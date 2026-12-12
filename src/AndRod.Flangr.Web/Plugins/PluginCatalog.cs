using System.Reflection;
using AndRod.Flangr.Application.DataSources.Plugin;
using AndRod.Flangr.Plugins;

namespace AndRod.Flangr.Web.Plugins;

/// <summary>
/// The plugins of the plugins folder: each subfolder <c>&lt;Name&gt;/&lt;Name&gt;.dll</c> is loaded into a context
/// of its own and runs only if it was built against the gateway's major.minor. A plugin that cannot be loaded or
/// throws is skipped or marked failed; the gateway starts anyway.
/// </summary>
public sealed class PluginCatalog
{
    private static readonly string ContractsName = typeof(IGatewayPlugin).Assembly.GetName().Name!;

    private readonly List<Slot> _slots;

    // What each plugin registered (descriptors, menu items, sign-in buttons), by the plugin's folder; by reference, as
    // equal records may differ in owner.
    private readonly Dictionary<object, string> _owners = new(ReferenceEqualityComparer.Instance);

    private IReadOnlyList<Assembly> _assemblies;

    private PluginCatalog(List<Slot> slots)
    {
        _slots = slots;
        _assemblies = RunningAssemblies();
    }

    /// <summary>The version of the plugin contracts, which is the gateway's version.</summary>
    public static Version HostVersion { get; } = typeof(IGatewayPlugin).Assembly.GetName().Version!;

    /// <summary>Every folder of the plugins folder, sorted by name.</summary>
    public IReadOnlyList<PluginEntry> Entries => _slots.Select(s => s.Entry).ToList();

    /// <summary>The main assemblies of the running plugins.</summary>
    public IReadOnlyList<Assembly> Assemblies => _assemblies;

    /// <summary>
    /// Whether a Settings menu item is shown: the gateway's own always, a plugin's only while the plugin runs.
    /// </summary>
    public bool IsShown(SettingsNavItem item) => IsOn(item);

    /// <summary>
    /// Whether a sign-in button is shown (its own predicate aside): the gateway's own always, a plugin's only while
    /// the plugin runs.
    /// </summary>
    public bool IsShown(SignInButton button) => IsOn(button);

    /// <summary>Whether a data source kind is offered: only while the plugin that registered it runs.</summary>
    public bool IsShown(DataSourceKind kind) => IsOn(kind);

    /// <summary>
    /// Whether a registration belongs to a plugin that does not run (any more), so its sign-in method or session
    /// check is left out. For <see cref="AndRod.Flangr.Application.Security.SignInSlots.IsolateSignInSlotFailures"/>.
    /// </summary>
    public bool IsSwitchedOff(ServiceDescriptor descriptor) => !IsOn(descriptor);

    private bool IsOn(object registered) =>
        !_owners.TryGetValue(registered, out string? folder)
        || _slots.Any(s => s.Entry.Folder == folder && s.Entry.State == PluginState.Running);

    /// <summary>
    /// Logs what became of each plugin so far, with the exception of one that could not be loaded or configured.
    /// </summary>
    public void LogStates(ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(logger);

        foreach (Slot slot in _slots)
        {
            PluginEntry plugin = slot.Entry;
            if (plugin.State == PluginState.Running)
            {
                logger.LogInformation("Plugin {Folder} ({Name}) is running.", plugin.Folder, plugin.Name);
            }
            else
            {
                logger.LogWarning(
                    slot.Error,
                    "Plugin {Folder} is {State}: {Problem}",
                    plugin.Folder,
                    plugin.State,
                    plugin.Problem
                );
            }
        }
    }

    /// <summary>Loads the plugins of <paramref name="directory"/>; a missing directory has none.</summary>
    public static PluginCatalog Load(string directory, Version hostVersion)
    {
        List<Slot> slots = [];
        if (!Directory.Exists(directory))
        {
            return new PluginCatalog(slots);
        }

        List<(string Name, bool IsFolder)> items;
        try
        {
            items = Directory
                .EnumerateDirectories(directory)
                .Select(d => (Name: Path.GetFileName(d), IsFolder: true))
                // Such as .pending, where uploaded plugins wait for the next start.
                .Where(i => !i.Name.StartsWith('.'))
                .Concat(
                    Directory
                        .EnumerateFiles(directory, "*.dll")
                        .Select(f => (Name: Path.GetFileName(f), IsFolder: false))
                )
                .OrderBy(i => i.Name, StringComparer.Ordinal)
                .ToList();
        }
        catch (Exception e) when (e is UnauthorizedAccessException or IOException)
        {
            // A folder the service user can't read (or a broken mount) is one problem on the list, not a crash.
            slots.Add(Slot.Skipped(directory, "The plugins folder could not be read: " + e.Message, error: e));
            return new PluginCatalog(slots);
        }

        HashSet<string> names = new(StringComparer.Ordinal);
        foreach ((string name, bool isFolder) in items)
        {
            Slot slot = isFolder
                ? LoadFolder(Path.Combine(directory, name), name, hostVersion)
                : Slot.Skipped(name, "Plugins go in a folder of their own.");
            if (slot.Entry.State == PluginState.Running && !names.Add(slot.Entry.Name!))
            {
                slot = new Slot(
                    slot.Entry with
                    {
                        State = PluginState.Skipped,
                        Problem = $"Another plugin is already called {slot.Entry.Name}.",
                    },
                    null,
                    null,
                    null
                );
            }

            slots.Add(slot);
        }

        return new PluginCatalog(slots);
    }

    // Reads the plugin's references before running any of its code, so a mismatched plugin never runs.
    private static Slot LoadFolder(string path, string folder, Version hostVersion)
    {
        string dll = Path.Combine(path, folder + ".dll");
        if (!File.Exists(dll))
        {
            return Slot.Skipped(folder, $"No {folder}.dll in the folder.");
        }

        Version? builtFor = null;
        try
        {
            Assembly assembly;
            try
            {
                assembly = new PluginLoadContext(dll).LoadFromAssemblyPath(dll);
            }
            catch (BadImageFormatException)
            {
                return Slot.Skipped(folder, "Not a .NET assembly.");
            }

            builtFor = assembly.GetReferencedAssemblies().FirstOrDefault(r => r.Name == ContractsName)?.Version;
            if (builtFor is null)
            {
                return Slot.Skipped(folder, "Not a gateway plugin.");
            }

            if (builtFor.Major != hostVersion.Major || builtFor.Minor != hostVersion.Minor)
            {
                string needs = $"{builtFor.Major}.{builtFor.Minor}";
                string has = $"{hostVersion.Major}.{hostVersion.Minor}";
                return Slot.Skipped(folder, $"{folder} needs gateway {needs}; this is {has}.", builtFor);
            }

            Type[] types = assembly
                .GetExportedTypes()
                .Where(t =>
                    t.IsClass
                    && !t.IsAbstract
                    && typeof(IGatewayPlugin).IsAssignableFrom(t)
                    && t.GetConstructor(Type.EmptyTypes) is not null
                )
                .ToArray();
            if (types.Length != 1)
            {
                return Slot.Skipped(
                    folder,
                    types.Length == 0 ? "Not a gateway plugin." : $"Found {types.Length} plugin classes; expected one.",
                    builtFor
                );
            }

            // Unwrapped, so a throwing constructor shows its own message rather than the reflection wrapper's.
            IGatewayPlugin plugin = (IGatewayPlugin)
                Activator.CreateInstance(
                    types[0],
                    BindingFlags.Public | BindingFlags.Instance | BindingFlags.DoNotWrapExceptions,
                    null,
                    null,
                    null
                )!;
            PluginEntry entry = new(folder, plugin.Name, builtFor, PluginState.Running, null);
            return new Slot(entry, plugin, assembly, null);
        }
        catch (Exception e)
        {
            return Slot.Skipped(folder, "Could not be loaded: " + e.Message, builtFor, e);
        }
    }

    /// <summary>
    /// Lets each running plugin register its services; a plugin that throws is skipped and the services are put back
    /// as they were before it, whatever it added, removed or replaced.
    /// </summary>
    public void ConfigureServices(PluginContext context)
    {
        foreach (Slot slot in Running())
        {
            List<ServiceDescriptor> before = context.Services.ToList();
            try
            {
                slot.Plugin!.ConfigureServices(
                    new PluginContext(
                        context.Services,
                        context.Configuration,
                        context.Environment,
                        context.UseAppDatabase
                    )
                );
            }
            catch (Exception e)
            {
                context.Services.Clear();
                foreach (ServiceDescriptor descriptor in before)
                {
                    context.Services.Add(descriptor);
                }

                Mark(slot, PluginState.Skipped, "Could not be loaded: " + e.Message, e);
                continue;
            }

            HashSet<ServiceDescriptor> existing = new(before, ReferenceEqualityComparer.Instance);
            foreach (ServiceDescriptor descriptor in context.Services.Where(d => !existing.Contains(d)))
            {
                _owners[descriptor] = slot.Entry.Folder;
                // A keyed descriptor (e.g. a data source kind's service) throws on ImplementationInstance.
                if (
                    !descriptor.IsKeyedService
                    && descriptor.ImplementationInstance is SettingsNavItem or SignInButton or DataSourceKind
                )
                {
                    _owners[descriptor.ImplementationInstance] = slot.Entry.Folder;
                }
            }
        }
    }

    /// <summary>Lets each running plugin add its endpoints; a plugin that throws is marked failed.</summary>
    public void Configure(WebApplication app)
    {
        foreach (Slot slot in Running())
        {
            try
            {
                slot.Plugin!.Configure(app);
            }
            catch (Exception e)
            {
                Fail(slot, e, app.Services);
            }
        }
    }

    /// <summary>Lets each running plugin prepare its data; a plugin that throws is marked failed.</summary>
    public async Task InitializeAsync(IServiceProvider services, CancellationToken ct)
    {
        foreach (Slot slot in Running())
        {
            try
            {
                await slot.Plugin!.InitializeAsync(services, ct);
            }
            catch (Exception e)
            {
                Fail(slot, e, services);
            }
        }
    }

    private List<Assembly> RunningAssemblies() =>
        _slots.Where(s => s.Entry.State == PluginState.Running).Select(s => s.Assembly!).ToList();

    // A copy, since a failing plugin changes its slot.
    private List<Slot> Running() => _slots.Where(s => s.Entry.State == PluginState.Running).ToList();

    private void Fail(Slot slot, Exception e, IServiceProvider services)
    {
        services
            .GetRequiredService<ILogger<PluginCatalog>>()
            .LogError(e, "Plugin {Folder} failed to start.", slot.Entry.Folder);
        Mark(slot, PluginState.Failed, "Failed to start: " + e.Message, e);
    }

    private void Mark(Slot slot, PluginState state, string problem, Exception error)
    {
        int index = _slots.IndexOf(slot);
        _slots[index] = slot with { Entry = slot.Entry with { State = state, Problem = problem }, Error = error };
        _assemblies = RunningAssemblies();
    }

    // Error is only for the log, never shown on the page.
    private sealed record Slot(PluginEntry Entry, IGatewayPlugin? Plugin, Assembly? Assembly, Exception? Error)
    {
        public static Slot Skipped(
            string folder,
            string problem,
            Version? builtFor = null,
            Exception? error = null
        ) => new(new PluginEntry(folder, null, builtFor, PluginState.Skipped, problem), null, null, error);
    }
}

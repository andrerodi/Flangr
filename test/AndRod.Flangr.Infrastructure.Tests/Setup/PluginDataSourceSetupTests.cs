using AndRod.Flangr.Application.DataSources;
using AndRod.Flangr.Application.DataSources.GetDataSources;
using AndRod.Flangr.Application.DataSources.Plugin;
using AndRod.Flangr.Application.DataSources.Plugin.AddPluginDataSourceVariables;
using AndRod.Flangr.Application.DataSources.Plugin.CreatePluginDataSource;
using AndRod.Flangr.Application.DataSources.Plugin.GetPluginDataSource;
using AndRod.Flangr.Application.DataSources.Plugin.UpdatePluginDataSource;
using AndRod.Flangr.Application.Security;
using AndRod.Flangr.Domain.DataSources;
using AndRod.Flangr.Domain.DataSources.Plugin;
using AndRod.Flangr.Domain.Security;
using Ardalis.Result;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AndRod.Flangr.Infrastructure.Tests.Setup;

public sealed class PluginDataSourceSetupTests : IAsyncDisposable
{
    private const string KIND = "fake-kind";

    private readonly FakeKindService _service = new();
    private readonly MediatorTestHost _host;

    public PluginDataSourceSetupTests()
    {
        _host = new MediatorTestHost(services =>
        {
            services.AddSingleton(new DataSourceKind(KIND, "Fake kind", "icon", typeof(object), typeof(FakeSettings)));
            services.AddKeyedScoped<IDataSourceKindService>(KIND, (_, _) => _service);
        });
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    private Task<Result<DataSourceId>> CreateAsync(
        string name = "Line 1",
        string type = KIND,
        object? settings = null
    ) => _host.SendAsync(new CreatePluginDataSourceCommand(type, name, settings ?? new FakeSettings("plc-1")));

    private async Task<List<DataSource>> StoredAsync()
    {
        await using var db = _host.Db.CreateContext();
        return await db.DataSources.AsNoTracking().ToListAsync(Ct);
    }

    [Fact]
    public async Task Add_variables_skips_known_paths_and_get_lists_them()
    {
        DataSourceId id = (await CreateAsync()).Value;

        Result first = await _host.SendAsync(
            new AddPluginDataSourceVariablesCommand(id, [new("aaa", "Alpha"), new("aaa"), new("bbb")])
        );
        Result again = await _host.SendAsync(new AddPluginDataSourceVariablesCommand(id, [new("aaa"), new("ccc")]));

        Assert.True(first.IsSuccess, string.Join("; ", first.Errors));
        Assert.True(again.IsSuccess, string.Join("; ", again.Errors));
        PluginDataSourceDetails details = (await _host.QueryAsync(new GetPluginDataSourceQuery(id))).Value;
        Assert.Equal(["aaa", "bbb", "ccc"], details.Variables.Select(v => v.Path));
        Assert.Equal("Alpha", details.Variables[0].Name);
        // The kind sees every variable the source will have, the old ones too.
        Assert.Equal(["aaa", "bbb", "ccc"], _service.Checked[^1].Order());
    }

    [Fact]
    public async Task Add_variables_refused_by_kind_adds_nothing()
    {
        DataSourceId id = (await CreateAsync()).Value;
        await _host.SendAsync(new AddPluginDataSourceVariablesCommand(id, [new("aaa")]));
        _service.CheckResult = Result.Invalid(new ValidationError("Reading 4,000 tags takes about 560 ms."));

        Result added = await _host.SendAsync(new AddPluginDataSourceVariablesCommand(id, [new("bbb"), new("ccc")]));

        Assert.Equal(ResultStatus.Invalid, added.Status);
        Assert.Equal("Reading 4,000 tags takes about 560 ms.", Assert.Single(added.ValidationErrors).ErrorMessage);
        Assert.Equal(["aaa", "bbb", "ccc"], _service.Checked[^1].Order());
        Assert.Equal(["aaa"], (await DetailsAsync(id)).Variables.Select(v => v.Path));
    }

    [Fact]
    public async Task Add_variables_returns_kind_warning_and_saves()
    {
        DataSourceId id = (await CreateAsync()).Value;
        _service.CheckResult = Result.SuccessWithMessage("Could not ask the device.");

        Result added = await _host.SendAsync(new AddPluginDataSourceVariablesCommand(id, [new("aaa")]));

        Assert.True(added.IsSuccess, string.Join("; ", added.Errors));
        Assert.Equal("Could not ask the device.", added.SuccessMessage);
        Assert.Equal(["aaa"], (await DetailsAsync(id)).Variables.Select(v => v.Path));
    }

    [Fact]
    public async Task Add_variables_with_only_known_paths_does_not_ask_kind()
    {
        DataSourceId id = (await CreateAsync()).Value;
        await _host.SendAsync(new AddPluginDataSourceVariablesCommand(id, [new("aaa")]));
        _service.Checked.Clear();

        Result added = await _host.SendAsync(new AddPluginDataSourceVariablesCommand(id, [new("aaa")]));

        Assert.True(added.IsSuccess);
        Assert.Empty(added.SuccessMessage);
        Assert.Empty(_service.Checked);
    }

    [Fact]
    public async Task Add_variables_to_unknown_source_is_not_found()
    {
        Result added = await _host.SendAsync(
            new AddPluginDataSourceVariablesCommand(DataSourceId.New(), [new("aaa")])
        );

        Assert.Equal(ResultStatus.NotFound, added.Status);
    }

    [Fact]
    public async Task Create_saves_core_row_and_settings()
    {
        Result<DataSourceId> created = await CreateAsync();

        Assert.True(created.IsSuccess, string.Join("; ", created.Errors));
        PluginDataSource stored = Assert.IsType<PluginDataSource>(Assert.Single(await StoredAsync()));
        Assert.Equal("Line 1", stored.Name);
        Assert.Equal(KIND, stored.PluginType);
        Assert.Equal(created.Value, stored.Id);
        Assert.Equal(new FakeSettings("plc-1"), _service.Saved[created.Value]);
    }

    [Fact]
    public async Task Create_returns_plugin_warning()
    {
        _service.SaveResult = Result.SuccessWithMessage("Careful");

        Result<DataSourceId> created = await CreateAsync();

        Assert.True(created.IsSuccess, string.Join("; ", created.Errors));
        Assert.Equal("Careful", created.SuccessMessage);
        Assert.Equal(created.Value, Assert.Single(await StoredAsync()).Id);
    }

    [Fact]
    public async Task Create_when_settings_save_fails_leaves_nothing()
    {
        _service.SaveResult = Result.Invalid(new ValidationError("Address", "Address is required."));

        Result<DataSourceId> created = await CreateAsync();

        Assert.Equal(ResultStatus.Invalid, created.Status);
        Assert.Empty(await StoredAsync());
    }

    [Fact]
    public async Task Create_when_kind_off_is_license_required()
    {
        _service.State = new DataSourceKindState(false, "License required");

        Result<DataSourceId> created = await CreateAsync();

        Assert.Equal(ResultStatus.Invalid, created.Status);
        Assert.Contains("License required", created.ValidationErrors.Select(e => e.ErrorMessage));
        Assert.Empty(await StoredAsync());
    }

    [Fact]
    public async Task Create_with_other_off_reason_shows_that_reason()
    {
        _service.State = new DataSourceKindState(false, "Driver missing");

        Result<DataSourceId> created = await CreateAsync();

        Assert.Contains("Driver missing", created.ValidationErrors.Select(e => e.ErrorMessage));
    }

    [Fact]
    public async Task Create_unknown_type_is_plugin_not_installed()
    {
        Result<DataSourceId> created = await CreateAsync(type: "nope");

        Assert.Equal(ResultStatus.Invalid, created.Status);
        Assert.Contains("Plugin not installed", created.ValidationErrors.Select(e => e.ErrorMessage));
    }

    [Fact]
    public async Task Create_with_wrong_settings_type_is_invalid()
    {
        Result<DataSourceId> created = await CreateAsync(settings: "not settings");

        Assert.Equal(ResultStatus.Invalid, created.Status);
        Assert.Empty(await StoredAsync());
    }

    [Fact]
    public async Task Create_duplicate_name_conflicts()
    {
        await CreateAsync();

        Result<DataSourceId> second = await CreateAsync();

        Assert.Equal(ResultStatus.Conflict, second.Status);
    }

    [Fact]
    public async Task Update_stale_version_conflicts()
    {
        DataSourceId id = (await CreateAsync()).Value;

        Result updated = await _host.SendAsync(
            new UpdatePluginDataSourceCommand(id, 99, "Line 1", new FakeSettings("x"))
        );

        Assert.Equal(ResultStatus.Conflict, updated.Status);
    }

    [Fact]
    public async Task Update_returns_plugin_warning()
    {
        DataSourceId id = (await CreateAsync()).Value;
        _service.SaveResult = Result.SuccessWithMessage("Careful");
        long version = (await DetailsAsync(id)).Version;

        Result updated = await _host.SendAsync(
            new UpdatePluginDataSourceCommand(id, version, "Line 1", new FakeSettings("x"))
        );

        Assert.True(updated.IsSuccess);
        Assert.Equal("Careful", updated.SuccessMessage);
        Assert.Equal(new FakeSettings("x"), _service.Saved[id]);
    }

    [Fact]
    public async Task Update_bumps_version_and_renames()
    {
        DataSourceId id = (await CreateAsync()).Value;
        PluginDataSourceDetails before = await DetailsAsync(id);

        Result updated = await _host.SendAsync(
            new UpdatePluginDataSourceCommand(id, before.Version, "Renamed", new FakeSettings("x"))
        );

        Assert.True(updated.IsSuccess, string.Join("; ", updated.Errors));
        PluginDataSourceDetails after = await DetailsAsync(id);
        Assert.Equal("Renamed", after.Name);
        Assert.True(after.Version > before.Version);
    }

    [Fact]
    public async Task Update_when_settings_save_fails_keeps_old_name()
    {
        DataSourceId id = (await CreateAsync()).Value;
        PluginDataSourceDetails before = await DetailsAsync(id);
        _service.SaveResult = Result.Invalid(new ValidationError("Address", "bad"));

        Result updated = await _host.SendAsync(
            new UpdatePluginDataSourceCommand(id, before.Version, "Renamed", new FakeSettings("x"))
        );

        Assert.Equal(ResultStatus.Invalid, updated.Status);
        Assert.Equal("Line 1", (await DetailsAsync(id)).Name);
    }

    [Fact]
    public async Task Update_when_kind_off_is_refused()
    {
        DataSourceId id = (await CreateAsync()).Value;
        _service.State = new DataSourceKindState(false, "License required");

        Result updated = await _host.SendAsync(
            new UpdatePluginDataSourceCommand(id, 0, "Line 1", new FakeSettings("x"))
        );

        Assert.Equal(ResultStatus.Invalid, updated.Status);
    }

    [Fact]
    public async Task Get_returns_details_with_settings()
    {
        DataSourceId id = (await CreateAsync()).Value;

        PluginDataSourceDetails details = await DetailsAsync(id);

        Assert.Equal("Line 1", details.Name);
        Assert.Equal(KIND, details.PluginType);
        Assert.Equal(new FakeSettings("plc-1"), details.Settings);
    }

    [Fact]
    public async Task List_shows_kind_name_endpoint_and_unavailable_reason()
    {
        await CreateAsync();

        DataSourceSummary on = Assert.Single(await _host.QueryAsync(new GetDataSourcesQuery()));
        Assert.Equal("Fake kind", on.Kind);
        Assert.Equal(KIND, on.PluginType);
        Assert.Equal("fake://plc-1", on.Endpoint);
        Assert.Null(on.Unavailable);

        _service.State = new DataSourceKindState(false, "License required");
        DataSourceSummary off = Assert.Single(await _host.QueryAsync(new GetDataSourcesQuery()));
        Assert.Equal("License required", off.Unavailable);
    }

    [Fact]
    public async Task List_without_plugin_shows_plugin_not_installed()
    {
        PluginDataSource orphan = PluginDataSource.Create("Orphan", "gone-kind").Value;
        _host.Seed(orphan);

        DataSourceSummary summary = Assert.Single(await _host.QueryAsync(new GetDataSourcesQuery()));

        Assert.Equal("Unknown plugin (gone-kind)", summary.Kind);
        Assert.Equal("gone-kind", summary.PluginType);
        Assert.Equal("", summary.Endpoint);
        Assert.Equal("Plugin not installed", summary.Unavailable);
    }

    [Fact]
    public async Task Unavailable_kind_is_not_listed_and_is_plugin_not_installed()
    {
        await using AsyncServiceScope scope = _host.CreateServiceScope();
        // The default availability says yes.
        DataSourceKinds kinds = scope.ServiceProvider.GetRequiredService<DataSourceKinds>();
        Assert.Contains(kinds.All, k => k.PluginType == KIND);

        await using var host = new MediatorTestHost(services =>
        {
            services.AddSingleton(new DataSourceKind(KIND, "Fake kind", "icon", typeof(object), typeof(FakeSettings)));
            services.AddKeyedScoped<IDataSourceKindService>(KIND, (_, _) => _service);
            services.AddSingleton<IDataSourceKindAvailability>(new Unavailable());
        });
        await using AsyncServiceScope scope2 = host.CreateServiceScope();
        DataSourceKinds hidden = scope2.ServiceProvider.GetRequiredService<DataSourceKinds>();

        Assert.Empty(hidden.All);
        Assert.Equal(new DataSourceKindState(false, "Plugin not installed"), hidden.StateOf(KIND));
        Assert.Null(hidden.Service(KIND));
    }

    [Fact]
    public async Task Viewer_cannot_create()
    {
        _host.AsUser(new CurrentUser("v", "viewer", "Viewer", SignInMethod.Local, Role.Viewer));

        Result<DataSourceId> created = await CreateAsync();

        Assert.Equal(ResultStatus.Forbidden, created.Status);
    }

    [Fact]
    public async Task Create_when_settings_save_errors_returns_the_error_and_leaves_nothing()
    {
        _service.SaveResult = Result.Error(new ErrorList(["Disk full."]));

        Result<DataSourceId> created = await CreateAsync();

        Assert.Equal(ResultStatus.Error, created.Status);
        Assert.Equal(["Disk full."], created.Errors);
        Assert.Empty(await StoredAsync());
    }

    [Fact]
    public async Task Create_when_settings_save_conflicts_returns_the_conflict_and_leaves_nothing()
    {
        _service.SaveResult = Result.Conflict("Address is used by Line 2.");

        Result<DataSourceId> created = await CreateAsync();

        Assert.Equal(ResultStatus.Conflict, created.Status);
        Assert.Equal(["Address is used by Line 2."], created.Errors);
        Assert.Empty(await StoredAsync());
    }

    [Fact]
    public async Task Create_when_settings_save_fails_otherwise_returns_a_generic_error()
    {
        _service.SaveResult = Result.Unavailable("Busy.");

        Result<DataSourceId> created = await CreateAsync();

        Assert.Equal(ResultStatus.Error, created.Status);
        Assert.Equal(["Saving the settings failed."], created.Errors);
        Assert.Empty(await StoredAsync());
    }

    [Fact]
    public async Task Create_when_kind_state_throws_is_plugin_not_installed()
    {
        _service.StateThrows = true;

        Result<DataSourceId> created = await CreateAsync();

        Assert.Equal(ResultStatus.Invalid, created.Status);
        Assert.Contains("Plugin not installed", created.ValidationErrors.Select(e => e.ErrorMessage));
    }

    [Fact]
    public async Task List_when_plugin_throws_on_load_shows_the_others()
    {
        DataSourceId broken = (await CreateAsync("Line 1")).Value;
        await CreateAsync("Line 2", settings: new FakeSettings("plc-2"));
        _service.LoadThrowsFor.Add(broken);

        IReadOnlyList<DataSourceSummary> list = await _host.QueryAsync(new GetDataSourcesQuery());

        Assert.Equal(["Line 1", "Line 2"], list.Select(s => s.Name));
        Assert.Equal("", list[0].Endpoint);
        Assert.Equal("fake://plc-2", list[1].Endpoint);
    }

    [Fact]
    public async Task List_when_plugin_throws_on_endpoint_shows_an_empty_endpoint()
    {
        await CreateAsync();
        _service.EndpointThrows = true;

        DataSourceSummary summary = Assert.Single(await _host.QueryAsync(new GetDataSourcesQuery()));

        Assert.Equal("Line 1", summary.Name);
        Assert.Equal("", summary.Endpoint);
    }

    [Fact]
    public async Task List_normalises_an_on_state_with_a_reason()
    {
        await CreateAsync();
        _service.State = new DataSourceKindState(true, "Trial, 3 days left");

        DataSourceSummary summary = Assert.Single(await _host.QueryAsync(new GetDataSourcesQuery()));

        Assert.Null(summary.Unavailable);
    }

    [Fact]
    public async Task Get_when_plugin_throws_on_load_is_an_error()
    {
        DataSourceId id = (await CreateAsync()).Value;
        _service.LoadThrowsFor.Add(id);

        Result<PluginDataSourceDetails> details = await _host.QueryAsync(new GetPluginDataSourceQuery(id));

        Assert.Equal(ResultStatus.Error, details.Status);
        Assert.Equal(["The plugin could not load the settings."], details.Errors);
    }

    [Fact]
    public async Task Get_when_kind_off_without_reason_is_license_required()
    {
        DataSourceId id = (await CreateAsync()).Value;
        _service.State = new DataSourceKindState(false, null);

        Result<PluginDataSourceDetails> details = await _host.QueryAsync(new GetPluginDataSourceQuery(id));

        Assert.Equal(ResultStatus.Invalid, details.Status);
        Assert.Equal("License required", Assert.Single(details.ValidationErrors).ErrorMessage);
    }

    [Fact]
    public async Task Add_variables_when_kind_off_is_refused_without_asking_the_kind()
    {
        DataSourceId id = (await CreateAsync()).Value;
        _service.State = new DataSourceKindState(false, "License required");

        Result added = await _host.SendAsync(new AddPluginDataSourceVariablesCommand(id, [new("abc")]));

        Assert.Equal(ResultStatus.Invalid, added.Status);
        Assert.Equal("License required", Assert.Single(added.ValidationErrors).ErrorMessage);
        Assert.Empty(_service.Checked);
        Assert.Equal(0, Assert.Single(await _host.QueryAsync(new GetDataSourcesQuery())).VariableCount);
    }

    [Fact]
    public async Task Add_variables_without_plugin_is_refused_and_saves_nothing()
    {
        PluginDataSource orphan = PluginDataSource.Create("Orphan", "gone-kind").Value;
        _host.Seed(orphan);

        Result added = await _host.SendAsync(new AddPluginDataSourceVariablesCommand(orphan.Id, [new("abc")]));

        Assert.Equal(ResultStatus.Invalid, added.Status);
        Assert.Equal("Plugin not installed", Assert.Single(added.ValidationErrors).ErrorMessage);
        Assert.Equal(0, Assert.Single(await _host.QueryAsync(new GetDataSourcesQuery())).VariableCount);
    }

    [Fact]
    public async Task Add_variables_with_too_short_path_is_refused()
    {
        DataSourceId id = (await CreateAsync()).Value;

        Result added = await _host.SendAsync(new AddPluginDataSourceVariablesCommand(id, [new("abc"), new("ab")]));

        Assert.Equal(ResultStatus.Invalid, added.Status);
        Assert.Contains(
            "Path must be at least 3 characters long.",
            added.ValidationErrors.Select(e => e.ErrorMessage)
        );
        Assert.Empty(_service.Checked);
        Assert.Empty((await DetailsAsync(id)).Variables);
    }

    [Fact]
    public async Task Add_variables_with_too_long_name_is_refused()
    {
        DataSourceId id = (await CreateAsync()).Value;

        Result added = await _host.SendAsync(
            new AddPluginDataSourceVariablesCommand(id, [new("abc", new string('n', 201))])
        );

        Assert.Equal(ResultStatus.Invalid, added.Status);
        Assert.Contains(
            "Name must not exceed 200 characters.",
            added.ValidationErrors.Select(e => e.ErrorMessage)
        );
        Assert.Empty((await DetailsAsync(id)).Variables);
    }

    [Fact]
    public async Task Add_variables_trims_the_name()
    {
        DataSourceId id = (await CreateAsync()).Value;

        Result added = await _host.SendAsync(
            new AddPluginDataSourceVariablesCommand(id, [new("abc", " " + new string('n', 200) + " ")])
        );

        Assert.True(added.IsSuccess, string.Join("; ", added.ValidationErrors.Select(e => e.ErrorMessage)));
        Assert.Equal(new string('n', 200), Assert.Single((await DetailsAsync(id)).Variables).Name);
    }

    private async Task<PluginDataSourceDetails> DetailsAsync(DataSourceId id) =>
        (await _host.QueryAsync(new GetPluginDataSourceQuery(id))).Value;

    private sealed record FakeSettings(string Address);

    private sealed class Unavailable : IDataSourceKindAvailability
    {
        public bool IsAvailable(DataSourceKind kind) => false;
    }

    private sealed class FakeKindService : IDataSourceKindService
    {
        public Dictionary<DataSourceId, object> Saved { get; } = [];
        public Result SaveResult { get; set; } = Result.Success();
        public Result CheckResult { get; set; } = Result.Success();
        public List<string[]> Checked { get; } = [];
        public DataSourceKindState State
        {
            get => StateThrows ? throw new InvalidOperationException("broken plugin") : _state;
            set => _state = value;
        }

        private DataSourceKindState _state = DataSourceKindState.On;
        public bool StateThrows { get; set; }
        public HashSet<DataSourceId> LoadThrowsFor { get; } = [];
        public bool EndpointThrows { get; set; }

        public string PluginType => KIND;
        public string DisplayName => "Fake kind";

        public bool IsOnWith(string licenseText, Guid installationId) => true;

        public object NewSettings() => new FakeSettings("");

        public Task<object?> LoadSettingsAsync(DataSourceId id, CancellationToken ct) =>
            LoadThrowsFor.Contains(id)
                ? throw new InvalidOperationException("broken settings")
                : Task.FromResult(Saved.GetValueOrDefault(id));

        public Task<Result> SaveSettingsAsync(DataSourceId id, object settings, CancellationToken ct)
        {
            if (SaveResult.IsSuccess)
            {
                Saved[id] = settings;
            }

            return Task.FromResult(SaveResult);
        }

        public Task<Result> CheckVariablesAsync(
            DataSourceId id,
            IReadOnlyList<DataSourceVariable> variables,
            CancellationToken ct
        )
        {
            Checked.Add([.. variables.Select(v => v.Path)]);
            return Task.FromResult(CheckResult);
        }

        public string Endpoint(object settings) =>
            EndpointThrows ? throw new InvalidOperationException("broken endpoint") : $"fake://{((FakeSettings)settings).Address}";

        public Result<IDataSourceConnector> CreateConnector(
            object settings,
            IReadOnlyList<DataSourceVariable> variables
        ) => throw new NotSupportedException();

        public string DefaultVariableName(DataSourceNode node) => node.Name;
    }
}

using System.Security.Claims;
using AndRod.Flangr.Application.DataSources.GetDataSources;
using AndRod.Flangr.Application.DataSources.Plugin.CreatePluginDataSource;
using AndRod.Flangr.Application.Persistence;
using AndRod.Flangr.Application.Security;
using AndRod.Flangr.Domain.DataSources;
using AndRod.Flangr.Domain.DataSources.Plugin;
using AndRod.Flangr.Web.Components.Nodes;
using AndRod.Flangr.Web.Components.Setup;
using AndRod.Flangr.Web.Setup;
using AndRod.Flangr.Web.Testing;
using AngleSharp.Dom;
using Ardalis.Result;
using Blazor.Diagrams;
using Bunit;
using Bunit.TestDoubles;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using MudBlazor.Services;
using NSubstitute;
using Point = Blazor.Diagrams.Core.Geometry.Point;

namespace AndRod.Flangr.Web.Tests.Pages;

/// <summary>
/// The node board with the test plugin's kind <c>test-source</c>: the components are rendered with bUnit, on the
/// services of the whole app with the plugin loaded, as an Engineer.
/// </summary>
public sealed class NodesPluginSourceTests : BunitContext
{
    private const string TEST_SOURCE = "test-source";

    private readonly PluginFolders _plugins = new();
    private readonly AppFactory _factory = new();
    private WebApplicationFactory<Program>? _app;
    private IServiceScope? _scope;

    private static CancellationToken Ct => Xunit.TestContext.Current.CancellationToken;

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            _scope?.Dispose();
            _app?.Dispose();
            _factory.Dispose();
            _plugins.Dispose();
        }
    }

    /// <summary>The app with the test plugin; <paramref name="settings"/> configure it, e.g. its kind off.</summary>
    private void StartApp(params (string Key, string Value)[] settings)
    {
        _plugins.AddTestPlugin();
        _app = _factory.WithWebHostBuilder(b =>
        {
            b.UseSetting("Plugins:Directory", _plugins.Root);
            foreach ((string key, string value) in settings)
            {
                b.UseSetting(key, value);
            }
        });
        _scope = _app.Services.CreateScope();

        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddMudServices();
        BunitAuthorizationContext auth = AddAuthorization();
        auth.SetAuthorized("engineer");
        auth.SetRoles(nameof(Domain.Security.Role.Engineer));
        auth.SetPolicies("Engineer");
        auth.SetClaims(
            new Claim(ClaimTypes.NameIdentifier, "engineer-id"),
            new Claim(SessionClaims.DISPLAY_NAME, "Engineer"),
            new Claim(SessionClaims.METHOD, SignInMethod.Local.Value)
        );
        IServiceScopeFactory appScopes = _app.Services.GetRequiredService<IServiceScopeFactory>();
        Services.AddScoped(sp => new ScopedMediator(appScopes, sp.GetRequiredService<AuthenticationStateProvider>()));
        // DataSourceKinds and the rest come from the app.
        Services.AddFallbackServiceProvider(_scope.ServiceProvider);
    }

    private ScopedMediator Mediator => Services.GetRequiredService<ScopedMediator>();

    private async Task<DataSourceSummary> SummaryAsync(string name) =>
        Assert.Single(await Mediator.QueryAsync(new GetDataSourcesQuery(), Ct), s => s.Name == name);

    private IRenderedComponent<MudDialogProvider> ShowDialog(DialogParameters<PluginDataSourceDialog> parameters)
    {
        IRenderedComponent<MudDialogProvider> provider = Render<MudDialogProvider>();
        _ = Services.GetRequiredService<IDialogService>().ShowAsync<PluginDataSourceDialog>("Data source", parameters);
        provider.WaitForAssertion(() => Assert.Equal(2, provider.FindAll("input").Count));
        return provider;
    }

    // The name field updates as one types; the test plugin's address field when it loses focus.
    private static Task TypeNameAsync(IRenderedComponent<MudDialogProvider> dialog, string value) =>
        dialog.FindAll("input")[0].InputAsync(new ChangeEventArgs { Value = value });

    private static Task TypeAddressAsync(IRenderedComponent<MudDialogProvider> dialog, string value) =>
        dialog.FindAll("input")[1].ChangeAsync(new ChangeEventArgs { Value = value });

    private static async Task SaveAsync(IRenderedComponent<MudDialogProvider> provider)
    {
        await provider.FindAll("button").Single(b => b.TextContent.Contains("Save")).ClickAsync(new());
        provider.WaitForAssertion(() => Assert.Empty(provider.FindAll(".mud-dialog")));
    }

    private IRenderedComponent<MudPopoverProvider> OpenAddMenu()
    {
        IRenderedComponent<MudPopoverProvider> popovers = Render<MudPopoverProvider>();
        IRenderedComponent<AddSourceMenu> menu = Render<AddSourceMenu>();
        menu.Find("button").Click();
        popovers.WaitForAssertion(() => Assert.Contains("OPC UA", popovers.Markup));
        return popovers;
    }

    [Fact]
    public void Add_menu_lists_test_source()
    {
        StartApp();

        IRenderedComponent<MudPopoverProvider> popovers = OpenAddMenu();

        Assert.Contains("Test source", popovers.Markup);
    }

    [Fact]
    public void Add_menu_hides_kind_when_off()
    {
        StartApp(("TestPlugin:SourceOff", "Trial ended"));

        IRenderedComponent<MudPopoverProvider> popovers = OpenAddMenu();

        Assert.DoesNotContain("Test source", popovers.Markup);
    }

    [Fact]
    public async Task Creating_test_source_through_dialog_lists_it_with_endpoint()
    {
        StartApp();
        IRenderedComponent<MudDialogProvider> dialog = ShowDialog(new() { { x => x.PluginType, TEST_SOURCE } });

        IReadOnlyList<IElement> inputs = dialog.FindAll("input");
        Assert.Equal("test-host", inputs[1].GetAttribute("value"));
        await TypeNameAsync(dialog, "Plant A");
        await TypeAddressAsync(dialog, "plc-7");
        await SaveAsync(dialog);

        DataSourceSummary source = await SummaryAsync("Plant A");
        Assert.Equal("Test source", source.Kind);
        Assert.Equal("test://plc-7", source.Endpoint);
        Assert.Null(source.Unavailable);
    }

    [Fact]
    public async Task Editing_test_source_saves_settings_and_shows_the_plugins_warning()
    {
        StartApp(("TestPlugin:SaveWarning", "Address not reachable yet"));
        Result<DataSourceId> created = await Mediator.SendAsync(
            new CreatePluginDataSourceCommand(TEST_SOURCE, "Plant B", CreateSettings()),
            Ct
        );
        Assert.True(created.IsSuccess, string.Join(", ", created.Errors));
        IRenderedComponent<MudSnackbarProvider> snackbars = Render<MudSnackbarProvider>();
        IRenderedComponent<MudDialogProvider> dialog = ShowDialog(new() { { x => x.Id, created.Value } });

        IReadOnlyList<IElement> inputs = dialog.FindAll("input");
        Assert.Equal("Plant B", inputs[0].GetAttribute("value"));
        Assert.Equal("old-host", inputs[1].GetAttribute("value"));
        await TypeAddressAsync(dialog, "new-host");
        await SaveAsync(dialog);

        Assert.Equal("test://new-host", (await SummaryAsync("Plant B")).Endpoint);
        snackbars.WaitForAssertion(() => Assert.Contains("Address not reachable yet", snackbars.Markup));
    }

    [Fact]
    public async Task Unavailable_source_shows_reason_and_only_delete()
    {
        StartApp(("TestPlugin:SourceOff", "Trial ended"));
        IAppDbContext db = _scope!.ServiceProvider.GetRequiredService<IAppDbContext>();
        db.DataSources.Add(PluginDataSource.Create("Plant C", TEST_SOURCE).Value);
        await db.SaveChangesAsync(Ct);
        DataSourceSummary source = await SummaryAsync("Plant C");
        Assert.Equal("Trial ended", source.Unavailable);

        IRenderedComponent<SourceNodeWidget> widget = Render<SourceNodeWidget>(p =>
            p.AddCascadingValue(new BlazorDiagram())
                .Add(x => x.Node, new SourceNode(source, new Point(0, 0), Substitute.For<IFlowActions>()))
        );

        IElement chip = widget.Find(".flow-node-unavailable");
        Assert.Contains("Trial ended", chip.TextContent);
        Assert.Contains("mud-chip-color-warning", chip.ClassName);
        Assert.True(widget.Find("button[title='Edit']").HasAttribute("disabled"));
        Assert.True(widget.Find("button[title='Variables']").HasAttribute("disabled"));
        Assert.False(widget.Find("button[title='Delete']").HasAttribute("disabled"));
    }

    [Fact]
    public async Task Source_node_shows_the_kinds_icon_by_plugin_type_not_by_name()
    {
        StartApp();
        Result<DataSourceId> created = await Mediator.SendAsync(
            new CreatePluginDataSourceCommand(TEST_SOURCE, "Plant D", CreateSettings()),
            Ct
        );
        Assert.True(created.IsSuccess, string.Join(", ", created.Errors));
        DataSourceSummary source = await SummaryAsync("Plant D");
        Assert.Equal(TEST_SOURCE, source.PluginType);

        // A display name that matches no kind: the icon still comes from the plugin type.
        IRenderedComponent<SourceNodeWidget> widget = Render<SourceNodeWidget>(p =>
            p.AddCascadingValue(new BlazorDiagram())
                .Add(
                    x => x.Node,
                    new SourceNode(source with { Kind = "Renamed" }, new Point(0, 0), Substitute.For<IFlowActions>())
                )
        );

        Assert.Equal(Icons.Material.Filled.Science, widget.FindComponent<FlowNodeCard>().Instance.Icon);
    }

    [Fact]
    public void Plugin_kind_without_own_path_texts_uses_the_generic_ones()
    {
        StartApp();

        VariablePathTexts texts = VariablePathTexts.Of(
            Services.GetRequiredService<Application.DataSources.Plugin.DataSourceKinds>().Service(TEST_SOURCE)!
        );

        Assert.Equal(new VariablePathTexts("Add by path", null, "path"), texts);
    }

    [Fact]
    public async Task Variables_dialog_of_plugin_source_speaks_of_paths_not_node_ids()
    {
        StartApp();
        Result<DataSourceId> created = await Mediator.SendAsync(
            new CreatePluginDataSourceCommand(TEST_SOURCE, "Plant E", CreateSettings()),
            Ct
        );
        Assert.True(created.IsSuccess, string.Join(", ", created.Errors));
        IRenderedComponent<MudDialogProvider> provider = Render<MudDialogProvider>();

        _ = Services.GetRequiredService<IDialogService>().ShowAsync<DataSourceVariablesDialog>(
            "Variables",
            new DialogParameters<DataSourceVariablesDialog>
            {
                { x => x.Id, created.Value },
                { x => x.Kind, "Test source" },
            }
        );

        provider.WaitForAssertion(() => Assert.Contains("or enter a path", provider.Markup));
        Assert.Contains("Add by path", provider.Markup);
        Assert.DoesNotContain("node id", provider.Markup);
        Assert.DoesNotContain("ns=2;s=Machine1.Temperature", provider.Markup);
    }

    // The settings model lives in the plugin, which this project does not reference.
    private object CreateSettings()
    {
        object settings = Services.GetRequiredService<Application.DataSources.Plugin.DataSourceKinds>()
            .Service(TEST_SOURCE)!.NewSettings();
        settings.GetType().GetProperty("Address")!.SetValue(settings, "old-host");
        return settings;
    }
}

using System.IO.Compression;
using AndRod.Flangr.Web.Plugins;
using AndRod.Flangr.Web.Testing;
using Bunit;
using Bunit.TestDoubles;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using MudBlazor.Services;
using NSubstitute;
using PluginsPage = AndRod.Flangr.Web.Components.Pages.Settings.Plugins;

namespace AndRod.Flangr.Web.Tests.Pages;

public sealed class PluginsPageUploadTests : BunitContext
{
    private readonly PluginFolders _plugins = new();
    private readonly IGatewayRestart _restart = Substitute.For<IGatewayRestart>();
    private readonly IDialogService _dialogs = Substitute.For<IDialogService>();

    protected override void Dispose(bool disposing)
    {
        _plugins.Dispose();
        base.Dispose(disposing);
    }

    private IRenderedComponent<PluginsPage> RenderPage(bool admin = true)
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddMudServices();
        Services.AddSingleton(_dialogs);
        Services.AddSingleton(PluginCatalog.Load(_plugins.Root, PluginCatalog.HostVersion));
        Services.AddSingleton(new PluginDirectory(_plugins.Root));
        Services.AddSingleton(_restart);

        BunitAuthorizationContext auth = AddAuthorization();
        auth.SetAuthorized("someone");
        if (admin)
        {
            auth.SetPolicies("Admin");
        }

        return Render<PluginsPage>();
    }

    private static byte[] PluginZip()
    {
        using MemoryStream stream = new();
        using (ZipArchive zip = new(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (string name in new[] { "Acme.Extra.dll", "Acme.Extra.deps.json" })
            {
                using StreamWriter writer = new(zip.CreateEntry(name).Open());
                writer.Write("x");
            }
        }

        return stream.ToArray();
    }

    private static void Upload(IRenderedComponent<PluginsPage> page, byte[] bytes) =>
        page.FindComponent<InputFile>().UploadFiles(InputFileContent.CreateFromBinary(bytes, "plugin.zip"));

    [Fact]
    public void Page_ShowsWarning()
    {
        IRenderedComponent<PluginsPage> page = RenderPage();

        Assert.Contains(
            "Plugins run with the gateway's full rights on this server. Only upload plugins you trust.",
            page.Markup
        );
    }

    [Fact]
    public void Upload_ValidZip_ShowsPendingAndRestart()
    {
        IRenderedComponent<PluginsPage> page = RenderPage();

        Upload(page, PluginZip());

        page.WaitForAssertion(() =>
        {
            Assert.Contains("Acme.Extra", page.Markup);
            Assert.Contains("Restart to activate", page.Markup);
            Assert.Contains("Restart now", page.Markup);
            Assert.Contains("If Flangr does not run as a service, start it again yourself.", page.Markup);
        });
        Assert.Equal(["Acme.Extra"], PendingPlugins.Names(_plugins.Root));
    }

    [Fact]
    public void Upload_InvalidZip_ShowsReasonAndStagesNothing()
    {
        IRenderedComponent<PluginsPage> page = RenderPage();

        Upload(page, [1, 2, 3, 4, 5, 6, 7, 8]);

        page.WaitForAssertion(() => Assert.Contains("Not a valid zip file.", page.Markup));
        Assert.Empty(PendingPlugins.Names(_plugins.Root));
        Assert.DoesNotContain("Restart now", page.Markup);
    }

    [Fact]
    public void Upload_RefusedWhenNoLongerAdmin()
    {
        IRenderedComponent<PluginsPage> page = RenderPage(admin: false);

        Upload(page, PluginZip());

        page.WaitForAssertion(() => Assert.Contains("Only admins can install plugins.", page.Markup));
        Assert.Empty(PendingPlugins.Names(_plugins.Root));
    }

    [Fact]
    public void RestartNow_Confirmed_CallsRestart()
    {
        Directory.CreateDirectory(Path.Combine(_plugins.Root, PluginPackage.PENDING_FOLDER, "Acme.Extra"));
        _dialogs
            .ShowMessageBoxAsync(
                Arg.Any<string?>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<string?>(),
                Arg.Any<DialogOptions?>()
            )
            .Returns(true);
        IRenderedComponent<PluginsPage> page = RenderPage();

        page.FindAll("button").Single(b => b.TextContent.Contains("Restart now")).Click();

        page.WaitForAssertion(() => _restart.Received(1).Restart());
    }
}

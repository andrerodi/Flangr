using AndRod.Flangr.Application.Users;
using AndRod.Flangr.Web.Components.Settings;
using AndRod.Flangr.Web.Setup;
using Bunit;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using MudBlazor.Services;
using NSubstitute;

namespace AndRod.Flangr.Web.Tests.Pages;

public sealed class LocalUserDialogTests : BunitContext
{
    private sealed class FixedClash(string? warning) : IUserNameClashCheck
    {
        public Task<string?> FindClashAsync(string userName, CancellationToken ct) => Task.FromResult(warning);
    }

    private sealed class ThrowingClash : IUserNameClashCheck
    {
        public Task<string?> FindClashAsync(string userName, CancellationToken ct) =>
            throw new InvalidOperationException("The check broke.");
    }

    private sealed class TokenRecordingClash : IUserNameClashCheck
    {
        public CancellationToken? Token { get; private set; }

        public Task<string?> FindClashAsync(string userName, CancellationToken ct)
        {
            Token = ct;
            return Task.FromResult<string?>(null);
        }
    }

    private IRenderedComponent<MudDialogProvider> Render(params IUserNameClashCheck[] checks)
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddMudServices();
        Services.AddScoped<ScopedMediator>(_ => new ScopedMediator(
            Substitute.For<IServiceScopeFactory>(),
            Substitute.For<AuthenticationStateProvider>()
        ));
        foreach (IUserNameClashCheck check in checks)
        {
            Services.AddSingleton(check);
        }

        // The dialog renders inside MudBlazor's own dialog host, as in the app.
        IRenderedComponent<MudDialogProvider> provider = Render<MudDialogProvider>();
        _ = Services.GetRequiredService<IDialogService>().ShowAsync<LocalUserDialog>();
        provider.WaitForElement("input");
        return provider;
    }

    private static async Task TypeNameAsync(IRenderedComponent<MudDialogProvider> dialog)
    {
        AngleSharp.Dom.IElement input = dialog.Find("input");
        await input.InputAsync(new Microsoft.AspNetCore.Components.ChangeEventArgs { Value = "jdoe" });
        await input.BlurAsync();
    }

    [Fact]
    public async Task NewUser_ClashCheckWarns_ShowsTheWarning()
    {
        IRenderedComponent<MudDialogProvider> dialog = Render(new FixedClash("clash!"));

        await TypeNameAsync(dialog);

        dialog.WaitForAssertion(() => Assert.Contains("clash!", dialog.Markup));
    }

    [Fact]
    public async Task NewUser_NoClash_ShowsNoWarning()
    {
        IRenderedComponent<MudDialogProvider> dialog = Render(new FixedClash(null));

        await TypeNameAsync(dialog);

        Assert.DoesNotContain("mud-alert", dialog.Markup);
    }

    // A broken check (say, of a plugin that failed to start) must not take the dialog down: admins create local
    // accounts exactly when other sign-in breaks.
    [Fact]
    public async Task NewUser_ClashCheckThrows_DialogStaysAndShowsTheOtherWarnings()
    {
        IRenderedComponent<MudDialogProvider> dialog = Render(new ThrowingClash(), new FixedClash("clash!"));

        await TypeNameAsync(dialog);

        dialog.WaitForAssertion(() => Assert.Contains("clash!", dialog.Markup));
        Assert.NotEmpty(dialog.FindAll("input"));
    }

    // A slow directory server must not stall the dialog: the checks get a token that times out.
    [Fact]
    public async Task NewUser_ClashCheck_GetsACancellableToken()
    {
        TokenRecordingClash check = new();
        IRenderedComponent<MudDialogProvider> dialog = Render(check);

        await TypeNameAsync(dialog);

        dialog.WaitForAssertion(() => Assert.True(check.Token?.CanBeCanceled));
    }
}

using AndRod.Flangr.Domain.Security;
using AndRod.Flangr.EnterpriseSignIn.ActiveDirectory;
using AndRod.Flangr.EnterpriseSignIn.Settings;
using AndRod.Flangr.EnterpriseSignIn.Tests.Settings;
using Ardalis.Result;
using NSubstitute;

namespace AndRod.Flangr.EnterpriseSignIn.Tests.ActiveDirectory;

public sealed class DirectoryNameClashCheckTests : IAsyncDisposable
{
    private const string Warning = "An Active Directory user with this name exists. This local account will hide it.";

    private readonly EnterpriseTestHost _host = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    private DirectoryNameClashCheck Check => _host.Get<DirectoryNameClashCheck>();

    private async Task EnableDirectoryAsync()
    {
        Result saved = await _host.WithServiceAsync(s =>
            s.UpdateActiveDirectoryAsync(
                new ActiveDirectorySettingsInput(
                    true,
                    "dc.corp.local",
                    636,
                    DirectorySecurity.Ldaps,
                    "DC=corp,DC=local",
                    "svc",
                    "svc-pw",
                    [new GroupRoleMapping("Admins", Role.Admin)]
                ),
                Ct
            )
        );
        Assert.True(saved.IsSuccess);
    }

    private void DirectoryHasUser(Result<bool> answer) =>
        _host.Directory.UserExistsAsync(default!, default, Ct).ReturnsForAnyArgs(answer);

    [Fact]
    public async Task NameClash_NullWhenOff_WarningWhenFound_NullWhenUnreachable()
    {
        await _host.Cache.LoadAsync(Ct);
        DirectoryHasUser(true);

        Assert.Null(await Check.FindClashAsync("jdoe", Ct));
        await _host.Directory.DidNotReceiveWithAnyArgs().UserExistsAsync(default!, default, Ct);

        await EnableDirectoryAsync();
        Assert.Equal(Warning, await Check.FindClashAsync("jdoe", Ct));
        await _host
            .Directory.Received(1)
            .UserExistsAsync(Arg.Any<ActiveDirectorySettings>(), new DirectoryUserName("jdoe", false), Arg.Any<CancellationToken>());

        DirectoryHasUser(false);
        Assert.Null(await Check.FindClashAsync("jdoe", Ct));

        DirectoryHasUser(Result<bool>.Unavailable("down"));
        Assert.Null(await Check.FindClashAsync("jdoe", Ct));
    }

    [Theory]
    [InlineData("*")]
    [InlineData("  ")]
    public async Task NameClash_UnparsableName_ReturnsNull_WithoutCallingTheDirectory(string name)
    {
        await EnableDirectoryAsync();
        DirectoryHasUser(true);

        Assert.Null(await Check.FindClashAsync(name, Ct));
        await _host.Directory.DidNotReceiveWithAnyArgs().UserExistsAsync(default!, default, Ct);
    }

    [Fact]
    public async Task NameClash_DirectoryThrows_ReturnsNull()
    {
        await EnableDirectoryAsync();
        _host
            .Directory.UserExistsAsync(default!, default, Ct)
            .ReturnsForAnyArgs<Task<Result<bool>>>(_ => throw new InvalidOperationException("LDAP blew up"));

        Assert.Null(await Check.FindClashAsync("jdoe", Ct));
    }

    // The plugin failed to start, so its settings never loaded: no warning, and the local account can still be made.
    [Fact]
    public async Task NameClash_SettingsNotLoaded_ReturnsNull()
    {
        DirectoryHasUser(true);

        Assert.Null(await Check.FindClashAsync("jdoe", Ct));
        await _host.Directory.DidNotReceiveWithAnyArgs().UserExistsAsync(default!, default, Ct);
    }
}

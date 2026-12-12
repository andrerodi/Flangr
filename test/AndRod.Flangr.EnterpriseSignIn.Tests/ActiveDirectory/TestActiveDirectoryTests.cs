using AndRod.Flangr.Domain.Security;
using AndRod.Flangr.EnterpriseSignIn.ActiveDirectory;
using AndRod.Flangr.EnterpriseSignIn.Settings;
using AndRod.Flangr.EnterpriseSignIn.Tests.Settings;
using Ardalis.Result;
using NSubstitute;

namespace AndRod.Flangr.EnterpriseSignIn.Tests.ActiveDirectory;

/// <summary>The settings page's "test" of the Active Directory form, ported from the old test query.</summary>
public sealed class TestActiveDirectoryTests : IAsyncDisposable
{
    private static readonly GroupRoleMapping[] AdminMapping = [new("Admins", Role.Admin)];

    private readonly EnterpriseTestHost _host = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private IActiveDirectoryClient Directory => _host.Directory;

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    private static ActiveDirectorySettingsInput AdForm(
        string? password = "svc-pw",
        bool enabled = true,
        string host = "dc.corp.local"
    ) => new(enabled, host, 636, DirectorySecurity.Ldaps, "DC=corp,DC=local", "svc", password, AdminMapping);

    private Task<Result> SaveAsync(ActiveDirectorySettingsInput form) =>
        _host.WithServiceAsync(s => s.UpdateActiveDirectoryAsync(form, Ct));

    private Task<Result<ActiveDirectoryTestReport>> TestAsync(ActiveDirectorySettingsInput form, string user, string password) =>
        _host.WithServiceAsync(s => s.TestActiveDirectoryAsync(form, user, password, Ct));

    private void DirectoryAnswers(Result<DirectoryUser> answer) =>
        Directory.AuthenticateAsync(default!, default, default!, Ct).ReturnsForAnyArgs(answer);

    private Task DidNotCallTheDirectoryAsync() =>
        Directory.DidNotReceiveWithAnyArgs().AuthenticateAsync(default!, default, default!, Ct);

    [Fact]
    public async Task TestActiveDirectory_ReportsRoleAndUnresolvedGroups()
    {
        Assert.True((await SaveAsync(AdForm("stored-pw"))).IsSuccess);
        DirectoryAnswers(new DirectoryUser("jdoe", "John Doe", new HashSet<string> { "Admins" }, ["Ghosts"]));

        // Unsaved form: disabled, no new password, so the stored password is used.
        Result<ActiveDirectoryTestReport> result = await TestAsync(AdForm(password: null, enabled: false), "CORP\\jdoe", "pw");

        Assert.True(result.IsSuccess);
        ActiveDirectoryTestReport report = result.Value;
        Assert.True(report.PasswordOk);
        Assert.Equal("John Doe", report.DisplayName);
        Assert.Equal(["Admins"], report.MatchedGroups);
        Assert.Equal(["Ghosts"], report.UnresolvedGroups);
        Assert.Equal(Role.Admin, report.Role);
        Assert.Null(report.Problem);

        await Directory
            .Received(1)
            .AuthenticateAsync(
                Arg.Is<ActiveDirectorySettings>(s =>
                    s.Host == "dc.corp.local" && !s.Enabled && s.ServiceAccountPassword.Value == "stored-pw"
                ),
                Arg.Is<DirectoryUserName>(u => u.Name == "jdoe"),
                "pw",
                Arg.Any<CancellationToken>()
            );
        Assert.True((await _host.WithServiceAsync(s => s.GetAsync(Ct))).ActiveDirectory.Enabled);
    }

    [Fact]
    public async Task TestActiveDirectory_NotMapped_ReportsTheRefusal()
    {
        DirectoryAnswers(new DirectoryUser("jdoe", "John Doe", new HashSet<string>(), []));

        Result<ActiveDirectoryTestReport> result = await TestAsync(AdForm(), "jdoe", "pw");

        Assert.True(result.Value.PasswordOk);
        Assert.Null(result.Value.Role);
        Assert.Equal("The user is not in any mapped group, so sign-in would be refused.", result.Value.Problem);
    }

    [Fact]
    public async Task TestActiveDirectory_WrongPassword_ReportsProblem_NotFailure()
    {
        DirectoryAnswers(Result<DirectoryUser>.Unauthorized());

        Result<ActiveDirectoryTestReport> result = await TestAsync(AdForm(), "jdoe", "bad");

        Assert.True(result.IsSuccess);
        Assert.False(result.Value.PasswordOk);
        Assert.Equal("The user name or password is wrong.", result.Value.Problem);
        Assert.Null(result.Value.Role);
    }

    [Theory]
    [InlineData("Could not reach the directory server x:636, or its certificate is not trusted.")]
    [InlineData("The service account could not sign in.")]
    public async Task TestActiveDirectory_Unavailable_PassesTheClientCauseThrough(string cause)
    {
        DirectoryAnswers(Result<DirectoryUser>.Unavailable(cause));

        Result<ActiveDirectoryTestReport> result = await TestAsync(AdForm(), "jdoe", "pw");

        Assert.True(result.IsSuccess);
        Assert.False(result.Value.PasswordOk);
        Assert.Equal(cause, result.Value.Problem);
    }

    [Fact]
    public async Task TestActiveDirectory_Forbidden_ReportsDisabledOrLocked()
    {
        DirectoryAnswers(Result<DirectoryUser>.Forbidden("whatever"));

        Result<ActiveDirectoryTestReport> result = await TestAsync(AdForm(), "jdoe", "pw");

        Assert.Equal("The account is disabled or locked.", result.Value.Problem);
    }

    [Fact]
    public async Task TestActiveDirectory_TypedPassword_OverridesTheStoredOne()
    {
        Assert.True((await SaveAsync(AdForm("stored-pw"))).IsSuccess);
        DirectoryAnswers(Result<DirectoryUser>.Unauthorized());

        await TestAsync(AdForm("typed-pw"), "jdoe", "pw");

        await Directory
            .Received(1)
            .AuthenticateAsync(
                Arg.Is<ActiveDirectorySettings>(s => s.ServiceAccountPassword.Value == "typed-pw"),
                Arg.Any<DirectoryUserName>(),
                "pw",
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task TestActiveDirectory_ServerChanged_BlankPassword_IsInvalid_AndNeverCallsTheDirectory()
    {
        Assert.True((await SaveAsync(AdForm("stored-pw"))).IsSuccess);

        Result<ActiveDirectoryTestReport> result = await TestAsync(
            AdForm(password: null, host: "evil.example.com"),
            "jdoe",
            "pw"
        );

        Assert.Equal(ResultStatus.Invalid, result.Status);
        await DidNotCallTheDirectoryAsync();
    }

    [Fact]
    public async Task TestActiveDirectory_BlankHost_IsInvalid_AndNeverCallsTheDirectory()
    {
        Result<ActiveDirectoryTestReport> result = await TestAsync(AdForm(enabled: false, host: ""), "jdoe", "pw");

        Assert.Equal(ResultStatus.Invalid, result.Status);
        await DidNotCallTheDirectoryAsync();
    }

    [Fact]
    public async Task TestActiveDirectory_InvalidForm_IsInvalid_AndNeverCallsTheDirectory()
    {
        Result<ActiveDirectoryTestReport> result = await TestAsync(AdForm() with { Port = 0 }, "jdoe", "pw");

        Assert.Equal(ResultStatus.Invalid, result.Status);
        await DidNotCallTheDirectoryAsync();
    }

    [Theory]
    [InlineData("", "pw")]
    [InlineData("jdoe", "")]
    [InlineData("*", "pw")]
    public async Task TestActiveDirectory_MissingUserOrPassword_IsInvalid_AndNeverCallsTheDirectory(string user, string password)
    {
        Result<ActiveDirectoryTestReport> result = await TestAsync(AdForm(), user, password);

        Assert.Equal(ResultStatus.Invalid, result.Status);
        await DidNotCallTheDirectoryAsync();
    }

}

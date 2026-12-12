using AndRod.Flangr.Application.Security;
using AndRod.Flangr.Application.Users;
using AndRod.Flangr.Domain.Security;
using AndRod.Flangr.EnterpriseSignIn.ActiveDirectory;
using AndRod.Flangr.EnterpriseSignIn.Settings;
using AndRod.Flangr.EnterpriseSignIn.Tests.Settings;
using Ardalis.Result;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace AndRod.Flangr.EnterpriseSignIn.Tests.ActiveDirectory;

/// <summary>
/// The plugin's Active Directory method behind the core's <see cref="PasswordSignIn"/>, with no local accounts, so
/// every typed name reaches it.
/// </summary>
public sealed class ActiveDirectoryPasswordSignInTests : IAsyncDisposable
{
    private const string Password = "a-long-enough-password";
    private const string NotMapped = "Your account is not in any group that has access to this gateway.";

    private readonly EnterpriseTestHost _host = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private IActiveDirectoryClient Directory => _host.Directory;

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    private async Task EnableDirectoryAsync(params GroupRoleMapping[] mappings)
    {
        if (mappings.Length == 0)
        {
            mappings = [new GroupRoleMapping("Admins", Role.Admin)];
        }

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
                    mappings
                ),
                Ct
            )
        );
        Assert.True(saved.IsSuccess);
    }

    private void DirectoryAnswers(Result<DirectoryUser> answer) =>
        Directory.AuthenticateAsync(default!, default, default!, Ct).ReturnsForAnyArgs(answer);

    private static DirectoryUser Jdoe(params string[] groups) =>
        new("jdoe", "John Doe", new HashSet<string>(groups, StringComparer.OrdinalIgnoreCase), []);

    // The core's sign-in, with a user store that knows no local account.
    private async Task<Result<AuthenticatedUser>> SignInAsync(string name, string password)
    {
        await _host.Cache.LoadAsync(Ct);
        using UserManager<LocalUser> users = new(
            Substitute.For<IUserStore<LocalUser>>(),
            null!,
            null!,
            null!,
            null!,
            null!,
            null!,
            null!,
            NullLogger<UserManager<LocalUser>>.Instance
        );
        PasswordSignIn signIn = new(
            users,
            [_host.Get<ActiveDirectoryPasswordSignIn>()],
            NullLogger<PasswordSignIn>.Instance
        );
        return await signIn.SignInAsync(name, password, Ct);
    }

    private Task DidNotCallTheDirectoryAsync() =>
        Directory.DidNotReceiveWithAnyArgs().AuthenticateAsync(default!, default, default!, Ct);

    [Fact]
    public async Task PasswordSignIn_ValidAdUser_SignsIn()
    {
        await EnableDirectoryAsync();
        DirectoryAnswers(Jdoe("Admins"));

        Result<AuthenticatedUser> result = await SignInAsync("jdoe", Password);

        Assert.True(result.IsSuccess);
        Assert.Equal(EnterpriseSignInMethods.ActiveDirectory, result.Value.Method);
        Assert.Equal("ActiveDirectory", result.Value.Method.Value);
    }

    [Fact]
    public async Task SignIn_UnknownName_AdOff_IsUnauthorized()
    {
        Result<AuthenticatedUser> result = await SignInAsync("nobody", Password);

        Assert.Equal(ResultStatus.Unauthorized, result.Status);
        await DidNotCallTheDirectoryAsync();
    }

    [Fact]
    public async Task SignIn_AdUserInMappedGroups_GetsHighestRole()
    {
        await EnableDirectoryAsync(new GroupRoleMapping("Viewers", Role.Viewer), new GroupRoleMapping("Admins", Role.Admin));
        DirectoryAnswers(new DirectoryUser("jdoe", "John Doe", new HashSet<string> { "viewers", "ADMINS" }, ["Ghosts"]));

        Result<AuthenticatedUser> result = await SignInAsync(@"CORP\jdoe", Password);

        Assert.True(result.IsSuccess);
        Assert.Equal("ad:jdoe", result.Value.Id);
        Assert.Equal("jdoe", result.Value.UserName);
        Assert.Equal("John Doe", result.Value.DisplayName);
        Assert.Equal(EnterpriseSignInMethods.ActiveDirectory, result.Value.Method);
        Assert.Equal(Role.Admin, result.Value.Role);
        Assert.Null(result.Value.SecurityStamp);
        await Directory
            .Received(1)
            .AuthenticateAsync(
                Arg.Is<ActiveDirectorySettings>(s =>
                    s.Host == "dc.corp.local" && s.ServiceAccountPassword.Value == "svc-pw"
                ),
                new DirectoryUserName("jdoe", false),
                Password,
                Ct
            );
    }

    [Fact]
    public async Task SignIn_AdUserInNoMappedGroup_IsForbidden()
    {
        await EnableDirectoryAsync(new GroupRoleMapping("Admins", Role.Admin));
        DirectoryAnswers(Jdoe());

        Result<AuthenticatedUser> result = await SignInAsync("jdoe", Password);

        Assert.Equal(ResultStatus.Forbidden, result.Status);
        Assert.Contains(NotMapped, result.Errors);
    }

    [Fact]
    public async Task SignIn_DirectoryUnavailable_ReturnsUnavailable()
    {
        await EnableDirectoryAsync();
        DirectoryAnswers(Result<DirectoryUser>.Unavailable("The directory server cannot be reached."));

        Result<AuthenticatedUser> result = await SignInAsync("jdoe", Password);

        Assert.Equal(ResultStatus.Unavailable, result.Status);
        Assert.Contains("The directory server cannot be reached.", result.Errors);
    }

    [Fact]
    public async Task SignIn_EmptyName_IsUnauthorized_WithoutCallingTheDirectory()
    {
        await EnableDirectoryAsync();

        Result<AuthenticatedUser> result = await SignInAsync("  ", Password);

        Assert.Equal(ResultStatus.Unauthorized, result.Status);
        await DidNotCallTheDirectoryAsync();
    }

    [Theory]
    [InlineData("*")]
    [InlineData(@"CORP\")]
    public async Task SignIn_UnparsableName_AdOn_IsUnauthorized_WithoutCallingTheDirectory(string name)
    {
        await EnableDirectoryAsync();

        Result<AuthenticatedUser> result = await SignInAsync(name, Password);

        Assert.Equal(ResultStatus.Unauthorized, result.Status);
        await DidNotCallTheDirectoryAsync();
    }

    [Fact]
    public async Task SignIn_DirectoryForbidden_PassesThroughWithItsMessage()
    {
        await EnableDirectoryAsync();
        DirectoryAnswers(Result<DirectoryUser>.Forbidden("The account is locked."));

        Result<AuthenticatedUser> result = await SignInAsync("jdoe", Password);

        Assert.Equal(ResultStatus.Forbidden, result.Status);
        Assert.Contains("The account is locked.", result.Errors);
    }

    [Fact]
    public async Task SignIn_DirectoryInvalid_KeepsStatusAndValidationErrors()
    {
        await EnableDirectoryAsync();
        DirectoryAnswers(Result<DirectoryUser>.Invalid(new ValidationError("Bad.")));

        Result<AuthenticatedUser> result = await SignInAsync("jdoe", Password);

        Assert.Equal(ResultStatus.Invalid, result.Status);
        Assert.Contains(result.ValidationErrors, e => e.ErrorMessage == "Bad.");
    }

    [Fact]
    public async Task SignIn_DirectoryCancelled_Propagates()
    {
        await EnableDirectoryAsync();
        Directory
            .AuthenticateAsync(default!, default, default!, Ct)
            .ReturnsForAnyArgs<Task<Result<DirectoryUser>>>(_ => throw new OperationCanceledException());

        await Assert.ThrowsAsync<OperationCanceledException>(() => SignInAsync("jdoe", Password));
    }

    [Fact]
    public async Task SignIn_EmptyPassword_IsUnauthorized_WithoutCallingTheDirectory()
    {
        await EnableDirectoryAsync();

        Result<AuthenticatedUser> result = await _host
            .Get<ActiveDirectoryPasswordSignIn>()
            .SignInAsync("jdoe", string.Empty, Ct);

        Assert.Equal(ResultStatus.Unauthorized, result.Status);
        await DidNotCallTheDirectoryAsync();
    }

    [Fact]
    public void ActiveDirectory_KeepsTheSessionClaimOfTheCore()
    {
        Assert.Equal(SignInMethod.From("ActiveDirectory"), EnterpriseSignInMethods.ActiveDirectory);
        Assert.Equal(SignInMethod.From("OpenIdConnect"), EnterpriseSignInMethods.OpenIdConnect);
    }

    // The plugin failed to start, so its settings never loaded: the next method is tried, nothing throws.
    [Fact]
    public async Task PasswordSignIn_SettingsNotLoaded_IsUnauthorizedWithoutCallingLdap()
    {
        DirectoryAnswers(Jdoe("Admins"));

        ActiveDirectoryPasswordSignIn method = _host.Get<ActiveDirectoryPasswordSignIn>();

        Result<AuthenticatedUser> result = await method.SignInAsync("jdoe", Password, Ct);

        Assert.Equal(ResultStatus.Unauthorized, result.Status);
        await DidNotCallTheDirectoryAsync();
    }
}

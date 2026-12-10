using AndRod.Flangr.Application.Users;
using AndRod.Flangr.Domain.Security;
using AndRod.Flangr.Infrastructure.Security;
using AndRod.Flangr.Infrastructure.Tests.Setup;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace AndRod.Flangr.Infrastructure.Tests.Security;

public sealed class Argon2IdentityPasswordHasherTests : IAsyncDisposable
{
    private readonly MediatorTestHost _host = new();

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    private static LocalUser NewUser(string name) =>
        new()
        {
            UserName = name,
            DisplayName = name,
            Role = Role.Viewer,
            IsEnabled = true,
        };

    [Fact]
    public async Task Hasher_HashThenVerify_Succeeds()
    {
        await using AsyncServiceScope scope = _host.CreateServiceScope();
        IPasswordHasher<LocalUser> hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<LocalUser>>();
        LocalUser user = NewUser("anna");

        string hash = hasher.HashPassword(user, "correct horse battery");

        Assert.IsType<Argon2IdentityPasswordHasher>(hasher);
        Assert.Equal(
            PasswordVerificationResult.Success,
            hasher.VerifyHashedPassword(user, hash, "correct horse battery")
        );
    }

    [Fact]
    public async Task Hasher_WrongPassword_Fails()
    {
        await using AsyncServiceScope scope = _host.CreateServiceScope();
        IPasswordHasher<LocalUser> hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<LocalUser>>();
        LocalUser user = NewUser("anna");
        string hash = hasher.HashPassword(user, "correct horse battery");

        Assert.Equal(PasswordVerificationResult.Failed, hasher.VerifyHashedPassword(user, hash, "wrong password!!"));
        Assert.Equal(PasswordVerificationResult.Failed, hasher.VerifyHashedPassword(user, null!, "anything"));
        Assert.Equal(PasswordVerificationResult.Failed, hasher.VerifyHashedPassword(user, "", "anything"));
    }

    [Fact]
    public async Task CreateUser_ElevenCharacterPassword_Fails()
    {
        await using AsyncServiceScope scope = _host.CreateServiceScope();
        UserManager<LocalUser> users = scope.ServiceProvider.GetRequiredService<UserManager<LocalUser>>();

        IdentityResult result = await users.CreateAsync(NewUser("bob"), "aaaaaaaaaaa");

        Assert.False(result.Succeeded);
        Assert.Contains(result.Errors, e => e.Code == "PasswordTooShort");
    }

    [Fact]
    public async Task CreateUser_TwelveCharacters_NoCompositionRules_Succeeds()
    {
        await using AsyncServiceScope scope = _host.CreateServiceScope();
        UserManager<LocalUser> users = scope.ServiceProvider.GetRequiredService<UserManager<LocalUser>>();

        IdentityResult result = await users.CreateAsync(NewUser("carl"), "aaaaaaaaaaaa");

        Assert.True(result.Succeeded, string.Join(", ", result.Errors.Select(e => e.Description)));
        LocalUser? stored = await users.FindByNameAsync("carl");
        Assert.NotNull(stored);
        Assert.Equal(Role.Viewer, stored.Role);
    }
}

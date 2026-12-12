using AndRod.Flangr.Application.Security;
using AndRod.Flangr.Application.Users;
using AndRod.Flangr.Application.Users.CreateLocalUser;
using AndRod.Flangr.Application.Users.DeleteLocalUser;
using AndRod.Flangr.Application.Users.GetLocalUsers;
using AndRod.Flangr.Application.Users.ResetLocalUserPassword;
using AndRod.Flangr.Application.Users.UpdateLocalUser;
using AndRod.Flangr.Domain.Security;
using AndRod.Flangr.Infrastructure.Tests.Setup;
using Ardalis.Result;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AndRod.Flangr.Infrastructure.Tests.Users;

public sealed class LocalUserCommandsTests : IAsyncDisposable
{
    private const string Password = "a-long-enough-password";
    private const string LastAdminMessage = "At least one enabled administrator must remain.";

    private readonly MediatorTestHost _host = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    private async Task<Guid> CreateAsync(string name, Role role = Role.Viewer)
    {
        Result<Guid> result = await _host.SendAsync(new CreateLocalUserCommand(name, name.ToUpperInvariant(), role, Password));
        Assert.True(result.IsSuccess);
        return result.Value;
    }

    private async Task<LocalUser> LoadAsync(Guid id)
    {
        using var db = _host.Db.CreateContext();
        return await db.Users.SingleAsync(u => u.Id == id, Ct);
    }

    [Fact]
    public async Task Create_StoresTheUser()
    {
        Guid id = await CreateAsync("jdoe", Role.Engineer);

        LocalUser user = await LoadAsync(id);
        Assert.Equal("jdoe", user.UserName);
        Assert.Equal(Role.Engineer, user.Role);
        Assert.True(user.IsEnabled);
    }

    [Fact]
    public async Task Create_DuplicateUserName_IsInvalid()
    {
        await CreateAsync("jdoe");

        Result<Guid> result = await _host.SendAsync(new CreateLocalUserCommand("JDoe", "J", Role.Viewer, Password));

        Assert.Equal(ResultStatus.Invalid, result.Status);
        Assert.Contains(result.ValidationErrors, e => e.Identifier == "UserName");
    }

    [Fact]
    public async Task Create_ShortPassword_IsInvalid_WithoutEchoingIt()
    {
        Result<Guid> result = await _host.SendAsync(new CreateLocalUserCommand("jdoe", "J", Role.Viewer, "short"));

        Assert.Equal(ResultStatus.Invalid, result.Status);
        Assert.DoesNotContain("short", new CreateLocalUserCommand("jdoe", "J", Role.Viewer, "short").ToString());
    }

    [Fact]
    public async Task Update_LastEnabledAdmin_Demote_IsInvalid()
    {
        Guid admin = await CreateAsync("root", Role.Admin);

        Result result = await _host.SendAsync(new UpdateLocalUserCommand(admin, "Root", Role.Viewer, true));

        Assert.Equal(ResultStatus.Invalid, result.Status);
        Assert.Contains(result.ValidationErrors, e => e.ErrorMessage == LastAdminMessage);
        Assert.Equal(Role.Admin, (await LoadAsync(admin)).Role);
    }

    [Fact]
    public async Task Update_LastEnabledAdmin_Disable_IsInvalid()
    {
        Guid admin = await CreateAsync("root", Role.Admin);

        Result result = await _host.SendAsync(new UpdateLocalUserCommand(admin, "Root", Role.Admin, false));

        Assert.Equal(ResultStatus.Invalid, result.Status);
        Assert.Contains(result.ValidationErrors, e => e.ErrorMessage == LastAdminMessage);
        Assert.True((await LoadAsync(admin)).IsEnabled);
    }

    [Fact]
    public async Task Update_AdminWhenAnotherEnabledAdminExists_CanBeDemoted()
    {
        Guid first = await CreateAsync("root", Role.Admin);
        await CreateAsync("root2", Role.Admin);

        Result result = await _host.SendAsync(new UpdateLocalUserCommand(first, "Root", Role.Viewer, true));

        Assert.True(result.IsSuccess);
    }

    [Fact]
    public async Task Update_UnknownUser_IsNotFound()
    {
        Result result = await _host.SendAsync(new UpdateLocalUserCommand(Guid.NewGuid(), "X", Role.Viewer, true));

        Assert.Equal(ResultStatus.NotFound, result.Status);
    }

    [Fact]
    public async Task Update_RoleChange_ChangesTheSecurityStamp()
    {
        await CreateAsync("root", Role.Admin);
        Guid id = await CreateAsync("jdoe");
        string before = (await LoadAsync(id)).SecurityStamp!;

        Result result = await _host.SendAsync(new UpdateLocalUserCommand(id, "J Doe", Role.Engineer, true));

        Assert.True(result.IsSuccess);
        LocalUser user = await LoadAsync(id);
        Assert.NotEqual(before, user.SecurityStamp);
        Assert.Equal("J Doe", user.DisplayName);
        Assert.Equal(Role.Engineer, user.Role);
    }

    [Fact]
    public async Task Update_OnlyDisplayName_KeepsTheSecurityStamp()
    {
        Guid id = await CreateAsync("jdoe");
        string before = (await LoadAsync(id)).SecurityStamp!;

        await _host.SendAsync(new UpdateLocalUserCommand(id, "New Name", Role.Viewer, true));

        Assert.Equal(before, (await LoadAsync(id)).SecurityStamp);
    }

    [Fact]
    public async Task Delete_LastEnabledAdmin_IsInvalid()
    {
        Guid admin = await CreateAsync("root", Role.Admin);

        Result result = await _host.SendAsync(new DeleteLocalUserCommand(admin));

        Assert.Equal(ResultStatus.Invalid, result.Status);
        Assert.Contains(result.ValidationErrors, e => e.ErrorMessage == LastAdminMessage);
        Assert.NotNull(await LoadAsync(admin));
    }

    [Fact]
    public async Task Delete_AdminWhenAnotherEnabledAdminExists_Succeeds()
    {
        Guid first = await CreateAsync("root", Role.Admin);
        await CreateAsync("root2", Role.Admin);

        Result result = await _host.SendAsync(new DeleteLocalUserCommand(first));

        Assert.True(result.IsSuccess);
        using var db = _host.Db.CreateContext();
        Assert.False(await db.Users.AnyAsync(u => u.Id == first, Ct));
    }

    [Fact]
    public async Task Delete_UnknownUser_IsNotFound()
    {
        Result result = await _host.SendAsync(new DeleteLocalUserCommand(Guid.NewGuid()));

        Assert.Equal(ResultStatus.NotFound, result.Status);
    }

    [Fact]
    public async Task ResetPassword_ShortPassword_IsInvalid()
    {
        Guid id = await CreateAsync("jdoe");

        Result result = await _host.SendAsync(new ResetLocalUserPasswordCommand(id, "short"));

        Assert.Equal(ResultStatus.Invalid, result.Status);
        Assert.DoesNotContain("short", new ResetLocalUserPasswordCommand(id, "short").ToString());
    }

    [Fact]
    public async Task ResetPassword_ChangesThePassword_AndTheStamp()
    {
        Guid id = await CreateAsync("jdoe");
        string before = (await LoadAsync(id)).SecurityStamp!;

        Result result = await _host.SendAsync(new ResetLocalUserPasswordCommand(id, "another-long-password"));

        Assert.True(result.IsSuccess);
        await using var scope = _host.CreateServiceScope();
        var users = scope.ServiceProvider.GetRequiredService<Microsoft.AspNetCore.Identity.UserManager<LocalUser>>();
        LocalUser user = (await users.FindByIdAsync(id.ToString()))!;
        Assert.True(await users.CheckPasswordAsync(user, "another-long-password"));
        Assert.False(await users.CheckPasswordAsync(user, Password));
        Assert.NotEqual(before, user.SecurityStamp);
    }

    [Fact]
    public async Task ResetPassword_ClearsLockout()
    {
        Guid id = await CreateAsync("jdoe");
        await using (var scope = _host.CreateServiceScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<Microsoft.AspNetCore.Identity.UserManager<LocalUser>>();
            LocalUser user = (await users.FindByIdAsync(id.ToString()))!;
            await users.SetLockoutEndDateAsync(user, DateTimeOffset.UtcNow.AddHours(1));
            for (int i = 0; i < 3; i++)
            {
                await users.AccessFailedAsync(user);
            }
        }

        Result result = await _host.SendAsync(new ResetLocalUserPasswordCommand(id, "another-long-password"));

        Assert.True(result.IsSuccess);
        LocalUser stored = await LoadAsync(id);
        Assert.Null(stored.LockoutEnd);
        Assert.Equal(0, stored.AccessFailedCount);
    }

    [Fact]
    public async Task ResetPassword_UnknownUser_IsNotFound()
    {
        Result result = await _host.SendAsync(new ResetLocalUserPasswordCommand(Guid.NewGuid(), Password));

        Assert.Equal(ResultStatus.NotFound, result.Status);
    }

    [Fact]
    public async Task AsEngineer_EveryUserCommand_IsForbidden()
    {
        Guid id = await CreateAsync("jdoe");
        _host.AsUser(new CurrentUser("e", "eng", "Eng", SignInMethod.Local, Role.Engineer));

        Assert.Equal(ResultStatus.Forbidden, (await _host.SendAsync(new CreateLocalUserCommand("x", "X", Role.Viewer, Password))).Status);
        Assert.Equal(ResultStatus.Forbidden, (await _host.SendAsync(new UpdateLocalUserCommand(id, "X", Role.Viewer, true))).Status);
        Assert.Equal(ResultStatus.Forbidden, (await _host.SendAsync(new ResetLocalUserPasswordCommand(id, Password))).Status);
        Assert.Equal(ResultStatus.Forbidden, (await _host.SendAsync(new DeleteLocalUserCommand(id))).Status);
        Assert.Equal(ResultStatus.Forbidden, (await _host.QueryAsync(new GetLocalUsersQuery())).Status);
    }

    [Fact]
    public async Task Get_ReturnsUsersSortedByName_WithoutHashes()
    {
        await CreateAsync("charlie", Role.Engineer);
        await CreateAsync("Zed");
        await CreateAsync("alice", Role.Admin);
        Guid bob = await CreateAsync("bob");
        await _host.SendAsync(new UpdateLocalUserCommand(bob, "Bob B", Role.Viewer, false));

        Result<IReadOnlyList<LocalUserRow>> result = await _host.QueryAsync(new GetLocalUsersQuery());

        Assert.True(result.IsSuccess);
        Assert.Equal(["alice", "bob", "charlie", "Zed"], result.Value.Select(r => r.UserName));
        LocalUserRow row = result.Value[1];
        Assert.Equal(bob, row.Id);
        Assert.Equal("Bob B", row.DisplayName);
        Assert.Equal(Role.Viewer, row.Role);
        Assert.False(row.IsEnabled);
        Assert.False(row.IsLockedOut);
        Assert.DoesNotContain(typeof(LocalUserRow).GetProperties(), p => p.Name.Contains("Hash", StringComparison.Ordinal));
    }
}

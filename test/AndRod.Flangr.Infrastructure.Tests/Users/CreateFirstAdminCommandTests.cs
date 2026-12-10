using AndRod.Flangr.Application.Users;
using AndRod.Flangr.Application.Users.CreateFirstAdmin;
using AndRod.Flangr.Domain.Security;
using AndRod.Flangr.Infrastructure.DependencyInjection;
using AndRod.Flangr.Infrastructure.Security;
using AndRod.Flangr.Infrastructure.Tests.Setup;
using Ardalis.Result;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AndRod.Flangr.Infrastructure.Tests.Users;

public sealed class CreateFirstAdminCommandTests : IAsyncLifetime
{
    private const string Password = "a-long-enough-password";

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "first-admin-" + Guid.NewGuid());
    private readonly MediatorTestHost _host;
    private SetupCodeFile _setupCode = null!;
    private string _code = "";

    public CreateFirstAdminCommandTests()
    {
        // Anonymous: nobody has signed in on a fresh install.
        _host = new MediatorTestHost(services => services.AddSetupCode(_directory)).AsUser(null);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _setupCode = _host.CreateServiceScope().ServiceProvider.GetRequiredService<SetupCodeFile>();
        await _setupCode.EnsureAsync(Ct);
        _code = (await File.ReadAllLinesAsync(_setupCode.FilePath, Ct))[0];
    }

    public async ValueTask DisposeAsync()
    {
        await _host.DisposeAsync();
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    private CreateFirstAdminCommand Command(string? code = null, string password = Password) =>
        new(code ?? _code, "admin", "The Admin", password);

    private async Task<List<LocalUser>> UsersAsync()
    {
        using var db = _host.Db.CreateContext();
        return await db.Users.ToListAsync(Ct);
    }

    [Fact]
    public async Task CreateFirstAdmin_WithTheCode_CreatesAnEnabledAdmin_AndConsumesTheCode()
    {
        Result result = await _host.SendAsync(Command());

        Assert.True(result.IsSuccess);
        LocalUser user = Assert.Single(await UsersAsync());
        Assert.Equal("admin", user.UserName);
        Assert.Equal("The Admin", user.DisplayName);
        Assert.Equal(Role.Admin, user.Role);
        Assert.True(user.IsEnabled);
        Assert.False(_setupCode.IsActive);
        Assert.False(File.Exists(_setupCode.FilePath));
    }

    [Fact]
    public async Task CreateFirstAdmin_Twice_SecondIsForbidden()
    {
        await _host.SendAsync(Command());

        Result second = await _host.SendAsync(Command());

        Assert.Equal(ResultStatus.Forbidden, second.Status);
        Assert.Single(await UsersAsync());
    }

    [Fact]
    public async Task CreateFirstAdmin_WrongCode_IsUnauthorized_AndCreatesNoUser()
    {
        Result result = await _host.SendAsync(Command(code: "AAAAA-AAAAA"));

        Assert.Equal(ResultStatus.Unauthorized, result.Status);
        Assert.Empty(await UsersAsync());
        Assert.True(_setupCode.IsActive);
    }

    [Fact]
    public async Task CreateFirstAdmin_ShortPassword_IsInvalid_OnPassword_AndTheCodeStaysActive()
    {
        const string password = "xq7-short";

        Result result = await _host.SendAsync(Command(password: password));

        Assert.Equal(ResultStatus.Invalid, result.Status);
        Assert.All(result.ValidationErrors, e => Assert.DoesNotContain(password, e.ErrorMessage, StringComparison.Ordinal));
        Assert.Contains(result.ValidationErrors, e => e.Identifier == "Password");
        Assert.Empty(await UsersAsync());
        Assert.True(_setupCode.IsActive);
        Assert.True(File.Exists(_setupCode.FilePath));
    }

    [Fact]
    public async Task CreateFirstAdmin_InvalidUserName_IsInvalidOnUserName()
    {
        Result result = await _host.SendAsync(new CreateFirstAdminCommand(_code, "bad name!", "The Admin", Password));

        Assert.Equal(ResultStatus.Invalid, result.Status);
        Assert.Contains(result.ValidationErrors, e => e.Identifier == "UserName");
        Assert.True(_setupCode.IsActive);
    }

    [Fact]
    public async Task CreateFirstAdmin_WhitespaceUserName_IsInvalidOnUserName()
    {
        Result result = await _host.SendAsync(new CreateFirstAdminCommand(_code, "   ", "The Admin", Password));

        Assert.Equal(ResultStatus.Invalid, result.Status);
        Assert.Contains(result.ValidationErrors, e => e.Identifier == "UserName");
        Assert.True(_setupCode.IsActive);
    }
}

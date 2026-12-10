using AndRod.Flangr.Application.Security;
using AndRod.Flangr.Application.Users;
using AndRod.Flangr.Application.Users.CreateLocalUser;
using AndRod.Flangr.Domain.Security;
using AndRod.Flangr.Infrastructure.Tests.Setup;
using Ardalis.Result;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using NSubstitute;

namespace AndRod.Flangr.Infrastructure.Tests.Security;

public sealed class PasswordSignInTests : IAsyncDisposable
{
    private const string Password = "a-long-enough-password";
    private readonly MediatorTestHost _host = new();
    private readonly FakeLogger<PasswordSignIn> _logger = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    private async Task CreateAsync(string name, Role role = Role.Viewer)
    {
        Result<Guid> result = await _host.SendAsync(new CreateLocalUserCommand(name, name.ToUpperInvariant(), role, Password));
        Assert.True(result.IsSuccess);
    }

    private async Task<Result<AuthenticatedUser>> SignInAsync(string name, string password)
    {
        await using AsyncServiceScope scope = _host.CreateServiceScope();
        await scope.ServiceProvider.GetRequiredService<SignInSettingsCache>().LoadAsync(Ct);
        return await scope.ServiceProvider.GetRequiredService<PasswordSignIn>().SignInAsync(name, password, Ct);
    }

    [Fact]
    public async Task SignIn_LocalCorrectPassword_ReturnsLocalUserWithRole()
    {
        await CreateAsync("jdoe", Role.Engineer);

        Result<AuthenticatedUser> result = await SignInAsync("JDoe", Password);

        Assert.True(result.IsSuccess);
        Assert.Equal("jdoe", result.Value.UserName);
        Assert.Equal("JDOE", result.Value.DisplayName);
        Assert.Equal(SignInMethod.Local, result.Value.Method);
        Assert.Equal(Role.Engineer, result.Value.Role);
        Assert.False(string.IsNullOrEmpty(result.Value.SecurityStamp));
    }

    [Fact]
    public async Task SignIn_LocalWrongPassword_IsUnauthorized()
    {
        await CreateAsync("jdoe");

        Result<AuthenticatedUser> result = await SignInAsync("jdoe", "wrong-password-here");

        Assert.Equal(ResultStatus.Unauthorized, result.Status);
    }

    [Fact]
    public async Task SignIn_DisabledLocal_IsForbidden_EvenWithTheRightPassword()
    {
        await CreateAsync("jdoe");
        await DisableAsync("jdoe");

        Result<AuthenticatedUser> result = await SignInAsync("jdoe", Password);

        Assert.Equal(ResultStatus.Forbidden, result.Status);
        Assert.Contains("This account is disabled.", result.Errors);
    }

    [Fact]
    public async Task SignIn_DisabledLocal_WrongPassword_IsUnauthorized()
    {
        await CreateAsync("jdoe");
        await DisableAsync("jdoe");

        Result<AuthenticatedUser> result = await SignInAsync("jdoe", "wrong-password-here");

        Assert.Equal(ResultStatus.Unauthorized, result.Status);
        using var db = _host.Db.CreateContext();
        Assert.Equal(1, (await db.Users.SingleAsync(Ct)).AccessFailedCount);
    }

    [Fact]
    public async Task SignIn_FiveWrongPasswords_LocksOut_SixthWithRightPasswordIsForbidden()
    {
        await CreateAsync("jdoe");
        for (int i = 0; i < 5; i++)
        {
            Assert.Equal(ResultStatus.Unauthorized, (await SignInAsync("jdoe", "wrong-password-here")).Status);
        }

        Result<AuthenticatedUser> result = await SignInAsync("jdoe", Password);

        Assert.Equal(ResultStatus.Forbidden, result.Status);
        Assert.Contains("Too many failed attempts. Try again in a few minutes.", result.Errors);
    }

    [Fact]
    public async Task SignIn_UnknownName_IsUnauthorized()
    {
        Result<AuthenticatedUser> result = await SignInAsync("nobody", Password);

        Assert.Equal(ResultStatus.Unauthorized, result.Status);
    }

    private static IPasswordSignInMethod Method(Result<AuthenticatedUser> result)
    {
        IPasswordSignInMethod method = Substitute.For<IPasswordSignInMethod>();
        method.SignInAsync(default!, default!, Ct).ReturnsForAnyArgs(result);
        return method;
    }

    private static AuthenticatedUser PluginUser(string name) =>
        new("test:" + name, name, name, SignInMethod.From("TestPlugin"), Role.Viewer, null);

    private async Task<Result<AuthenticatedUser>> SignInWithAsync(string name, string password, params IPasswordSignInMethod[] methods)
    {
        await using AsyncServiceScope scope = _host.CreateServiceScope();
        PasswordSignIn signIn = new(scope.ServiceProvider.GetRequiredService<UserManager<LocalUser>>(), methods, _logger);
        return await signIn.SignInAsync(name, password, Ct);
    }

    [Fact]
    public async Task SignIn_LocalUserExists_NoMethodIsAsked()
    {
        await CreateAsync("jdoe");
        IPasswordSignInMethod method = Method(PluginUser("jdoe"));

        Result<AuthenticatedUser> ok = await SignInWithAsync("jdoe", Password, method);
        Result<AuthenticatedUser> bad = await SignInWithAsync("jdoe", "wrong-password-here", method);

        Assert.Equal(SignInMethod.Local, ok.Value.Method);
        Assert.Equal(ResultStatus.Unauthorized, bad.Status);
        await method.DidNotReceiveWithAnyArgs().SignInAsync(default!, default!, Ct);
    }

    [Fact]
    public async Task SignIn_FirstMethodUnauthorized_AsksTheNext()
    {
        IPasswordSignInMethod first = Method(Result.Unauthorized());
        IPasswordSignInMethod second = Method(PluginUser("plugin-user"));

        Result<AuthenticatedUser> result = await SignInWithAsync(" plugin-user ", Password, first, second);

        Assert.True(result.IsSuccess);
        Assert.Equal("test:plugin-user", result.Value.Id);
        await first.Received(1).SignInAsync("plugin-user", Password, Ct);
        await second.Received(1).SignInAsync("plugin-user", Password, Ct);
    }

    [Fact]
    public async Task SignIn_AllMethodsUnauthorized_IsUnauthorized()
    {
        Result<AuthenticatedUser> result = await SignInWithAsync(
            "nobody", Password, Method(Result.Unauthorized()), Method(Result.Unauthorized()));

        Assert.Equal(ResultStatus.Unauthorized, result.Status);
    }

    [Fact]
    public async Task SignIn_MethodForbids_StopsThere()
    {
        IPasswordSignInMethod first = Method(Result.Forbidden("Not you."));
        IPasswordSignInMethod second = Method(PluginUser("jdoe"));

        Result<AuthenticatedUser> result = await SignInWithAsync("jdoe", Password, first, second);

        Assert.Equal(ResultStatus.Forbidden, result.Status);
        Assert.Contains("Not you.", result.Errors);
        await second.DidNotReceiveWithAnyArgs().SignInAsync(default!, default!, Ct);
    }

    [Theory]
    [InlineData("jdoe", "")]
    [InlineData("  ", Password)]
    public async Task SignIn_EmptyPassword_NoMethodIsAsked(string name, string password)
    {
        IPasswordSignInMethod method = Method(PluginUser("jdoe"));

        Result<AuthenticatedUser> result = await SignInWithAsync(name, password, method);

        Assert.Equal(ResultStatus.Unauthorized, result.Status);
        await method.DidNotReceiveWithAnyArgs().SignInAsync(default!, default!, Ct);
    }

    [Fact]
    public async Task SignIn_MethodThrows_IsLogged_AndTheNextIsAsked()
    {
        IPasswordSignInMethod broken = Substitute.For<IPasswordSignInMethod>();
        broken
            .SignInAsync(default!, default!, Ct)
            .ReturnsForAnyArgs<Task<Result<AuthenticatedUser>>>(_ => throw new InvalidOperationException("broken method"));
        IPasswordSignInMethod next = Method(PluginUser("plugin-user"));

        Result<AuthenticatedUser> result = await SignInWithAsync("plugin-user", Password, broken, next);

        Assert.True(result.IsSuccess);
        Assert.Contains(
            _logger.Collector.GetSnapshot(),
            r => r.Level == LogLevel.Error && r.Exception?.Message == "broken method"
        );
    }

    [Fact]
    public async Task SignIn_MethodThrows_AndNoneAnswers_IsUnavailable()
    {
        IPasswordSignInMethod broken = Substitute.For<IPasswordSignInMethod>();
        broken
            .SignInAsync(default!, default!, Ct)
            .ReturnsForAnyArgs<Task<Result<AuthenticatedUser>>>(_ => throw new InvalidOperationException("broken method"));
        IPasswordSignInMethod next = Method(Result.Unauthorized());

        Result<AuthenticatedUser> result = await SignInWithAsync("plugin-user", Password, broken, next);

        Assert.Equal(ResultStatus.Unavailable, result.Status);
        Assert.Contains("Sign-in is not possible right now.", result.Errors);
    }

    [Fact]
    public async Task SignIn_MethodThatCannotBeCreated_LocalAndLaterMethodsStillWork()
    {
        IPasswordSignInMethod later = Method(PluginUser("plugin-user"));
        await using MediatorTestHost host = new(services =>
        {
            services.AddFakeLogging();
            services.AddScoped<IPasswordSignInMethod>(_ => throw new InvalidOperationException("missing dependency"));
            services.AddSingleton(later);
            services.IsolateSignInSlotFailures();
        });
        Result<Guid> created = await host.SendAsync(new CreateLocalUserCommand("jdoe", "JDOE", Role.Viewer, Password));
        Assert.True(created.IsSuccess);

        await using AsyncServiceScope scope = host.CreateServiceScope();
        await scope.ServiceProvider.GetRequiredService<SignInSettingsCache>().LoadAsync(Ct);
        PasswordSignIn signIn = scope.ServiceProvider.GetRequiredService<PasswordSignIn>();

        Assert.Equal(SignInMethod.Local, (await signIn.SignInAsync("jdoe", Password, Ct)).Value.Method);
        Assert.Equal("test:plugin-user", (await signIn.SignInAsync("plugin-user", Password, Ct)).Value.Id);
        Assert.Contains(
            scope.ServiceProvider.GetFakeLogCollector().GetSnapshot(),
            r => r.Level == LogLevel.Error && r.Exception?.Message == "missing dependency"
        );
    }

    [Fact]
    public async Task SignIn_SwitchedOffMethod_KnowsNoOne_LocalStillWorks()
    {
        IPasswordSignInMethod off = Method(PluginUser("plugin-user"));
        ServiceDescriptor? owned = null;
        await using MediatorTestHost host = new(services =>
        {
            services.AddScoped(_ => off);
            owned = services[^1];
            services.IsolateSignInSlotFailures(d => ReferenceEquals(d, owned));
        });
        Result<Guid> created = await host.SendAsync(new CreateLocalUserCommand("jdoe", "JDOE", Role.Viewer, Password));
        Assert.True(created.IsSuccess);

        await using AsyncServiceScope scope = host.CreateServiceScope();
        await scope.ServiceProvider.GetRequiredService<SignInSettingsCache>().LoadAsync(Ct);
        PasswordSignIn signIn = scope.ServiceProvider.GetRequiredService<PasswordSignIn>();

        Assert.Equal(SignInMethod.Local, (await signIn.SignInAsync("jdoe", Password, Ct)).Value.Method);
        Assert.Equal(ResultStatus.Unauthorized, (await signIn.SignInAsync("plugin-user", Password, Ct)).Status);
        await off.DidNotReceiveWithAnyArgs().SignInAsync(default!, default!, Ct);
    }

    [Fact]
    public async Task TheCore_RegistersNoOtherMethod()
    {
        await using AsyncServiceScope scope = _host.CreateServiceScope();

        Assert.Empty(scope.ServiceProvider.GetServices<IPasswordSignInMethod>());
    }

    private async Task DisableAsync(string name)
    {
        using var db = _host.Db.CreateContext();
        LocalUser user = await db.Users.SingleAsync(u => u.UserName == name, Ct);
        user.IsEnabled = false;
        await db.SaveChangesAsync(Ct);
    }

    [Fact]
    public async Task SignIn_MethodInvalid_KeepsStatusAndValidationErrors()
    {
        Result<AuthenticatedUser> result = await SignInWithAsync(
            "jdoe", Password, Method(Result<AuthenticatedUser>.Invalid(new ValidationError("Bad."))));

        Assert.Equal(ResultStatus.Invalid, result.Status);
        Assert.Contains(result.ValidationErrors, e => e.ErrorMessage == "Bad.");
    }

    [Fact]
    public async Task SignIn_MethodCancelled_Propagates()
    {
        IPasswordSignInMethod cancelled = Substitute.For<IPasswordSignInMethod>();
        cancelled
            .SignInAsync(default!, default!, Ct)
            .ReturnsForAnyArgs<Task<Result<AuthenticatedUser>>>(_ => throw new OperationCanceledException());

        await Assert.ThrowsAsync<OperationCanceledException>(() => SignInWithAsync("jdoe", Password, cancelled));
    }
}

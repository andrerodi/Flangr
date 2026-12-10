using AndRod.Flangr.Web.Tests.Setup;
using AndRod.Flangr.Web.Testing;
using System.Security.Claims;
using AndRod.Flangr.Application.Security;
using AndRod.Flangr.Application.Users;
using AndRod.Flangr.Domain.Security;
using AndRod.Flangr.Web.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;

namespace AndRod.Flangr.Web.Tests.Security;

public sealed class SessionValidatorTests : IClassFixture<AppFactory>
{
    private const string PASSWORD = "correct horse battery";
    private static readonly CancellationToken Ct = CancellationToken.None;

    private readonly AppFactory _factory;
    private readonly SessionValidator _validator;
    private readonly SessionActivity _activity;
    // The app's own validator knows no method but Local; this one also accepts the test plugin's sessions, so the
    // limits can be tested without local accounts.
    private readonly SessionValidator _checked;

    public SessionValidatorTests(AppFactory factory)
    {
        _factory = factory;
        _validator = factory.Services.GetRequiredService<SessionValidator>();
        _activity = factory.Services.GetRequiredService<SessionActivity>();
        SetLimits(SessionLimits.Default);
        _checked = ValidatorWith(new FixedCheck(Plugin, true));
    }

    private void SetLimits(SessionLimits limits) => Limits.Set(_factory, limits);

    // A session of the given method, signed in now and not yet touched.
    private ClaimsPrincipal Principal(SignInMethod method) =>
        SessionClaims.ToPrincipal(
            new AuthenticatedUser("test:plugin-user", "plugin-user", "Plugin User", method, Role.Viewer, null),
            SessionClaims.NewSessionId(),
            _factory.Time.GetUtcNow(),
            "test"
        );

    private async Task<(ClaimsPrincipal Principal, Guid Id)> LocalPrincipalAsync(Role role = Role.Viewer)
    {
        string name = "user" + Guid.NewGuid().ToString("N")[..10];
        await _factory.CreateLocalUserAsync(name, PASSWORD, role);
        using IServiceScope scope = _factory.Services.CreateScope();
        UserManager<LocalUser> users = scope.ServiceProvider.GetRequiredService<UserManager<LocalUser>>();
        LocalUser user = (await users.FindByNameAsync(name))!;
        ClaimsPrincipal principal = SessionClaims.ToPrincipal(
            new AuthenticatedUser(
                user.Id.ToString(),
                name,
                user.DisplayName,
                SignInMethod.Local,
                role,
                await users.GetSecurityStampAsync(user)
            ),
            SessionClaims.NewSessionId(),
            _factory.Time.GetUtcNow(),
            "test"
        );
        return (principal, user.Id);
    }

    private async Task ChangeUserAsync(Guid id, Action<LocalUser> change, bool renewStamp)
    {
        using IServiceScope scope = _factory.Services.CreateScope();
        UserManager<LocalUser> users = scope.ServiceProvider.GetRequiredService<UserManager<LocalUser>>();
        LocalUser user = (await users.FindByIdAsync(id.ToString()))!;
        change(user);
        Assert.True((await users.UpdateAsync(user)).Succeeded);
        if (renewStamp)
        {
            Assert.True((await users.UpdateSecurityStampAsync(user)).Succeeded);
        }
    }

    private static string Sid(ClaimsPrincipal principal) => principal.FindFirstValue(SessionClaims.SESSION_ID)!;

    [Fact]
    public async Task Validate_WithinLimits_IsValid()
    {
        ClaimsPrincipal p = Principal(Plugin);
        _activity.Touch(Sid(p));
        _factory.Time.Advance(TimeSpan.FromHours(1));

        Assert.True(await _checked.IsValidAsync(p, Ct));
    }

    [Fact]
    public async Task Validate_IdleTooLong_IsInvalid()
    {
        ClaimsPrincipal p = Principal(Plugin);
        _activity.Touch(Sid(p));
        _factory.Time.Advance(TimeSpan.FromHours(8) + TimeSpan.FromMinutes(1));

        Assert.False(await _checked.IsValidAsync(p, Ct));
    }

    [Fact]
    public async Task Validate_ActivityKeepsItAlive()
    {
        ClaimsPrincipal p = Principal(Plugin);
        _activity.Touch(Sid(p));
        for (int i = 0; i < 2; i++)
        {
            _factory.Time.Advance(TimeSpan.FromHours(7));
            Assert.True(await _checked.IsValidAsync(p, Ct));
            _activity.Touch(Sid(p));
        }

        _factory.Time.Advance(TimeSpan.FromHours(6));
        Assert.True(await _checked.IsValidAsync(p, Ct)); // 20 hours in total
    }

    [Fact]
    public async Task Validate_MaxLengthReached_IsInvalid_DespiteActivity()
    {
        ClaimsPrincipal p = Principal(Plugin);
        for (int i = 0; i < 4; i++)
        {
            _activity.Touch(Sid(p));
            _factory.Time.Advance(TimeSpan.FromHours(7));
        }

        _activity.Touch(Sid(p)); // 28 hours in, still active
        Assert.False(await _checked.IsValidAsync(p, Ct));
    }

    [Fact]
    public async Task Validate_LimitsOff_StaysValidAfterAYear()
    {
        SetLimits(new SessionLimits(null, null));
        ClaimsPrincipal p = Principal(Plugin);
        _activity.Touch(Sid(p));
        _factory.Time.Advance(TimeSpan.FromDays(365));

        Assert.True(await _checked.IsValidAsync(p, Ct));
    }

    [Fact]
    public async Task Validate_UnknownSessionId_StartsTheIdleClockNow()
    {
        ClaimsPrincipal p = Principal(Plugin); // never touched, as after an app restart
        _factory.Time.Advance(TimeSpan.FromHours(7));
        Assert.True(await _checked.IsValidAsync(p, Ct));

        _factory.Time.Advance(TimeSpan.FromHours(7));
        Assert.True(await _checked.IsValidAsync(p, Ct)); // 14 hours since sign-in, 7 since the first check
    }

    [Fact]
    public async Task Validate_LocalUserWithChangedStamp_IsRevoked()
    {
        (ClaimsPrincipal p, Guid id) = await LocalPrincipalAsync();
        Assert.True(await _validator.IsValidAsync(p, Ct));

        await ChangeUserAsync(id, u => u.Role = Role.Engineer, renewStamp: true);

        Assert.False(await _validator.IsValidAsync(p, Ct));
    }

    [Fact]
    public async Task Validate_LocalUserWithRenewedStamp_SameRole_IsRevoked()
    {
        (ClaimsPrincipal p, Guid id) = await LocalPrincipalAsync();

        await ChangeUserAsync(id, _ => { }, renewStamp: true);

        Assert.False(await _validator.IsValidAsync(p, Ct));
    }

    [Fact]
    public void AuthenticationStateProvider_IsTheRevalidatingOne()
    {
        using IServiceScope scope = _factory.Services.CreateScope();

        Assert.IsType<SessionRevalidationProvider>(
            scope.ServiceProvider.GetRequiredService<Microsoft.AspNetCore.Components.Authorization.AuthenticationStateProvider>()
        );
    }

    [Fact]
    public async Task Validate_LocalUserWithChangedRoleButSameStamp_IsRevoked()
    {
        (ClaimsPrincipal p, Guid id) = await LocalPrincipalAsync();

        await ChangeUserAsync(id, u => u.Role = Role.Admin, renewStamp: false);

        Assert.False(await _validator.IsValidAsync(p, Ct));
    }

    [Fact]
    public async Task Validate_DisabledLocalUser_IsRevoked()
    {
        (ClaimsPrincipal p, Guid id) = await LocalPrincipalAsync();

        await ChangeUserAsync(id, u => u.IsEnabled = false, renewStamp: false);

        Assert.False(await _validator.IsValidAsync(p, Ct));
    }

    [Fact]
    public async Task Validate_DeletedLocalUser_IsRevoked()
    {
        (ClaimsPrincipal p, Guid id) = await LocalPrincipalAsync();
        using (IServiceScope scope = _factory.Services.CreateScope())
        {
            UserManager<LocalUser> users = scope.ServiceProvider.GetRequiredService<UserManager<LocalUser>>();
            Assert.True((await users.DeleteAsync((await users.FindByIdAsync(id.ToString()))!)).Succeeded);
        }

        Assert.False(await _validator.IsValidAsync(p, Ct));
    }

    [Fact]
    public async Task Validate_PluginUser_IsNotLookedUp()
    {
        // An id that is no local user at all: a lookup would revoke it.
        ClaimsPrincipal p = Principal(Plugin);
        _activity.Touch(Sid(p));

        Assert.True(await _checked.IsValidAsync(p, Ct));
    }

    [Fact]
    public async Task Validate_SettingsChangedToShorterIdle_AppliesAtNextCheck()
    {
        ClaimsPrincipal p = Principal(Plugin);
        _activity.Touch(Sid(p));
        _factory.Time.Advance(TimeSpan.FromHours(2));
        Assert.True(await _checked.IsValidAsync(p, Ct));

        SetLimits(new SessionLimits(TimeSpan.FromHours(1), null));

        Assert.False(await _checked.IsValidAsync(p, Ct));
    }

    [Fact]
    public async Task Validate_MissingClaims_IsInvalid_AndNeverThrows()
    {
        Assert.False(await _validator.IsValidAsync(new ClaimsPrincipal(), Ct));
        Assert.False(
            await _validator.IsValidAsync(
                new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, "x")], "test")),
                Ct
            )
        );
        ClaimsPrincipal broken = new(
            new ClaimsIdentity(
                [
                    new Claim(SessionClaims.SESSION_ID, "s"),
                    new Claim(SessionClaims.SIGNED_IN_AT, "not-a-number"),
                    new Claim(SessionClaims.METHOD, "Local"),
                    new Claim(ClaimTypes.NameIdentifier, "not-a-guid"),
                    new Claim(ClaimTypes.Name, "x"),
                    new Claim(SessionClaims.DISPLAY_NAME, "x"),
                    new Claim(ClaimTypes.Role, "Viewer"),
                ],
                "test"
            )
        );
        Assert.False(await _validator.IsValidAsync(broken, Ct));
    }

    [Fact]
    public async Task Validate_RevokedPluginSession_IsInvalid()
    {
        ClaimsPrincipal p = Principal(Plugin);
        _activity.Touch(Sid(p));
        Assert.True(await _checked.IsValidAsync(p, Ct));

        _activity.Revoke(Sid(p));

        Assert.False(await _checked.IsValidAsync(p, Ct));
        _factory.Time.Advance(TimeSpan.FromMinutes(5));
        Assert.False(await _checked.IsValidAsync(p, Ct)); // and no fresh idle clock brings it back
    }

    [Fact]
    public async Task Validate_RevokedLocalSession_IsInvalid_OtherSessionsOfTheUserStay()
    {
        (ClaimsPrincipal p, Guid _) = await LocalPrincipalAsync();
        CurrentUser u = SessionClaims.ToCurrentUser(p)!;
        ClaimsPrincipal other = SessionClaims.ToPrincipal(
            new AuthenticatedUser(u.Id, u.UserName, u.DisplayName, u.Method, u.Role, p.FindFirstValue(SessionClaims.SECURITY_STAMP)),
            SessionClaims.NewSessionId(),
            _factory.Time.GetUtcNow(),
            "test"
        );

        _activity.Revoke(Sid(p));

        Assert.False(await _validator.IsValidAsync(p, Ct));
        Assert.True(await _validator.IsValidAsync(other, Ct));
    }

    [Fact]
    public async Task Validate_RevokedSession_StaysRevokedUntilTheCookieCannotLiveAnyMore()
    {
        SetLimits(new SessionLimits(null, null));
        ClaimsPrincipal p = Principal(Plugin);
        _activity.Revoke(Sid(p));

        _factory.Time.Advance(AuthenticationSetup.CookieLifetime - TimeSpan.FromMinutes(1));
        _activity.Touch(SessionClaims.NewSessionId()); // gives the pruning a chance

        Assert.True(_activity.IsRevoked(Sid(p)));
        Assert.False(await _checked.IsValidAsync(p, Ct));
    }

    [Fact]
    public void Revoked_IsPrunedOnceTheCookieCannotLiveAnyMore()
    {
        ShiftedTimeProvider time = new();
        SessionActivity activity = new(time);
        activity.Revoke("s1");

        time.Advance(AuthenticationSetup.CookieLifetime + TimeSpan.FromHours(2));
        activity.Touch("s2");

        Assert.False(activity.IsRevoked("s1"));
    }

    private static readonly SignInMethod Plugin = SignInMethod.From("TestPlugin");
    private static readonly SignInMethod Other = SignInMethod.From("OtherPlugin");
    private static readonly SignInMethod Third = SignInMethod.From("ThirdPlugin");

    private sealed class FixedCheck(SignInMethod method, bool valid) : ISessionCheck
    {
        public SignInMethod Method { get; } = method;

        public ValueTask<bool> IsStillValidAsync(CurrentUser user, ClaimsPrincipal principal, CancellationToken ct) =>
            ValueTask.FromResult(valid);
    }

    // A validator whose services hold only the given checks.
    private SessionValidator ValidatorWith(params ISessionCheck[] checks) =>
        ValidatorWith(services =>
        {
            foreach (ISessionCheck check in checks)
            {
                services.AddSingleton(check);
            }
        }, out _);

    private SessionValidator ValidatorWith(
        Action<IServiceCollection> register,
        out FakeLogCollector logs,
        Func<ServiceDescriptor, bool>? isSwitchedOff = null
    )
    {
        ServiceCollection services = new();
        services.AddFakeLogging();
        register(services);
        services.IsolateSignInSlotFailures(isSwitchedOff);
        ServiceProvider provider = services.BuildServiceProvider();
        logs = provider.GetFakeLogCollector();

        return new SessionValidator(
            _activity,
            _factory.Services.GetRequiredService<SignInSettingsCache>(),
            provider.GetRequiredService<IServiceScopeFactory>(),
            _factory.Time,
            provider.GetRequiredService<ILogger<SessionValidator>>()
        );
    }

    private sealed class ThrowingCheck(SignInMethod method) : ISessionCheck
    {
        public SignInMethod Method { get; } = method;

        public ValueTask<bool> IsStillValidAsync(CurrentUser user, ClaimsPrincipal principal, CancellationToken ct) =>
            throw new InvalidOperationException("broken check");
    }

    [Fact]
    public async Task IsValid_CheckThatCannotBeCreated_LeavesOtherMethodsAlone_AndIsLogged()
    {
        SessionValidator validator = ValidatorWith(
            services =>
            {
                services.AddSingleton<ISessionCheck>(_ => throw new InvalidOperationException("missing dependency"));
                services.AddSingleton<ISessionCheck>(new FixedCheck(Other, true));
                services.AddScoped<ISessionCheck>(_ => new FixedCheck(Third, true));
            },
            out FakeLogCollector logs
        );
        ClaimsPrincipal other = Principal(Other);
        _activity.Touch(Sid(other));
        ClaimsPrincipal third = Principal(Third);
        _activity.Touch(Sid(third));

        Assert.True(await validator.IsValidAsync(other, Ct));
        Assert.True(await validator.IsValidAsync(third, Ct));
        Assert.False(await validator.IsValidAsync(PluginPrincipal(), Ct)); // its own method has no check left
        Assert.Contains(
            logs.GetSnapshot(),
            r => r.Level == LogLevel.Error && r.Exception?.Message == "missing dependency"
        );
    }

    [Fact]
    public async Task IsValid_CheckThatThrows_EndsOnlyItsOwnMethod_AndIsLogged()
    {
        SessionValidator validator = ValidatorWith(
            services =>
            {
                services.AddSingleton<ISessionCheck>(new ThrowingCheck(Plugin));
                services.AddSingleton<ISessionCheck>(new FixedCheck(Other, true));
            },
            out FakeLogCollector logs
        );
        ClaimsPrincipal other = Principal(Other);
        _activity.Touch(Sid(other));

        Assert.False(await validator.IsValidAsync(PluginPrincipal(), Ct));
        Assert.True(await validator.IsValidAsync(other, Ct));
        Assert.Contains(logs.GetSnapshot(), r => r.Level == LogLevel.Error && r.Exception?.Message == "broken check");
    }

    [Fact]
    public async Task IsValid_SwitchedOffCheck_EndsItsSessions_AndLeavesOthersAlone()
    {
        ServiceDescriptor? owned = null;
        SessionValidator validator = ValidatorWith(
            services =>
            {
                services.AddSingleton<ISessionCheck>(new FixedCheck(Plugin, true));
                owned = services[^1];
                services.AddSingleton<ISessionCheck>(new FixedCheck(Other, true));
            },
            out _,
            d => ReferenceEquals(d, owned)
        );
        ClaimsPrincipal other = Principal(Other);
        _activity.Touch(Sid(other));

        Assert.False(await validator.IsValidAsync(PluginPrincipal(), Ct));
        Assert.True(await validator.IsValidAsync(other, Ct));
    }

    private ClaimsPrincipal PluginPrincipal()
    {
        ClaimsPrincipal p = Principal(Plugin);
        _activity.Touch(Sid(p));
        return p;
    }

    [Fact]
    public async Task IsValid_MethodWithoutSessionCheck_IsFalse()
    {
        Assert.False(await _validator.IsValidAsync(PluginPrincipal(), Ct));
        Assert.False(await ValidatorWith(new FixedCheck(Other, true)).IsValidAsync(PluginPrincipal(), Ct));
    }

    [Fact]
    public async Task IsValid_AllChecksForTheMethodMustAgree()
    {
        ClaimsPrincipal p = PluginPrincipal();

        Assert.True(await ValidatorWith(new FixedCheck(Plugin, true)).IsValidAsync(p, Ct));
        Assert.True(
            await ValidatorWith(new FixedCheck(Plugin, true), new FixedCheck(Other, false))
                .IsValidAsync(p, Ct)
        );
        Assert.False(
            await ValidatorWith(new FixedCheck(Plugin, true), new FixedCheck(Plugin, false)).IsValidAsync(p, Ct)
        );
    }

    [Fact]
    public async Task IsValid_PluginCheckSaysYes_LimitsStillApply()
    {
        ClaimsPrincipal p = PluginPrincipal();
        SessionValidator validator = ValidatorWith(new FixedCheck(Plugin, true));

        _activity.Revoke(Sid(p));

        Assert.False(await validator.IsValidAsync(p, Ct));
    }

    // Sessions of a method only the Pro plugin signs in with: nothing in the core vouches for them.
    private ClaimsPrincipal EnterprisePrincipal(string method)
    {
        ClaimsPrincipal p = SessionClaims.ToPrincipal(
            new AuthenticatedUser("S-1-5-21-1", "ad.user", "Ad User", SignInMethod.From(method), Role.Viewer, null),
            SessionClaims.NewSessionId(),
            _factory.Time.GetUtcNow(),
            "test"
        );
        _activity.Touch(Sid(p));
        return p;
    }

    [Fact]
    public async Task IsValid_ActiveDirectorySessionWithoutPlugin_IsFalse() =>
        Assert.False(await _validator.IsValidAsync(EnterprisePrincipal("ActiveDirectory"), Ct));

    [Fact]
    public async Task IsValid_OpenIdConnectSessionWithoutPlugin_IsFalse() =>
        Assert.False(await _validator.IsValidAsync(EnterprisePrincipal("OpenIdConnect"), Ct));
}

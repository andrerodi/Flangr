using System.Security.Claims;
using AndRod.Flangr.Application.Security;
using AndRod.Flangr.Application.Users;
using AndRod.Flangr.Domain.Security;
using AndRod.Flangr.Web.Security;
using AndRod.Flangr.Web.Testing;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace AndRod.Flangr.Web.Tests.Security;

public sealed class SessionStarterTests(AppFactory factory) : IClassFixture<AppFactory>
{
    [Fact]
    public async Task Start_ReturnsPrincipalWithNewSessionAndMarksActivity()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        string name = "user" + Guid.NewGuid().ToString("N")[..10];
        await factory.CreateLocalUserAsync(name, "correct horse battery", Role.Viewer);
        using IServiceScope scope = factory.Services.CreateScope();
        UserManager<LocalUser> users = scope.ServiceProvider.GetRequiredService<UserManager<LocalUser>>();
        LocalUser local = (await users.FindByNameAsync(name))!;
        AuthenticatedUser user = new(
            local.Id.ToString(),
            name,
            local.DisplayName,
            SignInMethod.Local,
            Role.Viewer,
            await users.GetSecurityStampAsync(local)
        );

        ClaimsPrincipal principal = factory.Services.GetRequiredService<ISessionStarter>().Start(user);

        Assert.Equal(SignInMethod.Local.Value, principal.FindFirstValue(SessionClaims.METHOD));
        Assert.Equal(user.Id, principal.FindFirstValue(ClaimTypes.NameIdentifier));
        Assert.False(string.IsNullOrEmpty(principal.FindFirstValue(SessionClaims.SESSION_ID)));
        Assert.True(await factory.Services.GetRequiredService<SessionValidator>().IsValidAsync(principal, ct));
    }
}

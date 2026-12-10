using System.Security.Claims;
using AndRod.Flangr.Application.Security;
using AndRod.Flangr.Domain.Security;
using Ardalis.Result;

namespace AndRod.Flangr.Web.TestPlugin;

/// <summary>Signs in <c>plugin-user</c> with <c>plugin-pass</c>; every other name is not the plugin's.</summary>
public sealed class TestPasswordSignIn : IPasswordSignInMethod
{
    public static readonly SignInMethod Method = SignInMethod.From("TestPlugin");

    public Task<Result<AuthenticatedUser>> SignInAsync(string userName, string password, CancellationToken ct) =>
        Task.FromResult<Result<AuthenticatedUser>>(
            userName == "plugin-user" && password == "plugin-pass"
                ? new AuthenticatedUser("test:plugin-user", "plugin-user", "Plugin User", Method, Role.Viewer, null)
                : Result.Unauthorized()
        );
}

/// <summary>Whether <c>POST /test-plugin/end-sessions</c> ended the plugin's sessions.</summary>
public sealed class TestSessions
{
    public bool Ended { get; set; }
}

/// <summary>Keeps the plugin's sessions until they were ended.</summary>
public sealed class TestSessionCheck(TestSessions sessions) : ISessionCheck
{
    public SignInMethod Method => TestPasswordSignIn.Method;

    public ValueTask<bool> IsStillValidAsync(CurrentUser user, ClaimsPrincipal principal, CancellationToken ct) =>
        ValueTask.FromResult(!sessions.Ended);
}

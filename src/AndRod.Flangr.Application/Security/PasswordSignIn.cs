using AndRod.Flangr.Application.Users;
using AndRod.Flangr.Domain.Security;
using Ardalis.Result;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;

namespace AndRod.Flangr.Application.Security;

/// <summary>
/// Checks a typed user name and password: a local account first, then each <see cref="IPasswordSignInMethod"/> in
/// registration order; a method that throws is logged and skipped. It is not a mediator message, so the password never
/// travels through the pipeline, and it never appears in a result, log or exception.
/// </summary>
public sealed class PasswordSignIn(
    UserManager<LocalUser> users,
    IEnumerable<IPasswordSignInMethod> methods,
    ILogger<PasswordSignIn> logger
)
{
    private const string Disabled = "This account is disabled.";
    private const string LockedOut = "Too many failed attempts. Try again in a few minutes.";
    private const string Unavailable = "Sign-in is not possible right now.";

    /// <returns>
    /// The signed-in user; <see cref="ResultStatus.Unauthorized"/> for an unknown user or a wrong password, or
    /// <see cref="ResultStatus.Unavailable"/> instead when a method threw and no other answered;
    /// <see cref="ResultStatus.Forbidden"/> for a disabled or locked-out local account; otherwise the first answer of
    /// a sign-in method that is not <see cref="ResultStatus.Unauthorized"/>, such as
    /// <see cref="ResultStatus.Unavailable"/> when the directory can't be used.
    /// </returns>
    public async Task<Result<AuthenticatedUser>> SignInAsync(string userName, string password, CancellationToken ct)
    {
        // An empty password must never reach a method: LDAP, for one, treats it as an anonymous bind.
        if (string.IsNullOrWhiteSpace(userName) || string.IsNullOrEmpty(password))
        {
            return Result.Unauthorized();
        }

        string typed = userName.Trim();
        LocalUser? local = await users.FindByNameAsync(typed);
        if (local is not null)
        {
            return await SignInLocalAsync(local, password);
        }

        bool anyFailed = false;
        foreach (IPasswordSignInMethod method in methods)
        {
            Result<AuthenticatedUser> result;
            try
            {
                result = await method.SignInAsync(typed, password, ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // A broken method (a plugin's, say) must not keep the others from working; it just knows no one.
                logger.LogError(ex, "The sign-in method {Method} failed; the next one is tried.", method.GetType().FullName);
                anyFailed = true;
                continue;
            }

            if (result.Status != ResultStatus.Unauthorized)
            {
                return result;
            }
        }

        // The user may well belong to the method that failed: no reason to call the password wrong.
        return anyFailed ? Result.Unavailable(Unavailable) : Result.Unauthorized();
    }

    private async Task<Result<AuthenticatedUser>> SignInLocalAsync(LocalUser user, string password)
    {
        // Before the password check, so the lockout really stops guessing.
        if (await users.IsLockedOutAsync(user))
        {
            return Result.Forbidden(LockedOut);
        }

        if (!await users.CheckPasswordAsync(user, password))
        {
            Ensure(await users.AccessFailedAsync(user));
            return Result.Unauthorized();
        }

        // After the password check, so a disabled account is only revealed to someone who knows the password.
        if (!user.IsEnabled)
        {
            return Result.Forbidden(Disabled);
        }

        Ensure(await users.ResetAccessFailedCountAsync(user));

        return new AuthenticatedUser(
            user.Id.ToString(),
            user.UserName!,
            user.DisplayName,
            SignInMethod.Local,
            user.Role,
            await users.GetSecurityStampAsync(user)
        );
    }

    private static void Ensure(IdentityResult result)
    {
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(
                "The sign-in attempt could not be recorded: " + string.Join("; ", result.Errors.Select(e => e.Code))
            );
        }
    }
}

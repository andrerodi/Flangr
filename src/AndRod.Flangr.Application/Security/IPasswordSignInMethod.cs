using Ardalis.Result;

namespace AndRod.Flangr.Application.Security;

/// <summary>
/// A way to check a typed user name and password other than the local accounts, such as a plugin's. <see cref="PasswordSignIn"/> asks every registered method in registration order, after the local
/// accounts. It is never given an empty user name or password.
/// </summary>
public interface IPasswordSignInMethod
{
    /// <summary>
    /// <see cref="ResultStatus.Unauthorized"/>: not this method's user, or a wrong password; the next method is
    /// tried. Any other result is final.
    /// </summary>
    Task<Result<AuthenticatedUser>> SignInAsync(string userName, string password, CancellationToken ct);
}

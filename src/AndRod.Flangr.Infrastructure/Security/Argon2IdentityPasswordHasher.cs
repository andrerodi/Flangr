using AndRod.Flangr.Application.Users;
using Microsoft.AspNetCore.Identity;
using BasePasswordHasher = AndRod.Flangr.Base.Domain.ValueObjects.IPasswordHasher;

namespace AndRod.Flangr.Infrastructure.Security;

/// <summary>Lets ASP.NET Core Identity hash local passwords with the application's Argon2id hasher.</summary>
internal sealed class Argon2IdentityPasswordHasher(BasePasswordHasher hasher) : IPasswordHasher<LocalUser>
{
    public string HashPassword(LocalUser user, string password) => hasher.Hash(password);

    public PasswordVerificationResult VerifyHashedPassword(
        LocalUser user,
        string? hashedPassword,
        string providedPassword
    )
    {
        if (string.IsNullOrEmpty(hashedPassword))
        {
            return PasswordVerificationResult.Failed;
        }

        return hasher.Verify(providedPassword, hashedPassword)
            ? PasswordVerificationResult.Success
            : PasswordVerificationResult.Failed;
    }
}

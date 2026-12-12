using Ardalis.Result;
using Microsoft.AspNetCore.Identity;

namespace AndRod.Flangr.Application.Users;

internal static class IdentityErrors
{
    /// <summary>Identity's complaints as an invalid result, keyed by the field they name.</summary>
    public static Result ToInvalid(this IdentityResult result) =>
        Result.Invalid(result.Errors.Select(e => new ValidationError(FieldOf(e.Code), e.Description)).ToArray());

    // Identity codes name the field: PasswordTooShort, InvalidUserName, DuplicateUserName, ...
    private static string FieldOf(string code) =>
        code.Contains("Password", StringComparison.Ordinal) ? "Password"
        : code.Contains("UserName", StringComparison.Ordinal) ? "UserName"
        : string.Empty;
}

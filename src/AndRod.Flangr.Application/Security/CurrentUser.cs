using AndRod.Flangr.Domain.Security;
using Vogen;

namespace AndRod.Flangr.Application.Security;

/// <summary>
/// How a user proved who they are: the core's methods, or a name a plugin chose (1-40 ASCII letters or digits,
/// starting with a letter). The value is what a session's method claim holds, so it must never change for a method.
/// </summary>
[ValueObject<string>]
[Instance("Local", "Local")]
[Instance("System", "System", "The application itself (background work), not a person.")]
public readonly partial struct SignInMethod
{
    private const int MaxLength = 40;

    // Starting with a letter also keeps numbers out, as the enum this replaced refused them by name.
    private static Validation Validate(string input) =>
        input.Length is > 0 and <= MaxLength && char.IsAsciiLetter(input[0]) && input.All(char.IsAsciiLetterOrDigit)
            ? Validation.Ok
            : Validation.Invalid($"A sign-in method is 1-{MaxLength} ASCII letters or digits, starting with a letter.");
}

/// <summary>The signed-in user a message runs for.</summary>
public sealed record CurrentUser(string Id, string UserName, string DisplayName, SignInMethod Method, Role Role)
{
    /// <summary>The application itself; may do everything.</summary>
    public static CurrentUser System { get; } = new("system", "system", "System", SignInMethod.System, Role.Admin);

    public bool IsSystem => Id == System.Id;

    public bool IsAtLeast(Role role) => Role >= role;
}

/// <summary>The user of the current scope, if anyone is signed in.</summary>
public interface ICurrentUser
{
    CurrentUser? User { get; }
}

/// <summary>Holds the <see cref="CurrentUser"/> of one scope; the host sets it when the scope starts.</summary>
public sealed class CurrentUserAccessor : ICurrentUser
{
    public CurrentUser? User { get; set; }
}

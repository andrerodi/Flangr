using AndRod.Flangr.Domain.Security;
using Microsoft.AspNetCore.Identity;

namespace AndRod.Flangr.Application.Users;

/// <summary>A user with a local account (name and password), managed with ASP.NET Core Identity.</summary>
public sealed class LocalUser : IdentityUser<Guid>
{
    /// <summary>Creates a user with a new time-ordered id, like every other entity of the application.</summary>
    public LocalUser()
    {
        Id = Guid.CreateVersion7();
    }

    public string DisplayName { get; set; } = string.Empty;

    /// <summary>What the user may do. A column, not an Identity role table.</summary>
    public Role Role { get; set; } = Role.Viewer;

    /// <summary>A disabled user cannot sign in.</summary>
    public bool IsEnabled { get; set; } = true;
}

using AndRod.Flangr.Base.Domain.ValueObjects;

namespace AndRod.Flangr.EnterpriseSignIn.Settings;

/// <summary>Settings for signing in with an OpenID Connect identity provider.</summary>
/// <remarks><c>Scopes</c> is space separated and comes on top of <c>openid profile</c>.</remarks>
public sealed record OidcSettings(
    bool Enabled,
    string DisplayName,
    string Authority,
    string ClientId,
    Secret ClientSecret,
    string Scopes,
    string RoleClaim,
    IReadOnlyList<GroupRoleMapping> Mappings
)
{
    /// <summary>OpenID Connect sign-in off, with nothing filled in.</summary>
    public static readonly OidcSettings Disabled = new(
        false,
        string.Empty,
        string.Empty,
        string.Empty,
        Secret.Empty,
        string.Empty,
        "groups",
        []
    );
}

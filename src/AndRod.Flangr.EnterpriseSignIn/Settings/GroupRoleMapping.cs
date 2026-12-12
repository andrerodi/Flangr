using AndRod.Flangr.Domain.Security;

namespace AndRod.Flangr.EnterpriseSignIn.Settings;

/// <summary>Gives members of an external group (directory or identity provider) a <see cref="Role"/>.</summary>
public sealed record GroupRoleMapping(string Group, Role Role)
{
    /// <summary>
    /// The highest role granted by the mappings whose group the user is a member of, or null if none match.
    /// Group names are compared ignoring case.
    /// </summary>
    public static Role? HighestRole(IEnumerable<GroupRoleMapping> mappings, IReadOnlySet<string> userGroups)
    {
        ArgumentNullException.ThrowIfNull(mappings);
        ArgumentNullException.ThrowIfNull(userGroups);

        Role? highest = null;

        foreach (GroupRoleMapping mapping in mappings)
        {
            if (!userGroups.Contains(mapping.Group, StringComparer.OrdinalIgnoreCase))
            {
                continue;
            }

            if (highest is null || mapping.Role > highest)
            {
                highest = mapping.Role;
            }
        }

        return highest;
    }
}

namespace AndRod.Flangr.EnterpriseSignIn.ActiveDirectory;

/// <summary>Decides which configured groups a user belongs to.</summary>
internal static class GroupResolution
{
    /// <summary>
    /// A name is matched only when it resolves to exactly one group (<c>cn</c> is not unique in the directory, so a
    /// look-alike group must not grant membership). A name with no group or with several is unresolved.
    /// </summary>
    /// <param name="hits">For each configured name, the SIDs of the groups found under it.</param>
    /// <param name="userSids">The SIDs in the user's <c>tokenGroups</c>.</param>
    public static (HashSet<string> MemberOf, List<string> Unresolved) Resolve(
        IEnumerable<(string Group, IReadOnlyList<string> Sids)> hits,
        IReadOnlySet<string> userSids
    )
    {
        HashSet<string> memberOf = new(StringComparer.OrdinalIgnoreCase);
        List<string> unresolved = [];

        foreach ((string group, IReadOnlyList<string> sids) in hits)
        {
            if (sids.Count != 1)
            {
                unresolved.Add(group);
            }
            else if (userSids.Contains(sids[0]))
            {
                memberOf.Add(group);
            }
        }

        return (memberOf, unresolved);
    }
}

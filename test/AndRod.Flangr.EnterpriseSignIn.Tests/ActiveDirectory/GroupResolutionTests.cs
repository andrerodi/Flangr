using AndRod.Flangr.EnterpriseSignIn.ActiveDirectory;

namespace AndRod.Flangr.EnterpriseSignIn.Tests.ActiveDirectory;

public class GroupResolutionTests
{
    private static readonly IReadOnlySet<string> UserSids = new HashSet<string> { "S-1", "S-2" };

    [Fact]
    public void Resolve_SingleGroupTheUserIsIn_IsMember()
    {
        var (memberOf, unresolved) = GroupResolution.Resolve([("Admins", ["S-1"])], UserSids);

        Assert.Equal(["Admins"], memberOf);
        Assert.Empty(unresolved);
    }

    [Fact]
    public void Resolve_SingleGroupTheUserIsNotIn_IsNeitherMemberNorUnresolved()
    {
        var (memberOf, unresolved) = GroupResolution.Resolve([("Admins", ["S-9"])], UserSids);

        Assert.Empty(memberOf);
        Assert.Empty(unresolved);
    }

    [Fact]
    public void Resolve_AmbiguousName_IsUnresolvedEvenWhenTheUserIsInOneOfThem()
    {
        var (memberOf, unresolved) = GroupResolution.Resolve([("Admins", ["S-9", "S-1"])], UserSids);

        Assert.Empty(memberOf);
        Assert.Equal(["Admins"], unresolved);
    }

    [Fact]
    public void Resolve_NoGroupFound_IsUnresolved()
    {
        var (memberOf, unresolved) = GroupResolution.Resolve([("Ghosts", [])], UserSids);

        Assert.Empty(memberOf);
        Assert.Equal(["Ghosts"], unresolved);
    }
}

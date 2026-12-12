using AndRod.Flangr.Domain.Security;
using AndRod.Flangr.EnterpriseSignIn.Settings;

namespace AndRod.Flangr.EnterpriseSignIn.Tests.Settings;

public class GroupRoleMappingTests
{
    [Fact]
    public void HighestRole_SeveralMatches_ReturnsTheHighest()
    {
        GroupRoleMapping[] mappings = [new("OT-Admins", Role.Admin), new("Domain Users", Role.Viewer)];

        Role? role = GroupRoleMapping.HighestRole(mappings, new HashSet<string> { "domain users", "OT-Admins" });

        Assert.Equal(Role.Admin, role);
    }

    [Fact]
    public void HighestRole_NoMatch_ReturnsNull()
    {
        GroupRoleMapping[] mappings = [new("OT-Admins", Role.Admin)];

        Assert.Null(GroupRoleMapping.HighestRole(mappings, new HashSet<string> { "other" }));
    }
}

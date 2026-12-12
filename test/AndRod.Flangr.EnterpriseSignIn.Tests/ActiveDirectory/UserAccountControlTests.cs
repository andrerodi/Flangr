using AndRod.Flangr.EnterpriseSignIn.ActiveDirectory;

namespace AndRod.Flangr.EnterpriseSignIn.Tests.ActiveDirectory;

public class UserAccountControlTests
{
    [Theory]
    [InlineData(0x200, null, false)]
    [InlineData(0x202, null, true)]
    [InlineData(0x200, 0x10, true)]
    [InlineData(0x200, 0x0, false)]
    public void IsDisabledOrLocked_Flags(int uac, int? computed, bool expected) =>
        Assert.Equal(expected, UserAccountControl.IsDisabledOrLocked(uac, computed));
}

using AndRod.Flangr.EnterpriseSignIn.ActiveDirectory;

namespace AndRod.Flangr.EnterpriseSignIn.Tests.ActiveDirectory;

public class SidFormatTests
{
    [Fact]
    public void SidFormat_KnownBytes_GivesKnownString()
    {
        byte[] sid =
        [
            0x01, 0x05, 0x00, 0x00, 0x00, 0x00, 0x00, 0x05, 0x15, 0x00, 0x00, 0x00, 0xDC, 0xF4, 0xDC, 0x3B,
            0x83, 0x3D, 0x2B, 0x46, 0x82, 0x8B, 0xA6, 0x28, 0x00, 0x02, 0x00, 0x00,
        ];

        Assert.Equal("S-1-5-21-1004336348-1177238915-682003330-512", SidFormat.ToString(sid));
    }
}

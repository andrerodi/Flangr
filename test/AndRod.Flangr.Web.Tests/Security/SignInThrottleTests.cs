using AndRod.Flangr.Web.Security;

namespace AndRod.Flangr.Web.Tests.Security;

public class SignInThrottleTests
{
    [Fact]
    public void TryAcquire_IpOverItsLimit_CreatesNoEntriesForNewNames()
    {
        SignInThrottle throttle = new(TimeProvider.System);
        for (int i = 0; i < SignInThrottle.PER_IP; i++)
        {
            Assert.True(throttle.TryAcquire("1.2.3.4", "name" + i));
        }

        int before = throttle.EntryCount;
        for (int i = 0; i < 100; i++)
        {
            Assert.False(throttle.TryAcquire("1.2.3.4", "other" + i));
        }

        Assert.Equal(before, throttle.EntryCount);
    }

    [Fact]
    public void TryAcquire_VeryLongName_DoesNotMakeALongKey_AndStillCounts()
    {
        SignInThrottle throttle = new(TimeProvider.System);
        string name = new('a', 1_000_000);
        for (int i = 0; i < SignInThrottle.PER_IP_AND_NAME; i++)
        {
            Assert.True(throttle.TryAcquire("1.2.3.4", name));
        }

        Assert.False(throttle.TryAcquire("1.2.3.4", name.ToUpperInvariant()));
    }

    [Fact]
    public void TryAcquire_NameOverItsLimit_StillCountsTheIp()
    {
        SignInThrottle throttle = new(TimeProvider.System);
        for (int i = 0; i < SignInThrottle.PER_IP_AND_NAME + 1; i++)
        {
            throttle.TryAcquire("1.2.3.4", "same");
        }

        // 11 attempts counted for the address: 19 more fit, the 20th over the limit of 30 does not.
        int allowed = 0;
        while (throttle.TryAcquire("1.2.3.4", "n" + allowed))
        {
            allowed++;
        }

        Assert.Equal(SignInThrottle.PER_IP - (SignInThrottle.PER_IP_AND_NAME + 1), allowed);
    }
}

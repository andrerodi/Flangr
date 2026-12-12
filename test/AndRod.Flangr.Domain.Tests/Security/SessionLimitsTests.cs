using AndRod.Flangr.Domain.Security;

namespace AndRod.Flangr.Domain.Tests.Security;

public class SessionLimitsTests
{
    private static readonly DateTimeOffset T0 = new(2026, 1, 1, 8, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Evaluate_IdleExceeded_ReturnsIdleExpired()
    {
        SessionVerdict verdict = SessionLimits.Default.Evaluate(
            T0,
            T0.AddHours(1),
            T0.AddHours(9).AddSeconds(1)
        );

        Assert.Equal(SessionVerdict.IdleExpired, verdict);
    }

    [Fact]
    public void Evaluate_MaxLengthExceeded_ReturnsMaxLengthExpired()
    {
        DateTimeOffset now = T0.AddHours(24).AddSeconds(1);

        SessionVerdict verdict = SessionLimits.Default.Evaluate(T0, now.AddMinutes(-1), now);

        Assert.Equal(SessionVerdict.MaxLengthExpired, verdict);
    }

    [Fact]
    public void Evaluate_WithinLimits_IsValid()
    {
        Assert.Equal(SessionVerdict.Valid, SessionLimits.Default.Evaluate(T0, T0, T0.AddHours(1)));
    }

    [Fact]
    public void Evaluate_BothOff_IsAlwaysValid()
    {
        SessionLimits off = new(null, null);

        Assert.Equal(SessionVerdict.Valid, off.Evaluate(T0, T0, T0.AddDays(365)));
    }
}

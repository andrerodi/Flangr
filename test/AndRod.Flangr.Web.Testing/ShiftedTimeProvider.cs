namespace AndRod.Flangr.Web.Testing;

/// <summary>
/// The real clock plus an offset that tests move forward. Timers stay real: with a <c>FakeTimeProvider</c> the
/// background samplers of the application would fire once per period for every skipped period (days of them) and
/// the test would not come back.
/// </summary>
public sealed class ShiftedTimeProvider : TimeProvider
{
    private long _shiftTicks;

    public void Advance(TimeSpan by) => Interlocked.Add(ref _shiftTicks, by.Ticks);

    public override DateTimeOffset GetUtcNow() => base.GetUtcNow() + TimeSpan.FromTicks(Interlocked.Read(ref _shiftTicks));
}

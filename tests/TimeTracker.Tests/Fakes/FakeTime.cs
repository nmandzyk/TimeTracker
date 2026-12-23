namespace TimeTracker.Tests.Fakes;

internal sealed class FakeTime(DateTimeOffset now) : TimeProvider
{
    private DateTimeOffset _now = now;
    private long _timestamp;

    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    public void Advance(TimeSpan by)
    {
        _now += by;
        _timestamp += by.Ticks;
    }

    // Time asleep on systems whose monotonic clock stops during sleep (Linux, macOS)
    public void AdvanceWallClockOnly(TimeSpan by) => _now += by;

    public override long GetTimestamp() => _timestamp;

    public override DateTimeOffset GetUtcNow() => _now;
}

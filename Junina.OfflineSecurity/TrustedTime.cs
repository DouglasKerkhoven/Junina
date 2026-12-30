namespace Junina.OfflineSecurity;

// The anchor and high-water mark are deliberately volatile in this laboratory.
public sealed class TrustedTime(TimeProvider time, OfflineLimits limits)
{
    private readonly object gate = new();
    private DateTimeOffset? high;
    private long stamp;
    private DateTimeOffset anchor;
    private bool failed;

    public void Anchor(DateTimeOffset cloudUtc)
    {
        lock (gate)
        {
            var wall = time.GetUtcNow();
            if (wall + limits.ClockTolerance < cloudUtc ||
                (high is not null && cloudUtc + limits.ClockTolerance < high.Value) ||
                cloudUtc + limits.ClockTolerance < wall)
                throw new OfflineDenied("untrusted-clock");
            anchor = cloudUtc;
            stamp = time.GetTimestamp();
            high = high is null || wall > high ? wall : high;
            failed = false;
        }
    }

    public void Invalidate() { lock (gate) failed = true; }

    public DateTimeOffset Now()
    {
        lock (gate)
        {
            if (high is null || failed) throw new OfflineDenied("clock-not-trusted");
            var wall = time.GetUtcNow();
            var monotonicFloor = anchor + time.GetElapsedTime(stamp);
            var floor = high.Value > monotonicFloor ? high.Value : monotonicFloor;
            if (wall + limits.ClockTolerance < floor)
            {
                failed = true;
                throw new OfflineDenied("clock-regression");
            }
            if (wall > high) high = wall;
            return wall;
        }
    }
}

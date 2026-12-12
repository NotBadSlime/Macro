namespace MacroHid.Core;

public readonly record struct MouseMoveSlice(MouseMoveMode Mode, int X, int Y, TimeSpan Offset)
{
    public bool PreservePath { get; init; }

    public MouseMoveInputAction ToInputAction(MouseButton buttons) => new(Mode, X, Y, buttons) { PreservePath = this.PreservePath };
}

public static class MouseMoveSmoothing
{
    public static readonly TimeSpan SliceInterval = TimeSpan.FromMilliseconds(8);
    public const int MaxCurveOffset = 10_000;
    private const int PreferredDeltaPerSlice = 96;
    private const int MaxInstantSlices = 8;
    private const int MaxTimedSlicesPerSample = 4;
    private const long PathSampleIntervalTicks = 4 * TimeSpan.TicksPerMillisecond;
    private const int MaxPathSamples = 15_000;

    public static IReadOnlyList<MouseMoveSlice> Split(MouseMoveStep step)
    {
        if (step.Mode == MouseMoveMode.Relative && step.CurveOffset is int curveOffset && step.Duration > TimeSpan.Zero
            && (step.X != 0 || step.Y != 0))
        {
            return SamplePath(step.X, step.Y, step.Duration, curveOffset);
        }

        return Split(step.Mode, step.X, step.Y, step.Duration);
    }

    private static IReadOnlyList<MouseMoveSlice> SamplePath(int x, int y, TimeSpan duration, int curveOffset)
    {
        var ticks = duration.Ticks;
        var sampleCount = (int)Math.Min(MaxPathSamples, 1 + (ticks - 1) / PathSampleIntervalTicks);
        // A curved segment needs a sample at t = 1/2, otherwise short moves
        // can miss most (or all) of the requested bow. Keep the endpoint deadline.
        if (curveOffset != 0 && (sampleCount & 1) != 0 && ticks >= 2 * TimeSpan.TicksPerMillisecond)
            sampleCount++;
        var length = Math.Sqrt((double)x * x + (double)y * y);
        var normalX = -((double)y) / length;
        var normalY = x / length;
        var curvature = Math.Clamp(curveOffset, -MaxCurveOffset, MaxCurveOffset);
        var sliceTicks = ticks / sampleCount;
        var remainingTicks = ticks % sampleCount;
        var slices = new List<MouseMoveSlice>();
        var sentX = 0;
        var sentY = 0;
        for (var i = 1; i <= sampleCount; i++)
        {
            var t = i / (double)sampleCount;
            // A quintic time curve gives the motion zero velocity and acceleration at both ends.
            var progress = t * t * t * (10 + t * (-15 + 6 * t));
            var bow = 4 * progress * (1 - progress) * curvature;
            var targetX = (int)Math.Round(x * progress + normalX * bow, MidpointRounding.AwayFromZero);
            var targetY = (int)Math.Round(y * progress + normalY * bow, MidpointRounding.AwayFromZero);
            var dx = targetX - sentX;
            var dy = targetY - sentY;
            if (dx == 0 && dy == 0)
            {
                continue;
            }

            var offset = TimeSpan.FromTicks(sliceTicks * i + remainingTicks * i / sampleCount);
            slices.Add(new MouseMoveSlice(MouseMoveMode.Relative, dx, dy, offset) { PreservePath = true });
            sentX = targetX;
            sentY = targetY;
        }

        return slices;
    }

    public static IReadOnlyList<MouseMoveSlice> Split(MouseMoveMode mode, int x, int y, TimeSpan duration)
    {
        if (mode != MouseMoveMode.Relative || (x == 0 && y == 0))
        {
            return [new MouseMoveSlice(mode, x, y, TimeSpan.Zero)];
        }

        var slices = new List<MouseMoveSlice>();
        if (duration < SliceInterval)
        {
            AddDelta(slices, x, y, TimeSpan.Zero, MaxInstantSlices);
            return slices;
        }

        var steps = Math.Max(2, (int)Math.Ceiling(duration.TotalMilliseconds / SliceInterval.TotalMilliseconds));
        var sentX = 0;
        var sentY = 0;
        for (var i = 1; i <= steps; i++)
        {
            var progress = EaseOut(i / (double)steps);
            var targetX = (int)Math.Round(x * progress, MidpointRounding.AwayFromZero);
            var targetY = (int)Math.Round(y * progress, MidpointRounding.AwayFromZero);
            var dx = targetX - sentX;
            var dy = targetY - sentY;
            sentX = targetX;
            sentY = targetY;
            if (dx == 0 && dy == 0)
            {
                continue;
            }

            var offset = TimeSpan.FromMilliseconds(duration.TotalMilliseconds * (i - 1) / steps);
            AddDelta(slices, dx, dy, offset, MaxTimedSlicesPerSample);
        }

        return slices;
    }

    private static void AddDelta(List<MouseMoveSlice> slices, int x, int y, TimeSpan offset, int maxParts)
    {
        var distance = Math.Max(Math.Abs((long)x), Math.Abs((long)y));
        var preferredParts = (distance + PreferredDeltaPerSlice - 1) / PreferredDeltaPerSlice;
        // Each slice can require its own system call and cursor edge check at this same deadline.
        var parts = (int)Math.Min(maxParts, preferredParts);
        var sentX = 0;
        var sentY = 0;
        for (var i = 1; i <= parts; i++)
        {
            var targetX = (int)Math.Round(x * (i / (double)parts), MidpointRounding.AwayFromZero);
            var targetY = (int)Math.Round(y * (i / (double)parts), MidpointRounding.AwayFromZero);
            var dx = targetX - sentX;
            var dy = targetY - sentY;
            sentX = targetX;
            sentY = targetY;
            slices.Add(new MouseMoveSlice(MouseMoveMode.Relative, dx, dy, offset));
        }
    }

    private static double EaseOut(double t)
    {
        var remaining = 1 - Math.Clamp(t, 0, 1);
        return 1 - (remaining * remaining * remaining);
    }
}

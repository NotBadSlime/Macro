using MacroHid.Core;
using MacroHid.Runtime;

internal static class MousePrecisionTests
{
    public static void AbsolutePixels()
    {
        foreach (var size in new[] { 1, 1366, 1920, 2560, 3440, 3840, 5120, 7680, 11520, 65536 })
        {
            var bounds = new VirtualDesktopBounds(-size, -100, size, size);
            foreach (var x in Enumerable.Range(0, size).Append(int.MaxValue).Append(int.MinValue))
            {
                int expected = Math.Clamp(x, 0, size - 1);
                var packet = SendInputEncoder.Encode(new MouseMoveInputAction(MouseMoveMode.Absolute,
                    x == int.MinValue ? x : x + bounds.Left, x == int.MinValue ? x : x + bounds.Top), bounds).Single();
                if ((long)packet.MouseX * size >> 16 != expected || (long)packet.MouseY * size >> 16 != expected)
                    throw new Exception($"Coordinate {x} did not round-trip on a {size}-pixel axis.");
            }
        }
    }

    public static void CurvedMoves()
    {
        foreach (int ms in new[] { 2, 4, 9, 10, 11, 17, 25, 160, 225 })
        foreach (int offset in new[] { -85, 85 })
        {
            var duration = TimeSpan.FromMilliseconds(ms);
            var step = new MouseMoveStep(MouseMoveMode.Relative, 540, 0, duration) { CurveOffset = offset };
            var moves = MouseMoveSmoothing.Split(step);
            if (moves.Where(s => s.Offset <= duration / 2).Sum(s => s.Y) != offset ||
                moves.Sum(s => s.X) != 540 || moves.Sum(s => s.Y) != 0 ||
                moves.Any(s => s.Offset > duration) || moves.Count > Math.Ceiling(ms / 4d) + 1 ||
                moves.Zip(moves.Skip(1)).Any(pair => pair.First.Offset >= pair.Second.Offset))
                throw new Exception($"Curve precision regression for {ms} ms, offset {offset}.");
        }
    }
}

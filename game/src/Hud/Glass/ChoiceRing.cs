using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace Hearth.Hud.Glass;

/// <summary>
/// Where the pills of a ring go round what was clicked: the first over it, the last under it, the others in pairs left and right, each
/// with its near end on the ring. When that would lie on a face or leave the window the whole ring moves, as little as it can. No engine
/// here (tests: game/tests/Hud/ChoiceRingTests.cs).
/// </summary>
public static class ChoiceRing
{
    public readonly record struct Box(float X, float Y, float W, float H)
    {
        public bool Meets(Box o) => X < o.X + o.W && o.X < X + W && Y < o.Y + o.H && o.Y < Y + H;
        public bool Holds(Box o) => o.X >= X && o.Y >= Y && o.X + o.W <= X + W && o.Y + o.H <= Y + H;
        public Box Moved(float x, float y) => new(X + x, Y + y, W, H);
        public Box Grown(float by) => new(X - by, Y - by, W + by * 2, H + by * 2);
    }

    const float Gap = 12;

    /// <summary>The boxes of a ring round 0, 0. <paramref name="clear"/> is the half size of what must stay free in the middle (a head, a chair).</summary>
    /// <param name="noneUnder">Nothing under the middle: somebody stands there.</param>
    /// <param name="last">The last one belongs under the middle (More…, Back); without it an odd one out goes there.</param>
    public static List<Box> Round(IReadOnlyList<(float W, float H)> pills, float clear, bool last, bool noneUnder = false)
    {
        var made = new Box[pills.Count];
        if (pills.Count == 0) return [];
        var high = 0f;
        foreach (var p in pills) high = Math.Max(high, p.H);
        var under = !noneUnder && pills.Count > 1 && (last || pills.Count % 2 == 0) ? pills.Count - 1 : -1;
        var sides = pills.Count - 1 - (under > 0 ? 1 : 0);
        var rows = (sides + 1) / 2;
        // Two rows stand apart, one over and one under the middle; more of them close up.
        var step = high + (rows == 2 ? 64 : 20);
        // How far up and down the ring reaches: past the middle, and past the rows at its sides.
        var tall = Math.Max(clear + high / 2 + 14, (rows - 1) / 2f * step + high + 34);
        made[0] = Centred(0, -tall, pills[0]);
        if (under > 0) made[under] = Centred(0, tall, pills[under]);
        for (var i = 0; i < sides; i++)
        {
            var row = i / 2;
            var y = (row - (rows - 1) / 2f) * step;
            // The near end follows the ring: further out beside the middle than near its top and foot.
            var share = Math.Min(1, Math.Abs(y) / (tall + high));
            var near = Math.Max(clear + 22, 84) + 26 * MathF.Sqrt(1 - share * share) - 14;
            var p = pills[1 + i];
            // (Right first: that is where a right hand reads on.)
            made[1 + i] = new Box(i % 2 == 0 ? near : -near - p.W, y - p.H / 2, p.W, p.H);
        }
        return [.. made];
    }

    static Box Centred(float x, float y, (float W, float H) p) => new(x - p.W / 2, y - p.H / 2, p.W, p.H);

    /// <summary>The ring round (<paramref name="x"/>, <paramref name="y"/>), moved as little as it must be to touch none of <paramref name="keeps"/> and stay in <paramref name="room"/>; null when there is no such place. The crown is what stands over the ring (its name) and moves with it.</summary>
    /// <param name="furthest">How far it may move.</param>
    // (Thousands of places may be tried on the frame of a click: made well at once, not after it has run often.)
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    public static (List<Box> Pills, float X, float Y, Box Crown)? Place(IReadOnlyList<(float W, float H)> pills, float x, float y, float clear, bool last, IReadOnlyList<Box> keeps, Box room, (float W, float H) crown = default, (float X, float Y)? other = null, bool noneUnder = false, float furthest = 760)
    {
        var ring = Round(pills, clear, last, noneUnder);
        var over = ring.Count == 0 ? default : Centred(0, ring[0].Y - Gap - crown.H / 2, crown);
        if (crown.H > 0) ring.Add(over);
        Box[] parts = [.. ring], held = [.. keeps];
        // (Moved away, it is still nearer to whom it is round than to the other one, or it would seem to be round them.)
        static float Far(float dx, float dy) => dx * dx + dy * dy;
        bool Free(float ax, float ay) =>
            !((ax, ay) != (x, y) && other is { } o && Far(ax - o.X, ay - o.Y) < Far(ax - x, ay - y) * 1.4f) && Fits(parts, held, room, ax, ay);
        if (Free(x, y)) return Made(x, y);
        // In widening rings of places round its own.
        for (var far = 24f; far <= furthest; far += 24)
        {
            var turns = Math.Max(8, (int)(far / 24) * 6);
            (float X, float Y)? best = null;
            for (var i = 0; i < turns; i++)
            {
                // (Sideways before up or down: names stand over people.)
                var angle = MathF.Tau * ((i + 1) / 2 * (i % 2 == 0 ? 1 : -1)) / turns;
                var (ax, ay) = (x + far * MathF.Cos(angle), y + far * MathF.Sin(angle));
                if (Free(ax, ay)) { best = (ax, ay); break; }
            }
            if (best is { } found) return Made(found.X, found.Y);
        }
        return null;

        (List<Box>, float, float, Box)? Made(float ax, float ay) => (ring.GetRange(0, pills.Count).ConvertAll((b) => b.Moved(ax, ay)), ax, ay, over.Moved(ax, ay));
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    static bool Fits(Box[] parts, Box[] keeps, Box room, float ax, float ay)
    {
        foreach (var box in parts)
        {
            var at = box.Moved(ax, ay);
            if (!room.Holds(at)) return false;
            foreach (var keep in keeps) if (keep.Meets(at)) return false;
        }
        return true;
    }
}

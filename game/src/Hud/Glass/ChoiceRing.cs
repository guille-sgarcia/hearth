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
        /// <summary>How much of it the other one covers.</summary>
        public float Shared(Box o) => Math.Max(0, Math.Min(X + W, o.X + o.W) - Math.Max(X, o.X)) * Math.Max(0, Math.Min(Y + H, o.Y + o.H) - Math.Max(Y, o.Y));
    }

    /// <summary>A ring in its place. Crown: what stands over it, its name. Cost: how far it moved and opened, and much more where it lies on a body.</summary>
    public readonly record struct Seat(List<Box> Pills, float X, float Y, Box Crown, float Cost);

    const float Gap = 12;

    /// <summary>The boxes of a ring round 0, 0. <paramref name="clear"/> is the half size of what must stay free in the middle (a head, a chair).</summary>
    /// <param name="noneUnder">Nothing under the middle: somebody stands there.</param>
    /// <param name="last">The last one belongs under the middle (More…, Back); without it an odd one out goes there.</param>
    /// <param name="left">How much further out its left side stands, to go past somebody there.</param>
    /// <param name="right">The same on the right.</param>
    public static List<Box> Round(IReadOnlyList<(float W, float H)> pills, float clear, bool last, bool noneUnder = false, float left = 0, float right = 0)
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
            made[1 + i] = new Box(i % 2 == 0 ? near + right : -near - left - p.W, y - p.H / 2, p.W, p.H);
        }
        return [.. made];
    }

    static Box Centred(float x, float y, (float W, float H) p) => new(x - p.W / 2, y - p.H / 2, p.W, p.H);

    /// <summary>The ring round (<paramref name="x"/>, <paramref name="y"/>), moved as little as it must be to touch none of <paramref name="keeps"/> and stay in <paramref name="room"/>; null when there is no such place. The crown is what stands over the ring (its name) and moves with it.</summary>
    /// <param name="furthest">How far it may move.</param>
    /// <param name="bodies">What it should not lie on either: where no place is free of them, it takes the one that covers least.</param>
    /// <param name="hub">The size of the disc in its middle; 0 for none.</param>
    // (Thousands of places may be tried on the frame of a click: made well at once, not after it has run often.)
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    public static Seat? Place(IReadOnlyList<(float W, float H)> pills, float x, float y, float clear, bool last, IReadOnlyList<Box> keeps, Box room, (float W, float H) crown = default, (float X, float Y)? other = null, bool noneUnder = false, float furthest = 760, IReadOnlyList<Box>? bodies = null, float hub = 0, float left = 0, float right = 0)
    {
        var ring = Round(pills, clear, last, noneUnder, left, right);
        var over = ring.Count == 0 ? default : Centred(0, ring[0].Y - Gap - crown.H / 2, crown);
        if (crown.H > 0) ring.Add(over);
        if (hub > 0) ring.Add(Centred(0, 0, (hub, hub)));
        Box[] parts = [.. ring], held = [.. keeps], soft = bodies == null ? [] : [.. bodies];
        Seat? least = null;
        // (Moved away, it is still nearer to whom it is round than to the other one, or it would seem to be round them.)
        static float Far(float dx, float dy) => dx * dx + dy * dy;
        // True where it is free of everything; where it lies on a body only, the least of those is remembered.
        [MethodImpl(MethodImplOptions.AggressiveOptimization)]
        bool Free(float ax, float ay, float far)
        {
            if ((ax, ay) != (x, y) && other is { } o && Far(ax - o.X, ay - o.Y) < Far(ax - x, ay - y) * 1.4f) return false;
            if (!Fits(parts, held, room, ax, ay)) return false;
            var covers = Covers(parts, soft, ax, ay);
            if (covers <= 0) return true;
            var cost = far + (left + right) / 2 + 1000 + covers;
            if (least is not { } had || cost < had.Cost) least = Made(ax, ay, cost);
            return false;
        }
        if (Free(x, y, 0)) return Made(x, y, (left + right) / 2);
        // In widening rings of places round its own.
        for (var far = 24f; far <= furthest; far += 24)
        {
            var turns = Math.Max(8, (int)(far / 24) * 6);
            for (var i = 0; i < turns; i++)
            {
                // (Sideways before up or down: names stand over people.)
                var angle = MathF.Tau * ((i + 1) / 2 * (i % 2 == 0 ? 1 : -1)) / turns;
                var (ax, ay) = (x + far * MathF.Cos(angle), y + far * MathF.Sin(angle));
                if (Free(ax, ay, far)) return Made(ax, ay, far + (left + right) / 2);
            }
        }
        return least;

        Seat Made(float ax, float ay, float cost) => new(ring.GetRange(0, pills.Count).ConvertAll((b) => b.Moved(ax, ay)), ax, ay, over.Moved(ax, ay), cost);
    }

    /// <summary>How far one of its sides may stand out, to go past somebody who is beside the middle.</summary>
    static readonly (float Left, float Right)[] Opens = [(0, 0), (0, 60), (60, 0), (0, 120), (120, 0), (0, 180), (180, 0)];
    /// <summary>Further off than this it hangs over nobody.</summary>
    const float Near = 264;

    /// <summary>
    /// The best ring there is: off every face, and off the bodies if any place near by allows it; opened on one side where somebody stands
    /// there; else moved. Null when only a list will do.
    /// </summary>
    /// <param name="two">Round a person: nothing under the middle if it can be, and never far from them.</param>
    public static Seat? Best(IReadOnlyList<(float W, float H)> pills, float x, float y, float clear, bool last, IReadOnlyList<Box> keeps, IReadOnlyList<Box> bodies, Box room, (float W, float H) crown, (float X, float Y)? other, float hub, bool two)
    {
        Seat? best = null;
        bool[] forms = two ? [true, false] : [false];
        foreach (var bare in forms)
            foreach (var (left, right) in Opens)
            {
                var open = left + right;
                // (One or two pills have no sides to open.)
                if (open > 0 && pills.Count < 3) break;
                var extra = two && !bare ? 40 : 0;
                // (No further than what would still be better than the one there is.)
                var furthest = best is { Cost: < 1000 } had ? Math.Min(Near, had.Cost - open / 2 - extra) : Near;
                // (Opened, it is round both of them: it need not keep away from the other.)
                if (Place(pills, x, y, clear, last && !bare, keeps, room, crown, open > 0 ? null : other, bare, furthest, bodies, hub, left, right) is not { } seat) continue;
                seat = seat with { Cost = seat.Cost + extra };
                if (best is not { } before || seat.Cost < before.Cost) best = seat;
                if (best is { Cost: <= 0 }) return best;
            }
        // A thing has no list beside it while a ring fits anywhere.
        return best ?? (two ? null : Place(pills, x, y, clear, last, keeps, room, crown, bodies: bodies, hub: hub));
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    static float Covers(Box[] parts, Box[] bodies, float ax, float ay)
    {
        var sum = 0f;
        foreach (var box in parts)
        {
            var at = box.Moved(ax, ay);
            foreach (var body in bodies) sum += at.Shared(body);
        }
        return sum;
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

    /// <summary>
    /// Where a list goes beside (<paramref name="x"/>, <paramref name="y"/>): the nearest place that is off everything, the roomier side first;
    /// with none, over the least of a body; over one of <paramref name="keeps"/> only where there is nothing else.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    public static Box Beside(float w, float h, float x, float y, IReadOnlyList<Box> keeps, IReadOnlyList<Box> bodies, Box room)
    {
        const float air = 12;
        float right = Math.Max(room.X, room.X + room.W - w), foot = Math.Max(room.Y, room.Y + room.H - h);
        (x, y) = (Math.Clamp(x, room.X, room.X + room.W), Math.Clamp(y, room.Y, room.Y + room.H));
        List<float> across = x > room.X + room.W / 2 ? [x - 90 - w, x + 90] : [x + 90, x - 90 - w], down = [y - h / 2];
        // (Its own places, and those beside, over and under each thing in the way.)
        foreach (var some in new[] { keeps, bodies })
            foreach (var k in some)
            {
                across.Add(k.X - w - air);
                across.Add(k.X + k.W + air);
                down.Add(k.Y - h - air);
                down.Add(k.Y + k.H + air);
            }
        var best = default(Box);
        var least = float.MaxValue;
        foreach (var ax in across)
            foreach (var ay in down)
            {
                var at = new Box(Math.Clamp(ax, room.X, right), Math.Clamp(ay, room.Y, foot), w, h);
                float held = 0, over = 0;
                foreach (var k in keeps) held += at.Shared(k);
                foreach (var b in bodies) over += at.Shared(b);
                float dx = at.X + w / 2 - x, dy = at.Y + h / 2 - y;
                var cost = MathF.Sqrt(dx * dx + dy * dy) + (held > 0 ? 1e6f + held : 0) + (over > 0 ? 1000 + over : 0);
                if (cost < least) (best, least) = (at, cost);
            }
        return best;
    }
}

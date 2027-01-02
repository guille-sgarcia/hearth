using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace Hearth.Core.View;

/// <summary>
/// Cuts a mesh level at a height, as a saw would: what is under it, what is over it, and the outline of the cut, which is
/// filled to make the flat top of a wall that has been taken down to a stub.
/// </summary>
public static class Slice
{
    /// <summary>A corner of a half: the mesh's own corner <paramref name="A"/>, or a new one that far from it towards <paramref name="B"/>.</summary>
    public readonly record struct Mix(int A, int B, float T);

    public sealed record Half(Mix[] Corners, int[] Index);

    /// <summary>The two halves, and the top of the lower one as triangles (three corners each, in no order of turning).</summary>
    public sealed record Cut(Half Below, Half Above, Vector3[] Top);

    /// <summary>Corners closer than this are one (metres).</summary>
    const float Close = 2e-4f;

    /// <summary>The cut, or null where all of the mesh is on one side of it.</summary>
    public static Cut? At(IReadOnlyList<Vector3> at, IReadOnlyList<int> index, float height)
    {
        bool Over(int i) => at[i].Y > height + 1e-5f;
        var (any, all) = (false, true);
        foreach (var i in index) if (Over(i)) any = true; else all = false;
        if (!any || all) return null;

        var (below, above) = (new Maker(), new Maker());
        var rim = new List<(Vector3 From, Vector3 To)>();
        for (var f = 0; f + 2 < index.Count; f += 3)
        {
            var corners = new[] { index[f], index[f + 1], index[f + 2] };
            var high = corners.Count(Over);
            if (high is 0 or 3) { (high == 0 ? below : above).Add(corners.Select((i) => new Mix(i, i, 0)).ToList()); continue; }
            var (low, up) = (new List<Mix>(), new List<Mix>());
            Vector3 rising = default, falling = default;
            for (var k = 0; k < 3; k++)
            {
                var (a, b) = (corners[k], corners[(k + 1) % 3]);
                (Over(a) ? up : low).Add(new(a, a, 0));
                if (Over(a) == Over(b)) continue;
                // (From the lower corner always, so that the faces on both sides of an edge get the very same point.)
                var (from, to) = Over(a) ? (b, a) : (a, b);
                var t = Math.Clamp((height - at[from].Y) / (at[to].Y - at[from].Y), 0, 1);
                var point = Vector3.Lerp(at[from], at[to], t) with { Y = height };
                low.Add(new(from, to, t));
                up.Add(new(from, to, t));
                if (Over(b)) rising = point; else falling = point;
            }
            below.Add(low);
            above.Add(up);
            rim.Add((rising, falling));
        }
        return new(below.Done(), above.Done(), Loops(rim).SelectMany(Fill).Select((p) => p with { Y = height }).ToArray());
    }

    sealed class Maker
    {
        readonly Dictionary<Mix, int> _known = new();
        readonly List<Mix> _corners = new();
        readonly List<int> _index = new();

        /// <summary>A three- or four-cornered face.</summary>
        public void Add(List<Mix> face)
        {
            var ids = face.ConvertAll((corner) =>
            {
                if (!_known.TryGetValue(corner, out var id)) { _known[corner] = id = _corners.Count; _corners.Add(corner); }
                return id;
            });
            for (var k = 1; k + 1 < ids.Count; k++) _index.AddRange(new[] { ids[0], ids[k], ids[k + 1] });
        }

        public Half Done() => new(_corners.ToArray(), _index.ToArray());
    }

    /// <summary>The pieces of the outline joined end to end. One that does not come round to its start is closed straight across.</summary>
    static IEnumerable<List<Vector2>> Loops(List<(Vector3 From, Vector3 To)> rim)
    {
        static (int, int) Key(Vector3 p) => ((int)MathF.Round(p.X / Close), (int)MathF.Round(p.Z / Close));
        var on = new Dictionary<(int, int), List<(Vector3 From, Vector3 To)>>();
        foreach (var piece in rim)
        {
            if (Key(piece.From) == Key(piece.To)) continue;
            if (!on.TryGetValue(Key(piece.From), out var list)) on[Key(piece.From)] = list = new();
            list.Add(piece);
        }
        foreach (var start in on.Keys.ToList())
            while (on[start].Count > 0)
            {
                var loop = new List<Vector2>();
                var here = start;
                while (on.TryGetValue(here, out var next) && next.Count > 0)
                {
                    var piece = next[^1];
                    next.RemoveAt(next.Count - 1);
                    loop.Add(new(piece.From.X, piece.From.Z));
                    here = Key(piece.To);
                    if (here == start) break;
                    if (!on.TryGetValue(here, out var more) || more.Count == 0) loop.Add(new(piece.To.X, piece.To.Z));
                }
                if (Straight(loop) is { Count: >= 3 } shape) yield return shape;
            }

        // Without the points a straight side has in the middle of it.
        static List<Vector2> Straight(List<Vector2> loop) => loop.Where((p, i) =>
        {
            var (a, b) = (p - loop[(i + loop.Count - 1) % loop.Count], loop[(i + 1) % loop.Count] - p);
            return MathF.Abs(a.X * b.Y - a.Y * b.X) > 1e-5f * (a.Length() + b.Length());
        }).ToList();
    }

    /// <summary>A flat shape as triangles, ear by ear.</summary>
    static IEnumerable<Vector3> Fill(List<Vector2> shape)
    {
        static float Turn(Vector2 a, Vector2 b, Vector2 c) => (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
        var left = shape.ToList();
        var way = MathF.Sign(Enumerable.Range(0, left.Count).Sum((i) => left[i].X * left[(i + 1) % left.Count].Y - left[i].Y * left[(i + 1) % left.Count].X));
        while (left.Count >= 3)
        {
            var ear = Enumerable.Range(0, left.Count).FirstOrDefault((i) =>
            {
                var (a, b, c) = (left[(i + left.Count - 1) % left.Count], left[i], left[(i + 1) % left.Count]);
                if (Turn(a, b, c) * way <= 0) return false;
                return !left.Any((p) => p != a && p != b && p != c && Turn(a, b, p) * way >= 0 && Turn(b, c, p) * way >= 0 && Turn(c, a, p) * way >= 0);
            }, -1);
            if (ear < 0) yield break;
            foreach (var i in new[] { (ear + left.Count - 1) % left.Count, ear, (ear + 1) % left.Count }) yield return new(left[i].X, 0, left[i].Y);
            left.RemoveAt(ear);
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

namespace Hearth.People;

/// <summary>
/// Hair as locks (locks.ts): a hairstyle grown as broad clumps laid in layers like roof tiles. Each
/// starts at a root on the head, is combed along it away from the part, then falls under its own
/// weight, sliding over the hair beneath, the ears, neck and shoulders without passing through them;
/// its end tapers to a soft point. A clump is shaded leaning to the smooth volume the hair makes as
/// a whole (<see cref="Mass"/>), so the hair reads as one sculpted mass with its clumps' grooves.
/// Curls are coils; a pony's tail is a sheaf of locks round one path, hung free to swing.
/// <para>
/// Everything is in head space: the origin is the top of the neck (the hair's pivot), y up, the
/// face along +z. The groomed volume (<see cref="HairBuilder"/>) is the surface the locks lie on.
/// </para>
/// </summary>
public static class HairLocks
{
    public sealed class Lock
    {
        public required List<Vector3> Points;
        public required List<Vector3> Normals;
        /// <summary>Half the width at its widest, metres; thickness as a share of it.</summary>
        public float Width, Flat = 0.3f;
        /// <summary>0 deepest, 1 outermost.</summary>
        public float Layer;
        public float Seed;
        /// <summary>Where along it (0..1) the taper to the tip begins; the narrowest share at the root.</summary>
        public float Taper = 0.7f, Root = 0.4f;
        /// <summary>How the end draws in (below 1 round, above 1 a fine point); how much of its own roundness shows.</summary>
        public float Point = 0.6f, Relief = 0.36f;
        /// <summary>How far its shading leans to the hair's mass (0 for hair off the head).</summary>
        public float Mass = 1;
        /// <summary>Broader toward its end, so hanging hair keeps its body.</summary>
        public float Swell;
        /// <summary>A wave down its length: amplitude (m) and wavelength (m).</summary>
        public float Wave, WaveLength = 0.06f, Phase;
        /// <summary>A coil round the path: radius, turns over the length, the wire's radius.</summary>
        public (float Radius, float Turns, float Wire)? Coil;
        /// <summary>A round rope (a loc), <see cref="Width"/> its radius.</summary>
        public bool Rope;
        /// <summary>Hangs free of the head (a tail): skinned along the tail's chain.</summary>
        public bool Free;
        /// <summary>How thinly its hairs are spread, 0 a full lock to 1 a few strays.</summary>
        public float Sparse;
        /// <summary>Cut straight across: how much of the thinning out toward its end it is spared, 0 to 1.</summary>
        public float Blunt;
    }

    /// <summary>What a style is grown over: the head's measures in head space and the surfaces to lie on.</summary>
    public sealed class Head
    {
        public required string Style;
        public required bool Feminine;
        /// <summary>The dome fitted over the skull: centre (0, Cy, Cz), radii.</summary>
        public float Cy, Cz, Rx, Ry, Rz;
        public float EyeY, ChinY, FaceHalf, FringeY, Part, Bottom, ShoulderY;
        /// <summary>Signed distance to what the locks lie on (the groomed volume and the body), and to the bare body.</summary>
        public required Func<float, float, float, float> Under, Body;
        /// <summary>Above the hairline: positive where hair grows on the scalp.</summary>
        public required Func<float, float, float, float> Line;
        /// <summary>The tie of a tied style and its tail's path (t 0..1 down the tail).</summary>
        public Vector3 Knot;
        public Func<float, Vector3>? Tail;
        public float TailLength;
    }

    static float Smooth(float lo, float hi, float v)
    {
        float t = Math.Clamp((v - lo) / (hi - lo), 0, 1);
        return t * t * (3 - 2 * t);
    }

    static Vector3 Flatten(Vector3 a, Vector3 n) => a - n * a.Dot(n);
    static Vector3 Norm(Vector3 a) { float l = a.Length(); return l > 1e-9f ? a / l : new Vector3(0, 1, 0); }

    const float Step = 0.005f;

    /// <summary>The way the hair falls over the head as a whole: down and a little back.</summary>
    static readonly Vector3 Fall = new Vector3(0, -0.8f, -0.6f).Normalized();

    /// <summary>Outward normal of the smooth volume the hair makes: the dome, and for hanging hair the column it falls as.</summary>
    public static Vector3 Mass(Head h, Vector3 p)
    {
        var dome = Norm(new Vector3(p.X / (h.Rx * h.Rx), (p.Y - h.Cy) / (h.Ry * h.Ry), (p.Z - h.Cz) / (h.Rz * h.Rz)));
        if (!Hangs(h.Style)) return dome;
        var column = Norm(new Vector3(p.X / (h.Rx * h.Rx), -0.25f / h.Rz, (p.Z - h.Cz) / (h.Rz * h.Rz)));
        return Norm(dome.Lerp(column, Smooth(0.15f, 0.07f, p.Y)));
    }

    public static bool Hangs(string style) => style is "long" or "waves" or "bob" or "locs";

    sealed class Grower
    {
        public required Func<Vector3, Vector3, Vector3> Comb;
        public required Func<float, float, Vector3, float> Lift;
        public required Func<Vector3, float, float> FallBy;
        public Func<Vector3, float, bool>? Stop;
        public Func<float, float> Window = _ => 0;
        public float Hug = 1;
        public bool Cling;
        /// <summary>One that ends sooner than this is not grown: combed off the hairline, it would lie there as a stub.</summary>
        public float Least;
        public Func<Vector3, Vector3, float, Vector3>? Steer;
        /// <summary>Long hair: below the jaw it hangs over the shoulders, before or behind them.</summary>
        public bool Drapes;
    }

    /// <summary>Plan the locks of a style (null for none: buzz and bald are the volume or the skin alone).</summary>
    public static List<Lock>? Plan(Head h, int seed)
    {
        string style = h.Style;
        if (style is "bald" or "buzz") return null;
        var rnd = new Random(seed);
        float R() => (float)rnd.NextDouble();
        var centre = new Vector3(0, 0.125f, h.Cz);

        Vector3 Gradient(Func<float, float, float, float> f, Vector3 p, float e = 0.0015f) => Norm(new Vector3(
            f(p.X + e, p.Y, p.Z) - f(p.X - e, p.Y, p.Z), f(p.X, p.Y + e, p.Z) - f(p.X, p.Y - e, p.Z), f(p.X, p.Y, p.Z + e) - f(p.X, p.Y, p.Z - e)));
        Vector3 OnSurface(Vector3 dir)
        {
            float lo = 0.02f, hi = 0.25f;
            for (int i = 0; i < 26; i++)
            {
                float mid = (lo + hi) / 2;
                var p = centre + dir * mid;
                if (h.Under(p.X, p.Y, p.Z) < 0) lo = mid; else hi = mid;
            }
            return centre + dir * lo;
        }
        // Where hair grows: inside the line, and where the volume stands off the skin.
        bool Grows(Vector3 p, float jitter) => h.Line(p.X, p.Y, p.Z) > 0.002f + jitter * 0.0015f && h.Body(p.X, p.Y, p.Z) < 0.05f;

        /// <summary>Roots close behind the hairline, from straight ahead round to an angle: what breaks its edge into hairs.</summary>
        List<(Vector3 p, Vector3 n)> Front(int count, float round, float back)
        {
            var found = new List<(Vector3, Vector3)>();
            for (int i = 0; i < count; i++)
            {
                float a = ((i + 0.8f * R()) / count * 2 - 1) * round, want = 0.0005f + back * R() * R();
                // (Down the scalp from the crown until it is that near the line.)
                float lo = 0.1f, hi = 1.45f;
                for (int k = 0; k < 18; k++)
                {
                    float polar = (lo + hi) / 2;
                    var q = OnSurface(new Vector3(MathF.Sin(polar) * MathF.Sin(a), MathF.Cos(polar), MathF.Sin(polar) * MathF.Cos(a)));
                    if (h.Line(q.X, q.Y, q.Z) > want) lo = polar; else hi = polar;
                }
                var p = OnSurface(new Vector3(MathF.Sin(lo) * MathF.Sin(a), MathF.Cos(lo), MathF.Sin(lo) * MathF.Cos(a)));
                found.Add((p, Gradient(h.Under, p)));
            }
            return found;
        }

        /// <summary>Roots spread evenly over the growing hair (a golden spiral, thinned to the count).</summary>
        List<(Vector3 p, Vector3 n)> Roots(int count, Func<Vector3, bool>? keep = null)
        {
            // (As many tries as give the count: every so-manieth of a finer spiral falls into step with its turn, and left whole bands
            // of the crown bare and others crowded.)
            List<(Vector3, Vector3)> Spiral(int tries)
            {
                var found = new List<(Vector3, Vector3)>();
                for (int i = 0; i < tries; i++)
                {
                    float t = (i + 0.5f) / tries;
                    float polar = MathF.Acos(1 - 2 * t);
                    float turn = i * 2.399963f + R() * 0.3f;
                    var dir = new Vector3(MathF.Sin(polar) * MathF.Sin(turn), MathF.Cos(polar), MathF.Sin(polar) * MathF.Cos(turn));
                    var p = OnSurface(dir);
                    if (!Grows(p, R() * 2 - 1) || (keep is not null && !keep(p))) continue;
                    found.Add((p, Gradient(h.Under, p)));
                }
                return found;
            }
            var first = Spiral(count * 2);
            return first.Count == 0 ? first : Spiral(Math.Min(count * 16, (int)(count * 2f * count / first.Count)));
        }

        (List<Vector3> points, List<Vector3> normals) Grow(Vector3 root, Vector3 normal, Grower g, float length, float layer, Random r)
        {
            var p = root - normal * 0.0015f;
            var points = new List<Vector3> { p };
            var normals = new List<Vector3> { normal };
            var dir = Norm(Flatten(g.Comb(p, root), normal));
            float travel = 0;
            float frame = (float)r.NextDouble() * 0.02f, edgeAt = (float)(r.NextDouble() * r.NextDouble()) * 0.014f - 0.001f, edgeWave = (float)r.NextDouble() * 40;
            int steps = (int)MathF.Ceiling(length / Step);
            for (int i = 0; i < steps; i++)
            {
                if (g.Drapes && p.Y < h.ChinY + 0.012f) { Drape(points, normals, layer, r); break; }
                var n = Gradient(h.Under, p);
                var comb = Norm(Flatten(g.Comb(p, root), n));
                float fall = g.FallBy(p, travel);
                var want = dir * 1.3f + comb * (1 - fall) + Vector3.Down * fall * 1.4f;
                if (g.Steer is not null) want += g.Steer(p, root, travel);
                want = Norm(want);
                var q = p + want * Step;
                // Clear of the face: a window beside it the hair keeps out of.
                float open = g.Window(q.Y);
                float half = open > 0 ? MathF.Max(0.001f, open + edgeAt + 0.0006f * MathF.Sin(q.Y * 70 + edgeWave)) : 0;
                float mid = h.Part * Smooth(0.14f, 0.17f, q.Y);
                if (half > 0 && q.Z > h.Cz + 0.01f && MathF.Abs(q.X - mid) < half)
                {
                    float s = q.X == mid ? 1 : MathF.Sign(q.X - mid);
                    q = new Vector3(mid + s * (half + frame * 0.3f), q.Y, q.Z);
                }
                // Lie at the right height over what is underneath: pushed out, and held to it on top.
                float lift = g.Lift(travel, layer, q);
                // Lying on the body (the shoulders, the back) rather than on the hair, the layers pile up
                // a few millimetres apart: laid at the same height they cut through each other, and
                // their darker undersides showed through as jagged patches.
                float onBody = 1 - Smooth(0.0f, 0.012f, h.Body(q.X, q.Y, q.Z) - h.Under(q.X, q.Y, q.Z));
                lift += onBody * (0.0015f + layer * 0.0045f);
                for (int k = 0; k < 2; k++)
                {
                    float d = h.Under(q.X, q.Y, q.Z);
                    var nq = Gradient(h.Under, q);
                    if (d < lift) q += nq * (lift - d);
                    else if (g.Cling) q -= nq * (d - lift) * g.Hug;
                    else if (q.Y > 0.12f && travel < 0.2f) q -= nq * (d - lift) * g.Hug * Smooth(0.12f, 0.16f, q.Y);
                }
                // Never into the body (the shoulders under hanging hair).
                float body = h.Body(q.X, q.Y, q.Z);
                if (body < lift + 0.002f) q += Gradient(h.Body, q) * (lift + 0.002f - body);
                var moved = q - p;
                if (moved.Length() < 1e-5f) break;
                dir = Norm(dir.Lerp(Norm(moved), 0.85f));
                travel += moved.Length();
                p = q;
                points.Add(p);
                normals.Add(Gradient(h.Under, p));
                if (g.Stop is not null && g.Stop(p, travel)) break;
            }
            return (points, normals);
        }

        // Below the jaw long hair hangs like a string laid over what is there: straight down from the head, over the front or the
        // back of the shoulder it meets, along the chest or the back, and free below. Settled as a whole, so a lock leans forward to
        // clear the shoulder from well above it. (Stepped down a point at a time it met the shoulder's top and went out along it as a slab.)
        void Drape(List<Vector3> points, List<Vector3> normals, float layer, Random r)
        {
            var from = points[^1];
            bool before = from.Z > h.Cz + 0.006f;
            float way = before ? 1 : -1, off = 0.003f + layer * 0.0075f + (before ? 0.002f : 0.003f);
            // Uneven ends: most near the hem, some well short of it.
            float u = (float)r.NextDouble(), end = h.Bottom + 0.004f + (before ? 0.012f : 0) + (before ? 0.09f : 0.05f) * u * u, drift = (float)r.NextDouble() - 0.5f;
            int n = Math.Max(4, (int)MathF.Ceiling((from.Y - end) / 0.009f));
            float side = MathF.Sign(from.X), most = h.Rx * (before ? 0.98f : 0.9f), x0 = MathF.Abs(from.X);
            // Before the shoulder the locks close in a little and lie side by side down the chest; behind it they fall where they are.
            float to = before ? 0.044f + 0.052f * Math.Clamp(0.5f + drift * 0.9f + (x0 - h.FaceHalf - 0.012f) * 12, 0, 1) : Math.Min(most, x0 + drift * 0.016f);
            var x = new float[n + 1]; var need = new float[n + 1]; var z = new float[n + 1];
            for (int i = 0; i <= n; i++)
            {
                float y = from.Y + (end - from.Y) * i / n;
                x[i] = side * (x0 + (to - x0) * Smooth(0.02f, 0.13f, from.Y - y));
                z[i] = way * from.Z;
                // What it lies on there, from outside in. (Beside the jaw nothing does: it hangs clear of the cheek.)
                need[i] = float.NegativeInfinity;
                if (i == 0 || (before && y > h.ChinY - 0.012f)) continue;
                float w = z[0] + 0.12f, stop = z[0] - 0.05f;
                while (w > stop)
                {
                    float d = MathF.Min(h.Body(x[i], y, way * w), h.Under(x[i], y, way * w)) - off;
                    if (d < 0.0004f) { need[i] = w; break; }
                    w -= MathF.Max(0.0008f, d * 0.8f);
                }
            }
            for (int i = 1; i <= n; i++) z[i] = MathF.Max(z[i - 1], need[i]);
            for (int pass = 0; pass < 90; pass++)
            {
                for (int i = 1; i < n; i++) z[i] = MathF.Max(need[i], (z[i - 1] + z[i + 1]) * 0.5f - 0.00012f);
                z[n] = MathF.Max(need[n], z[n - 1] - 0.0006f);
            }
            for (int i = 1; i <= n; i++)
            {
                var p = new Vector3(x[i], from.Y + (end - from.Y) * i / n, way * z[i]);
                points.Add(p);
                // Its face: out from what it lies on, or from the head where it hangs clear.
                var skin = Gradient(h.Under, p); var clear = Norm(new Vector3(p.X * 0.7f, 0, way * 0.08f));
                normals.Add(Norm(clear.Lerp(Norm(new Vector3(skin.X * 0.6f, skin.Y * 0.5f, skin.Z)), Smooth(0.03f, 0.008f, h.Under(p.X, p.Y, p.Z)))));
            }
        }

        if (style == "locs") return Groom.Locs(Groom.LocPaths(h, OnSurface, rnd));
        var locks = new List<Lock>();
        // Locks are grown side by side: each with its own random stream, drawn here in order.
        var jobs = new List<Func<Lock?>>();
        void Job(Vector3 root, Vector3 n, Grower g, float length, float layer, Func<Lock, Lock> shape)
        {
            int s = rnd.Next();
            float lockSeed = R();
            jobs.Add(() =>
            {
                var r = new Random(s);
                var (pts, nrm) = Grow(root, n, g, length, layer, r);
                if (pts.Count < 3 || (root.Z > h.Cz && pts.Count * Step < g.Least)) return null;
                return shape(new Lock { Points = pts, Normals = nrm, Layer = layer, Seed = lockSeed });
            });
        }
        float Side(float x) => x - h.Part >= 0 ? 1 : -1;

        if (Hangs(style))
        {
            bool bob = style == "bob";
            // Combed from the part, over and down; below the crown they fall, held off the face
            // in a window as wide as the face, and long hair is drawn back behind the shoulders.
            var g = new Grower
            {
                Comb = (p, root) =>
                {
                    float s = Side(root.X);
                    // (The back of the head falls straight down, so the locks cover the middle of the back too.)
                    var away = new Vector3(s * 0.9f * (1 - (bob ? 0.97f : 0.92f) * Smooth(0.02f, -0.05f, p.Z)), -0.15f - 0.5f * Smooth(0.0f, -0.06f, p.Z), -0.45f + 0.35f * Smooth(0.02f, -0.06f, p.Z));
                    return away;
                },
                Lift = (travel, lay, p) => 0.0006f + lay * (0.0022f + 0.0035f * Smooth(0, 0.05f, travel)),
                FallBy = (p, travel) => Smooth(0.15f, 0.09f, p.Y) * 0.8f + Smooth(0.0f, 0.12f, travel) * 0.2f,
                // (It opens over a couple of centimetres: all at once, every lock off the forehead was thrown to one spot at the temple, and knotted there.)
                Window = y => (h.FaceHalf + (PlayLook.On ? -0.003f : bob ? 0.002f : 0.004f)) * Smooth(h.FringeY + 0.026f, h.FringeY - 0.010f, y),
                Least = bob ? 0.10f : 0.17f,
                Hug = 1,
                Drapes = !bob,
                Stop = (p, travel) => p.Y < h.Bottom + 0.004f,
                Steer = (p, root, travel) =>
                {
                    var v = Vector3.Zero;
                    // A bob's ends turn in under.
                    if (bob) v += new Vector3(-p.X, 0, -(p.Z - h.Cz)) * (6f * Smooth(h.Bottom + 0.03f, h.Bottom, p.Y));
                    return v;
                },
            };
            // (Where a bob's fringe grows, nothing else does.)
            bool Fringed(Vector3 q) => bob && q.Z > h.Cz + 0.045f && MathF.Abs(q.X) < h.FaceHalf * 0.85f;
            // Waves run together: neighbours bend at the same heights, each a little off its own way. Straight hair only wanders.
            Lock Waved(Lock l)
            {
                if (PlayLook.On && bob)
                {
                    l.Taper = 0.61f + l.Seed * 0.19f;
                    l.Point = 0.52f;
                    l.Blunt = 0.28f;
                    l.Wave *= 1.55f;
                    l.Width *= 0.82f;
                }
                if (style != "waves") { l.Phase = l.Seed * 6; l.WaveLength = 0.09f + l.Seed * 0.05f; return l; }
                if (PlayLook.On)
                {
                    l.Width *= 0.76f;
                    l.Swell *= 0.34f;
                    l.Mass = 0.68f;
                    l.Relief = 0.68f;
                }
                var root = l.Points[0];
                float down = 0; for (int i = 1; i < l.Points.Count; i++) down += (l.Points[i] - l.Points[i - 1]).Length();
                l.WaveLength = 0.076f + 0.006f * l.Seed;
                l.Phase = -down / l.WaveLength * MathF.Tau + l.Points[^1].Y / 0.079f * -MathF.Tau + MathF.Atan2(root.X, root.Z - h.Cz) * 2.5f + (l.Seed - 0.5f) * 1.3f;
                return l;
            }
            float reach = h.Cy + h.Ry - h.Bottom + (bob ? 0.08f : 0.16f);
            foreach (var layer in new[] { 0.1f, 0.4f, 0.7f, 1f })
                foreach (var (p, n) in Roots(layer < 0.2f ? 46 : 58, q => q.Y > h.EyeY + 0.02f && !Fringed(q)))
                {
                    float len = reach * (0.92f + R() * 0.16f);
                    float wave = style == "waves" ? 0.0055f + R() * 0.003f : 0.0012f + R() * 0.0012f;
                    float width = (bob ? 0.0085f : 0.009f) + R() * 0.006f;
                    Job(p, n, g, len, layer, l =>
                    {
                        l.Width = width; l.Flat = 0.24f; l.Taper = bob ? 0.86f : 0.6f + 0.15f * l.Seed; l.Root = 0.45f; l.Point = bob ? 0.3f : 0.85f;
                        l.Swell = bob ? 0.15f : 0.35f; l.Relief = 0.45f; l.Wave = wave; l.Sparse = layer * 0.35f; l.Blunt = bob ? 0.8f : 0;
                        return Waved(l);
                    });
                }
            // From the hairline itself, finer: the edge of the hair is hairs, not an edge.
            foreach (var (p, n) in Front(bob ? 46 : 96, 1.15f, 0.010f))
            {
                if (bob && MathF.Abs(p.X) < h.FaceHalf * 0.85f) continue;
                float width = 0.0045f + R() * 0.004f, wave = style == "waves" ? 0.006f : 0.001f + R() * 0.002f;
                Job(p, n, g, reach * (0.85f + R() * 0.2f), 0.4f + 0.6f * R(), l =>
                {
                    l.Width = width; l.Flat = 0.2f; l.Taper = bob ? 0.86f : 0.7f; l.Root = 0.6f; l.Point = bob ? 0.3f : 0.7f; l.Swell = bob ? 0.15f : 0.5f; l.Relief = 0.4f; l.Wave = wave; l.Sparse = 0.5f; l.Blunt = bob ? 0.8f : 0;
                    return Waved(l);
                });
            }
            // And either side of the part, over the crown, so it is a line and not a bare strip.
            for (int i = 0; i < 120; i++)
            {
                float s = i % 2 == 0 ? 1 : -1, t = (i / 2 + 0.7f * R()) / 60, polar = -0.35f + 1.8f * t;
                var p = OnSurface(new Vector3(0, MathF.Cos(polar), MathF.Sin(polar)));
                p = OnSurface(new Vector3(h.Part + s * (0.0015f + 0.004f * R()), p.Y - centre.Y, p.Z - centre.Z).Normalized());
                if (!Grows(p, 0) || Fringed(p)) continue;
                float width = 0.0065f + R() * 0.005f;
                Job(p, Gradient(h.Under, p), g, reach * (0.95f + R() * 0.12f), 0.35f + 0.65f * R(), l =>
                {
                    l.Width = width; l.Flat = 0.22f; l.Taper = bob ? 0.86f : 0.72f; l.Root = 0.6f; l.Point = bob ? 0.3f : 0.6f;
                    l.Swell = bob ? 0.15f : 0.4f; l.Relief = 0.4f; l.Wave = style == "waves" ? 0.006f : 0.0015f; l.Sparse = 0.25f; l.Blunt = bob ? 0.8f : 0;
                    return Waved(l);
                });
            }
            // A few hairs that lie their own way over the rest.
            if (bob)
            {
                // The fringe: combed forward from the front of the crown and let fall over the forehead, its ends uneven.
                Grower Fringe(float end) => new()
                {
                    Comb = (p, root) => new Vector3(root.X * 0.8f, -0.25f, 1),
                    Lift = (travel, lay, p) => 0.0008f + lay * 0.004f * Smooth(0, 0.03f, travel),
                    FallBy = (p, travel) => Smooth(h.FringeY + 0.05f, h.FringeY + 0.015f, p.Y),
                    Hug = 1,
                    Stop = (p, _) => p.Y < end,
                };
                foreach (var (p, n) in Roots(230, q => q.Z > h.Cz + 0.035f && MathF.Abs(q.X) < h.FaceHalf * 1.12f && h.Line(q.X, q.Y, q.Z) > 0.004f))
                {
                    float width = 0.0062f + R() * 0.004f, layer = R();
                    float end = h.FringeY + 0.004f - 0.004f - R() * 0.007f + 0.05f * p.X * p.X / h.FaceHalf;
                    Job(p, n, Fringe(end), 0.16f, layer, l =>
                    {
                        l.Width = width; l.Flat = 0.2f; l.Taper = 0.75f; l.Root = 0.6f; l.Point = 0.4f; l.Relief = 0.4f; l.Wave = 0.0008f; l.Sparse = 0.3f + 0.5f * layer; l.Blunt = 0.5f;
                        if (PlayLook.On) Groom.Fringe(h, l);
                        return l;
                    });
                }
            }
        }
        else if (style is "pony" or "tie")
        {
            var knot = h.Knot;
            var g = new Grower
            {
                // (Brushed back off the face and over the crown; behind it, round the head to the tie.)
                Comb = (p, _) =>
                {
                    var a = (p - centre).Normalized();
                    var round = Norm(Flatten((knot - centre).Normalized(), a));
                    return Norm(Norm(knot - p).Lerp(round, 0.5f)).Lerp(new Vector3(-p.X * 2, 0.25f, -1), Smooth(-0.02f, 0.05f, p.Z - h.Cz));
                },
                Lift = (travel, lay, _) => 0.0008f + lay * 0.0014f + MathF.Min(travel, 0.12f) * 0.004f,
                FallBy = (_, _) => 0,
                Least = 0.05f,
                Stop = (p, travel) => (p - knot).Length() < 0.016f || (travel > 0.01f && p.Z > h.Cz && h.Line(p.X, p.Y, p.Z) < 0),
                Hug = 1,
                Cling = true,
            };
            foreach (var layer in new[] { 0f, 0.5f, 1f })
                foreach (var (p, n) in Roots(layer > 0 ? 80 : 60))
                {
                    float width = 0.0085f + R() * 0.005f;
                    Job(p, n, g, 0.3f, 0.4f + layer * 0.6f, l => { l.Width = width; l.Flat = 0.22f; l.Taper = 0.9f; l.Root = 0.5f; l.Relief = 0.3f; l.Sparse = 0.4f * layer; return l; });
                }
            foreach (var (p, n) in Front(110, 2.9f, 0.007f))
            {
                float width = 0.004f + R() * 0.004f;
                Job(p, n, g, 0.3f, 0.3f + 0.5f * R(), l => { l.Width = width; l.Flat = 0.2f; l.Taper = 0.85f; l.Root = 0.6f; l.Relief = 0.3f; l.Wave = 0.0012f * l.Seed; l.Sparse = 0.55f; return l; });
            }
            // The tail: one gathered mass from the tie, locks round one path like the staves of a sheaf,
            // gathered tight at the tie, full for most of its length, drawn in to a point.
            if (PlayLook.On && style == "tie") Groom.Chignon(knot, locks);
            else if (h.Tail is not null)
            {
                var path = h.Tail;
                float Radius(float t) => PlayLook.On
                    ? 0.008f + 0.021f * Smooth(0, 0.26f, t) - 0.025f * Smooth(0.54f, 1, t)
                    : 0.007f + 0.011f * Smooth(0, 0.22f, t) - 0.0155f * Smooth(0.6f, 1.0f, t);
                void TailLock(float a, float depth, float length, float width, float layer, bool wisp)
                {
                    var points = new List<Vector3>(); var normals = new List<Vector3>();
                    const int n = 40;
                    for (int k = 0; k <= n; k++)
                    {
                        float t = k / (float)n * length;
                        var c = path(MathF.Min(1.2f, t));
                        var T = Norm(path(MathF.Min(1.2f, t + 0.01f)) - path(MathF.Max(0, t - 0.01f)));
                        var u = Norm(Flatten(Vector3.Right, T));
                        var w = T.Cross(u);
                        float turn = a + 0.5f * t + (wisp ? 0.25f * MathF.Sin(t * 9 + a) * Smooth(0.7f, 1, t) : 0);
                        var dir = u * MathF.Cos(turn) + w * MathF.Sin(turn);
                        var p = c + dir * Radius(MathF.Min(1, t)) * depth;
                        float d = h.Body(p.X, p.Y, p.Z);
                        if (d < 0.004f) p += Gradient(h.Body, p) * (0.004f - d);
                        points.Add(p);
                        normals.Add(Norm(dir + new Vector3(0, 0, -0.15f)));
                    }
                    locks.Add(new Lock
                    {
                        Points = points, Normals = normals, Width = width, Flat = 0.4f, Layer = layer, Seed = R(), Taper = wisp ? 0.55f : 0.62f + R() * 0.08f,
                        Root = 0.9f, Mass = 0, Point = 1.1f, Relief = 0.3f, Free = true,
                    });
                }
                for (int i = 0; i < 5; i++) TailLock(i / 5f * MathF.Tau + R() * 0.4f, 0.35f, 0.93f + R() * 0.05f, 0.013f, 0.3f, false);
                for (int i = 0; i < 9; i++) TailLock(i / 9f * MathF.Tau + R() * 0.25f, 0.95f, 0.96f + R() * 0.06f, 0.0125f + R() * 0.002f, 0.6f + 0.3f * R(), false);
                for (int i = 0; i < 3; i++) TailLock(R() * MathF.Tau, 0.6f, 1.04f + R() * 0.06f, 0.004f, 0.8f, true);
                // A lock wound round the tie, as a band: the gather reads.
                {
                    var T = Norm(path(0.04f) - path(0));
                    var u = Norm(Flatten(Vector3.Right, T));
                    var w = T.Cross(u);
                    var c0 = path(0.015f);
                    var points = new List<Vector3>(); var normals = new List<Vector3>();
                    for (int k = 0; k <= 36; k++)
                    {
                        float a = k / 36f * MathF.PI * 2.2f;
                        var dir = u * MathF.Cos(a) + w * MathF.Sin(a);
                        points.Add(c0 + dir * 0.0085f + T * (0.004f * k / 36f));
                        normals.Add(dir);
                    }
                    locks.Add(new Lock { Points = points, Normals = normals, Width = 0.0045f, Flat = 0.7f, Layer = 1, Seed = R(), Taper = 0.97f, Root = 1, Mass = 0, Point = 0.5f, Relief = 0.4f });
                }
            }
        }
        else if (style is "curls" or "coils")
        {
            bool close = style == "coils";
            // Tight springy coils over a soft dark mass, crowded so no scalp shows, finer at the front.
            // (And over the hair that hangs below the scalp's, down to its ends; without them its foot was straight.)
            var hung = new List<(Vector3 p, Vector3 n)>();
            for (int i = 0; !close && i < 300; i++)
            {
                float y = h.Bottom + 0.010f + (h.EyeY + 0.03f - h.Bottom) * ((i * 0.618034f + 0.1f * R()) % 1), a = (((i + R()) / 300) * 2 - 1) * 2.15f;
                var from = new Vector3(0, y, h.Cz); var way = new Vector3(MathF.Sin(a), 0, -MathF.Cos(a));
                float lo = 0.02f, hi = 0.2f;
                if (h.Under(way.X * lo, y, h.Cz + way.Z * lo) > 0) continue;
                for (int k = 0; k < 20; k++) { float mid = (lo + hi) / 2; var q = from + way * mid; if (h.Under(q.X, q.Y, q.Z) < 0) lo = mid; else hi = mid; }
                var p = from + way * lo;
                if (h.Body(p.X, p.Y, p.Z) < 0.004f || (PlayLook.On && y < h.Bottom + 0.038f)) continue;
                hung.Add((p, Gradient(h.Under, p)));
            }
            // (None from the very foot of the volume: they hung below it one by one.)
            hung.RemoveAll(c => c.p.Y < h.Bottom + 0.045f);
            foreach (var (p, n) in Roots(close ? 850 : PlayLook.On ? 620 : 520).Concat(Front(120, 1.5f, 0.012f)).Concat(hung))
            {
                float sag = Smooth(0.18f, 0.06f, p.Y);
                float low = Smooth(0.12f, 0.075f, p.Y);
                float length = (0.024f + R() * 0.006f) * (1 - 0.35f * low);
                var jitter = new Vector3((R() - 0.5f) * 0.2f, (R() - 0.5f) * 0.16f, (R() - 0.5f) * 0.2f);
                var outward = Norm(n + Vector3.Down * (0.15f + sag * 0.35f) + jitter);
                if (PlayLook.On)
                {
                    // Coils lie over each other, with the grain of the mass.
                    var grain = new Vector3(-0.4f, -sag, -0.64f);
                    outward = Norm(outward + Flatten(grain, n) * 1.3f + jitter * 2);
                    length *= close ? 0.46f : 0.76f + R() * 0.34f;
                }
                if (!close && p.Y < h.Bottom + 0.040f) continue;
                var points = new List<Vector3>(); var normals = new List<Vector3>();
                for (int k = 0; k <= 24; k++)
                {
                    float t = k / 24f;
                    var q = p - n * 0.002f + outward * (t * length) + Vector3.Down * (t * t * 0.008f * (0.5f + sag));
                    // Turn back into the same cluster, rather than hanging a
                    // whole helical turn below the lower edge of the mass.
                    if (PlayLook.On || close)
                    {
                        float tuck = Smooth(0.42f, 1, t) * (close ? 1 : low);
                        q += (Vector3.Up * 0.018f - n * 0.008f) * tuck;
                        q.Y = MathF.Max(q.Y, h.Bottom + 0.013f);
                    }
                    // Kept inside one rounded volume round the head, the outline a soft round mass.
                    // (Below its middle, a column: the hair there hangs.)
                    float wide = 0.018f * Smooth(h.Cy, h.ChinY, q.Y), ex = q.X / (h.Rx + 0.03f + wide), ey = MathF.Max(0, q.Y - h.Cy) / (h.Ry + 0.026f), ez = (q.Z - h.Cz) / (h.Rz + 0.028f + wide);
                    float e = MathF.Sqrt(ex * ex + ey * ey + ez * ez);
                    if (e > 1 && !close)
                    {
                        float k2 = (1 + 0.03f * MathF.Tanh((e - 1) / 0.03f)) / e;
                        q = new Vector3(q.X * k2, q.Y > h.Cy ? h.Cy + (q.Y - h.Cy) * k2 : q.Y, h.Cz + (q.Z - h.Cz) * k2);
                    }
                    if (PlayLook.On || close)
                    {
                        // Sit proud of the underlying shell at the middle of
                        // the curl. Both ends return to it, especially at the jaw.
                        float dome = MathF.Sin(t * MathF.PI);
                        q = p + (q - p) * (0.72f - 0.42f * low) + n * ((close ? 0.006f : 0.008f) * dome);
                        if (!close) q.Y = MathF.Max(q.Y, h.Bottom + 0.013f);
                    }
                    // Clear of the face.
                    if (q.Z > h.Cz + 0.03f && q.Y < h.FringeY - 0.012f && MathF.Abs(q.X) < h.FaceHalf) q = new Vector3(q.X, q.Y + (h.FringeY - 0.012f - q.Y) * 0.7f, q.Z);
                    points.Add(q);
                    normals.Add(n);
                }
                float near = 0.62f + 0.38f * Smooth(0.004f, 0.022f, h.Line(p.X, p.Y, p.Z));
                float pitch = 0.0054f + R() * 0.0008f;
                if (PlayLook.On) pitch *= 1.06f + 0.38f * R();
                locks.Add(new Lock
                {
                    Points = points, Normals = normals, Width = 0.004f, Flat = 1, Layer = R(), Seed = R(), Taper = 0.72f, Root = 0.8f,
                    Coil = close ? (0.0043f * near, 2.1f + R(), 0.004f) :
                        ((0.005f + R() * (PlayLook.On ? 0.003f : 0.0006f)) * near, length / (pitch * (0.8f + 0.2f * near)), 0.0036f + R() * 0.0004f),
                });
            }
        }
        else
        {
            // Short hair (crop, side part): broad overlapping tufts that follow one smooth brushed flow.
            bool sidePart = style == "sidepart";
            Vector3 Flow(Vector3 p)
            {
                float top = MathF.Max(Smooth(0.15f, 0.19f, p.Y), Smooth(0.025f, 0.055f, p.Z) * Smooth(0.075f, 0.05f, MathF.Abs(p.X)));
                float byEar = Smooth(0.15f, 0.12f, p.Y) * Smooth(-0.07f, -0.03f, p.Z);
                var sides = new Vector3(MathF.Sign(p.X) * 0.1f, -0.9f + 0.55f * byEar, -0.75f - 0.3f * byEar);
                // (The sideburn lies down before the ear.)
                sides = sides.Lerp(new Vector3(0, -1, -0.12f), Smooth(h.Cz + 0.008f, h.Cz + 0.024f, p.Z) * Smooth(0.15f, 0.125f, p.Y));
                float behind = Smooth(-0.03f, -0.08f, p.Z);
                if (sidePart)
                {
                    float s = Side(p.X);
                    float front = Smooth(0.03f, 0.06f, p.Z);
                    var over = s > 0 ? new Vector3(0.85f, -0.05f + 0.5f * front, -0.55f) : new Vector3(-0.35f, -0.5f + 0.35f * front, -0.85f);
                    return sides.Lerp(over.Lerp(new Vector3(s * 0.4f, -0.3f, -1), behind), top);
                }
                var upBack = new Vector3(0.32f + (p.X - h.Part) * 0.6f, 0.1f, -1);
                return sides.Lerp(upBack.Lerp(new Vector3(0.2f * MathF.Sign(p.X), -0.6f, -1), behind), top);
            }
            Grower Tuft(float stand, float cut, float turn) => new()
            {
                Comb = (p, _) => Flow(p).Rotated((p - centre).Normalized(), turn),
                Lift = (travel, lay, p) =>
                {
                    float inside = h.Line(p.X, p.Y, p.Z);
                    float near = Smooth(0.002f, 0.018f, inside);
                    float up = Smooth(0.14f, 0.19f, p.Y);
                    return (0.0005f + lay * (0.0009f + 0.0034f * up)) * near + stand * up * MathF.Min(travel, 0.03f) * Smooth(0.004f, 0.025f, inside) + 0.0003f;
                },
                FallBy = (_, _) => 0,
                Stop = (p, travel) => travel > 0.012f && h.Line(p.X, p.Y, p.Z) < -0.002f + cut * 0.7f,
                Hug = 1,
                Cling = true,
            };
            foreach (var (p, n) in Roots(1300))
            {
                float top = Smooth(0.15f, 0.2f, p.Y);
                float nape = Smooth(0.11f, 0.07f, p.Y) * Smooth(0.0f, -0.04f, p.Z);
                float low = MathF.Max(Smooth(0.16f, 0.11f, p.Y), nape);
                if (sidePart && MathF.Abs(p.X - h.Part) < 0.0022f && p.Z > -0.05f) continue;
                float layer = Math.Clamp(0.1f + 0.6f * R() + 0.3f * top, 0, 1);
                float length = (0.022f + top * (sidePart ? 0.072f : 0.05f) * (0.7f + 0.6f * R())) * (1 - 0.45f * low) * (0.85f + 0.3f * R());
                float inside = h.Line(p.X, p.Y, p.Z);
                float width = (0.0024f + R() * 0.0016f) * (0.9f + top * 0.35f) * (1 - 0.25f * low);
                float taper = 0.35f + R() * 0.25f, sparse = 0.3f + 0.45f * R() + 0.2f * low;
                float turn = (R() + R() - 1) * (sidePart ? 0.25f : 0.5f) * (0.35f + 0.65f * top);
                Job(p, n, Tuft(0.009f * (0.5f + R()), R() * 0.004f, turn), length, layer, l => { l.Width = width; l.Flat = 0.24f; l.Taper = taper; l.Root = 0.7f; l.Relief = 0.3f; l.Point = 0.7f; l.Wave = 0.0012f * l.Seed; l.Sparse = sparse; return l; });
            }
            foreach (var (p, n) in Front(210, 3.0f, 0.011f))
            {
                float top = Smooth(0.15f, 0.17f, p.Y);
                float width = 0.0032f + R() * 0.0024f, length = (0.013f + 0.022f * top) * (0.7f + 0.6f * R()), turn = (R() + R() - 1) * 0.6f;
                Job(p, n, Tuft(0.006f, 0, turn), length, 0.3f + 0.5f * R(), l => { l.Width = width; l.Flat = 0.2f; l.Taper = 0.4f; l.Root = 0.8f; l.Relief = 0.25f; l.Point = 0.8f; l.Sparse = 0.75f; return l; });
            }
        }

        if (PlayLook.On && (Hangs(style) || style is "pony" or "tie" or "curls"))
        {
            // A narrow fan in front of each ear, lying on the wearer rather
            // than pulled back with the pony or out with the crown.
            bool loose = Hangs(style);
            var temple = new Grower
            {
                Comb = (p, _) => new Vector3(MathF.Sign(p.X) * 0.14f, -1, loose ? 0.18f : -0.04f),
                Lift = (travel, lay, _) => 0.001f + lay * 0.003f,
                FallBy = (_, t) => Smooth(0.02f, 0.07f, t),
                Window = _ => h.FaceHalf - 0.005f,
                Cling = !loose,
            };
            foreach (var (p, n) in Front(64, 1.23f, 0.012f))
            {
                if (MathF.Abs(MathF.Atan2(p.X, p.Z - h.Cz)) < (loose ? 1.0f : 0.88f)) continue;
                float length = loose ? 0.035f + 0.045f * R() * R() : 0.023f + 0.023f * R();
                Job(p, n, temple, length, R(), l =>
                {
                    l.Width = loose ? 0.0032f : 0.0026f;
                    l.Sparse = loose ? 0.62f : 0.64f;
                    l.Wave = 0.001f + l.Seed * 0.0015f;
                    l.Taper = 0.38f;
                    return l;
                });
            }
        }
        var grown = new Lock?[jobs.Count];
        Parallel.For(0, jobs.Count, i => grown[i] = jobs[i]());
        foreach (var l in grown) if (l is not null) locks.Add(l);
        if (System.Environment.GetEnvironmentVariable("HEARTH_HAIR_DEBUG") == "1")
        {
            int pts = 0; float under = 0;
            foreach (var l in locks) { pts += l.Points.Count; foreach (var p in l.Points) under += h.Under(p.X, p.Y, p.Z) < 0 ? 1 : 0; }
            GD.Print($"locks {style}: {jobs.Count} grown, {locks.Count} kept, {pts} points, {under / Math.Max(1, pts):P0} under the volume");
        }
        return locks;
    }

    /// <summary>The locks as one mesh, in head space: positions, normals, uvs (across, along), a 0..1 per vertex along its lock, the lock.</summary>
    public sealed class Swept
    {
        public readonly List<Vector3> Positions = new(), Normals = new(), Tangents = new();
        public readonly List<Vector2> Uvs = new();
        /// <summary>Along the lock 0..1, its shade, and how far across it from its middle, -1..1.</summary>
        public readonly List<float> Along = new(), Shade = new(), Across = new();
        public readonly List<int> LockOf = new(), Indices = new();
        /// <summary>
        /// The same locks for farther off (<see cref="HairFar.Errors"/>): fewer rings along, then only their sides; then a few hundred
        /// broad ones in place of them all, with points of their own, and fewer of those.
        /// </summary>
        public readonly List<int>[] Far = [new(), new(), new(), new()];
    }

    /// <summary>How far each cut of a lock may stray from its path (metres): the nearest, then the ones for farther off.</summary>
    const float Nearest = 0.0008f;
    static readonly float[] Stray = [0.0022f, 0.0045f, 0.013f, 0.022f];
    /// <summary>About how many broad locks stand in for a whole head of them.</summary>
    const int Broad = 170;

    static List<Vector3> Resample(List<Vector3> pts, int count)
    {
        var lengths = new float[pts.Count];
        for (int i = 1; i < pts.Count; i++) lengths[i] = lengths[i - 1] + (pts[i] - pts[i - 1]).Length();
        float total = lengths[^1];
        var outp = new List<Vector3>(count);
        int seg = 0;
        for (int i = 0; i < count; i++)
        {
            float want = total * i / (count - 1);
            while (seg < pts.Count - 2 && lengths[seg + 1] < want) seg++;
            float span = lengths[seg + 1] - lengths[seg];
            float t = span > 1e-9f ? (want - lengths[seg]) / span : 0;
            outp.Add(pts[seg].Lerp(pts[seg + 1], Math.Clamp(t, 0, 1)));
        }
        return outp;
    }

    /// <summary>Sweep every lock into a bowed ribbon or a coiled wire.</summary>
    public static Swept Mesh(Head h, List<Lock> locks)
    {
        var parts = new Swept[locks.Count];
        // (Curls stand out from the volume and make its outline: more of them stay.)
        int one = locks.Exists(l => l.Coil is not null) ? 2 : Math.Max(2, (locks.Count + Broad - 1) / Broad);
        if (PlayLook.On && h.Style == "curls") one = 3;
        if (h.Style == "locs") one = 3;
        Parallel.For(0, locks.Count, li => parts[li] = SweepOne(h, locks[li], li, one, h.Style is "crop" or "sidepart" ? 1.5f : 3));
        var all = new Swept();
        foreach (var s in parts)
        {
            int baseAt = all.Positions.Count;
            all.Positions.AddRange(s.Positions); all.Normals.AddRange(s.Normals); all.Tangents.AddRange(s.Tangents); all.Uvs.AddRange(s.Uvs);
            all.Along.AddRange(s.Along); all.Across.AddRange(s.Across); all.Shade.AddRange(s.Shade); all.LockOf.AddRange(s.LockOf);
            foreach (var i in s.Indices) all.Indices.Add(i + baseAt);
            for (int l = 0; l < all.Far.Length; l++) foreach (var i in s.Far[l]) all.Far[l].Add(i + baseAt);
        }
        return all;
    }

    /// <param name="most">How many times its own width a lock may be that stands in for others. (Short tufts over a volume that shows between them stay small: wide, they are flakes.)</param>
    static Swept SweepOne(Head h, Lock lk, int index, int one, float most)
    {
        var s = new Swept();
        var pts = lk.Points;
        float length = 0;
        for (int i = 1; i < pts.Count; i++) length += (pts[i] - pts[i - 1]).Length();
        if (length < 0.004f) return s;
        int count = Math.Max(6, Math.Min(160, (int)MathF.Round(length / (lk.Coil is null ? length > 0.18f ? 0.0065f : 0.005f : 0.0012f))));
        var at = Resample(pts, count);
        // Rounded, so a lock bends in smooth curves.
        for (int pass = 0; pass < 4; pass++)
        {
            var was = at.ToArray();
            for (int i = 2; i < count - 1; i++) at[i] = was[i] * 0.5f + (was[i - 1] + was[i + 1]) * 0.25f;
        }
        // The lock's own up (out of the hair) along it, smoothed.
        var ups = new Vector3[count];
        for (int i = 0; i < count; i++)
        {
            float f = i / (float)(count - 1) * (pts.Count - 1);
            int k = Math.Min(pts.Count - 2, (int)f);
            ups[i] = Norm(lk.Normals[k].Lerp(lk.Normals[k + 1], f - k));
        }
        for (int pass = 0; pass < 12; pass++)
        {
            var was = (Vector3[])ups.Clone();
            for (int i = 0; i < count; i++) ups[i] = Norm(was[i] * 2 + was[Math.Max(0, i - 1)] + was[Math.Min(count - 1, i + 1)]);
        }
        // A wave down its length, across the lock's face.
        if (lk.Wave > 0)
            for (int i = 1; i < count; i++)
            {
                float v = i / (float)(count - 1);
                var t = Norm(at[Math.Min(count - 1, i + 1)] - at[Math.Max(0, i - 1)]);
                var side = t.Cross(Flatten(ups[i], t).Normalized());
                at[i] += side * (lk.Wave * Smooth(0.15f, 0.45f, v) * MathF.Sin(v * length / lk.WaveLength * MathF.Tau + lk.Phase));
            }
        if (lk.Rope) { Tube(s, at.ToArray(), ups, lk, index); return s; }
        bool broad = index % one == 0;
        float grown = MathF.Min(most, 0.4f + 0.7f * one);
        if (lk.Coil is { } coil)
        {
            // A curl is a flat ribbon of hairs wound round the path, its face out. (A few steps a turn: it is shaded round.)
            const int Turn = 8;
            int steps = Math.Max(12, (int)MathF.Round(coil.Turns * Turn));
            var path = Resample(at, steps);
            var wire = new Vector3[steps]; var outs = new Vector3[steps]; var rank = new float[steps];
            for (int i = 0; i < steps; i++)
            {
                float v = i / (float)(steps - 1);
                var t = Norm(path[Math.Min(steps - 1, i + 1)] - path[Math.Max(0, i - 1)]);
                var up = Norm(Flatten(ups[Math.Min(count - 1, (int)(v * (count - 1)))], t));
                var side = t.Cross(up);
                float a = v * coil.Turns * MathF.Tau + lk.Seed * 6;
                float r = coil.Radius * (0.6f + 0.4f * Smooth(0, 0.2f, v));
                var dir = side * MathF.Cos(a) + up * MathF.Sin(a);
                wire[i] = path[i] + dir * r;
                outs[i] = dir;
                // (Farther off: four steps a turn, then about one, then a broad ribbon down the path.)
                rank[i] = i == 0 || i == steps - 1 ? 1 : i % 5 == 0 ? Stray[1] * 1.1f : i % 2 == 0 ? Stray[0] * 1.1f : Nearest * 1.1f;
            }
            Ribbon(s, h, wire, outs, rank, v => coil.Wire * (0.55f + 0.45f * Smooth(0, 0.1f, v)) * MathF.Sqrt(MathF.Max(0.02f, 1 - Smooth(0.8f, 1, v) * 0.96f)), 2, lk, index, Own(s));
            if (broad)
            {
                float Curl(float v) => (coil.Radius + coil.Wire * 0.5f) * (0.6f + 0.4f * Smooth(0, 0.2f, v)) * 1.7f;
                Ribbon(s, h, at.ToArray(), ups, Ranks(Curl), Curl, 2, lk, index, Wide(s));
            }
            return s;
        }
        float WidthAt(float v)
        {
            float rootGrow = lk.Root + (1 - lk.Root) * Smooth(0, 0.2f, v);
            float tipT = (v - lk.Taper) / MathF.Max(1e-3f, 1 - lk.Taper);
            float tip = tipT <= 0 ? 1 : MathF.Pow(MathF.Max(0, 1 - tipT), lk.Point) * (1 - 0.25f * tipT * (1 - tipT));
            float swell = 1 + lk.Swell * Smooth(0.3f, 0.85f, v);
            return MathF.Max(lk.Width * rootGrow * tip * swell, 0.00015f);
        }
        Ribbon(s, h, at.ToArray(), ups, Ranks(WidthAt), WidthAt, lk.Width < 0.0055f ? 2 : 3, lk, index, Own(s));
        if (broad)
        {
            // (No broader at its root: along the hairline it would come down over the forehead.)
            float Broader(float v) => WidthAt(v) * (1 + (grown - 1) * Smooth(0, 0.25f, v));
            Ribbon(s, h, at.ToArray(), ups, Ranks(Broader), Broader, 2, lk, index, Wide(s));
        }
        return s;

        // Rings only where it bends, turns or narrows: what each one is worth is how far the lock would stray without it.
        float[] Ranks(Func<float, float> width)
        {
            var left = new Vector3[count]; var right = new Vector3[count]; var rank = new float[count];
            for (int i = 0; i < count; i++)
            {
                var t = Norm(at[Math.Min(count - 1, i + 1)] - at[Math.Max(0, i - 1)]);
                var side = t.Cross(Norm(Flatten(ups[i], t))) * width(i / (float)(count - 1));
                left[i] = at[i] - side; right[i] = at[i] + side;
            }
            rank[0] = rank[^1] = 1;
            void Split(int a, int b, float most)
            {
                if (b - a < 2) return;
                float far = 0; int where = a + 1;
                for (int i = a + 1; i < b; i++)
                {
                    float d = MathF.Max(Off(at[i], at[a], at[b]), MathF.Max(Off(left[i], left[a], left[b]), Off(right[i], right[a], right[b])));
                    if (d > far) { far = d; where = i; }
                }
                rank[where] = MathF.Min(most, far);
                if (far < Nearest) return;
                Split(a, where, rank[where]); Split(where, b, rank[where]);
            }
            Split(0, count - 1, 1);
            return rank;
        }
        // At play distance most wisps are narrower than a pixel. Keep the ones
        // that carry through to broad locks, and the full outline of tied hair.
        (List<int>, float, bool)[] Own(Swept to) =>
            PlayLook.On && !broad && index % 2 != 0 && h.Style is not ("pony" or "tie")
                ? [(to.Indices, 0, false), (to.Far[0], Stray[0], false)]
                : [(to.Indices, 0, false), (to.Far[0], Stray[0], false), (to.Far[1], Stray[1], true)];
        // (Across the street every other one of them will do.)
        (List<int>, float, bool)[] Wide(Swept to) => index % (one * 2) == 0 ? [(to.Far[2], Stray[2], true), (to.Far[3], Stray[3], true)] : [(to.Far[2], Stray[2], true)];
    }

    /// <summary>How far a point is off the straight from one to another.</summary>
    static float Off(Vector3 p, Vector3 a, Vector3 b)
    {
        var ab = b - a; float l = ab.LengthSquared();
        float t = l < 1e-12f ? 0 : Math.Clamp((p - a).Dot(ab) / l, 0, 1);
        return (a + ab * t - p).Length();
    }

    /// <summary>
    /// A lock as a bowed ribbon, two or three points across: its hairs, and the gaps between them at its edges and its end, are
    /// drawn on it (<see cref="Surfaces.HairShader"/>). A ring is made where its rank says the nearest of its cuts needs it.
    /// </summary>
    /// <summary>A rope: a round tube, its radius uneven and its surface wound, with one of fewer sides and rings for each distance.</summary>
    static void Tube(Swept s, Vector3[] centre, Vector3[] ups, Lock lk, int index)
    {
        int n = centre.Length; var run = new float[n]; for (int i = 1; i < n; i++) run[i] = run[i - 1] + (centre[i] - centre[i - 1]).Length();
        void Cut(List<int> to, int sides, int step)
        {
            int baseAt = s.Positions.Count, rings = 0;
            for (int i = 0; ; i = Math.Min(n - 1, i + step))
            {
                float v = run[i] / run[^1], left = run[^1] - run[i];
                var t = Norm(centre[Math.Min(n - 1, i + 1)] - centre[Math.Max(0, i - 1)]); var up = Norm(Flatten(ups[i], t)); var side = t.Cross(up);
                // (Blunt at the end, and a little thicker toward it, as they are.)
                float r = lk.Width * (0.92f + 0.26f * Smooth(0.35f, 0.8f, v) + 0.05f * MathF.Sin(run[i] * 190 + lk.Seed * 9)) * MathF.Sqrt(Math.Clamp(left / (lk.Width * 1.3f), 0.02f, 1));
                for (int k = 0; k <= sides; k++)
                {
                    float a = k * MathF.Tau / sides, wind = MathF.Sin(a * 2 + run[i] * 210 + lk.Seed * 7);
                    var n_ = side * MathF.Cos(a) + up * MathF.Sin(a);
                    s.Positions.Add(centre[i] + n_ * (r * (sides > 6 ? 1 + 0.07f * wind : 1))); s.Normals.Add(Norm(n_ + t * (sides > 6 ? 0.28f * MathF.Cos(a * 2 + run[i] * 210 + lk.Seed * 7) : 0)));
                    s.Tangents.Add(Norm(t + n_.Cross(t) * 0.9f)); s.Uvs.Add(new Vector2(lk.Seed * 3 + a * 0.05f, 0.5f + 1.7f * v)); s.Along.Add(0.3f + 0.25f * v); s.Across.Add(0);
                    s.Shade.Add((0.74f + 0.24f * lk.Layer) * (0.92f + 0.16f * lk.Seed) * (1 + 0.16f * wind) * (0.82f + 0.18f * MathF.Max(0, MathF.Sin(a)))); s.LockOf.Add(index);
                }
                if (++rings > 1)
                    for (int k = 0; k < sides; k++)
                    {
                        int c = baseAt + (rings - 2) * (sides + 1) + k, d = c + sides + 1;
                        to.Add(c); to.Add(d); to.Add(c + 1); to.Add(c + 1); to.Add(d); to.Add(d + 1);
                    }
                if (i == n - 1) break;
            }
        }
        Cut(s.Indices, 7, 2); Cut(s.Far[0], 5, 3); Cut(s.Far[1], 4, 4); Cut(s.Far[2], 3, 7); Cut(s.Far[3], 3, 12);
    }

    static void Ribbon(Swept s, Head h, Vector3[] centre, Vector3[] ups, float[] rank, Func<float, float> widthAt, int wide, Lock lk, int index, (List<int> To, float Least, bool Sides)[] cuts)
    {
        const float Bow = 0.055f;
        // The hairs come out of the head over its first few millimetres, whatever its length: the pattern runs fast there.
        const float Out = 0.004f, Shown = 0.054f;
        int n = centre.Length;
        var rings = new List<(int At, float Rank)>();
        float length = 0;
        var run = new float[n];
        for (int i = 1; i < n; i++) run[i] = length += (centre[i] - centre[i - 1]).Length();
        int first = 1;
        while (first < n - 2 && run[first] < Out) first++;
        float least = cuts[0].Least > 0 ? cuts[0].Least : lk.Wave > 0.004f ? Nearest * 1.6f : Nearest;
        for (int i = 0; i < n; i++) if (rank[i] > least || i == first && cuts[0].Least == 0) rings.Add((i, rank[i]));
        int baseAt = s.Positions.Count;
        foreach (var (i, _) in rings)
        {
            float v = run[i] / length;
            var t = Norm(centre[Math.Min(n - 1, i + 1)] - centre[Math.Max(0, i - 1)]);
            var up = Norm(Flatten(ups[i], t));
            var side = t.Cross(up);
            float w = widthAt(v), hgt = w * lk.Flat;
            float rel = lk.Relief * (0.25f + 0.75f * Smooth(0.04f, 0.4f, v));
            float along = i <= first ? Shown * run[i] / run[first] : Shown + (1 - Shown - 0.3f * lk.Blunt) * (run[i] - run[first]) / MathF.Max(1e-4f, length - run[first]);
            for (int k = 0; k < wide; k++)
            {
                float c = k / (wide - 1f) * 2 - 1, x = c * w;
                var p = centre[i] + side * x + up * (hgt * (wide == 2 ? 0.4f : 1 - c * c) - 0.5f * x * x / (2 * Bow));
                var own = Norm(up + side * (2 * lk.Flat * c));
                var bent = Norm(up + side * (x / Bow));
                var whole = lk.Coil is not null ? Norm(up + ups[0] * 0.1f + Mass(h, p) * (PlayLook.On ? 0.82f : 0.35f)) : lk.Mass > 0 ? Norm(bent.Lerp(Mass(h, p), lk.Mass)) : bent;
                var nrm = Norm(whole + (own + side * c * 0.5f) * rel);
                s.Positions.Add(p);
                s.Normals.Add(nrm);
                // The highlight runs along the tangent. Below the chin, where locks fan over the shoulders
                // at many angles, it follows the hair's fall as a whole as much as the lock's own way, so
                // crossing locks do not light up in separate blocks.
                float fan = lk.Coil is null ? lk.Mass * 0.92f * Smooth(h.ChinY + 0.02f, h.ChinY - 0.05f, p.Y) : 0;
                // (On the sides of a short cut too: tufts brushed back over the ear shone under a high sun, and the volume between them, combed down, did not.)
                if (h.Style is "crop" or "sidepart") fan = 0.85f * Smooth(0.17f, 0.13f, p.Y);
                var flow = Vector3.Down.Dot(t) > 0 ? Vector3.Down : Vector3.Up;
                s.Tangents.Add(Norm(Flatten(fan > 0 ? Norm(t.Lerp(flow, fan)) : t, nrm)));
                s.Uvs.Add(new Vector2(lk.Seed * 3 + c * lk.Width * 40, along * 4));
                s.Along.Add(v);
                s.Across.Add(c);
                // Darker deep in the hair, lighter on the outer layers.
                s.Shade.Add((0.80f + 0.26f * MathF.Min(1, lk.Layer)) * (0.94f + 0.12f * lk.Seed));
                s.LockOf.Add(index);
            }
        }
        // (Clockwise seen from outside.)
        void Strip(List<int> to, float stray, bool sides)
        {
            int last = 0;
            for (int r = 1; r < rings.Count; r++)
            {
                if (rings[r].Rank <= stray && r != rings.Count - 1) continue;
                for (int k = 0; k + 1 < wide; k += sides ? wide - 1 : 1)
                {
                    int a = baseAt + last * wide + k, b = a + (sides ? wide - 1 : 1), c = a + (r - last) * wide, d = b + (r - last) * wide;
                    to.Add(a); to.Add(c); to.Add(b);
                    to.Add(b); to.Add(c); to.Add(d);
                }
                last = r;
            }
        }
        foreach (var (to, stray, sides) in cuts) Strip(to, stray, sides);
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Hearth.People;

namespace Hearth.MotionTool;

/// <summary>What one motion did to one figure, over its measured frames.</summary>
public sealed class Reading
{
    /// <summary>Skin (or the layer under) standing outside the garment that covers it: mean and worst area (cm²), worst depth (mm).</summary>
    public double PokeMean, PokeMost, PokeDeep;
    /// <summary>The same for a lower garment through an upper one.</summary>
    public double LayerMean, LayerMost, LayerDeep;
    /// <summary>Cloth edges longer or shorter than cut: the 99th percentile over the worst frame, and the 1st.</summary>
    public double Stretch, Squash;
    /// <summary>How much the cloth shakes against its own body: the RMS second difference (mm a frame² at 60 fps) over the hips.</summary>
    public double Jitter;
    /// <summary>Arms and hands inside the trunk or the legs: worst area (cm²) and depth (mm).</summary>
    public double ArmMost, ArmDeep;
    /// <summary>Hair inside the body or the clothes: the worst share of its points (%), worst depth (mm).</summary>
    public double HairMost, HairDeep;
    /// <summary>Biggest single-frame kink in the path of any bone, over the hips (mm a frame²), and where in the motion.</summary>
    public double Pop, PopAt;
    public string DeepAt = "", LayerAt = "", ArmWhere = "";
}

/// <summary>
/// Measures bodies and clothes in motion on the CPU-skinned meshes. A point of skin that a garment
/// covers at rest must stay under it: looked at along its own normal, the garment is found on the way
/// out; found behind it instead, the skin has come through, by that distance.
/// </summary>
public sealed class Meter
{
    readonly Mannequin _m;
    readonly List<(Skinned Under, Skinned Over, int[] Points, bool Skin)> _covers = new();
    readonly Skinned _body;
    readonly int[] _arm, _trunk;
    readonly Skinned? _bottom;

    public Meter(Mannequin m)
    {
        _m = m;
        m.SkinRest();
        _body = m.Meshes[0];
        var worn = m.Meshes.Where(s => !s.IsBody && !s.IsHair && s.Rest.Length > 800 && !s.Name.Contains("shoe") && Garments.Contains(s.Name)).ToList();
        foreach (var over in worn)
        {
            var grid = new TriangleGrid(over);
            foreach (var under in m.Meshes)
            {
                // (The shirt under an open front is cut to the opening, where it is meant to be seen.)
                if (under == over || under.IsHair || (under.Name == "under" && over.Name == "cardigan") || (!under.IsBody && !(worn.Contains(under) && Order(under) < Order(over)))) continue;
                var hit = new bool[under.At.Length];
                float hips = m.Parts.Person.Plan.Marks.HipY * m.Scale;
                bool falls = over.Name is "skirt" or "mini" or "dress";
                Parallel.For(0, hit.Length, v =>
                {
                    if (under.Shown is { } shown && !shown[v]) return;
                    float reach = falls && under.At[v].Y < hips ? 0.2f : 0.03f;
                    hit[v] = grid.Ahead(under.At[v] - under.Normal[v] * 0.001f, under.Normal[v], reach) < reach;
                });
                var points = Enumerable.Range(0, hit.Length).Where(v => hit[v]).ToArray();
                if (points.Length > 20) _covers.Add((under, over, points, under.IsBody));
            }
        }
        bool Mostly(int v, Func<int, bool> own) { float w = 0; for (int k = 0; k < 4; k++) if (own(_body.Bones[v * 4 + k])) w += _body.Weights[v * 4 + k]; return w > 0.95f; }
        _arm = Enumerable.Range(0, _body.Rest.Length).Where(v => Mostly(v, b => b is Bone.ForeL or Bone.ForeR or Bone.HandL or Bone.HandR)).ToArray();
        _trunk = Enumerable.Range(0, _body.Rest.Length).Where(v => Mostly(v, b => b is Bone.Hips or Bone.Spine or Bone.Chest or Bone.LegL or Bone.LegR or Bone.ShinL or Bone.ShinR or Bone.Neck or Bone.Head)).ToArray();
        _bottom = null;
    }

    static readonly string[] Garments = ["tee", "tank", "sweater", "under", "croptop", "cardigan", "shirt", "hoodie", "dress", "jeans", "trousers", "leggings", "skirt", "mini", "shorts"];
    static int Order(Skinned s) => s.Name switch { "jeans" or "trousers" or "leggings" or "skirt" or "mini" or "shorts" => 0, "under" => 1, _ => 2 };

    static float[] Areas(Skinned s)
    {
        var a = new float[s.At.Length];
        for (int t = 0; t < s.Index.Length; t += 3)
        {
            int i = s.Index[t], j = s.Index[t + 1], k = s.Index[t + 2];
            float area = (s.At[j] - s.At[i]).Cross(s.At[k] - s.At[i]).Length() / 6;
            a[i] += area; a[j] += area; a[k] += area;
        }
        return a;
    }

    /// <summary>Play the script and measure from <paramref name="settle"/> seconds on, every <paramref name="every"/>th frame at 60 fps.</summary>
    public Reading Measure(MotionScript script, int every = 4)
    {
        var r = new Reading();
        const float dt = 1 / 60f;
        int frames = (int)(script.Seconds * 60), n = 0;
        var cloth = _m.Meshes.Where(s => Garments.Contains(s.Name)).ToList();
        var edges = cloth.Select(Edges).ToList();
        Vector3[]?[] was = new Vector3[cloth.Count][], before = new Vector3[cloth.Count][];
        Vector3[]? bodyWas = null, bodyBefore = null;
        double jitter = 0; long jn = 0;
        for (int f = 0; f < frames; f++)
        {
            float t = f * dt;
            _m.Step(script, t, dt);
            var bones = _m.Puppet.Posing.Frames();
            var hips = (_m.Puppet.Skeleton * bones[Bone.Hips]).Orthonormalized().AffineInverse();
            // (Pops: every bone's origin and a point 20 cm along it, over the hips, and the hips themselves in the world.)
            var joints = new Vector3[Bone.Count * 2];
            for (int b = 0; b < Bone.Count; b++)
            {
                var w = _m.Puppet.Skeleton * bones[b];
                joints[b * 2] = b == Bone.Hips ? w.Origin : hips * w.Origin;
                joints[b * 2 + 1] = hips * (w * new Vector3(0, 0.2f, 0));
            }
            if (bodyWas is { } bw && bodyBefore is { } bb)
                for (int v = 0; v < joints.Length; v++)
                {
                    double pop = (joints[v] - 2 * bw[v] + bb[v]).Length() * 1000;
                    if (pop > r.Pop && t > 0.25f) { r.Pop = pop; r.PopAt = t; }
                }
            bodyBefore = bodyWas; bodyWas = joints;
            int phase = f % every;
            if (t < 0.25f || (phase != 0 && phase < every - 2)) { if (phase == 0) { Array.Clear(was); Array.Clear(before); } continue; }
            if (phase == every - 2) { Array.Clear(was); Array.Clear(before); }
            _m.Skin();
            for (int c = 0; c < cloth.Count; c++)
            {
                var now = Local(cloth[c].At, hips);
                if (was[c] is { } w && before[c] is { } b)
                    for (int v = 0; v < now.Length; v += 7) { jitter += (now[v] - 2 * w[v] + b[v]).LengthSquared(); jn++; }
                before[c] = was[c]; was[c] = now;
            }
            if (phase != 0) continue;
            n++;
            double poke = 0, layer = 0;
            foreach (var over in _covers.Select(c => c.Over).Distinct())
            {
                var grid = new TriangleGrid(over);
                foreach (var (under, _, points, skin) in _covers.Where(c => c.Over == over))
                {
                    var area = Areas(under);
                    var deep = new float[points.Length];
                    float outward = over.Name is "skirt" or "mini" or "dress" ? 0.3f : 0.07f;
                    var seat = _m.Puppet.Around(Vector3.Zero).Seat;
                    Parallel.For(0, points.Length, i =>
                    {
                        int v = points[i];
                        // (What is pressed down into the seat nobody sees.)
                        if (seat.On && under.At[v].Y < seat.Top && under.At[v].Dot(new Vector3(seat.Forward.X, 0, seat.Forward.Z)) < seat.Edge) return;
                        if (grid.Ahead(under.At[v] - under.Normal[v] * 0.0005f, under.Normal[v], outward) < outward) return;
                        float back = grid.Behind(under.At[v], under.Normal[v], 0.1f);
                        if (back < 0.1f) deep[i] = back;
                    });
                    double sum = 0; float most = 0; int at = 0;
                    for (int i = 0; i < deep.Length; i++) if (deep[i] > 0.0005f) { sum += area[points[i]] * 1e4; if (deep[i] > most) { most = deep[i]; at = points[i]; } }
                    if (skin) { poke += sum; if (most * 1000 > r.PokeDeep) { r.PokeDeep = most * 1000; r.DeepAt = $"{Where(under, at)} t={t:0.00}"; } }
                    else { layer += sum; if (most * 1000 > r.LayerDeep) { r.LayerDeep = most * 1000; r.LayerAt = $"{under.Name}/{over.Name} {Where(under, at)} t={t:0.00}"; } }
                }
            }
            r.PokeMean += poke; r.PokeMost = Math.Max(r.PokeMost, poke);
            r.LayerMean += layer; r.LayerMost = Math.Max(r.LayerMost, layer);
            for (int c = 0; c < cloth.Count; c++)
            {
                var ratios = new List<float>();
                foreach (var (a, b, rest) in edges[c]) ratios.Add((cloth[c].At[a] - cloth[c].At[b]).Length() / (rest * _m.Scale));
                if (ratios.Count == 0) continue;
                ratios.Sort();
                r.Stretch = Math.Max(r.Stretch, ratios[(int)(ratios.Count * 0.99f)]);
                r.Squash = r.Squash == 0 ? ratios[(int)(ratios.Count * 0.01f)] : Math.Min(r.Squash, ratios[(int)(ratios.Count * 0.01f)]);
            }
            // Hands and forearms in the trunk and the legs; hair in the body and the clothes.
            var trunk = new PointGrid(_body, _trunk);
            {
                var area = Areas(_body);
                double sum = 0;
                foreach (var v in _arm)
                {
                    float d = trunk.Depth(_body.At[v]);
                    if (d < 0.004f) continue;
                    sum += area[v] * 1e4; if (d * 1000 > r.ArmDeep) { r.ArmDeep = d * 1000; r.ArmWhere = $"{Bone.Names[_body.Bones[v * 4]]} at {_body.Rest[v]} t={t:0.00}"; }
                }
                r.ArmMost = Math.Max(r.ArmMost, sum);
            }
            foreach (var hair in _m.Meshes.Where(s => s.IsHair))
            {
                var all = cloth.Select(c => new PointGrid(c, null)).Append(new PointGrid(_body, null)).ToList();
                int inside = 0, count = 0; float most = 0;
                var sync = new object();
                Parallel.For(0, hair.At.Length / 9, i =>
                {
                    float d = 0;
                    foreach (var g in all) d = MathF.Max(d, g.Depth(hair.At[i * 9]));
                    float rest = _hairRest is { } hr && hr.TryGetValue(hair, out var own) ? own[i] : 0;
                    lock (sync) { count++; if (d > rest + 0.004f) { inside++; most = MathF.Max(most, d); } }
                });
                r.HairMost = Math.Max(r.HairMost, 100.0 * inside / count); r.HairDeep = Math.Max(r.HairDeep, most * 1000);
            }
        }
        r.PokeMean /= Math.Max(1, n); r.LayerMean /= Math.Max(1, n);
        r.Jitter = Math.Sqrt(jitter / Math.Max(1, jn)) * 1000;
        return r;
    }

    Dictionary<Skinned, float[]>? _hairRest;

    /// <summary>How deep each hair point lies in the body and the clothes as they are cut (hair is laid on them), so only what motion adds counts.</summary>
    public Meter WithHair()
    {
        _m.SkinRest();
        _hairRest = new();
        var all = _m.Meshes.Where(s => Garments.Contains(s.Name)).Select(c => new PointGrid(c, null)).Append(new PointGrid(_body, null)).ToList();
        foreach (var hair in _m.Meshes.Where(s => s.IsHair))
        {
            var d = new float[hair.At.Length / 9 + 1];
            Parallel.For(0, hair.At.Length / 9, i => { foreach (var g in all) d[i] = MathF.Max(d[i], g.Depth(hair.At[i * 9])); });
            _hairRest[hair] = d;
        }
        return this;
    }

    static string Where(Skinned s, int v)
    {
        int best = 0; for (int k = 1; k < 4; k++) if (s.Weights[v * 4 + k] > s.Weights[v * 4 + best]) best = k;
        int b = s.Bones[v * 4 + best];
        return $"{(b < Bone.Count ? Bone.Names[b] : "cloth")}({s.Rest[v].X:0.00},{s.Rest[v].Y:0.00},{s.Rest[v].Z:0.00})";
    }

    static Vector3[] Local(Vector3[] at, Transform3D inv)
    {
        var o = new Vector3[at.Length];
        for (int v = 0; v < o.Length; v++) o[v] = inv * at[v];
        return o;
    }

    static List<(int, int, float)> Edges(Skinned s)
    {
        var seen = new HashSet<long>(); var list = new List<(int, int, float)>();
        for (int t = 0; t < s.Index.Length; t++)
        {
            int a = s.Index[t], b = s.Index[t % 3 == 2 ? t - 2 : t + 1];
            if (a > b) (a, b) = (b, a);
            if (!seen.Add((long)a << 32 | (uint)b)) continue;
            float l = (s.Rest[a] - s.Rest[b]).Length();
            if (l > 0.003f) list.Add((a, b, l));
        }
        return list;
    }
}

/// <summary>
/// Holes in a skirt or a dress as an eye sees them: the figure is drawn from eight sides, and a patch of leg
/// counts where the outer face of the cloth is seen close by on both sides of it (above and below, or left and
/// right). Slits between two points of the cloth, and a calf cutting through the hem, are small for the meter
/// of covered skin; to an eye they are what is wrong.
/// </summary>
public sealed class Holes
{
    const float Near = 0.035f, Away = 4;
    readonly Mannequin _m;
    readonly Raster _r = new(150, 150);
    public double Mean, Most, Frames;
    /// <summary>Count only skin that cloth closes in all round: a patch come through it. Without it, a knee under the front hem counts too where the sides hang lower.</summary>
    public bool Closed;
    public string At = "";
    /// <summary>The worst views: when, from where, how much.</summary>
    public readonly List<(float T, float Yaw, double Area, string Where)> Seen = new();
    public Holes(Mannequin m) => _m = m;

    public Holes Look(MotionScript script, int every = 3)
    {
        var cloth = _m.Meshes.Where(s => s.Name is "skirt" or "mini" or "dress").ToList();
        if (cloth.Count == 0) return this;
        var m = _m.Parts.Person.Plan.Marks;
        int n = 0, shown = 0;
        for (int f = 0; f < script.Seconds * 60; f++)
        {
            float t = f / 60f;
            _m.Step(script, t, 1 / 60f);
            if (t < 0.25f || f % every != 0) continue;
            _m.Skin();
            var hips = _m.Puppet.Skeleton * _m.Puppet.Posing.Frames()[Bone.Hips].Origin;
            double worst = 0;
            for (int view = 0; view < 8; view++)
            {
                float yaw = view * MathF.PI / 4 + 0.3f;
                var focus = hips - new Vector3(0, 0.27f * _m.Scale, 0);
                _r.Look(focus + new Vector3(MathF.Sin(yaw) * Away, 0.5f, MathF.Cos(yaw) * Away), focus, 13);
                foreach (var s in _m.Meshes)
                {
                    // (Arms are the body's too; hair and tops hide nothing here.)
                    if (!s.IsBody && !cloth.Contains(s)) continue;
                    int id = s.IsBody ? 0 : cloth.Contains(s) ? 1 : 2;
                    _r.Draw(s.At, s.Normal, s.Index, v => s.Colour[v], s.TwoSided, v => id > 0 ? id : 10 + (Closed && Lead(s, v) is Bone.Count or Bone.Count + 1 ? Bone.ForeL : Major(s, v)));
                }
                int w = _r.Wide, h = _r.High, reach = (int)(Near * _r.PerMetre(Away)), count = 0;
                var on = new Dictionary<int, int>();
                if (Closed) _patch = new int[w * h];
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        int b = _r.Seen[y * w + x] - 10;
                        if (b is not (Bone.Hips or Bone.LegL or Bone.LegR or Bone.ShinL or Bone.ShinR)) continue;
                        bool Cloth(int dx, int dy)
                        {
                            for (int k = 1; k <= reach; k++)
                            {
                                int px = x + dx * k, py = y + dy * k;
                                if (px < 0 || py < 0 || px >= w || py >= h) return false;
                                int q = _r.Seen[py * w + px];
                                if (q == 1) return true;
                                if (q < 10) return false;
                            }
                            return false;
                        }
                        if (Closed) { if (Within(x, y)) { count++; on[b] = on.GetValueOrDefault(b) + 1; } continue; }
                        if (!((Cloth(0, 1) && Cloth(0, -1)) || (Cloth(1, 0) && Cloth(-1, 0)))) continue;
                        count++; on[b] = on.GetValueOrDefault(b) + 1;
                    }
                double area = count / Math.Pow(_r.PerMetre(Away), 2) * 1e4;
                if (area > 0.1) Seen.Add((t, yaw, area, Bone.Names[on.MaxBy(k => k.Value).Key]));
                worst = Math.Max(worst, area);
            }
            n++; Mean += worst; if (worst > 0.1) shown++;
            if (worst > Most) { Most = worst; At = $"t={t:0.00}"; }
        }
        Mean /= Math.Max(1, n); Frames = 100.0 * shown / Math.Max(1, n);
        return this;
    }

    int[] _patch = [];
    readonly Stack<int> _next = new();
    /// <summary>Whether the patch of skin this point is in has nothing but cloth round it. (Each patch is filled once: 1 closed, 2 open.)</summary>
    bool Within(int x, int y)
    {
        int w = _r.Wide, h = _r.High, from = y * w + x;
        if (_patch[from] != 0) return _patch[from] == 1;
        var all = new List<int> { from }; bool closed = true;
        _patch[from] = 3; _next.Push(from);
        while (_next.TryPop(out int p))
        {
            int px = p % w, py = p / w;
            if (px == 0 || py == 0 || px == w - 1 || py == h - 1) { closed = false; continue; }
            foreach (int q in (ReadOnlySpan<int>)[p - 1, p + 1, p - w, p + w])
            {
                int seen = _r.Seen[q];
                if (seen == 1 || _patch[q] != 0) continue;
                if (seen < 10) { closed = false; continue; }
                _patch[q] = 3; _next.Push(q); all.Add(q);
            }
        }
        foreach (int p in all) _patch[p] = closed ? 1 : 2;
        return closed;
    }

    /// <summary>The bone that moves a point most. (The elbows' and knees' half joints come after the body's own bones, the elbows first.)</summary>
    static int Lead(Skinned s, int v)
    {
        int best = 0; for (int k = 1; k < 4; k++) if (s.Weights[v * 4 + k] > s.Weights[v * 4 + best]) best = k;
        return s.Bones[v * 4 + best];
    }

    static int Major(Skinned s, int v)
    {
        int best = 0; for (int k = 1; k < 4; k++) if (s.Weights[v * 4 + k] > s.Weights[v * 4 + best]) best = k;
        int b = s.Bones[v * 4 + best];
        return b < Bone.Count ? b : Bone.Hips;
    }
}

/// <summary>
/// How much thigh a seated skirt or dress leaves bare to people in front of it: of the skin it covers standing, what is
/// seen (cm², the mean of ten views: five round the front, from a standing and from a seated eye's height).
/// </summary>
public static class Bared
{
    public static double Of(Mannequin m, MotionScript script, float at, Action<int, Raster>? shown = null)
    {
        for (int f = 0; f <= at * 60; f++) m.Step(script, f / 60f, 1 / 60f);
        return Now(m, shown);
    }

    /// <summary>The same of a body as it stands.</summary>
    public static double Now(Mannequin m, Action<int, Raster>? shown = null)
    {
        const float away = 2.6f;
        var cloth = m.Meshes.Where(s => s.Name is "skirt" or "mini" or "dress").ToList();
        if (cloth.Count == 0) return 0;
        m.Skin();
        float hem = cloth.Min(c => c.Index.Min(v => c.Rest[v].Y));
        var r = new Raster(220, 220);
        var focus = m.Puppet.Skeleton * m.Puppet.Posing.Frames()[Bone.Hips].Origin + new Vector3(0, -0.05f, 0.15f);
        double sum = 0;
        for (int view = 0; view < 10; view++)
        {
            float yaw = (view % 5 - 2) * 0.45f;
            r.Look(focus + new Vector3(MathF.Sin(yaw) * away, view < 5 ? 1.0f : 0.45f, MathF.Cos(yaw) * away), focus, 20);
            foreach (var s in m.Meshes)
                if (!s.IsHair) r.Draw(s.At, s.Normal, s.Index, v => s.Colour[v], s.TwoSided, v => s.IsBody && s.Rest[v].Y > hem && s.Bones[v * 4] is (Bone.LegL or Bone.LegR) ? 2 : 1);
            if (view == 0) shown?.Invoke(view, r);
            int count = r.Seen.Count(k => k == 2);
            sum += count / Math.Pow(r.PerMetre(away), 2) * 1e4;
        }
        return sum / 10;
    }
}

/// <summary>A garment's triangles in a grid, to look along a short ray.</summary>
public sealed class TriangleGrid
{
    const float Cell = 0.03f;
    readonly Skinned _s;
    readonly Dictionary<long, List<int>> _cells = new();
    static long Key(int x, int y, int z) => ((long)(x + 100000) << 42) ^ ((long)(y + 100000) << 21) ^ (uint)(z + 100000);

    public TriangleGrid(Skinned s)
    {
        _s = s;
        for (int t = 0; t < s.Index.Length; t += 3)
        {
            Vector3 a = s.At[s.Index[t]], b = s.At[s.Index[t + 1]], c = s.At[s.Index[t + 2]];
            var lo = a.Min(b.Min(c)) / Cell; var hi = a.Max(b.Max(c)) / Cell;
            for (int x = (int)MathF.Floor(lo.X); x <= (int)MathF.Floor(hi.X); x++)
                for (int y = (int)MathF.Floor(lo.Y); y <= (int)MathF.Floor(hi.Y); y++)
                    for (int z = (int)MathF.Floor(lo.Z); z <= (int)MathF.Floor(hi.Z); z++)
                    {
                        long k = Key(x, y, z);
                        if (!_cells.TryGetValue(k, out var l)) _cells[k] = l = new();
                        l.Add(t);
                    }
        }
    }

    /// <summary>How far ahead the garment's outside is crossed going out (its own outward face along the ray), up to <paramref name="reach"/>.</summary>
    public float Ahead(Vector3 from, Vector3 dir, float reach) => Cast(from, dir, reach, 1);

    /// <summary>How far behind it is.</summary>
    public float Behind(Vector3 from, Vector3 normal, float reach) => Cast(from, -normal, reach, -1);

    float Cast(Vector3 from, Vector3 dir, float reach, int facing)
    {
        float best = reach;
        long last = long.MinValue;
        for (float d = 0; d <= best + Cell * 0.5f; d += Cell * 0.45f)
        {
            var p = (from + dir * d) / Cell;
            long k = Key((int)MathF.Floor(p.X), (int)MathF.Floor(p.Y), (int)MathF.Floor(p.Z));
            if (k == last) continue;
            last = k;
            if (!_cells.TryGetValue(k, out var l)) continue;
            foreach (var t in l)
            {
                Vector3 a = _s.At[_s.Index[t]], e = _s.At[_s.Index[t + 1]] - a, f = _s.At[_s.Index[t + 2]] - a;
                var h = dir.Cross(f);
                float det = e.Dot(h);
                if (MathF.Abs(det) < 1e-12f) continue;
                var s = from - a;
                float u = s.Dot(h) / det;
                if (u < -1e-3f || u > 1.001f) continue;
                var q = s.Cross(e);
                float v = dir.Dot(q) / det;
                if (v < -1e-3f || u + v > 1.001f) continue;
                float dist = f.Dot(q) / det;
                if (dist < 0 || dist >= best) continue;
                // (Which way the cloth faces there, from its own normals.)
                var n = _s.Normal[_s.Index[t]] + _s.Normal[_s.Index[t + 1]] + _s.Normal[_s.Index[t + 2]];
                if (n.Dot(dir) * facing <= 0) continue;
                best = dist;
            }
        }
        return best;
    }
}

/// <summary>A surface's points with their normals in a grid: how deep a point lies under the surface near it.</summary>
public sealed class PointGrid
{
    const float Cell = 0.03f;
    readonly Skinned _s;
    readonly Dictionary<long, List<int>> _cells = new();
    static long Key(int x, int y, int z) => ((long)(x + 100000) << 42) ^ ((long)(y + 100000) << 21) ^ (uint)(z + 100000);

    public PointGrid(Skinned s, int[]? points)
    {
        _s = s;
        int n = points?.Length ?? s.At.Length;
        for (int i = 0; i < n; i++)
        {
            int v = points?[i] ?? i;
            var p = s.At[v] / Cell;
            long k = Key((int)MathF.Floor(p.X), (int)MathF.Floor(p.Y), (int)MathF.Floor(p.Z));
            if (!_cells.TryGetValue(k, out var l)) _cells[k] = l = new();
            l.Add(v);
        }
    }

    /// <summary>Depth under the nearest of the surface (0 outside, or nothing within reach).</summary>
    public float Depth(Vector3 q)
    {
        var c = q / Cell;
        int cx = (int)MathF.Floor(c.X), cy = (int)MathF.Floor(c.Y), cz = (int)MathF.Floor(c.Z);
        float best = float.PositiveInfinity; int at = -1;
        for (int x = cx - 1; x <= cx + 1; x++) for (int y = cy - 1; y <= cy + 1; y++) for (int z = cz - 1; z <= cz + 1; z++)
            if (_cells.TryGetValue(Key(x, y, z), out var l)) foreach (var v in l) { float d = (_s.At[v] - q).LengthSquared(); if (d < best) { best = d; at = v; } }
        return at < 0 ? 0 : MathF.Max(0, (_s.At[at] - q).Dot(_s.Normal[at]));
    }
}

/// <summary>
/// How much of the hair on the chest and the back is sunk into the clothes (0..1): what is seen of it over bare skin and
/// not once the garment is there too, from the front, both sides of it, and behind.
/// </summary>
public static class Sunk
{
    public static double Share(Mannequin m, MotionScript script, int every = 10)
    {
        double skin = 0, worn = 0;
        var r = new Raster(220, 220);
        float top = m.Parts.Person.Plan.Marks.ShoulderY - m.Parts.Person.Plan.Joints[Bone.Chest].Y;
        for (int f = 0; f <= script.To * 60; f++)
        {
            m.Step(script, f / 60f, 1 / 60f);
            if (f < script.From * 60 || f % every != 0) continue;
            m.Skin();
            var chest = m.Puppet.Skeleton * m.Puppet.Posing.Frames()[Bone.Chest];
            var focus = chest * new Vector3(0, top - 0.09f, 0);
            foreach (float yaw in new[] { 0f, 0.6f, -0.6f, MathF.PI })
                for (int with = 0; with < 2; with++)
                {
                    var way = (chest.Basis * new Vector3(MathF.Sin(yaw), 0.1f, MathF.Cos(yaw))).Normalized();
                    r.Look(focus + way * 3, focus, 7);
                    foreach (var s in m.Meshes)
                        if (s.IsBody || s.IsHair || with == 1) r.Draw(s.At, s.Normal, s.Index, v => s.Colour[v], s.TwoSided, _ => s.IsHair ? 1 : 2);
                    int count = 0;
                    for (int y = r.High / 2 - (int)(0.09f * r.PerMetre(3)); y < r.High; y++) for (int x = 0; x < r.Wide; x++) if (r.Seen[y * r.Wide + x] == 1) count++;
                    if (with == 0) skin += count; else worn += count;
                }
        }
        return skin < 500 ? 0 : 1 - worn / skin;
    }
}

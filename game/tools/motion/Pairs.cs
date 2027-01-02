using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.Anim;
using Hearth.People;
using Hearth.People.LookData;

namespace Hearth.MotionTool;

/// <summary>Two dressed bodies at a touch (<see cref="Touch"/>), stepped as the view steps them, with no engine.</summary>
public sealed class Pairs
{
    static string Look(string frame, string head, double height, double weight, string clothes, double years = 0) => FormattableString.Invariant(
        $"{{\"frame\":\"{frame}\",\"head\":\"{head}\",\"height\":{height},\"weight\":{weight},{clothes}{(years > 0 ? FormattableString.Invariant($",\"years\":{years}") : "")}}}");
    const string Skirted = "\"topStyle\":\"collar\",\"top\":\"#493852\",\"bottomStyle\":\"skirt\",\"bottom\":\"#d8c49c\",\"hair\":\"tie\",\"skin\":\"#a4694a\"", Striped = "\"topStyle\":\"tee\",\"top\":\"#e8dcc0\",\"bottomStyle\":\"jeans\",\"hair\":\"crop\"",
        Cardigan = "\"topStyle\":\"cardigan\",\"top\":\"#374d48\",\"bottomStyle\":\"trousers\",\"bottom\":\"#865436\",\"hair\":\"buzz\"", Childs = "\"topStyle\":\"sweater\",\"top\":\"#7c3f62\",\"bottomStyle\":\"skirt\",\"bottom\":\"#33415c\",\"hair\":\"bob\"";

    /// <summary>The people it can be tried on: the tallest and slightest with the shortest and heaviest there are, and children.</summary>
    public static readonly Dictionary<string, string> Bodies = new()
    {
        ["tall"] = Look("masculine", "jonah", 1, 0.1, Striped), ["short"] = Look("feminine", "adele", 0, 0.95, Skirted), ["tallw"] = Look("feminine", "adele", 1, 0.3, Skirted), ["shortm"] = Look("masculine", "hugo", 0, 0.8, Cardigan),
        ["mira"] = Look("feminine", "mira", 0.45, 0.4, Skirted), ["soren"] = Look("masculine", "soren", 0.75, 0.45, Cardigan), ["heavy"] = Look("masculine", "hugo", 0.5, 0.95, Cardigan),
        ["pia"] = Look("feminine", "mira", 0.5, 0.4, Childs, 7), ["boy"] = Look("masculine", "jonah", 0.5, 0.4, Striped, 5), ["tot"] = Look("masculine", "jonah", 0.5, 0.4, Striped, 2.4), ["teen"] = Look("masculine", "jonah", 0.6, 0.4, Striped, 14),
    };

    /// <summary>(Bare, there are only the two puppets.)</summary>
    public readonly Mannequin A = null!, B = null!;
    readonly Puppet _pa, _pb;
    public readonly Touch Touch;
    /// <summary>Whoever begins it.</summary>
    public Puppet Lead => _pa;
    public readonly PairAct Act;
    public float Time { get; private set; }
    readonly Vector2 _a = new(-0.55f, 0), _b = new(0.55f, 0); readonly float _ya = MathF.PI / 2, _yb = -MathF.PI / 2;
    const float Dt = 1 / 60f;
    /// <summary>How long the next frame is.</summary>
    float _long = Dt;
    /// <summary>The bodies are posed only this often, as those far off are, though the touch goes on every frame.</summary>
    float _every, _rest;
    /// <summary>Both have been told to sit.</summary>
    bool _sit, _lie;
    // (The sim still has them at it.)
    bool _keep = true;

    static readonly Dictionary<string, FigureParts> _bare = new();
    public static Puppet Bare(string name)
    {
        FigureParts parts; lock (_bare) if (!_bare.TryGetValue(name, out parts!)) _bare[name] = parts = FigureParts.Of(Appearance.FromJson(Bodies[name]));
        var plan = parts.Person.Plan; var posing = new Posing(plan) { Skirted = parts.Posing.Skirted, Short = parts.Posing.Short, Mouth = parts.Posing.Mouth, Room = new ArmRoom(parts.Person) };
        var p = new Puppet { Grown = Growth.Grown(parts.Person.Look), Ground = (_, _) => 0 }; p.Wear(posing, plan, new Animator(posing, plan, 7)); return p;
    }

    public Pairs(string kind, string one, string two, bool bare = false)
    {
        Act = PairActs.For(kind)!;
        Mannequin Of(string name) { var look = Appearance.FromJson(Bodies[name]); var m = new Mannequin(FigureParts.Of(look).Dress()); m.Puppet.Grown = Growth.Grown(look); m.Puppet.Ground = (_, _) => 0; return m; }
        if (bare) (_pa, _pb) = (Bare(one), Bare(two)); else { A = Of(one); B = Of(two); (_pa, _pb) = (A.Puppet, B.Puppet); }
        // (Side by side on a sofa, the other on the lead's left.)
        if (Act.Beside) { (_a, _b, _ya, _yb) = (Vector2.Zero, new Vector2(0.62f, 0), 0, 0); foreach (var p in new[] { _pa, _pb }) { p.SeatHeight = 0.44f; p.SetPose(PoseKind.Sit, 0); } }
        Touch = new Touch(Act, _pa, _pb);
    }

    public void Step()
    {
        Time += _long;
        Touch.Step(_long, _keep);
        float dt = _rest += _long; bool pose = dt >= _every; if (pose) _rest = 0;
        foreach (var (p, m, home, yaw, other) in new[] { (_pa, A, _a, _ya, _b), (_pb, B, _b, _yb, _a) })
        {
            // (Let go of, each is where they would be of themselves, as the view has it.)
            var (at, turn) = p.Touch == Touch ? Touch.Place(p, home, yaw, other) : (home, yaw);
            var (_, sat, seat) = p.Touch == Touch ? Touch.Carried(p) : (0, false, 0);
            if (sat) { p.SeatHeight = seat; p.SetPose(PoseKind.Sit, 0.5f); } else if (_lie) { p.BedHeight = 0.5f; p.SetPose(PoseKind.Sleep, 0.5f); } else if (_sit) { p.SeatHeight = 0.44f; p.SetPose(PoseKind.Sit, 0.5f); } else if (p.Kind == PoseKind.Sit && !Act.Beside) p.SetPose(PoseKind.Idle, 0.35f);
            p.MoveTo(at.X, at.Y, turn); if (!pose) continue; p.Step(dt); m?.Sway(dt, new Vector3(0.3f, 0, 0.2f));
        }
    }
    public void Skin() { A.Skin(); B.Skin(); }

    /// <summary>How a touch comes to its end: of itself, asked to (<see cref="Touch.End"/>), dropped between two frames, or dropped by an order to sit down, or to lie down, in the same frame.</summary>
    public enum Ending { Own, Asked, Dropped, Sat, Laid }
    static readonly int[] Ends = [Bone.HandL, Bone.HandR, Bone.FootL, Bone.FootR];
    /// <summary>
    /// The furthest a hand or a foot goes in one frame, and the most that way changes from one frame to the next (metres): from before the touch begins until
    /// both have stood for a while after it, ended as told, <paramref name="at"/> seconds in.
    /// </summary>
    public static (float Far, string What, float Jolt, string Where) Quickest(string kind, string one, string two, Ending how = Ending.Own, float at = 0, float frame = Dt, bool feet = false)
    {
        var run = new Pairs(kind, one, two, true) { _keep = false, _long = frame }; var who = new[] { run._pa, run._pb }; Vector3[] last = new Vector3[8], went = new Vector3[8]; float far = 0, jolt = 0; string what = "", where = "";
        float whole = run.Act.In + run.Act.Seconds + run.Act.Out + 1, until = how == Ending.Own ? whole : at + 1.1f; bool ended = false;
        // (They have stood there before it.)
        foreach (var (p, home, yaw) in new[] { (who[0], run._a, run._ya), (who[1], run._b, run._yb) }) { var had = p.Touch; p.Touch = null; for (int i = 0; i < 24; i++) { p.MoveTo(home.X, home.Y, yaw); p.Step(Dt); } p.Touch = had; }
        for (int f = 0; run.Time < until; f++)
        {
            if (!ended && how != Ending.Own && run.Time >= at) { ended = true; if (how == Ending.Asked) run.Touch.End(); else { run.Touch.Alive = false; run.Touch.Release(); run._sit = how == Ending.Sat; run._lie = how == Ending.Laid; } }
            if (run.Touch.Done) run.Touch.Release();
            run.Step();
            for (int k = 0; k < 8; k++)
            {
                var p = who[k / 4]; var now = p.Skeleton * p.Posing.Frames()[Ends[k % 4]].Origin; var by = now - last[k];
                if (feet && k % 4 < 2) continue;
                string When() => FormattableString.Invariant($"{(k < 4 ? one : two)}'s {Bone.Names[Ends[k % 4]]} at {run.Time:0.00} s");
                if (f > 0 && by.Length() > far) (far, what) = (by.Length(), When());
                if (f > 1 && (by - went[k]).Length() > jolt) (jolt, where) = ((by - went[k]).Length(), When());
                last[k] = now; went[k] = by;
            }
        }
        return (far, what, jolt, where);
    }

    /// <summary>The frame rates a touch is held to be the same at. ("uneven": as an old machine has them.)</summary>
    public static readonly (string Name, Func<int, float> Long)[] Rates =
    [
        ("60", _ => 1 / 60f), ("30", _ => 1 / 30f), ("20", _ => 1 / 20f), ("15", _ => 1 / 15f), ("uneven", i => (i * 7 % 11) switch { 0 => 0.075f, 1 or 2 => 0.045f, 3 or 4 or 5 => 0.033f, 6 or 7 => 0.021f, _ => 0.012f }),
        ("far off", _ => 1 / 120f), ("a long one", i => i % 40 == 9 ? 0.2f : 1 / 60f), // (the game stood still for a fifth of a second)
    ];
    /// <summary>Where both one's hands and feet are all through a touch, at this rate of frames, ended as told <paramref name="at"/> seconds in.</summary>
    static List<(float At, Vector3[] Ends)> Path(string kind, string one, string two, Func<int, float> rate, Ending how, float at, float every)
    {
        var run = new Pairs(kind, one, two, true) { _keep = false, _every = every }; var who = new[] { run._pa, run._pb }; var path = new List<(float, Vector3[])>();
        float until = how == Ending.Own ? run.Act.In + run.Act.Seconds + run.Act.Out + 0.6f : at + 1.2f; bool ended = false;
        foreach (var (p, home, yaw) in new[] { (who[0], run._a, run._ya), (who[1], run._b, run._yb) }) { var had = p.Touch; p.Touch = null; for (int i = 0; i < 24; i++) { p.MoveTo(home.X, home.Y, yaw); p.Step(Dt); } p.Touch = had; }
        for (int f = 0; run.Time < until; f++)
        {
            run._long = rate(f);
            if (!ended && how != Ending.Own && run.Time >= at) { ended = true; if (how == Ending.Asked) run.Touch.End(); else { run.Touch.Alive = false; run.Touch.Release(); run._sit = how == Ending.Sat; run._lie = how == Ending.Laid; } }
            if (run.Touch.Done) run.Touch.Release();
            run.Step(); path.Add((run.Time, who.SelectMany(p => Ends.Select(b => p.Skeleton * p.Posing.Frames()[b].Origin)).ToArray()));
        }
        return path;
    }
    static readonly Dictionary<(string, string, string, Ending, float), List<(float At, Vector3[] Ends)>> _fine = new();
    /// <summary>
    /// How far the hands (and the feet) of the two are at this rate from where they are at 240 frames a second, at the same moment give or take the length of a
    /// frame (metres): the most there is, and when.
    /// </summary>
    public static (float Hands, string What, float Feet) Apart(string kind, string one, string two, Func<int, float> rate, Ending how = Ending.Own, float at = 0, float every = 0)
    {
        List<(float At, Vector3[] Ends)> fine; lock (_fine) if (!_fine.TryGetValue((kind, one, two, how, at), out fine!)) _fine[(kind, one, two, how, at)] = fine = Path(kind, one, two, _ => 1 / 240f, how, at, 0);
        float hands = 0, feet = 0; string what = ""; int f = 0, frame = 0;
        foreach (var (t, ends) in Path(kind, one, two, rate, how, at, every))
        {
            // (What is worked out from where the other was last drawn is a frame old: at fifteen a second that is what a hand does in a fifteenth.)
            float slack = MathF.Max(rate(frame++), every) + 1 / 60f; while (f < fine.Count - 1 && fine[f].At < t - slack) f++;
            for (int k = 0; k < 8; k++)
            {
                float near = float.MaxValue; for (int i = f; i < fine.Count && fine[i].At <= t + 1 / 240f; i++) near = MathF.Min(near, (fine[i].Ends[k] - ends[k]).Length());
                if (near == float.MaxValue) continue;
                if (k % 4 >= 2) feet = MathF.Max(feet, near); else if (near > hands) (hands, what) = (near, FormattableString.Invariant($"{(k < 4 ? one : two)}'s {Bone.Names[Ends[k % 4]]} at {t:0.00} s"));
            }
        }
        return (hands, what, feet);
    }

    /// <summary>
    /// A pick-up called off <paramref name="at"/> seconds in (below 0: never): at each moment how high the child's feet are, how far off them each of the lead's palms is,
    /// and how far up they are meant to be (<see cref="Touch.Lifted"/>).
    /// </summary>
    public static List<(float At, float Up, float Left, float Right, float Meant)> Lift(string one, string two, float at)
    {
        var run = new Pairs("pick up", one, two, true) { _keep = false }; var path = new List<(float, float, float, float, float)>(); bool ended = false; float floor = 0; var child = run._pb; var c = child.Plan.Contact; var j = child.Plan.Joints;
        float whole = run.Act.In + run.Act.Seconds + run.Act.Out;
        for (int f = 0; run.Time < (at < 0 ? whole : at + 2); f++)
        {
            if (!ended && at >= 0 && run.Time >= at) { ended = true; run.Touch.End(); }
            if (run.Touch.Done) break;
            run.Step(); var g = child.Posing.Frames(); var to = child.Skeleton; float s = to.Basis.Scale.X;
            float sole = MathF.Min((to * g[Bone.FootL]).Origin.Y, (to * g[Bone.FootR]).Origin.Y); if (f == 0) floor = sole;
            // (Their front and their back, and the thighs: the nearest of it.)
            float Off(Vector3 palm)
            {
                float least = 9;
                foreach (var q in c.Chest) { int b = c.BoneAt(q); var back = c.OnBack(q.X, q.Y).At; foreach (var of in new[] { q, back }) least = MathF.Min(least, (to * (g[b] * (of - j[b])) - palm).Length()); }
                return least;
            }
            path.Add((run.Time, sole - floor, Off(Palm(run._pa, 1)), Off(Palm(run._pa, -1)), run.Touch.Lifted));
        }
        return path;
    }

    public static Vector3 Palm(Puppet p, int side)
    {
        int h = side > 0 ? Bone.HandL : Bone.HandR; return p.Skeleton * (p.Posing.Frames()[h] * ((p.Plan.Joints[h] - p.Plan.Joints[h - 1]).Normalized() * 0.075f));
    }
    public static Vector3 Lips(Puppet p) => p.Skeleton * (p.Posing.Frames()[Bone.Head] * (p.Posing.Mouth - p.Plan.Joints[Bone.Head]));
    /// <summary>How far the lower of the soles is off the ground (metres); how far a knee is bent (degrees).</summary>
    public static float OffGround(Puppet p) => (p.Skeleton * p.Posing.Lowest(p.Posing.Sets!.SoleL)).Y is var l && (p.Skeleton * p.Posing.Lowest(p.Posing.Sets!.SoleR)).Y is var r ? MathF.Min(l, r) : 0;
    public static float Knee(Puppet p) { var g = p.Posing.Frames(); Vector3 hip = g[Bone.LegL].Origin, knee = g[Bone.ShinL].Origin; return (knee - hip).AngleTo(g[Bone.FootL].Origin - knee) * 180 / MathF.PI; }

    static readonly int[] Arms = [Bone.ArmL, Bone.ArmR, Bone.ForeL, Bone.ForeR, Bone.HandL, Bone.HandR];

    /// <summary>How deep (mm) each piece of one, skin or cloth, is in the other's body, its arms and what is on them apart ("arms"), and in what. Only what is in by more than a pinch.</summary>
    public Dictionary<string, (float Deep, int Points, string In)> Inside(Mannequin of, Mannequin into)
    {
        BodyFields.For(into.Parts.Person, into.Parts.Outfit); var field = into.Parts.Outfit.BodyField!; var p = into.Puppet; var g = p.Posing.Frames(); var j = p.Plan.Joints; var m = p.Plan.Marks;
        var found = new Dictionary<string, (float, int, string)>();
        int[] trunk = [Bone.Hips, Bone.Spine, Bone.Chest, Bone.Head, Bone.LegL, Bone.LegR];
        var back = trunk.Select(b => (p.Skeleton * g[b]).AffineInverse()).ToArray();
        foreach (var mesh in of.Meshes)
            for (int v = 0; v < mesh.At.Length; v++)
            {
                if (mesh.Shown is { } shown && !shown[v]) continue;
                for (int i = 0; i < trunk.Length; i++)
                {
                    int b = trunk[i]; var l = back[i] * mesh.At[v] + j[b];
                    bool here = b == Bone.Head ? l.Y > j[Bone.Head].Y : b is Bone.LegL or Bone.LegR ? l.Y < m.CrotchY + 0.02f && l.Y > m.Knee.Y && (l.X > 0) == (b == Bone.LegL) : p.Plan.Contact.BoneAt(l) == b && l.Y < m.ShoulderY + 0.02f && l.Y > m.CrotchY && MathF.Abs(l.X) < MathF.Max(m.ChestHalf, m.HipHalf);
                    if (!here) continue;
                    float d = -field.Sample(l.X, l.Y, l.Z) * m.Scale * 1000; if (d < 3) continue;
                    float arm = 0; for (int k = 0; k < 4; k++) if (Array.IndexOf(Arms, mesh.Bones[v * 4 + k]) >= 0) arm += mesh.Weights[v * 4 + k];
                    var name = arm > 0.25f ? "arms" : mesh.Name; // (a sleeve to the shoulder)
                    var had = found.GetValueOrDefault(name); found[name] = (MathF.Max(had.Item1, d), had.Item2 + 1, d > had.Item1 ? Bone.Names[b] : had.Item3);
                }
            }
        return found;
    }
    static string Say(Dictionary<string, (float Deep, int Points, string In)> found) => found.Count == 0 ? "clear" : string.Join(", ", found.Select(x => $"{x.Key} {x.Value.Points} pts {x.Value.Deep:0} mm ({x.Value.In})"));

    public string Measure()
    {
        Puppet a = A.Puppet, b = B.Puppet;
        float hands = MathF.Max((Palm(a, 1) - Palm(b, -1)).Length(), (Palm(a, -1) - Palm(b, 1)).Length());
        return $"palms {hands * 1000:0} mm, lips {(Lips(a) - Lips(b)).Length() * 1000:0}, off the ground {OffGround(a) * 1000:0}/{OffGround(b) * 1000:0}, knees {Knee(a):0}/{Knee(b):0}, apart {(a.Root.Origin - b.Root.Origin).Length():0.00}; first in second: {Say(Inside(A, B))}; second in first: {Say(Inside(B, A))}";
    }
}

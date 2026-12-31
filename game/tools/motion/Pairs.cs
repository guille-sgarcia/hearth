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

    public readonly Mannequin A, B;
    public readonly Touch Touch;
    public readonly PairAct Act;
    public float Time { get; private set; }
    readonly Vector2 _a = new(-0.55f, 0), _b = new(0.55f, 0);
    const float Dt = 1 / 60f;

    public Pairs(string kind, string one, string two)
    {
        Act = PairActs.For(kind)!;
        Mannequin Of(string name) { var look = Appearance.FromJson(Bodies[name]); var m = new Mannequin(FigureParts.Of(look).Dress()); m.Puppet.Grown = Growth.Grown(look); m.Puppet.Ground = (_, _) => 0; return m; }
        A = Of(one); B = Of(two);
        Touch = new Touch(Act, A.Puppet, B.Puppet);
    }

    public void Step()
    {
        Time += Dt;
        Touch.Step(Dt, true);
        foreach (var (m, home, yaw, other) in new[] { (A, _a, MathF.PI / 2, _b), (B, _b, -MathF.PI / 2, _a) })
        {
            var p = m.Puppet; var (at, turn) = Touch.Place(p, home, yaw, other);
            var (_, sat, seat) = Touch.Carried(p);
            if (sat) { p.SeatHeight = seat; p.SetPose(PoseKind.Sit, 0.5f); } else if (p.Kind == PoseKind.Sit) p.SetPose(PoseKind.Idle, 0.35f);
            p.MoveTo(at.X, at.Y, turn); p.Step(Dt); m.Sway(Dt, new Vector3(0.3f, 0, 0.2f));
        }
    }
    public void Skin() { A.Skin(); B.Skin(); }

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

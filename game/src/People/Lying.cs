using System;
using System.Collections.Generic;
using Godot;
using Hearth.Anim;

namespace Hearth.People;

/// <summary>
/// Rest points (body space), each carried rigidly by one bone: the seat, the shoulder blades, the
/// soles. The posed figure is measured by them (skinSet / lowestIn in character.ts, with each point
/// on the bone that moves it most).
/// </summary>
public sealed class PointSet
{
    public readonly Vector3[] Points;
    public readonly int[] Bones;
    public PointSet(Vector3[] points, int[] bones) { Points = points; Bones = bones; }
    public bool Empty => Points.Length == 0;

    /// <summary>The body's welded rest vertices the given bones move most, kept by <paramref name="keep"/>, every <paramref name="stride"/>th.</summary>
    public static PointSet OfBody(ShapedPerson person, Func<int, bool> owner, Func<Vector3, bool> keep, int stride = 3)
    {
        var P = person.Human.Positions;
        var pts = new List<Vector3>(); var bones = new List<int>();
        for (int v = 0; v < person.Human.Asset.Welded; v += stride)
        {
            int b = person.Major[v];
            if (!owner(b)) continue;
            var p = new Vector3(P[v * 3], P[v * 3 + 1], P[v * 3 + 2]);
            if (!keep(p)) continue;
            pts.Add(p); bones.Add(b);
        }
        return new PointSet(pts.ToArray(), bones.ToArray());
    }

    /// <summary>The lowest posed point (skeleton space, body units) under the bone frames <paramref name="g"/>.</summary>
    public Vector3 Lowest(Transform3D[] g, Vector3[] joints)
    {
        var low = new Vector3(0, float.PositiveInfinity, 0);
        for (int i = 0; i < Points.Length; i++)
        {
            int b = Bones[i];
            var p = g[b] * (Points[i] - joints[b]);
            if (p.Y < low.Y) low = p;
        }
        return low;
    }
}

/// <summary>The point sets a figure is measured by when it lies down or plants its feet.</summary>
public sealed class BodySets
{
    public required PointSet Seat, Side, Back, Head, SoleL, SoleR;

    public static BodySets Of(ShapedPerson person, Vector3[] soles, int[] soleBones)
    {
        float hipY = person.Plan.Marks.HipY;
        List<Vector3> l = new(), r = new();
        for (int i = 0; i < soles.Length; i++) (soleBones[i] == Bone.FootL ? l : r).Add(soles[i]);
        return new BodySets
        {
            // (The seat: what the hips' bone moves, from the waist down to the top of the thighs.)
            Seat = PointSet.OfBody(person, b => b == Bone.Hips, p => p.Y > hipY - 0.3f && p.Y < hipY + 0.2f),
            // (Lying on one side: the hip, which the thigh moves as much as the hips.)
            Side = PointSet.OfBody(person, b => b is Bone.Hips or Bone.LegL or Bone.LegR, p => p.Y > person.Plan.Marks.CrotchY + 0.02f && p.Y < hipY + 0.2f),
            // (The shoulder blades: what the chest moves.)
            Back = PointSet.OfBody(person, b => b == Bone.Chest, _ => true),
            // (The back of the head, behind the ears.)
            Head = PointSet.OfBody(person, b => b == Bone.Head, p => p.Z < person.Plan.Joints[Bone.Head].Z, 6),
            SoleL = new PointSet(l.ToArray(), Array.ConvertAll(l.ToArray(), _ => Bone.FootL)),
            SoleR = new PointSet(r.ToArray(), Array.ConvertAll(r.ToArray(), _ => Bone.FootR)),
        };
    }
}

public sealed partial class Posing
{
    /// <summary>The figure's measuring sets (set by the figure once its clothes and shoes are cut).</summary>
    public BodySets? Sets;
    /// <summary>What a lying body rests on the mattress with (null: unmeasured).</summary>
    public PointSet? Rests => Sets is null || Sets.Seat.Empty ? null : OnSide ? Sets.Side : Sets.Seat;
    /// <summary>Asleep on one side, not on the back.</summary>
    public bool OnSide { get; private set; }
    float[]? _lieKnees, _lieHips;
    float? _lieBack;
    float _legRoom = float.NaN;
    /// <summary>
    /// Lying on the back: the most there may be from the hips to the ankles (metres), for the feet to be on
    /// the bed. The knees come up by as much as that takes. (NaN, as told: knees up for ease, legs long in a skirt.)
    /// </summary>
    public float LegRoom
    {
        get => float.IsNaN(_legRoom) ? Skirted ? 1 : 0.66f : Skirted || Covered ? _legRoom : MathF.Min(_legRoom, 0.66f);
        set { if (!_legRoom.Equals(value)) { _legRoom = value; _lieKnees = null; _lieHips = null; _lieBack = null; _lieSide = null; _pillowFor = float.NaN; } }
    }

    bool _under;
    /// <summary>Asleep under a cover: the knees come up as far as the feet need to stay on the bed, in a short skirt too.</summary>
    public bool Covered
    {
        get => _under;
        set { if (_under != value) { _under = value; _lieKnees = null; _lieHips = null; _lieBack = null; _lieSide = null; _pillowFor = float.NaN; } }
    }

    /// <summary>Each bone's posed frame in skeleton space (body units), as the skeleton would pose it (one buffer, filled again at each call).</summary>
    readonly Transform3D[] _frames = new Transform3D[Bone.Count];

    public Transform3D[] Frames()
    {
        var g = _frames;
        g[0] = new Transform3D(new Basis(R[0].Q), HipsPos);
        for (int b = 1; b < Bone.Count; b++)
        {
            int p = Bone.Parent[b];
            g[b] = g[p] * new Transform3D(new Basis(R[b].Q), _j[b] - _j[p]);
        }
        return g;
    }

    /// <summary>What keeps the arms out of the body (null: nothing does).</summary>
    public ArmRoom? Room;

    /// <summary>The lowest posed point of a set (skeleton space, body units).</summary>
    public Vector3 Lowest(PointSet set) => set.Lowest(Frames(), _j);

    /// <summary>
    /// Lying on the back: bend each knee until that foot's lowest point meets the plane the seat rests
    /// on, so the hips and both feet lie on the mattress (settleLyingLegs, the knee). Solved once per figure.
    /// </summary>
    void SettleLyingLegs()
    {
        if (Sets is null || Sets.Seat.Empty) return;
        if (_lieKnees is null)
        {
            var result = new float[2];
            foreach (var (index, shin, sole) in new[] { (0, R[Bone.ShinL], Sets.SoleL), (1, R[Bone.ShinR], Sets.SoleR) })
            {
                float start = shin.X;
                result[index] = start;
                if (sole.Empty) continue;
                float FootAt(float bend)
                {
                    shin.X = bend;
                    var g = Frames();
                    return sole.Lowest(g, _j).Y - Sets.Seat.Lowest(g, _j).Y;
                }
                // More bend brings the foot down toward the mattress while the thigh is raised.
                float lo = MathF.Max(0, start - 1.2f), hi = MathF.Min(2.6f, start + 1.2f);
                float fLo = FootAt(lo), fHi = FootAt(hi);
                if (fLo * fHi > 0) result[index] = MathF.Abs(fLo) < MathF.Abs(fHi) ? lo : hi;
                else
                {
                    bool rising = fLo < 0;
                    for (int step = 0; step < 18; step++)
                    {
                        float mid = (lo + hi) / 2;
                        if ((FootAt(mid) < 0) == rising) lo = mid; else hi = mid;
                    }
                    result[index] = (lo + hi) / 2;
                }
                shin.X = start;
            }
            _lieKnees = result;
        }
        R[Bone.ShinL].X = _lieKnees[0];
        R[Bone.ShinR].X = _lieKnees[1];
    }

    /// <summary>
    /// Lying on the back in a skirt or dress, the legs lie long: each leg is lowered (or raised) at the
    /// hip until its heel rests on the plane the seat rests on, so the legs and the hem lie on the
    /// mattress instead of standing off it. Solved once per figure.
    /// </summary>
    void SettleLyingStraight()
    {
        if (Sets is null || Sets.Seat.Empty) return;
        if (_lieHips is null)
        {
            var result = new float[2];
            foreach (var (index, leg, sole) in new[] { (0, R[Bone.LegL], Sets.SoleL), (1, R[Bone.LegR], Sets.SoleR) })
            {
                float start = leg.X;
                result[index] = start;
                if (sole.Empty) continue;
                // (The heel a few millimetres into the cover, as a resting heel presses it.)
                float rest = -0.004f / _m.Scale;
                float FootAt(float x)
                {
                    leg.X = x;
                    var g = Frames();
                    return sole.Lowest(g, _j).Y - Sets.Seat.Lowest(g, _j).Y - rest;
                }
                result[index] = LieSolve.Root(FootAt, start - 0.6f, start + 0.6f);
                leg.X = start;
            }
            _lieHips = result;
        }
        R[Bone.LegL].X = _lieHips[0];
        R[Bone.LegR].X = _lieHips[1];
    }

    /// <summary>
    /// Lying on the back, the shoulder blades rest on the mattress with the seat: a back that curves
    /// forward off it is eased back at the spine and the chest, as little as does, until the chest comes
    /// down to the seat's plane; the neck keeps the head's lie (settleLyingBack).
    /// </summary>
    void SettleLyingBack()
    {
        if (Sets is null || Sets.Seat.Empty || Sets.Back.Empty) return;
        BoneRot spine = R[Bone.Spine], chest = R[Bone.Chest];
        if (_lieBack is null)
        {
            float s0 = spine.X, c0 = chest.X;
            float Gap(float t)
            {
                spine.X = s0 + t / 2; chest.X = c0 + t / 2;
                var g = Frames();
                float v = Sets.Back.Lowest(g, _j).Y - Sets.Seat.Lowest(g, _j).Y;
                spine.X = s0; chest.X = c0;
                return v;
            }
            float turn = 0;
            while (turn > -0.5f && Gap(turn) > 0.012f / _m.Scale) turn -= 0.02f;
            _lieBack = turn;
        }
        spine.X += _lieBack.Value / 2;
        chest.X += _lieBack.Value / 2;
        R[Bone.Neck].X -= _lieBack.Value;
        SettleOnPillow();
    }

    /// <summary>How far the pillow stands over what the back lies on (body units; NaN: the pose's own lie of the head).</summary>
    public float Pillow = float.NaN;
    float _pillowFor = float.NaN, _pillowTurn;

    /// <summary>
    /// Lying on the back, the head on the pillow: the neck and the head are bent, as one, until the back
    /// of the head lies a little in it. Solved once for a pillow.
    /// </summary>
    void SettleOnPillow()
    {
        if (float.IsNaN(Pillow) || Sets is null || Sets.Head.Empty || Sets.Seat.Empty) return;
        BoneRot neck = R[Bone.Neck], head = R[Bone.Head];
        if (_pillowFor != Pillow)
        {
            float n0 = neck.X, h0 = head.X, want = Pillow;
            float Over(float turn)
            {
                neck.X = n0 + turn * 0.6f; head.X = h0 + turn * 0.4f;
                var g = Frames();
                float v = Sets.Head.Lowest(g, _j).Y - Sets.Seat.Lowest(g, _j).Y - want;
                neck.X = n0; head.X = h0;
                return v;
            }
            float lo = -0.25f, hi = 0.75f;
            for (int step = 0; step < 14; step++) { float mid = (lo + hi) / 2; if (Over(mid) < 0) lo = mid; else hi = mid; }
            _pillowFor = Pillow; _pillowTurn = (lo + hi) / 2;
        }
        neck.X += _pillowTurn * 0.6f;
        head.X += _pillowTurn * 0.4f;
    }

    /// <summary>
    /// Plant both feet on uneven ground. <paramref name="rise"/> gives, per side (0 left, 1 right), how far the
    /// ground under that foot stands above the ground the figure was put on (body units). The leg over the
    /// higher ground is bent at the knee (two-bone IK, the foot keeping its turn) to lift its sole by the
    /// difference; the caller lowers the whole figure onto the lower foot's ground.
    /// Returns the lower side's rise (what the figure must be moved by).
    /// </summary>
    public float PlantFeet(float riseL, float riseR)
    {
        float low = MathF.Min(riseL, riseR);
        for (int side = 1; side >= -1; side -= 2)
        {
            float lift = (side > 0 ? riseL : riseR) - low;
            if (lift < 1e-4f) continue;
            var g = Frames();
            int foot = side > 0 ? Bone.FootL : Bone.FootR;
            var ankle = g[foot].Origin + new Vector3(0, lift, 0);
            PlaceFoot(side, ankle);
        }
        return low;
    }

    /// <summary>
    /// Hold one ankle at a point (skeleton space, body units) by two-bone IK, <paramref name="weight"/> of
    /// the way from where the pose put it: the standing foot locked to the ground while walking.
    /// </summary>
    public void LockFoot(int side, Vector3 ankle, float weight)
    {
        if (weight <= 1e-3f) return;
        var g = Frames();
        int foot = side > 0 ? Bone.FootL : Bone.FootR;
        PlaceFoot(side, g[foot].Origin.Lerp(ankle, Math.Clamp(weight, 0, 1)));
    }
}

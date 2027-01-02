using System;
using Godot;
using Hearth.Anim;

namespace Hearth.People;

/// <summary>
/// A bone's turn kept as three.js keeps it: an Euler (with its order) and a quaternion, each
/// written through to the other, so the poses port line for line from character.ts.
/// </summary>
public sealed class BoneRot
{
    Vector3 _e;
    string _order = "XYZ";
    Quaternion _q = Quaternion.Identity;

    public Quaternion Q { get => _q; set { _q = value.Normalized(); _e = ToEuler(_q, _order); } }
    public string Order { get => _order; set { _order = value; _q = FromEuler(_e, _order); } }
    public float X { get => _e.X; set { _e.X = value; _q = FromEuler(_e, _order); } }
    public float Y { get => _e.Y; set { _e.Y = value; _q = FromEuler(_e, _order); } }
    public float Z { get => _e.Z; set { _e.Z = value; _q = FromEuler(_e, _order); } }
    public void Set(float x, float y, float z) { _e = new Vector3(x, y, z); _q = FromEuler(_e, _order); }
    public void Reset() { _order = "XYZ"; _e = Vector3.Zero; _q = Quaternion.Identity; }
    /// <summary>q = q * by (three's quaternion.multiply).</summary>
    public void Multiply(Quaternion by) => Q = _q * by;
    /// <summary>q = by * q (three's quaternion.premultiply).</summary>
    public void Premultiply(Quaternion by) => Q = by * _q;

    static Quaternion Ax(float a) => new(Vector3.Right, a);
    static Quaternion Ay(float a) => new(Vector3.Up, a);
    static Quaternion Az(float a) => new(Vector3.Back, a);

    public static Quaternion FromEuler(Vector3 e, string order) => order switch
    {
        "YXZ" => Ay(e.Y) * Ax(e.X) * Az(e.Z),
        "XZY" => Ax(e.X) * Az(e.Z) * Ay(e.Y),
        "ZXY" => Az(e.Z) * Ax(e.X) * Ay(e.Y),
        "ZYX" => Az(e.Z) * Ay(e.Y) * Ax(e.X),
        "YZX" => Ay(e.Y) * Az(e.Z) * Ax(e.X),
        _ => Ax(e.X) * Ay(e.Y) * Az(e.Z),
    };

    /// <summary>three.js Euler.setFromRotationMatrix for the orders the poses use.</summary>
    public static Vector3 ToEuler(Quaternion q, string order)
    {
        float x = q.X, y = q.Y, z = q.Z, w = q.W;
        float m11 = 1 - 2 * (y * y + z * z), m12 = 2 * (x * y - w * z), m13 = 2 * (x * z + w * y);
        float m21 = 2 * (x * y + w * z), m22 = 1 - 2 * (x * x + z * z), m23 = 2 * (y * z - w * x);
        float m31 = 2 * (x * z - w * y), m32 = 2 * (y * z + w * x), m33 = 1 - 2 * (x * x + y * y);
        static float Cl(float v) => Math.Clamp(v, -1, 1);
        switch (order)
        {
            case "YXZ":
                {
                    float ex = MathF.Asin(-Cl(m23));
                    return MathF.Abs(m23) < 0.9999999f ? new Vector3(ex, MathF.Atan2(m13, m33), MathF.Atan2(m21, m22)) : new Vector3(ex, MathF.Atan2(-m31, m11), 0);
                }
            case "XZY":
                {
                    float ez = MathF.Asin(-Cl(m12));
                    return MathF.Abs(m12) < 0.9999999f ? new Vector3(MathF.Atan2(m32, m22), MathF.Atan2(m13, m11), ez) : new Vector3(MathF.Atan2(-m23, m33), 0, ez);
                }
            default:
                {
                    float ey = MathF.Asin(Cl(m13));
                    return MathF.Abs(m13) < 0.9999999f ? new Vector3(MathF.Atan2(-m23, m33), ey, MathF.Atan2(-m12, m11)) : new Vector3(MathF.Atan2(m32, m22), ey, 0);
                }
        }
    }
}

/// <summary>The poses (the Pose type in character.ts) this port carries.</summary>
public enum PoseKind { Idle, Walk, Sit, Sleep, Lie, Talk, Work }

/// <summary>A place on the body itself a hand goes to.</summary>
public enum HandPlace { Neck, Heart, Mouth }

/// <summary>Which hand shape a pose asks for (relaxed, or one of the baked shapes).</summary>
public enum HandShape { Relaxed, Open, Flat, Grip }

/// <summary>
/// One figure's pose: a turn per bone and the hips' position, in the figure's rest frame (body
/// metres). Port of poseFigure, placeArm, handOnHip, seatFigure and walkRate in character.ts.
/// </summary>
public sealed partial class Posing
{
    public readonly BoneRot[] R = new BoneRot[Bone.Count];
    public Vector3 HipsPos;
    public HandShape ShapeL, ShapeR;
    readonly Vector3[] _j;
    readonly Landmarks _m;
    /// <summary>The figure wears a skirt or dress (its knees come together; it lies with legs long).</summary>
    public bool Skirted;
    /// <summary>In a skirt too short to lie in with the knees up.</summary>
    public bool Short;

    const float ArmDown = 0.4f, ArmHang = 0.05f, Carry = 0.13f, Stance = 1.08f, SitKnees = 1.2f, HangTurn = 0.35f;
    public const float WalkStrideSpeed = 2.2f;

    public Posing(BodyPlan plan)
    {
        _j = plan.Joints; _m = plan.Marks;
        for (int i = 0; i < Bone.Count; i++) R[i] = new BoneRot();
        HipsPos = _j[0];
    }

    /// <summary>
    /// Stand as another body does, before this one is posed for the first time: whoever is at a touch with it reaches for where it is, and reached for
    /// a body at rest.
    /// </summary>
    public void TakeFrom(Posing old)
    {
        for (int b = 0; b < Bone.Count; b++) R[b].Q = old.R[b].Q;
        HipsPos = _j[0] + (old.HipsPos - old._j[0]) * (_j[0].Y / old._j[0].Y);
        (ShapeL, ShapeR, FloorY, CarrySide, CarryGrip, Cradle) = (old.ShapeL, old.ShapeR, old.FloorY, old.CarrySide, old.CarryGrip, old.Cradle);
        (Top, LegsUp, Covered, Toward, Pillow, LegRoom) = (old.Top, old.LegsUp, old.Covered, old.Toward, old.Pillow, old.LegRoom);
        (Borne, CarryKeeps, Away) = (old.Borne, old.CarryKeeps, old.Away);
        Array.Copy(old._drawnIn, _drawnIn, 2);
        Array.Copy(old._hung, _hung, _hung.Length);
        if (old.Room is { } room) Room?.TakeFrom(room);
    }

    /// <summary>The walk's phase rate (radians a second) for a figure moving at speed m/s (walkRate).</summary>
    public float WalkRate(float speed, float scale = 1)
    {
        float leg = (_j[Bone.LegL].Y - _j[Bone.FootL].Y) * _m.Scale * scale;
        float stride = MathF.Min(1.4f, speed / WalkStrideSpeed);
        float swing = MathF.Min(0.5f, 0.18f + stride * 0.34f);
        float pace = 0.67f * MathF.PI * MathF.Min(speed, 4) / (2 * MathF.Max(0.3f, leg) * MathF.Sin(swing));
        float walking = Math.Clamp((speed - 0.2f) / 0.3f, 0, 1);
        return 1.6f + (MathF.Max(1.6f, pace) - 1.6f) * walking;
    }

    static Quaternion FrameTurn(Vector3 a0, Vector3 n0, Vector3 a1, Vector3 n1)
    {
        static Basis B(Vector3 a, Vector3 n)
        {
            var x = a.Normalized();
            var y = (n - x * n.Dot(x)).Normalized();
            return new Basis(x, y, x.Cross(y));
        }
        return (B(a1, n1) * B(a0, n0).Transposed()).GetRotationQuaternion();
    }

    /// <summary>Two-bone arm IK (placeArm): the wrist to <paramref name="wrist"/>, the elbow toward the pole, the hand along fingers/palm. Directions for the left side; mirrored for the right.</summary>
    public void PlaceArm(int side, Vector3 wrist, Vector3 pole, Vector3 fingers, Vector3 palm)
    {
        bool left = side > 0;
        int arm = left ? Bone.ArmL : Bone.ArmR, fore = left ? Bone.ForeL : Bone.ForeR, hand = left ? Bone.HandL : Bone.HandR;
        Vector3 S = _j[arm], E0 = _j[fore], W0 = _j[hand];
        Vector3 Flip(Vector3 v) => left ? v : new Vector3(-v.X, v.Y, v.Z);
        Vector3 T = Flip(wrist), F = Flip(fingers).Normalized(), Pm = Flip(palm).Normalized();
        float upper = (E0 - S).Length(), lower = (W0 - E0).Length();
        var toT = T - S;
        float d = MathF.Min(toT.Length(), (upper + lower) * 0.995f);
        toT = toT.Normalized();
        float along = (upper * upper - lower * lower + d * d) / (2 * d);
        float h = MathF.Sqrt(MathF.Max(0, upper * upper - along * along));
        var bend = Flip(pole).Normalized();
        bend = (bend - toT * bend.Dot(toT)).Normalized();
        var E = S + toT * along + bend * h;
        var W = S + toT * d;
        var restPalm = Flip(new Vector3(-1, -0.17f, 0.06f));
        var qArm = new Quaternion((E0 - S).Normalized(), (E - S).Normalized());
        var qFore = FrameTurn(W0 - E0, restPalm, W - E, Pm);
        var qHand = FrameTurn(W0 - E0, restPalm, F, Pm);
        R[arm].Q = qArm;
        R[fore].Q = qArm.Inverse() * qFore;
        R[hand].Q = qFore.Inverse() * qHand;
    }

    /// <summary>Where the lips are (rest frame), for a bite.</summary>
    public Vector3 Mouth;

    /// <summary>
    /// Bring a hand to a place on the body, <paramref name="weight"/> of the way from where the pose has the
    /// arm: solved on this body, so it lands on any build. At the neck the palm rubs by <paramref name="rub"/>.
    /// </summary>
    public void HandTo(int side, HandPlace place, float weight, float rub)
    {
        if (weight <= 1e-3f) return;
        int arm = side > 0 ? Bone.ArmL : Bone.ArmR;
        Quaternion a = R[arm].Q, f = R[arm + 1].Q, h = R[arm + 2].Q;
        switch (place)
        {
            case HandPlace.Neck:
                PlaceArm(side, new Vector3(_m.NeckRadius + 0.075f, _m.ShoulderY + 0.075f + rub * 0.1f, _m.NeckBase.Z + 0.06f), new Vector3(0.9f, -0.5f, 0.9f), new Vector3(-0.35f, 0.35f, -0.85f), new Vector3(-0.8f, -0.3f, -0.2f));
                break;
            case HandPlace.Heart:
                PlaceArm(side, new Vector3(0.075f, _m.ShoulderY - 0.17f, _m.ChestFront + 0.03f), new Vector3(1, -0.8f, 0.1f), new Vector3(-0.85f, 0.42f, 0.02f), new Vector3(0, 0, -1));
                if (weight > 0.5f) { if (side > 0) ShapeL = HandShape.Flat; else ShapeR = HandShape.Flat; }
                break;
            default:
                // (The fingertips just short of the lips, from below and to the side, the back of the hand outward; the head and neck bow to it by their own turns.)
                PlaceArm(side, Mouth + new Vector3(0.085f, -0.1f, 0.085f), new Vector3(0.6f, -1, 0.1f), new Vector3(-0.5f, 0.8f, -0.3f), new Vector3(-0.45f, -0.1f, -0.9f));
                break;
        }
        // (The clip's own curve eases it; easing it again made the hand dart across the middle.)
        float w = MathF.Min(1, weight);
        R[arm].Q = a.Slerp(R[arm].Q, w); R[arm + 1].Q = f.Slerp(R[arm + 1].Q, w); R[arm + 2].Q = h.Slerp(R[arm + 2].Q, w);
    }

    void HandOnHip(Vector3 contact)
    {
        var fingers = new Vector3(0.16f, -0.42f, 0.89f).Normalized();
        var palm = new Vector3(-1, 0, 0.12f).Normalized();
        var T = contact - fingers * 0.05f - palm * 0.014f;
        PlaceArm(1, T, new Vector3(1, -0.25f, -0.12f), fingers, palm);
    }

    /// <summary>Bend a forearm (forearm() in poseFigure).</summary>
    void Forearm(int fore, int side, float bend, float inward, float turn)
    {
        Vector3 f = _j[side > 0 ? Bone.ForeL : Bone.ForeR], h = _j[side > 0 ? Bone.HandL : Bone.HandR];
        var axis = (h - f).Normalized();
        R[fore].Q = BoneRot.FromEuler(new Vector3(bend, -inward * side, 0), "YXZ") * new Quaternion(axis, turn * side);
    }

    /// <summary>Set every joint for a pose (poseFigure). <paramref name="manner"/> picks an idle variation 0..3.</summary>
    public void Pose(PoseKind pose, float phase, float stride = 0, int manner = 0) => Pose(pose, phase, stride, manner, false);

    /// <summary>Standing square, arms hung, legs straight: the base the walk and run clips are drawn over.</summary>
    public void Neutral() => Pose(PoseKind.Idle, 0, 0, 0, true);

    void Pose(PoseKind pose, float phase, float stride, int manner, bool neutral)
    {
        foreach (var r in R) r.Reset();
        HipsPos = _j[0];
        var rest = _j[0];
        BoneRot hips = R[Bone.Hips], armL = R[Bone.ArmL], armR = R[Bone.ArmR], foreL = R[Bone.ForeL], foreR = R[Bone.ForeR];
        BoneRot legL = R[Bone.LegL], legR = R[Bone.LegR], shinL = R[Bone.ShinL], shinR = R[Bone.ShinR], footL = R[Bone.FootL], footR = R[Bone.FootR];
        BoneRot spine = R[Bone.Spine], chest = R[Bone.Chest], neck = R[Bone.Neck], head = R[Bone.Head], handL = R[Bone.HandL], handR = R[Bone.HandR];
        ShapeL = ShapeR = HandShape.Relaxed;
        bool fem = _m.Feminine;
        float hang = _m.ArmAngle - (fem ? ArmHang : ArmHang * 0.4f);
        float carry = fem ? Carry : Carry * 0.45f;
        armL.Z = -hang;
        armR.Z = hang;
        foreL.Set(-0.2f, 0, carry);
        foreR.Set(-0.2f, 0, -carry);
        handL.Set(-0.08f, 0, -0.06f);
        handR.Set(-0.08f, 0, 0.06f);
        foreL.Multiply(new Quaternion((_j[Bone.HandL] - _j[Bone.ForeL]).Normalized(), HangTurn));
        foreR.Multiply(new Quaternion((_j[Bone.HandR] - _j[Bone.ForeR]).Normalized(), -HangTurn));
        float stance = MathF.Max(0, MathF.Atan2(_j[Bone.FootL].X - _j[Bone.LegL].X * Stance, _j[Bone.LegL].Y - _j[Bone.FootL].Y));
        void LegsIn(float l, float r)
        {
            legL.Z = -stance + l;
            legR.Z = stance + r;
            footL.Z = stance - l - hips.Z;
            footR.Z = -stance - r - hips.Z;
        }
        LegsIn(0, 0);
        float breath = MathF.Sin(phase * 0.55f);
        chest.X = breath * 0.012f;
        if (neutral) return;

        void SitLegs()
        {
            legL.X = -1.5f; legR.X = -1.5f;
            float hipX = _j[Bone.LegL].X;
            float kx = _j[Bone.ShinL].X - hipX, ky = _j[Bone.LegL].Y - _j[Bone.ShinL].Y;
            float together = Skirted ? Bone.SitKneesSkirt : SitKnees;
            float knees = MathF.Atan2(kx, ky) - MathF.Asin(Math.Clamp((hipX * together - hipX) / MathF.Sqrt(kx * kx + ky * ky), -0.5f, 0.5f));
            legL.Z = -knees; legR.Z = knees;
            float ax = _j[Bone.FootL].X - _j[Bone.ShinL].X, ay = _j[Bone.ShinL].Y - _j[Bone.FootL].Y;
            float shins = MathF.Atan2(ax, ay) + 0.04f;
            shinL.Order = shinR.Order = "YXZ";
            shinL.Y = shins; shinR.Y = -shins;
            footL.Z = 0; footR.Z = 0;
            shinL.X = 1.46f; shinR.X = 1.46f;
        }

        switch (pose)
        {
            case PoseKind.Walk:
                {
                    float swing = MathF.Sin(phase) * MathF.Min(0.5f, 0.18f + stride * 0.34f);
                    float lift = MathF.Cos(phase);
                    legL.X = -swing; legR.X = swing;
                    shinL.X = MathF.Max(0, lift) * 0.85f * MathF.Min(1, stride + 0.4f) + 0.05f;
                    shinR.X = MathF.Max(0, -lift) * 0.85f * MathF.Min(1, stride + 0.4f) + 0.05f;
                    footL.X = swing * 0.3f; footR.X = -swing * 0.3f;
                    armL.X = swing * 0.85f; armR.X = -swing * 0.85f;
                    foreL.X = -0.26f - MathF.Max(0, -swing) * 0.62f;
                    foreR.X = -0.26f - MathF.Max(0, swing) * 0.62f;
                    hips.Y = swing * 0.1f;
                    hips.Z = MathF.Sin(phase) * 0.025f;
                    spine.Y = -swing * 0.12f;
                    chest.Y = -swing * 0.08f;
                    spine.X = 0.035f;
                    HipsPos = new Vector3(rest.X, rest.Y - 0.012f + MathF.Abs(MathF.Cos(phase)) * 0.022f, rest.Z);
                    LegsIn(0, 0);
                    break;
                }
            case PoseKind.Sit:
                SitLegs();
                armL.Z = -ArmDown - 0.2f; armR.Z = ArmDown + 0.2f;
                armL.X = -0.3f; armR.X = -0.3f;
                Forearm(Bone.ForeL, 1, -0.9f, 0.1f, 1.1f);
                Forearm(Bone.ForeR, -1, -0.9f, 0.1f, 1.1f);
                handL.X = 0.12f; handR.X = 0.12f;
                ShapeL = ShapeR = HandShape.Flat;
                spine.X = 0.05f;
                head.Y = MathF.Sin(phase * 0.4f) * 0.1f;
                break;
            case PoseKind.Sleep:
            case PoseKind.Lie:
                {
                    bool skirted = Skirted && (pose == PoseKind.Lie || (Short && !Covered) || LegRoom > 0.76f);
                    legL.X = skirted ? -0.06f : -0.34f; legL.Y = 0.04f;
                    legR.X = -0.06f; legR.Y = -0.1f;
                    shinL.X = skirted ? 0.04f : 0.62f; shinR.X = skirted ? 0.04f : 0.1f;
                    footL.X = skirted ? 0.3f : 0.05f; footR.X = 0.4f;
                    footR.Z = -stance; legR.Z = stance; legL.Z = -stance;
                    if (skirted) legL.Y = legR.Y = 0.04f;
                    // (The hand rests on the belly, not in it.)
                    var wrist = new Vector3(0.07f, _m.WaistY + 0.02f, MathF.Max(_m.ChestFront - 0.005f, _m.BellyFront + _m.WristRadius));
                    PlaceArm(1, wrist, new Vector3(1, -0.2f, -0.5f), new Vector3(-0.9f, -0.25f, 0.05f), new Vector3(0, 0, -1));
                    ShapeL = HandShape.Flat;
                    armR.Z = 0.3f; armR.X = 0.05f;
                    Forearm(Bone.ForeR, -1, -0.15f, -0.05f, 0.9f);
                    head.Y = 0.4f; head.X = 0.1f; neck.X = 0.06f;
                    if (pose == PoseKind.Sleep)
                    {
                        hips.X = -MathF.PI / 2;
                        OnSide = false;
                        if (!skirted)
                        {
                            float sc = _m.Scale;
                            float thigh = new Vector2(_j[Bone.ShinL].Y - _j[Bone.LegL].Y, _j[Bone.ShinL].Z - _j[Bone.LegL].Z).Length() * sc;
                            float shank = new Vector2(_j[Bone.FootL].Y - _j[Bone.ShinL].Y, _j[Bone.FootL].Z - _j[Bone.ShinL].Z).Length() * sc;
                            float up = 0.15f;
                            // (On a short bed the knees would stand up like a tent: they turn on their side and draw them up instead.)
                            if (_legRoom < OnSideUnder * (thigh + shank)) { LieOnSide(thigh, shank, phase); break; }
                            for (; up < (Covered ? 1.2f : 1.0f); up += 0.025f)
                            {
                                float rise = thigh * MathF.Sin(up);
                                if (thigh * MathF.Cos(up) + MathF.Sqrt(MathF.Max(0, shank * shank - rise * rise)) < LegRoom) break;
                            }
                            legL.X = -up; legR.X = -up - 0.08f;
                            legL.Y = 0; legR.Y = -0.12f; legR.Z = stance + 0.12f;
                            shinL.X = up * 1.6f; shinR.X = up * 1.6f + 0.15f;
                            footL.X = 0.55f; footR.X = 0.5f; footR.Z = -0.1f;
                            SettleLyingLegs();
                        }
                        else SettleLyingStraight();
                        SettleLyingBack();
                        float deep = MathF.Sin(phase * 0.9f);
                        chest.X += (deep - 1) * 0.011f;
                        spine.X += (deep - 1) * 0.005f;
                    }
                    break;
                }
            case PoseKind.Talk:
                {
                    float beat = MathF.Sin(phase * 0.7f);
                    hips.Z = 0.03f;
                    LegsIn(0.01f, -0.01f);
                    spine.Z = -0.03f;
                    armL.X = -0.06f;
                    Forearm(Bone.ForeL, 1, -0.35f, 0.1f, 0.3f);
                    var S = _j[Bone.ArmR];
                    var wrist = new Vector3(MathF.Abs(S.X) + 0.1f, _m.WaistY - 0.03f + beat * 0.03f, S.Z + 0.22f + beat * 0.02f);
                    PlaceArm(-1, wrist, new Vector3(0.55f, -0.55f, -0.6f), new Vector3(0.75f, -0.2f, 0.62f), new Vector3(-0.2f, 0.9f, 0.35f));
                    ShapeR = HandShape.Open;
                    head.Y = MathF.Sin(phase * 0.45f) * 0.18f;
                    head.X = MathF.Sin(phase * 0.9f) * 0.04f;
                    break;
                }
            case PoseKind.Work:
                {
                    float tap = MathF.Sin(phase * 1.5f);
                    hips.X = 0.07f;
                    legL.X = legR.X = -0.07f;
                    spine.X = 0.03f; chest.X = 0.01f; neck.X = 0.1f; head.X = 0.16f;
                    Vector3 S = _j[Bone.ArmL], E = _j[Bone.ForeL], W = _j[Bone.HandL];
                    float upper = (E - S).Length(), lower = (W - E).Length();
                    float y = S.Y - upper - 0.05f;
                    float z = S.Z + 0.1f + lower * 0.72f;
                    var fingers = new Vector3(-0.3f, 0.1f, 0.95f); var palm = new Vector3(-0.75f, -0.62f, 0.05f);
                    PlaceArm(1, new Vector3(0.155f, y, z), new Vector3(0.35f, -0.5f, -0.8f), fingers, palm);
                    PlaceArm(-1, new Vector3(0.145f, y + 0.01f + tap * 0.012f, z + 0.01f), new Vector3(0.35f, -0.5f, -0.8f), fingers, palm);
                    ShapeL = ShapeR = HandShape.Grip;
                    break;
                }
            default:
                {
                    float sway = MathF.Sin(phase * 0.5f);
                    int w = manner == 3 ? -1 : 1;
                    float roll = (Skirted ? 0.035f : 0.085f) + sway * 0.008f;
                    float hipHalf = MathF.Abs(_j[Bone.LegL].X);
                    hips.Z = w * roll;
                    HipsPos = new Vector3(rest.X + w * 0.028f, rest.Y - hipHalf * MathF.Sin(roll), rest.Z);
                    spine.Z = -w * (0.06f + sway * 0.006f);
                    chest.Z = -w * 0.045f;
                    var (freeLeg, freeShin, freeFoot, bearLeg) = w > 0 ? (legR, shinR, footR, legL) : (legL, shinL, footL, legR);
                    if (w > 0) LegsIn(-roll - 0.008f, -roll - 0.035f);
                    else LegsIn(roll + 0.035f, roll + 0.008f);
                    freeLeg.X = -0.2f;
                    freeShin.X = 0.4f;
                    freeFoot.X = -0.17f;
                    freeLeg.Order = "XZY";
                    freeLeg.Y = -w * 0.16f;
                    bearLeg.Y = w * 0.04f;
                    armL.X = 0.03f + sway * 0.012f;
                    armR.X = 0.02f - sway * 0.012f;
                    if (w > 0) armL.Z += 0.05f; else armR.Z -= 0.05f;
                    head.Y = MathF.Sin(phase * 0.37f) * 0.1f;
                    head.Z = w * 0.06f;
                    neck.X = -0.02f;
                    if (manner == 1)
                    {
                        float y = _m.WaistY - Bone.HipRestDrop;
                        float sideX = (_m.HipReach ?? _m.WaistHalf + (_m.HipHalf - _m.WaistHalf) * 0.45f + 0.012f) + 0.002f;
                        HandOnHip(new Vector3(sideX, y, -0.005f));
                        ShapeL = HandShape.Flat;
                        head.Z = -0.07f;
                        head.Y += 0.12f;
                    }
                    else if (manner == 2)
                    {
                        // (Loose at the side, a little bent: held out with the palm up it asked for something, all the while they stood.)
                        armR.X = -0.03f;
                        foreR.X = -0.42f;
                        handR.X = -0.1f;
                        head.Z = -0.09f;
                        chest.Y = -0.08f;
                    }
                    else if (manner == 3)
                    {
                        foreR.X = -0.35f;
                        head.Z = -0.1f;
                        head.Y -= 0.12f;
                    }
                    break;
                }
        }
    }

    /// <summary>
    /// Lower a "sit" pose onto a seat <paramref name="seat"/> metres above the floor (world metres) and fold
    /// the legs so the soles land on the floor (seatFigure).
    /// </summary>
    public void Seat(float seat)
    {
        HipsPos = new Vector3(HipsPos.X, seat / _m.Scale + _m.SitHeight, HipsPos.Z);
        float hip = _j[0].Y;
        SeatLegs(seat, hip);
        if (LegsUp <= 0) return;
        for (int i = 0; i < 6; i++) _hung[i] = R[Bone.LegL + i].Q;
        LegsAlong(seat / _m.Scale);
        for (int i = 0; i < 6; i++) R[Bone.LegL + i].Q = _hung[i].Slerp(R[Bone.LegL + i].Q, MathF.Min(1, LegsUp));
    }
    readonly Quaternion[] _hung = new Quaternion[6];

    void SeatLegs(float seat, float hip)
    {
        for (int leg = Bone.LegL; leg <= Bone.LegR; leg += Bone.LegR - Bone.LegL)
        {
            int shin = leg + 1, foot = leg + 2;
            float thigh = new Vector2(_j[shin].Y - _j[leg].Y, _j[shin].Z - _j[leg].Z).Length();
            float thighLean = MathF.Atan2(_j[shin].Z - _j[leg].Z, _j[leg].Y - _j[shin].Y);
            float shank = new Vector2(_j[foot].Y - _j[shin].Y, _j[foot].Z - _j[shin].Z).Length();
            float shankLean = MathF.Atan2(_j[foot].Z - _j[shin].Z, _j[shin].Y - _j[foot].Y);
            float ankle = _j[foot].Y;
            float legY = HipsPos.Y + _j[leg].Y - hip;
            float outA = thighLean + 1.5f;
            float drop = legY - thigh * MathF.Cos(outA) - ankle;
            if (drop > shank)
            {
                outA = MathF.Max(MathF.PI / 2 - 0.6f, MathF.Acos(MathF.Min(1, (legY - ankle - shank) / thigh)));
                drop = legY - thigh * MathF.Cos(outA) - ankle;
            }
            float shinOut = MathF.Acos(Math.Clamp(drop / shank, -1, 1));
            R[leg].X = thighLean - outA;
            R[shin].X = shankLean - R[leg].X - shinOut;
        }
    }

    /// <summary>Sitting up in bed: how far the legs lie along the mattress rather than hang from it (0..1).</summary>
    public float LegsUp;

    /// <summary>The thighs a little raised and the heels on the bed, whose top is at <paramref name="top"/> (body units).</summary>
    void LegsAlong(float top)
    {
        for (int leg = Bone.LegL; leg <= Bone.LegR; leg += Bone.LegR - Bone.LegL)
        {
            int shin = leg + 1, foot = leg + 2;
            Vector3 t = _j[shin] - _j[leg], s = _j[foot] - _j[shin];
            float thigh = new Vector2(t.Y, t.Z).Length(), thighLean = MathF.Atan2(t.Z, -t.Y);
            float shank = new Vector2(s.Y, s.Z).Length(), shankLean = MathF.Atan2(s.Z, -s.Y);
            // (On a short bed the knees come up until the feet are on it.)
            float room = LegRoom > 0 ? LegRoom / _m.Scale : float.MaxValue, raised = 0.3f, down;
            while (true)
            {
                float knee = HipsPos.Y + _j[leg].Y - _j[0].Y + thigh * MathF.Sin(raised);
                // (The heel sticks out behind the ankle by about as much as the ankle stands over the ground.)
                down = MathF.Asin(Math.Clamp((knee - top - 0.75f * _j[foot].Y) / shank, 0, 0.98f));
                if (raised >= 1.1f || thigh * MathF.Cos(raised) + shank * MathF.Cos(down) <= room) break;
                raised += 0.04f;
            }
            R[leg].X = thighLean - (MathF.PI / 2 + raised);
            R[shin].X = shankLean - R[leg].X - (MathF.PI / 2 - down);
            R[foot].X = 0.35f;
        }
    }

    /// <summary>With less room than this share of a leg, a sleeper lies on their side.</summary>
    const float OnSideUnder = 0.96f;
    /// <summary>The side they turn to: 1 their left, -1 their right.</summary>
    public int Toward = 1;
    float[]? _lieSide;

    /// <summary>
    /// Asleep on one side, the knees drawn up as far as the bed is short: the lower leg flat on it, the upper on that, the
    /// lower hand by the pillow and the upper before the belly. The hips are turned as one with the back; the spine, and
    /// the neck to the pillow, bend sideways until the shoulder and the head lie down too. Lengths in metres.
    /// </summary>
    void LieOnSide(float thigh, float shank, float phase)
    {
        int s = Toward;
        OnSide = true;
        R[Bone.Hips].Q = new Quaternion(Vector3.Right, -MathF.PI / 2) * new Quaternion(Vector3.Up, MathF.PI / 2 * s);
        float t = 0, hip = 0, bend = 0;
        for (; t <= 1; t += 0.04f)
        {
            hip = Mathf.Lerp(0.65f, 1.5f, t); bend = Mathf.Lerp(1.1f, 2.4f, t);
            if (thigh * MathF.Cos(hip) + shank * MathF.Cos(hip - bend) < LegRoom) break;
        }
        for (int i = 0; i < 2; i++)
        {
            bool lower = i == 0;
            int side = lower ? s : -s, leg = side > 0 ? Bone.LegL : Bone.LegR;
            float h = hip + (lower ? 0 : 0.12f), k = bend + (lower ? 0 : 0.1f);
            // Each knee's height over the bed: the lower on it, the upper on the lower.
            float knee = 0.72f * _m.ThighRadius, from = MathF.Abs(_j[leg].X), half = _m.SeatHalf, high = lower ? half - from : half + from, want = lower ? knee : 3 * knee;
            // (The legs lean outward as they are made: down in the lower one, up in the upper.)
            float down1 = lower ? 1 : -1, lean = (MathF.Abs(_j[leg + 1].X) - from) * down1, shin = (MathF.Abs(_j[leg + 2].X) - MathF.Abs(_j[leg + 1].X)) * down1;
            float drop = MathF.Asin(Math.Clamp((high - lean - want) / (thigh / _m.Scale), -0.3f, 0.5f)), at = high - lean - MathF.Sin(drop) * thigh / _m.Scale;
            // The foot too: the lower on the bed, the upper on that. The thigh turns about itself for the shin to come down to it.
            float ankle = _m.AnkleRadius, down = (at - shin - (lower ? 2.9f * ankle : 3.9f * ankle)) / (shank / _m.Scale);
            float phi = drop * s / MathF.Max(0.5f, MathF.Sin(h));
            float u = MathF.Sin(k) * MathF.Cos(phi), w = MathF.Sin(k) * MathF.Cos(h) * MathF.Sin(phi), c = MathF.Cos(k) * MathF.Sin(h) * MathF.Sin(phi) - down * s;
            float twist = MathF.Asin(Math.Clamp(c / MathF.Sqrt(u * u + w * w), -1, 1)) - MathF.Atan2(w, u);
            R[leg].Q = new Quaternion(Vector3.Up, phi) * new Quaternion(Vector3.Right, -h) * new Quaternion(Vector3.Up, twist);
            R[leg + 1].Q = new Quaternion(Vector3.Right, k);
            R[leg + 2].Q = new Quaternion(Vector3.Right, 0.45f);
        }
        float shoulder = MathF.Abs(_j[Bone.ArmL].X), chin = _m.ShoulderY;
        PlaceArm(s, new Vector3(shoulder - 0.05f, chin + 0.06f, _m.ChestFront + 0.16f), new Vector3(0.1f, -1, 0.35f), new Vector3(-0.1f, 1, 0.1f), new Vector3(-1, 0, 0));
        PlaceArm(-s, new Vector3(-_m.SeatHalf + 0.06f, _m.WaistY + 0.12f, _m.ChestFront + 0.12f), new Vector3(-0.1f, -1, 0), new Vector3(-0.35f, 0.35f, 1), new Vector3(-1, 0, 0.1f));
        ShapeL = ShapeR = HandShape.Relaxed;
        R[Bone.Head].X = 0.12f; R[Bone.Neck].X = 0.08f; R[Bone.Spine].X = 0.1f; R[Bone.Chest].X = 0.08f;
        if (Sets is null || Sets.Seat.Empty || Sets.Back.Empty || Sets.Head.Empty) return;
        BoneRot spine = R[Bone.Spine], chest = R[Bone.Chest], neck = R[Bone.Neck], head = R[Bone.Head];
        float over = float.IsNaN(Pillow) ? 0.05f : Pillow;
        if (_lieSide is null || _lieSide[2] != over || _lieSide[3] != s)
        {
            var g0 = Sets;
            float Gap(PointSet set, float off) { var g = Frames(); return set.Lowest(g, _j).Y - g0.Side.Lowest(g, _j).Y - off; }
            float back = LieSolve.Root(a => { spine.Z = chest.Z = a / 2; return Gap(g0.Back, 0.004f); }, -0.3f, 0.3f);
            spine.Z = chest.Z = back / 2;
            float nod = LieSolve.Root(a => { neck.Z = a * 0.6f; head.Z = a * 0.4f; return Gap(g0.Head, over); }, -0.8f, 0.8f);
            _lieSide = [back, nod, over, s];
        }
        float breath = MathF.Sin(phase * 0.9f) - 1;
        spine.Z = chest.Z = _lieSide[0] / 2; neck.Z = _lieSide[1] * 0.6f; head.Z = _lieSide[1] * 0.4f;
        chest.X += breath * 0.011f; spine.X += breath * 0.005f;
    }

    /// <summary>
    /// Two-bone leg IK: put the ankle of a leg at <paramref name="ankle"/> (skeleton space, body units), starting from
    /// the leg as the pose has it: the knee keeps its own plane and the foot its turn in the world, so an ankle put
    /// where it already is changes nothing, and a hold that begins or ends with none does so unseen. (Worked out afresh with the
    /// knee straight ahead, every hold turned the knee at once.)
    /// </summary>
    public void PlaceFoot(int side, Vector3 ankle)
    {
        int leg = side > 0 ? Bone.LegL : Bone.LegR, shin = side > 0 ? Bone.ShinL : Bone.ShinR, foot = side > 0 ? Bone.FootL : Bone.FootR;
        var g = Frames();
        Vector3 H = g[leg].Origin, K = g[shin].Origin, A = g[foot].Origin;
        float upper = (K - H).Length(), lower = (A - K).Length(), full = upper + lower;
        Vector3 was = A - H, to = ankle - H;
        float d0 = was.Length(), d1 = to.Length();
        if (d0 < 1e-4f || d1 < 1e-4f) return;
        was /= d0; to /= d1;
        // Toward full stretch it gives way softly: a knee snapped straight, or out of it, is a jolt.
        float ease = full * 0.03f, from = full - ease;
        float Soft(float d) => d <= from ? d : from + ease * (1 - MathF.Exp(-(d - from) / ease));
        float reach = Math.Clamp(Soft(d1) + d0 - Soft(d0), MathF.Abs(upper - lower) + 0.01f, full * 0.9999f);
        // The knee's own way out of the line from hip to ankle (the thigh's front, when it is all but straight).
        var bend = K - H; bend -= was * bend.Dot(was);
        if (bend.LengthSquared() < 1e-8f) { bend = g[leg].Basis.Z; bend -= was * bend.Dot(was); }
        var swing = new Quaternion(was, to);
        var pole = (swing * bend).Normalized();
        float along = (upper * upper - lower * lower + reach * reach) / (2 * reach);
        var knee = to * along + pole * MathF.Sqrt(MathF.Max(0, upper * upper - along * along));
        var qLeg = new Quaternion((swing * (K - H)).Normalized(), knee.Normalized()) * swing;
        var qShin = new Quaternion((qLeg * (A - K)).Normalized(), (to * reach - knee).Normalized()) * qLeg;
        Quaternion hips = g[Bone.Parent[leg]].Basis.GetRotationQuaternion(), legWas = g[leg].Basis.GetRotationQuaternion(), shinWas = g[shin].Basis.GetRotationQuaternion(), footWas = g[foot].Basis.GetRotationQuaternion();
        Quaternion legNow = (qLeg * legWas).Normalized(), shinNow = (qShin * shinWas).Normalized();
        R[leg].Q = (hips.Inverse() * legNow).Normalized();
        R[shin].Q = (legNow.Inverse() * shinNow).Normalized();
        R[foot].Q = (shinNow.Inverse() * footWas).Normalized();
    }

    /// <summary>A hand that carries something in front (1 left, -1 right, 0 none): set by the person each frame.</summary>
    public int CarrySide;

    /// <summary>The carrying hand closes round an upright handle (an umbrella) instead of lying palm up.</summary>
    public bool CarryGrip;

    /// <summary>
    /// The forearm level in front at the waist, palm up, the elbow at the side: how a plate or an open
    /// book is carried. Laid over whatever the clip did with that arm.
    /// </summary>
    void CarryFront(int side)
    {
        int fore = side > 0 ? Bone.ForeL : Bone.ForeR, hand = side > 0 ? Bone.HandL : Bone.HandR;
        var elbow = _j[fore];
        float lower = (_j[hand] - elbow).Length();
        // (Directions for the left side; PlaceArm mirrors them.)
        if (CarryGrip)
        {
            var held = new Vector3(MathF.Abs(elbow.X) - 0.05f, elbow.Y + 0.1f, elbow.Z + lower * 0.85f);
            PlaceArm(side, held, new Vector3(0.4f, -0.6f, -1), new Vector3(-0.2f, 0.12f, 1), new Vector3(-1, 0, -0.2f));
            if (side > 0) ShapeL = HandShape.Grip; else ShapeR = HandShape.Grip;
            return;
        }
        var wrist = new Vector3(MathF.Abs(elbow.X) - 0.05f, elbow.Y + 0.03f, elbow.Z + lower * 0.95f);
        PlaceArm(side, wrist, new Vector3(0.4f, -0.4f, -1), new Vector3(-0.25f, 0.05f, 1), new Vector3(0, 1, 0.05f));
    }

    /// <summary>What is carried in front, laid over the pose (once a frame, before the figure is stood on its feet).</summary>
    public void CarryProp()
    {
        if (Cradle) { CradleArm(1); CradleArm(-1); }
        else if (CarrySide != 0) CarryFront(CarrySide);
    }

    /// <summary>Something held in both arms against the body (a baby).</summary>
    public bool Cradle;

    /// <summary>One forearm across the front under what is held, palm up: the left a little higher, where the head lies.</summary>
    void CradleArm(int side)
    {
        int fore = side > 0 ? Bone.ForeL : Bone.ForeR, hand = side > 0 ? Bone.HandL : Bone.HandR;
        var elbow = _j[fore];
        float lower = (_j[hand] - elbow).Length();
        var wrist = new Vector3(side > 0 ? 0.03f : 0.05f, elbow.Y + (side > 0 ? 0.07f : 0.05f), elbow.Z + lower * 0.62f);
        PlaceArm(side, wrist, new Vector3(0.6f, -0.5f, -0.6f), new Vector3(-1, 0.05f, 0.25f), new Vector3(0, 1, -0.15f));
    }

    /// <summary>Write the pose into a skeleton (bone poses: rest translation, the turn; the hips' position).</summary>
    public void Apply(Skeleton3D sk)
    {
        for (int b = 0; b < Bone.Count; b++) sk.SetBonePoseRotation(b, R[b].Q);
        sk.SetBonePosePosition(0, HipsPos);
    }
}

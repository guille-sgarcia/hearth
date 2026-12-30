using System;
using Godot;
using Hearth.Anim;
using Num = System.Numerics.Vector3;

namespace Hearth.People;

/// <summary>
/// Two bodies at one touch (<see cref="PairAct"/>): one clock, where each stands for it, how each bends, and each hand
/// brought by its own arm to a place on the other's body as that is posed. Everything is measured from the two
/// bodies, so any two builds meet. Whoever draws the two asks <see cref="Place"/> where to stand them, steps this
/// once a frame before them, and lets go of it when it is <see cref="Done"/>.
/// </summary>
public sealed class Touch
{
    public readonly PairAct Act;
    readonly Puppet[] _who;
    /// <summary>Seconds since the step in began, and how long they stay together.</summary>
    public float Time { get; private set; }
    float _seconds;
    public bool Done => Time >= Act.In + _seconds + Act.Out || !Alive;
    /// <summary>One of them has other business (gone, asleep, walking off): let go at once.</summary>
    public bool Alive = true;

    Vector2 _along; // from the lead to the other, as they stood
    bool _begun;
    // What the lips still want: nearer (each), lower (the taller), across.
    float _near, _drop, _slide;

    public Touch(PairAct act, Puppet lead, Puppet other)
    {
        Act = act; _who = [lead, other]; _seconds = act.Seconds;
        lead.Touch = other.Touch = this;
    }

    public int RoleOf(Puppet p) => p == _who[0] ? 0 : 1;
    public Puppet Partner(Puppet p) => _who[1 - RoleOf(p)];
    public float Close => _begun ? Act.Close(Time, _seconds) : 0;
    /// <summary>Seconds from when they came together.</summary>
    float Here => Time - Act.In;

    /// <summary>End it from where it is: they step back from here.</summary>
    public void End()
    {
        if (Here < 0) { Alive = false; return; }
        if (Here < _seconds) _seconds = Here;
    }

    /// <summary>Let both go (they are drawn on their own again).</summary>
    public void Release() { foreach (var p in _who) if (p.Touch == this) p.Touch = null; }

    static float Size(Puppet p) => p.Plan.Marks.Scale;
    static float Front(Puppet p) => MathF.Max(p.Plan.Marks.ChestFront, p.Plan.Marks.BellyFront) * Size(p) + 0.012f;
    static float Shoulders(Puppet p) => p.Plan.Marks.ShoulderY * Size(p);
    float Taller => Shoulders(_who[0]) - Shoulders(_who[1]);

    /// <summary>
    /// One frame on. <paramref name="keep"/>: the sim still has them at it, so a held touch goes on.
    /// </summary>
    public void Step(float dt, bool keep = false)
    {
        Time += dt;
        if (Act.Held && keep && Here > _seconds - 0.6f && Here < _seconds) _seconds = Here + 0.6f;
        if (!Act.Lips || Close < 0.6f || dt <= 0) { if (Here > _seconds) { float k = MathF.Exp(-dt / 0.12f); _near *= k; _drop *= k; _slide *= k; } return; }
        if (Here > _seconds) { float k = MathF.Exp(-dt / 0.12f); _near *= k; _drop *= k; _slide *= k; return; }
        // The lips are looked at as they were last drawn, and what is between them is closed a share at a time.
        Vector3 a = Lips(_who[0]), b = Lips(_who[1]), gap = b - a;
        var way = new Vector3(_along.X, 0, _along.Y); var left = new Vector3(_along.Y, 0, -_along.X);
        float share = 1 - MathF.Exp(-dt / 0.14f);
        _near = Math.Clamp(_near + (gap.Dot(way) - 0.012f) * 0.5f * share, -0.2f, 0.26f);
        _slide = Math.Clamp(_slide + gap.Dot(left) * 0.5f * share, -0.06f, 0.06f);
        _drop = Math.Clamp(_drop + gap.Y * share * 0.8f, -0.45f, 0.45f);
    }

    static Vector3 Lips(Puppet p) => p.Skeleton * (p.Posing.Frames()[Bone.Head] * (p.Posing.Mouth - p.Plan.Joints[Bone.Head]));

    /// <summary>
    /// Where to stand one of them now, given where both would stand of themselves (<paramref name="mine"/> with its heading, and <paramref name="theirs"/>).
    /// </summary>
    public (Vector2 At, float Yaw) Place(Puppet p, Vector2 mine, float yaw, Vector2 theirs)
    {
        int role = RoleOf(p), sign = role == 0 ? 1 : -1;
        if (!_begun)
        {
            var to = (theirs - mine) * sign;
            _along = to.LengthSquared() > 1e-4f ? to.Normalized() : new Vector2(MathF.Sin(yaw), MathF.Cos(yaw)) * sign;
            _begun = true;
        }
        float c = Close;
        var middle = (mine + theirs) / 2;
        if (Act.Beside)
        {
            // (Their hips meet; both face as the lead does.)
            if (role == 1 && _facing is null) return (mine, yaw);
            var ahead = new Vector2(MathF.Sin(_facing ?? yaw), MathF.Cos(_facing ?? yaw)); if (role == 0) _facing ??= yaw;
            var left = new Vector2(ahead.Y, -ahead.X);
            float apart = Half(_who[0]) + Half(_who[1]) + Act.Gap;
            var lead = role == 0 ? mine : theirs;
            return (mine.Lerp(role == 0 ? lead : lead + left * apart, c), yaw + Turned(yaw, _facing ?? yaw) * c);
        }
        float gap = Front(_who[0]) + Front(_who[1]) + Act.Gap;
        // (Two of very different heights do not meet front to front.)
        if (!Act.Lips && !Act.Lifts) gap += MathF.Max(0, MathF.Abs(Taller) - 0.3f) * 0.35f;
        if (Act.Lifts) gap = Mathf.Lerp(gap + 0.12f, Front(_who[0]) * 0.55f + Front(_who[1]) * 0.75f, Mixer<int>.Smooth(Lifted));
        gap -= _near * 0.9f;
        var side = new Vector2(_along.Y, -_along.X) * -sign; // (each one's own right)
        var stand = middle - _along * (sign * gap / 2) + side * Act.Aside + new Vector2(_along.Y, -_along.X) * (_slide * sign);
        if (Act.Knock > 0 && role == 1)
        {
            float t = Here - Act.KnockAt;
            if (t > 0) stand += _along * (Act.Knock * (1 - MathF.Exp(-t / 0.13f)));
        }
        if (Act.Lifts)
        {
            // Whoever carries goes where they would; the one carried goes with them, turned to them, wherever that is.
            var lead = _who[0];
            if (role == 0) return (mine, yaw + Turned(yaw, MathF.Atan2(_along.X, _along.Y)) * MathF.Min(1, c * 2) * (1 - Mixer<int>.Smooth(Lifted)));
            var ahead = new Vector2(lead.Root.Basis.Z.X, lead.Root.Basis.Z.Z).Normalized();
            if (Lifted > 0.02f) _along = _along.Slerp(ahead, Mixer<int>.Smooth(Lifted)).Normalized();
            // (The follower's own filter runs seven hundredths of a second behind.)
            stand = new Vector2(lead.Motion.X, lead.Motion.Z) + new Vector2(lead.Motion.Vx, lead.Motion.Vz) * 0.07f + _along * gap;
        }
        var toward = _along * sign;
        return (mine.Lerp(stand, c), yaw + Turned(yaw, MathF.Atan2(toward.X, toward.Y)) * MathF.Min(1, c * 2));
    }
    float? _facing;

    static float Half(Puppet p) => MathF.Max(p.Plan.Marks.HipHalf, p.Plan.Marks.SeatHalf) * Size(p) + 0.012f;
    static float Turned(float from, float to) { float d = to - from; return d - MathF.Floor((d + MathF.PI) / MathF.Tau) * MathF.Tau; }

    // ------------------------------------------------------------ carrying

    /// <summary>How far off the ground the child is (0..1).</summary>
    public float Lifted => !Act.Lifts ? 0 : Mixer<int>.Smooth((Here - 0.35f) / 0.9f) * Mixer<int>.Smooth(1 - (Here - _seconds + 0.5f) / 0.8f);

    /// <summary>
    /// For the one who is lifted: the floor to stand them on over <paramref name="floor"/>, and whether to be sat in the
    /// arms (with the seat's height over that floor) rather than hang in the hands.
    /// </summary>
    public (float Rise, bool Sat, float Seat) Carried(Puppet p)
    {
        if (!Act.Lifts || RoleOf(p) != 1) return (0, false, 0);
        float up = Lifted, s = Size(p);
        // Their seat on the crook of an arm at the lead's waist.
        float seat = _who[0].Plan.Marks.WaistY * Size(_who[0]) - 0.10f, stood = (p.Plan.Joints[Bone.Hips].Y - p.Plan.Marks.SitHeight) * s;
        // (Sat from the moment they leave the ground, at the height they stood: the legs hang, then close round the waist.)
        return up < 0.02f ? (0, false, 0) : (0, true, Mathf.Lerp(stood, seat, up));
    }

    // ------------------------------------------------------------ the bodies

    /// <summary>The bend of the body for the touch, laid over the pose: from <see cref="Animator"/>, with its other layers.</summary>
    internal void Bend(Puppet p, PoseDelta into)
    {
        int role = RoleOf(p); var part = Act.Role(role); float c = Close, s = Size(p);
        if (c <= 1e-3f) return;
        // The taller comes down to the other: at the knees, and over from the hips as far as that is much.
        float over = role == 0 ? Taller : -Taller, down = MathF.Max(0, over - Act.Let) * Act.Level;
        if (Act.Lifts) down *= role == 0 ? 1 - Mixer<int>.Smooth((Here - 0.45f) / 0.7f) + Mixer<int>.Smooth((Here - _seconds + 0.45f) / 0.4f) * Mixer<int>.Smooth(1 - (Here - _seconds) / Act.Out) : 0;
        if (Act.Lips) { float low = role == 0 ? _drop : -_drop; down = MathF.Max(0, -low) * 1.0f; into[Rig.Head, 0] += low > 0 ? -low * 0.9f : -low * 0.7f; }
        float leg = (p.Plan.Joints[Bone.LegL].Y - p.Plan.Joints[Bone.FootL].Y) * s, knees = MathF.Min(down * (Act.Lips ? 0.25f : 0.62f), leg * 0.5f), bow = (down - knees) / (0.55f * s);
        into.Hy -= knees / s * c;
        into.Hz -= (knees * 0.25f + (bow + part.Lean) * 0.10f * s) / s * c;
        float lean = (part.Lean + MathF.Min(0.6f, bow)) * c;
        // (Eased by its own envelope near the step in: a lean that began with the first step tipped them over.)
        into[Rig.Hips, 0] += lean * 0.45f; into[Rig.LegL, 0] -= lean * 0.45f; into[Rig.LegR, 0] -= lean * 0.45f;
        into[Rig.Spine, 0] += lean * 0.35f; into[Rig.Chest, 0] += lean * 0.2f;
        into[Rig.Neck, 0] += part.Bow * 0.4f * c - lean * 0.25f; into[Rig.Head, 0] += part.Bow * 0.6f * c;
        into[Rig.Neck, 1] += part.Turn * 0.4f * c; into[Rig.Head, 1] += part.Turn * 0.6f * c;
        into[Rig.Neck, 2] -= part.Tilt * 0.35f * c; into[Rig.Head, 2] -= part.Tilt * 0.65f * c;
        into[Rig.Spine, 2] -= part.Side * 0.5f * c; into[Rig.Chest, 2] -= part.Side * 0.5f * c;
        if (Act.Sway > 0)
        {
            float w = MathF.Sin(MathF.Max(0, Here) * 1.7f) * (role == 0 ? 1 : -1) * Act.Sway * c * Mixer<int>.Smooth(Here / 1.2f);
            into.Hx += w / s; into[Rig.Spine, 2] += w * 1.2f;
        }
        if (Act.Knock > 0 && role == 1)
        {
            // Thrown back: the chest first, the arms and the head after it, and a step to catch it.
            float t = Here - Act.KnockAt;
            if (t > 0)
            {
                float hit = t / 0.09f * MathF.Exp(1 - t / 0.09f), after = t / 0.22f * MathF.Exp(1 - t / 0.22f);
                into[Rig.Chest, 0] -= 0.22f * hit; into[Rig.Spine, 0] -= 0.24f * after; into[Rig.Head, 0] += 0.28f * hit - 0.1f * after;
                into[Rig.ArmL, 0] -= 0.75f * after; into[Rig.ArmR, 0] -= 0.6f * after; into[Rig.ArmL, 2] += 0.5f * after; into[Rig.ArmR, 2] -= 0.55f * after;
                into[Rig.ForeL, 0] -= 0.6f * after; into[Rig.ForeR, 0] -= 0.7f * after;
                into.Hy -= 0.035f * after / s;
            }
        }
        if (Act.Lifts && role == 1)
        {
            // Knees either side of the waist that carries them; both arms up for it before that.
            float sat = Lifted, up = Mixer<int>.Smooth((Time - 0.1f) / 0.5f) * (1 - sat);
            into[Rig.LegL, 2] += 0.55f * sat; into[Rig.LegR, 2] -= 0.55f * sat; into[Rig.ShinL, 0] += 0.25f * sat; into[Rig.ShinR, 0] += 0.25f * sat;
            into[Rig.ArmL, 0] -= 2.2f * up; into[Rig.ArmR, 0] -= 2.2f * up;
        }
    }

    /// <summary>The hands, once the body is posed and before it is cleared of itself.</summary>
    internal void Reach(Puppet p)
    {
        int role = RoleOf(p); var part = Act.Role(role);
        if (!_begun) return;
        float t = Here;
        foreach (var hand in part.Hands)
        {
            // (A held touch keeps its hands till the end of it, whatever the clip said.)
            float at = _seconds > Act.Seconds || t > _seconds ? t - (_seconds - Act.Seconds) : t;
            float w = hand.Weight(t < hand.To && t < _seconds ? t : at);
            if (w <= 1e-3f) continue;
            Aim(p, role, hand, w, t);
        }
        if (Act.Lifts && role == 0 && t < 1.0f)
        {
            // Into the armpits first, to lift by.
            float w = Mixer<int>.Smooth((t + 0.45f) / 0.45f) * Mixer<int>.Smooth((1.0f - t) / 0.3f);
            foreach (int side in new[] { 1, -1 })
                Aim(p, role, new PairHand(side, On.Armpit, Num.Zero, new Num(0.5f, 0.15f, -0.85f), new Num(1, 0, 0), new Num(0.7f, -0.8f, 0), 0, 9), w, t);
        }
    }

    void Aim(Puppet p, int role, PairHand hand, float w, float t)
    {
        var q = Partner(p); var m = q.Plan.Marks; var j = q.Plan.Joints;
        float s = hand.Side;
        // The point on the other's skin, which way is up and out there, and which way across goes on past the middle.
        // (Face to face my left hand comes to their right side, and across runs to their left; beside them it is the other way about.)
        float across = (Act.Beside ? -s : s) * hand.Near;
        int bone; Vector3 rest; var x = new Vector3(across, 0, 0); var outward = Vector3.Forward; // (Godot's forward is -z: out of the back)
        switch (hand.Place)
        {
            case On.BackHigh: bone = Bone.Chest; rest = new Vector3(0, m.ShoulderY - 0.11f, -m.ChestBack); break;
            case On.BackLow: bone = Bone.Spine; rest = new Vector3(0, m.WaistY + 0.09f, -m.ChestBack * 0.92f); break;
            case On.Shoulder: bone = Bone.Chest; rest = new Vector3(-across * (m.Shoulder.X - 0.01f), m.ShoulderY + 0.012f, m.Shoulder.Z); outward = Vector3.Up; break;
            case On.UpperArm: bone = across > 0 ? Bone.ArmR : Bone.ArmL; rest = Mirror(m.Shoulder.Lerp(m.Elbow, 0.45f), -across) + Mirror(new Vector3(m.ArmRadius * 0.8f, m.ArmRadius * 0.5f, 0), -across); outward = Vector3.Right * -across; break;
            case On.Cheek: bone = Bone.Head; rest = new Vector3(-across * 0.058f * Style.Head, q.Posing.Mouth.Y + 0.022f, q.Posing.Mouth.Z - 0.055f); outward = Vector3.Right * -across; break;
            case On.Chest: bone = Bone.Chest; rest = new Vector3(-across * 0.085f, m.ShoulderY - 0.13f, m.ChestFront); outward = Vector3.Back; break;
            case On.Waist: bone = Bone.Spine; rest = new Vector3(-across * m.WaistHalf, m.WaistY, 0); outward = Vector3.Right * -across; break;
            case On.Armpit: bone = Bone.Chest; rest = new Vector3(-across * m.ChestHalf, m.ShoulderY - 0.13f, 0); outward = Vector3.Right * -across; break;
            case On.Seat: bone = Bone.Hips; rest = new Vector3(-across * 0.03f, m.HipY - 0.09f, -m.ChestBack * 0.8f); outward = Vector3.Down; break;
            default: Between(p, role, hand, w, t); return;
        }
        var g = q.Posing.Frames();
        var frame = q.Skeleton * g[bone];
        // (Limb bones rest turned as the body does: a place on them is carried by the bone's own turn.)
        var turn = frame.Basis.Orthonormalized();
        Vector3 Dir(Num v) => turn * new Vector3(v.X * x.X, v.Y, v.Z);
        var cloth = 0.012f;
        var at = frame * (rest - j[bone]) + Dir(new Num(hand.At.X, hand.At.Y, 0)) * 1f + turn * outward * (cloth + hand.At.Z) + Dir(hand.Along) * hand.Shift(t) - new Vector3(_along.X, 0, _along.Y) * ((role == 0 ? 1 : -1) * hand.Back(t));
        Vector3 palm = Dir(hand.Palm), fingers = Dir(hand.Fingers);
        Put(p, hand, at, fingers, palm, w);
    }

    static Vector3 Mirror(Vector3 v, float side) => new(v.X * side, v.Y, v.Z);

    /// <summary>A hand that meets the other's in the space between them.</summary>
    void Between(Puppet p, int role, PairHand hand, float w, float t)
    {
        Puppet a = _who[0], b = _who[1];
        Vector3 ga = (a.Space * a.Root).Origin, gb = (b.Space * b.Root).Origin;
        // (Halfway between the two fronts, not the two middles: a slighter body stands nearer.)
        var ahead = new Vector3(_along.X, 0, _along.Y) * (role == 0 ? 1 : -1); var left = new Vector3(ahead.Z, 0, -ahead.X);
        var middle = (ga + gb) / 2 + new Vector3(_along.X, 0, _along.Y) * ((Front(a) - Front(b)) / 2);
        float low = MathF.Min(Shoulders(a), Shoulders(b));
        // (Heights are drawn for grown shoulders.)
        float size = low / 1.38f;
        middle.Y = MathF.Max(ga.Y, gb.Y) + low;
        Vector3 Dir(Num v) => left * (v.X * hand.Side) + Vector3.Up * v.Y + ahead * v.Z;
        // (Where the two hands are hand in hand they are one's left and the other's right: the same side of the line.)
        var at = middle + left * (hand.At.X * hand.Side) + Vector3.Up * (hand.At.Y * size) + ahead * hand.At.Z + Dir(hand.Along) * hand.Shift(t) - new Vector3(_along.X, 0, _along.Y) * ((role == 0 ? 1 : -1) * hand.Back(t));
        Put(p, hand, at, Dir(hand.Fingers), Dir(hand.Palm), w);
    }

    /// <summary>Bring the palm of a hand to a point of the world.</summary>
    static void Put(Puppet p, PairHand hand, Vector3 at, Vector3 fingers, Vector3 palm, float w)
    {
        var inv = p.Skeleton.AffineInverse(); var turn = inv.Basis.Orthonormalized();
        fingers = (turn * fingers).Normalized(); palm = (turn * palm).Normalized();
        palm = (palm - fingers * palm.Dot(fingers)).Normalized();
        // The wrist is a palm's length behind the point, and as far off it as a hand is thick.
        var wrist = inv * at - fingers * 0.075f - palm * 0.022f;
        p.Posing.ReachTo(hand.Side, wrist, fingers, palm, hand.Elbow, w, hand.Shape);
    }

    // ------------------------------------------------------------ the face

    /// <summary>The face for the moment, and whether the eyes are on the other.</summary>
    public (string Face, bool Watches) Mien(Puppet p)
    {
        var part = Act.Role(RoleOf(p)); float t = Here;
        return t < -0.2f ? (part.Before, true) : t > _seconds + 0.1f ? (part.After, true) : (part.Face, part.Watches);
    }
}

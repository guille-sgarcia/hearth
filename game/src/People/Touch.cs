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
    /// <summary>What the sim had them at when this began (null: put to it by hand, <see cref="Animator"/> or a play script).</summary>
    public (string Kind, double Stamp)? Asked;
    /// <summary>Seconds since the step in began, and how long they stay together.</summary>
    public float Time { get; private set; }
    float _seconds;
    public bool Done => Time >= Act.In + _seconds + Act.Out + MathF.Max(Act.Lead.Late, Act.Other.Late) || !Alive;
    /// <summary>One of them has other business (gone, asleep, walking off): let go at once.</summary>
    public bool Alive = true;

    Vector2 _along; // from the lead to the other, as they stood
    Vector2 _axis;  // (the same, before they go round each other)
    readonly (Vector2 At, float Yaw)?[] _from = new (Vector2, float)?[2], _drawn = new (Vector2, float)?[2];
    readonly Vector2?[] _line = new Vector2?[2];
    // One this came straight out of: its arms and its lean go as this one's come.
    Touch? _was;
    bool _begun;
    // What the lips still want: nearer (each), lower (the taller), across.
    float _near, _drop, _slide;
    // (They step in to a hand's breadth short of it, and what is measured brings them the rest of the way; and back out by the same: stepped
    // straight in, two heads were eight centimetres in each other on the way.)
    float Off => Act.Cheeks ? -0.26f : Act.Lips ? Brow ? -0.52f : -0.40f : 0;

    /// <summary>
    /// May these two be drawn at this? What is romantic, only when both are grown (<see cref="Hearth.Core.Sim.Touches.AgesAllow"/>). It is asked by
    /// everybody who puts two at a touch, and once more here, so there is no way to one past it.
    /// </summary>
    public static bool May(PairAct act, Puppet lead, Puppet other) => lead != other && Hearth.Core.Sim.Touches.AgesAllow(act.Id, lead.Grown, other.Grown);

    public Touch(PairAct act, Puppet lead, Puppet other)
    {
        if (!May(act, lead, other)) throw new ArgumentException($"a {act.Id} is not for these two");
        Act = act; _who = [lead, other]; _seconds = act.Seconds; _near = Off;
        lead.Touch = other.Touch = this;
    }

    /// <summary>Straight from one touch into another (hands held, then a kiss): from where they are, not by way of where each came from.</summary>
    public Touch(PairAct act, Puppet lead, Puppet other, Touch from) : this(act, lead, other)
    {
        for (int i = 0; i < 2; i++) _from[i] = from._drawn[from.RoleOf(_who[i])];
        from._was = null; _was = from; _after = from.Number; _near = MathF.Max(Off, -0.22f); // (they stand near already)
    }

    /// <summary>One of the two has another body from now on: it goes on with that one, from where it is.</summary>
    public void TakeOver(Puppet old, Puppet now)
    {
        _was?.TakeOver(old, now);
        for (int i = 0; i < 2; i++) if (_who[i] == old) _who[i] = now;
        if (old.Touch == this) old.Touch = null;
        now.Touch = this;
        // (Somebody who may not be at it is not put there by a change of clothes either.)
        if (!May(Act, _who[0], _who[1])) Alive = false;
    }

    /// <summary>How often this has been cut short: what it asks of the two is then not what it was a moment ago (<see cref="Unbroken"/>).</summary>
    public int Cuts { get; private set; }
    /// <summary>Which arms of theirs have just changed the way round they go to the other.</summary>
    public (bool Left, bool Right) Turns(Puppet p) { int o = RoleOf(p) * 2; return (_round[o]?.Took() == true, _round[o + 1]?.Took() == true); }

    /// <summary>This came straight out of that one.</summary>
    public bool Follows(long number) => _after == number;
    // (By number: one that kept the one before it kept all there had ever been.)
    readonly long _after = -1;
    /// <summary>Which this is of all there have been, from 1: whoever was at it remembers that, and not the touch itself, which would stay in memory with them.</summary>
    public readonly long Number = System.Threading.Interlocked.Increment(ref _made);
    static long _made;

    public int RoleOf(Puppet p) => p == _who[0] ? 0 : 1;
    public Puppet Partner(Puppet p) => _who[1 - RoleOf(p)];
    public float Close => _begun ? Act.Close(Time, _seconds) : 0;
    /// <summary>The same for one of them, who is a little behind the other.</summary>
    float CloseOf(int role) => _begun ? Act.Close(Time - Act.Role(role).Late, _seconds) : 0;
    /// <summary>Seconds from when they came together.</summary>
    float Here => Time - Act.In;

    /// <summary>End it from where it is: they step back from here.</summary>
    public void End()
    {
        if (_ended || Here >= _seconds) return;
        _ended = true; Cuts++;
        // (Still stepping in: back out from as near as they got.)
        if (Here < 0) { Time = Act.In + Act.Out * (1 - Time / Act.In); _seconds = 0; _never = true; return; }
        // (A child in the arms is set down first. One who is not up yet stays where they are.)
        _stays = Act.Lifts && Here < LiftFrom; _seconds = Act.Lifts && !_stays ? MathF.Min(_seconds, Here + SetDown) : Here;
    }
    bool _ended, _stays;
    /// <summary>When the lifting begins (seconds from when they came together: the hands are at the child), and how long before the end the setting down does, which is over as the hands go.</summary>
    const float LiftFrom = 0.35f, SetDown = 0.78f;
    // (Ended on the way in: a child who was not lifted yet is not lifted at all.)
    bool _never;
    /// <summary>Seconds since the push landed (less than nothing: not yet, or it was called off before it did).</summary>
    float Knocked => _ended && _seconds < Act.KnockAt ? -1 : Here - Act.KnockAt;
    /// <summary>The hands are going down: something else may begin.</summary>
    public bool Leaving => Here > _seconds + 0.12f;

    /// <summary>
    /// Is this still what the sim has them at (<paramref name="now"/>, of one of the two; <paramref name="with"/>: the other)? One
    /// that goes on for as long as it is wanted, or is long, is let go of as soon as it is another, or the same again.
    /// </summary>
    public bool Wanted(Hearth.Core.Sim.Touching? now, string with)
    {
        if (Asked is not { } asked) return true;
        bool same = now is not null && now.With == with && now.Kind == asked.Kind && now.Stamp == asked.Stamp;
        if (now is not null && !same && (Act.Held || Act.Seconds > 3)) End();
        return same;
    }

    /// <summary>The ground halfway between them.</summary>
    public Vector2 Middle => new Vector2(_who[0].Motion.X + _who[1].Motion.X, _who[0].Motion.Z + _who[1].Motion.Z) / 2;
    public bool Has(Puppet p) => p == _who[0] || p == _who[1];

    /// <summary>
    /// How far someone stood at <paramref name="at"/> gives way for these two: they and their elbows, and a dance's turning, need this much round them.
    /// </summary>
    public Vector2 Room(Vector2 at)
    {
        if (Act.Beside || Act.Lifts || !_begun) return Vector2.Zero;
        var off = at - Middle; float d = off.Length(), need = (Act.Turns > 0 ? 1.25f : 1.05f) * Mixer<int>.Smooth(Time / 0.6f) * Mixer<int>.Smooth(1 - (Here - _seconds) / Act.Out);
        return d >= need ? Vector2.Zero : (d < 0.05f ? new Vector2(_along.Y, -_along.X) : off / d) * (need - d);
    }

    /// <summary>Let both go (they are drawn on their own again).</summary>
    public void Release() { foreach (var p in _who) if (p.Touch == this) p.Touch = null; }

    static float Size(Puppet p) => p.Plan.Marks.Scale;
    static float Front(Puppet p) => MathF.Max(p.Plan.Marks.ChestFront, p.Plan.Marks.BellyFront) * Size(p) + 0.012f;
    static float Arm(Puppet p) => ((p.Plan.Joints[Bone.ForeL] - p.Plan.Joints[Bone.ArmL]).Length() + (p.Plan.Joints[Bone.HandL] - p.Plan.Joints[Bone.ForeL]).Length()) * Size(p);
    static float Shoulders(Puppet p) => p.Plan.Marks.ShoulderY * Size(p);
    float Taller => Shoulders(_who[0]) - Shoulders(_who[1]);
    const float UnderFrom = 0.235f;
    /// <summary>Too far apart in height for cheeks to meet (a grown person and a child, or a very tall one and a short one): the small one's cheek lies on the other's front.</summary>
    bool Under => Act.Cheeks && MathF.Abs(Taller) > UnderFrom;
    /// <summary>Too far apart in height for lips to meet without the one hanging from the other: it is a kiss on the forehead.</summary>
    public bool Brow => Act.Lips && MathF.Abs(Taller) > 0.27f;
    bool Small(int role) => role == 0 ? Taller < 0 : Taller > 0;
    /// <summary>A part's hands. In a hug whose shoulders are higher goes over, whoever began it; in a kiss the taller one's hand is on the other's back.</summary>
    PairHand[] HandsOf(int role) => (Act.Cheeks && MathF.Abs(Taller) > 0.10f || Act.Lips ? Act.Role(Small(role) ? 1 : 0) : Act.Role(role)).Hands;

    // Points of the two trunks and the two heads, in the world: filled again each time, never made again.
    readonly Vector3[]?[] _skins = new Vector3[4][];
    ReadOnlySpan<Vector3> Skin(Puppet p, bool head)
    {
        var g = p.Posing.Frames(); var c = p.Plan.Contact; var j = p.Plan.Joints; var at = p.Skeleton; var of = head ? c.Head : c.Chest;
        ref var into = ref _skins[RoleOf(p) * 2 + (head ? 1 : 0)]; if (into?.Length != of.Length) into = new Vector3[of.Length];
        if (head) { var h = at * g[Bone.Head]; for (int i = 0; i < of.Length; i++) into[i] = h * (of[i] - j[Bone.Head]); }
        else for (int i = 0; i < of.Length; i++) { int b = c.BoneAt(of[i]); into[i] = at * (g[b] * (of[i] - j[b])); }
        return into;
    }

    /// <summary>Two in each other's arms: as they were last drawn, their fronts are brought to touch, and cheek to cheek, on whatever builds they have.</summary>
    void Nestle(float dt)
    {
        Puppet a = _who[0], b = _who[1]; var ga = a.Posing.Frames(); var gb = b.Posing.Frames(); float share = 1 - MathF.Exp(-dt / 0.13f);
        // (Two thicknesses of cloth between skin and skin.)
        float near = MathF.Min(b.Plan.Contact.Before(Skin(a, false), gb, b.Skeleton), a.Plan.Contact.Before(Skin(b, false), ga, a.Skeleton)) - 0.020f;
        if (Under) { var (small, big) = Small(0) ? (a, b) : (b, a); near = MathF.Min(near, big.Plan.Contact.Before(Skin(small, true), big.Posing.Frames(), big.Skeleton) - 0.013f); }
        if (float.IsFinite(near)) _near = Math.Clamp(_near + Math.Clamp(near, -0.12f, 0.12f) * (near < 0 ? 0.9f : 0.35f) * share, -0.35f, 0.26f);
        if (Under) return;
        float beside = MathF.Min(b.Plan.Contact.Beside(Skin(a, true), gb, b.Skeleton, 1), a.Plan.Contact.Beside(Skin(b, true), ga, a.Skeleton, 1)) - 0.002f;
        // (Apart at once, nearer only when they stand by each other: half way in, what is before a cheek is not yet beside it.)
        if (float.IsFinite(beside) && (beside < 0 || Close > 0.98f)) _slide = Math.Clamp(_slide + Math.Clamp(beside, -0.05f, 0.05f) * (beside < 0 ? 0.7f : 0.2f) * share, -0.10f, 0.08f);
    }
    /// <summary>How far each stands to their own right for two heads to pass.</summary>
    float AsideOf() => Act.Cheeks ? Under ? 0.01f : (_who[0].Plan.Contact.HeadHalf * Size(_who[0]) + _who[1].Plan.Contact.HeadHalf * Size(_who[1])) * 0.5f + 0.022f : Act.Aside;

    /// <summary>
    /// One frame on. <paramref name="keep"/>: the sim still has them at it, so a held touch goes on.
    /// </summary>
    public void Step(float dt, bool keep = false)
    {
        Time += dt;
        if (_was is { } was) { was.Step(dt); if (was.Done) _was = null; }
        if (Act.Turns > 0) { float round = Act.Turns * MathF.Sin(MathF.Max(0, Here) * 0.36f) * Close, s = MathF.Sin(round), k = MathF.Cos(round); _along = new Vector2(_axis.X * k + _axis.Y * s, _axis.Y * k - _axis.X * s); }
        float more = Act.Lifts ? SetDown + 0.1f : 0.6f; if (Act.Held && keep && !_ended && Here > _seconds - more && Here < _seconds) _seconds = Here + more; // (a child is not set down before it is over)
        if (!Act.Lips && !Act.Cheeks || Close < (Act.Cheeks ? 0.35f : 0.6f) || dt <= 0) { if (Here > _seconds) { float k = MathF.Exp(-dt / 0.12f); _near = Off + (_near - Off) * k; _drop *= k; _slide *= k; } return; }
        if (Here > _seconds) { float k = MathF.Exp(-dt / 0.12f); _near = Off + (_near - Off) * k; _drop *= k; _slide *= k; return; }
        if (Act.Cheeks) { Nestle(dt); return; }
        // The lips are looked at as they were last drawn, and what is between them is closed a share at a time.
        Vector3 a = Kissed(0), b = Kissed(1), gap = b - a;
        var way = new Vector3(_along.X, 0, _along.Y); var left = new Vector3(_along.Y, 0, -_along.X);
        float share = 1 - MathF.Exp(-dt / 0.14f);
        // (And no nearer than the two faces are clear of each other, but for lips and noses that press a little.)
        float clear = MathF.Min(_who[1].Plan.Contact.Ahead(Skin(_who[0], true), _who[1].Posing.Frames(), _who[1].Skeleton), _who[0].Plan.Contact.Ahead(Skin(_who[1], true), _who[0].Posing.Frames(), _who[0].Skeleton));
        float to = MathF.Min(gap.Dot(way) - 0.027f, clear + 0.001f + (Brow ? 0.004f : 0.0205f) * Mixer<int>.Smooth((Here - 0.15f) / 0.5f)) - 0.6f * MathF.Max(0, MathF.Abs(gap.Y) - 0.03f); // (level first, then together)
        _near = Math.Clamp(_near + to * (to < 0 ? 1.2f : 0.38f) * share, -0.60f, 0.26f);
        _slide = Math.Clamp(_slide + gap.Dot(left) * 0.5f * share, -0.06f, 0.06f);
        _drop = Math.Clamp(_drop + gap.Y * share * 0.8f, -0.45f, 0.45f);
    }

    /// <summary>What of one of them the kiss is with: the lips, or the forehead of one too short for it (over the eyes, under the hair).</summary>
    public Vector3 Kissed(int role)
    {
        var p = _who[role]; if (!Brow || !Small(role)) return Lips(p);
        var head = p.Plan.Joints[Bone.Head]; var c = p.Plan.Contact; float y = p.Posing.Mouth.Y + 0.114f; float z = c.Face(0, y);
        return p.Skeleton * (p.Posing.Frames()[Bone.Head] * (new Vector3(0, y, float.IsNaN(z) ? p.Posing.Mouth.Z : z) - head));
    }
    static Vector3 Lips(Puppet p) => p.Skeleton * (p.Posing.Frames()[Bone.Head] * (p.Posing.Mouth - p.Plan.Joints[Bone.Head]));

    /// <summary>
    /// Where to stand one of them now, given where both would stand of themselves (<paramref name="mine"/> with its heading, and <paramref name="theirs"/>).
    /// </summary>
    public (Vector2 At, float Yaw) Place(Puppet p, Vector2 mine, float yaw, Vector2 theirs)
    {
        int who = RoleOf(p);
        if (Here < 0.5f && _from[who] is { } from)
        {
            // (Between them is where they are now, too.)
            if (_from[1 - who] is { } them) theirs = them.At;
            (mine, yaw) = from;
        }
        var placed = Placed(p, mine, yaw, theirs);
        _drawn[who] = placed;
        return placed;
    }

    (Vector2 At, float Yaw) Placed(Puppet p, Vector2 mine, float yaw, Vector2 theirs)
    {
        int role = RoleOf(p), sign = role == 0 ? 1 : -1;
        if (!_begun)
        {
            var to = (theirs - mine) * sign;
            _along = to.LengthSquared() > 1e-4f ? to.Normalized() : new Vector2(MathF.Sin(yaw), MathF.Cos(yaw)) * sign;
            _axis = _along;
            _begun = true;
        }
        float c = CloseOf(role);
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
        if (!Act.Lips && !Act.Lifts && !Act.Cheeks) gap += MathF.Max(0, MathF.Abs(Taller) - 0.3f) * 0.35f;
        // (Carried, they sit across the lead's front, one side to it: as far off as half their own width.)
        if (Act.Lifts) gap = Mathf.Lerp(gap + 0.12f, Front(_who[0]) + MathF.Max(Half(_who[1]), _who[1].Plan.Marks.Shoulder.X * Size(_who[1])) + 0.034f + 0.17f * (1 - Mixer<int>.Smooth(Lifted * 1.2f)), Across); // (clear of the knees of who has sat down on their heels for them)
        gap -= _near * 0.9f;
        var side = new Vector2(_along.Y, -_along.X) * -sign; // (each one's own right)
        _line[role] = middle - _along * (sign * gap / 2);
        var stand = middle - _along * (sign * gap / 2) + side * AsideOf() + new Vector2(_along.Y, -_along.X) * (_slide * sign);
        if (Act.Knock > 0 && role == 1)
        {
            float t = Knocked;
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
            // (And a little to the lead's left, so that the two heads are beside each other.)
            stand = new Vector2(lead.Motion.X, lead.Motion.Z) + new Vector2(lead.Motion.Vx, lead.Motion.Vz) * 0.07f + _along * gap + new Vector2(_along.Y, -_along.X) * (0.10f * Mixer<int>.Smooth(Lifted));
        }
        var toward = _along * sign;
        // (Turned to face past the lead's right.)
        if (Act.Lifts && role == 1) { float round = MathF.PI / 2 * Across, k = MathF.Cos(round), h = MathF.Sin(round); toward = new Vector2(toward.X * k + toward.Y * h, toward.Y * k - toward.X * h); }
        // (To the side first and then in, so that heads pass and do not meet.)
        var beside = Act.Cheeks ? (stand - middle).Dot(new Vector2(_along.Y, -_along.X)) * new Vector2(_along.Y, -_along.X) : Vector2.Zero;
        return (mine.Lerp(stand, c) + beside * (Mixer<int>.Smooth(c * 3.2f) - c), yaw + Turned(yaw, MathF.Atan2(toward.X, toward.Y)) * MathF.Min(1, c * 2));
    }
    float? _facing;
    float _reached;

    /// <summary>
    /// Where a foot goes in a touch as near as this (world; the ankle, and the way the toes point), or null: where the body has it.
    /// Two pairs of feet share one line: each pair is wider than its owner stands and half a gap to their own right, so toes come between the other's.
    /// </summary>
    public (Vector2 At, float Yaw)? FootSpot(Puppet p, int side)
    {
        int role = RoleOf(p), sign = role == 0 ? 1 : -1;
        if (!Act.Near || _line[role] is not { } line || CloseOf(role) < 0.25f || Here > _seconds) return null;
        float wide = 0.118f * MathF.Max(0.85f, MathF.Max(Size(_who[0]), Size(_who[1])));
        var toward = _along * sign; var left = new Vector2(toward.Y, -toward.X);
        var at = line - left * (wide / 2) + left * (side * wide) + toward * (p.Plan.Joints[Bone.FootL].Z * Size(p) - (Act.Cheeks ? 0.062f : 0.035f));
        return (at, MathF.Atan2(toward.X, toward.Y));
    }

    static float Half(Puppet p) => MathF.Max(p.Plan.Marks.HipHalf, p.Plan.Marks.SeatHalf) * Size(p) + 0.012f;
    static float Turned(float from, float to) { float d = to - from; return d - MathF.Floor((d + MathF.PI) / MathF.Tau) * MathF.Tau; }

    // ------------------------------------------------------------ carrying

    /// <summary>How far off the ground the child is (0..1).</summary>
    public float Lifted => !Act.Lifts || _never || _stays ? 0 : Mixer<int>.Smooth((Here - LiftFrom) / 0.9f) * Mixer<int>.Smooth(1 - (Here - _seconds + SetDown) / 0.8f);

    /// <summary>How far the child is turned to sit across the arms (0..1): done before the feet leave the ground, and undone when they are back on it.</summary>
    float Across => !Act.Lifts || _never ? 0 : Mixer<int>.Smooth((Here - 0.05f) / 0.55f) * Mixer<int>.Smooth(1 - (Here - _seconds - 0.15f) / 0.5f);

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
        _was?.Bend(p, into);
        int role = RoleOf(p); var part = Act.Role(role); float c = CloseOf(role), s = Size(p);
        if (c <= 1e-3f) return;
        // The taller comes down to the other: at the knees, and over from the hips as far as that is much.
        float over = role == 0 ? Taller : -Taller, down = MathF.Max(0, over - Act.Let) * Act.Level;
        bool under = Under, small = Small(role);
        // (To a child as far down as that is; to somebody grown hardly at all: they stand, and bow the head.)
        if (under) down = over <= 0 ? 0 : MathF.Min(0.30f, (over - UnderFrom) * 0.8f);
        // (Cheek to cheek, near enough: past a hand's breadth it is the jaw that the small one's cheek is at, sooner than that they squat.)
        else if (Act.Cheeks) down = MathF.Min(down, 0.105f);
        bool brow = Brow;
        if (Act.Lifts) down *= role == 0 ? 1 - Mixer<int>.Smooth((Here - 0.45f) / 0.7f) + Mixer<int>.Smooth((Here - _seconds + SetDown - 0.05f) / 0.6f) * Mixer<int>.Smooth(1 - (Here - _seconds) / Act.Out) : 0;
        float leg = (p.Plan.Joints[Bone.LegL].Y - p.Plan.Joints[Bone.FootL].Y) * s, knees, bow;
        if (Act.Lips)
        {
            // For the lips the taller comes down by the back and the neck, never by sitting into the knees; and the
            // other comes up to them, on their toes, with the chin raised. Only a great difference is left to the knees.
            float want = MathF.Max(0, role == 0 ? -_drop : _drop), rise = brow ? 0 : MathF.Max(0, role == 0 ? _drop : -_drop);
            knees = MathF.Min(0.012f + MathF.Max(0, want - 0.3f) * (brow ? 0.4f : 0.8f), leg * 0.3f); bow = 0;
            float fold = MathF.Min(want * 2.6f, 0.85f) * c, toes = MathF.Min(rise * 0.75f, 0.055f) * c / s;
            into[Rig.Hips, 0] += fold * 0.20f; into[Rig.LegL, 0] -= fold * 0.20f; into[Rig.LegR, 0] -= fold * 0.20f;
            into[Rig.Spine, 0] += fold * 0.26f; into[Rig.Chest, 0] += fold * 0.24f; into[Rig.Neck, 0] += fold * 0.28f; into[Rig.Head, 0] -= fold * 0.10f;
            into.Hz -= fold * 0.10f;
            into[Rig.Head, 0] -= MathF.Min(rise * 1.5f, 0.3f) * c; into[Rig.Neck, 0] -= MathF.Min(rise * 0.7f, 0.14f) * c;
            into.Hy += toes; into.Step[1] += toes; into.Step[4] += toes;
            into[Rig.FootL, 0] += toes * 8.4f; into[Rig.FootR, 0] += toes * 8.4f; // (as steep as leaves the balls of the feet on the ground)
        }
        else if (Act.Cheeks)
        {
            // (Grown, one goes down to somebody short by the back and the neck, the knees only given; to a small child on the knees after all.)
            // (Just short of where a cheek goes to the other's front, the knees do more of it: or the chin was in a shoulder.)
            float give = under ? 0.22f : Mathf.Lerp(0.22f, 0.52f, Mixer<int>.Smooth((over - 0.16f) / 0.06f));
            knees = MathF.Min(MathF.Min(down, 0.10f) * give + MathF.Max(0, down - 0.10f) * (_who[1 - role].Grown ? 0.22f : 0.62f), leg * 0.5f); bow = down * 0.45f / (0.55f * s); // (no further over than a chin has room beside the other's neck)
        }
        else { knees = MathF.Min(down * 0.62f, leg * 0.5f); bow = (down - knees) / (0.55f * s); }
        if (Act.Near && !Act.Lips) knees += 0.01f;
        into.Hy -= knees / s * c;
        into.Hz -= (knees * 0.25f + (bow + part.Lean) * 0.10f * s) / s * c;
        float lean = (part.Lean + MathF.Min(0.6f, bow)) * c, bend = part.Bow, turned = part.Turn, tilt = part.Tilt;
        // (A child's cheek on the front of whoever holds them; and that one bowed over them.)
        if (under) (bend, turned, tilt) = small ? (0.04f, 1.25f, 0.10f) : (Mathf.Lerp(0.14f, 0.46f, Math.Clamp((over - UnderFrom) / 0.35f, 0, 1)), 0.16f, 0.26f);
        // (On the forehead: straight at it, the one's head bent over it and the other's a little down.)
        if (brow) (bend, turned, tilt) = small ? (0.16f, 0.03f, 0.04f) : (-0.27f, 0.03f, -0.05f); // (chin first: the lips are there before the nose is in the hair)
        // The hips stay back of it: only from the ribs up are they against each other.
        if (Act.Cheeks) into.Hz -= 0.035f * c;
        // (Eased by its own envelope near the step in: a lean that began with the first step tipped them over.)
        into[Rig.Hips, 0] += lean * 0.45f; into[Rig.LegL, 0] -= lean * 0.45f; into[Rig.LegR, 0] -= lean * 0.45f;
        into[Rig.Spine, 0] += lean * 0.35f; into[Rig.Chest, 0] += lean * 0.2f;
        // (In a hug the heads bow and lean to their sides once they are past each other.)
        float aside = Act.Cheeks ? Mixer<int>.Smooth((c - 0.72f) / 0.28f) : c;
        into[Rig.Neck, 0] += bend * 0.4f * aside - lean * 0.25f; into[Rig.Head, 0] += bend * 0.6f * aside;
        // (For a kiss the heads are tipped before they are near, so that the noses go by each other from the start.)
        float early = Act.Lips ? Mixer<int>.Smooth(c * 2.6f) : c; if (!Act.Cheeks) aside = early;
        into[Rig.Neck, 1] += turned * 0.4f * early; into[Rig.Head, 1] += turned * 0.6f * early;
        into[Rig.Neck, 2] -= tilt * 0.35f * aside; into[Rig.Head, 2] -= tilt * 0.65f * aside;
        into[Rig.Spine, 2] -= part.Side * 0.5f * c; into[Rig.Chest, 2] -= part.Side * 0.5f * c;
        if (Act.Sway > 0)
        {
            float w = MathF.Sin(MathF.Max(0, Here) * 1.7f - role * 0.45f) * (role == 0 ? 1 : -1) * Act.Sway * c * Mixer<int>.Smooth(Here / 1.2f);
            into.Hx += w / s; into[Rig.Spine, 2] += w * 1.2f;
        }
        if (Act.Knock > 0 && role == 1)
        {
            // Thrown back: the chest first, the arms and the head after it, and a step to catch it.
            float t = Knocked;
            if (t > 0)
            {
                // (Over before they have caught themselves, it goes as they step back.)
                float still = MathF.Min(1, c * 4), hit = t / 0.09f * MathF.Exp(1 - t / 0.09f) * still, after = t / 0.22f * MathF.Exp(1 - t / 0.22f) * still;
                into[Rig.Chest, 0] -= 0.22f * hit; into[Rig.Spine, 0] -= 0.24f * after; into[Rig.Head, 0] += 0.28f * hit - 0.1f * after;
                into[Rig.ArmL, 0] -= 0.66f * after; into[Rig.ArmR, 0] -= 0.54f * after; into[Rig.ArmL, 2] += 0.5f * after; into[Rig.ArmR, 2] -= 0.55f * after;
                into[Rig.ForeL, 0] -= 0.6f * after; into[Rig.ForeR, 0] -= 0.7f * after;
                into.Hy -= 0.035f * after / s;
            }
        }
        if (Act.Lifts && role == 1)
        {
            // Both arms up for it; then sat across the arm that has them, the knees together and the shins hanging, leant against who it is.
            float sat = Lifted, up = Mixer<int>.Smooth((Time - 0.1f) / 0.5f) * (1 - Mixer<int>.Smooth((Here - 0.1f) / 0.5f)) * MathF.Min(1, c * 2);
            into[Rig.ArmL, 0] -= 2.2f * up; into[Rig.ArmR, 0] -= 2.2f * up;
            into[Rig.Spine, 2] += 0.10f * sat; into[Rig.ShinL, 0] -= 0.12f * sat; into[Rig.ShinR, 0] -= 0.05f * sat;
        }
    }

    /// <summary>The hands, once the body is posed and before it is cleared of itself.</summary>
    internal void Reach(Puppet p, float dt)
    {
        // (By the time since these hands were last posed: far off that is not every frame.)
        _was?.Reach(p, dt); _reached = dt;
        int role = RoleOf(p); var part = Act.Role(role);
        if (!_begun) return;
        float t = Here - part.Late;
        var hands = HandsOf(role);
        // (The game stood still for a moment: which way round a quick hand had begun to go says nothing now.)
        if (dt > 0.1f) for (int i = role * 2; i < role * 2 + 2; i++) if (_round[i] is { Quick: true } quick) quick.Forget();
        for (int i = 0; i < hands.Length; i++)
        {
            var hand = hands[i];
            // (A held touch keeps its hands till the end of it, whatever the clip said.)
            float at = _seconds > Act.Seconds || t > _seconds ? t - (_seconds - Act.Seconds) : t;
            float w = hand.Weight(t < hand.To && t < _seconds ? t : at);
            // (Cut short, a hand still on its way goes back from where it was.)
            ref float was = ref _hands[role * 2 + i];
            w = was = was + Math.Clamp(w - was, -dt / 0.26f, _ended && (!Act.Lifts || Here > _seconds || _stays) ? 0 : dt / 0.12f); // (and it does not first go up to where one that leaves would be; but a child who is up is held till they stand)
            if (w <= 1e-3f) { _round[role * 2 + (hand.Side > 0 ? 0 : 1)]?.Forget(); _aims[role * 2 + (hand.Side > 0 ? 0 : 1)].On = _lays[role * 2 + (hand.Side > 0 ? 0 : 1)].On = false; continue; }
            Aim(p, role, hand, w, t);
        }
    }

    readonly float[] _hands = new float[4];
    // How far round a back each hand lies, and how much of it on the side.
    readonly (bool On, float Round, float Side)[] _lays = new (bool, float, float)[4];
    // Where each hand was last sent, as its owner's chest has it.
    readonly (bool On, float W, Vector3 Wrist, Vector3 Fingers, Vector3 Palm)[] _aims = new (bool, float, Vector3, Vector3, Vector3)[4];
    static Vector3 Near(Vector3 from, Vector3 to, float most) { float a = from.AngleTo(to); return a <= most || a < 1e-4f ? to : from.Slerp(to, most / a).Normalized(); }
    readonly Posing.WayRound?[] _round = new Posing.WayRound?[4];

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
            case On.BackHigh or On.BackLow:
            {
                // On the skin itself: their back where the hand comes to lie, and square to it there.
                float y = (hand.Place == On.BackHigh ? m.ShoulderY - 0.11f : m.WaistY + 0.09f) + hand.At.Y;
                float acrossAt = hand.At.X;
                // (A small one reaches round well under their own shoulders: at them, their arms were in the ones that come down from over them.)
                float reach = Shoulders(p) + (Under ? -0.19f * Size(p) : 0.02f);
                if (Under && Small(role)) y = Math.Clamp(reach / Size(q) + hand.At.Y, m.HipY - 0.02f, y);
                // (And down to a child's no lower than the shoulder blades.)
                if (Under && !Small(role)) { y = m.ShoulderY - (s > 0 ? 0.10f : 0.17f); acrossAt = s > 0 ? -0.025f : -0.065f; }
                // As far round as the arm goes with a bend left in it: short of that the hand lies nearer the side they came by.
                var c = q.Plan.Contact; var frames = q.Posing.Frames(); var mine = p.Posing.Frames(); int arm = s > 0 ? Bone.ArmL : Bone.ArmR;
                var shoulder = p.Skeleton * mine[arm].Origin; float full = Arm(p) * 0.94f;
                float Far(float at) { var (sk, up) = c.OnBack(across * at, y); int bo = c.BoneAt(sk); var fr = q.Skeleton * frames[bo]; var rt = fr.Basis.Orthonormalized(); return (fr * (sk - j[bo]) + rt * (up * 0.035f - new Vector3(across * 0.075f, 0, 0)) - shoulder).Length(); }
                float round_ = acrossAt, least = -c.Half(y) * 0.72f, side = Small(role) && (MathF.Abs(Taller) > 0.24f || Arm(p) < 0.89f * Arm(q)) ? 1 : 0;
                if (Far(round_) > full) { float lo = least, hi = round_; for (int i = 0; i < 9; i++) { float mid = (lo + hi) / 2; if (Far(mid) > full) hi = mid; else lo = mid; } round_ = lo; side = MathF.Max(side, Mixer<int>.Smooth((Far(least) - Arm(p) * 0.985f) / 0.04f)); }
                // (As the two draw near, what is just in reach goes from one side of a back to the other between two frames: the hand slides there over it.)
                ref var lay = ref _lays[role * 2 + (s > 0 ? 0 : 1)]; if (lay.On) { round_ = Mathf.MoveToward(lay.Round, round_, 0.6f * _reached); side = Mathf.MoveToward(lay.Side, side, 4 * _reached); } lay = (true, round_, side);
                var (skin, away) = c.OnBack(across * round_, y); bone = c.BoneAt(skin); rest = skin;
                // (A flat hand lies on the highest of what is under it: over the hollow of the spine, on both sides of it.)
                float over = 0; for (float t2 = -0.075f; t2 < 0.11f; t2 += 0.03f) over = MathF.Max(over, (c.OnBack(skin.X + across * t2, y + hand.Fingers.Y * t2).At - skin).Dot(away));
                var on = q.Skeleton * frames[bone]; var round = on.Basis.Orthonormalized(); away = round * away;
                var lies = round * new Vector3(hand.Fingers.X * across, hand.Fingers.Y, hand.Fingers.Z); lies -= away * lies.Dot(away);
                // (A hand with its fingers bent rests on their ends and its heel: held off by as much as they are bent, and leant back.)
                bool bent = hand.Shape is not Fist.Flat; if (bent) lies = lies.Normalized() + away * 0.30f;
                var put = on * (rest - j[bone]) + away * ((bent ? 0.026f : 0.010f) + over * Size(q) * 0.8f + MathF.Min(0.014f, 0.16f * (acrossAt - round_)) + 0.075f * MathF.Max(0, 1 - MathF.Min(Size(p), Size(q)))) + round * new Vector3(hand.Along.X * across, hand.Along.Y, 0) * hand.Shift(t);
                if (side > 0)
                {
                    // (Arms too short to go round: the hands lie on the other's sides, just back of the middle.)
                    float y2 = Small(role) ? MathF.Min(y, reach / Size(q) + hand.At.Y) : y;
                    var at2 = new Vector3(-across * c.Half(y2), y2, -0.02f); int b2 = c.BoneAt(at2); var flank = q.Skeleton * frames[b2]; var swing = flank.Basis.Orthonormalized(); var out2 = swing * (Vector3.Right * -across);
                    put = put.Lerp(flank * (at2 - j[b2]) + out2 * (Under ? 0.050f : Brow ? 0.056f : 0.034f), side); lies = lies.Normalized().Lerp((swing * new Vector3(across * 0.12f, 0.15f, -1)).Normalized(), side); away = away.Lerp(out2, side);
                    if (away.LengthSquared() < 1e-6f) away = out2; away = away.Normalized();
                }
                Put(p, hand, put - new Vector3(_along.X, 0, _along.Y) * ((role == 0 ? 1 : -1) * hand.Back(t)), lies, -away, w, Under && !Small(role) ? new Num(1, 0.15f, -0.1f) : null); // (the elbows down beside a small one's shoulders, not across the face)
                return;
            }
            case On.Shoulder: bone = Bone.Chest; { float x0 = MathF.Max(0.05f, m.Shoulder.X - 0.01f - hand.At.X); rest = new Vector3(-across * (m.Shoulder.X - 0.01f), MathF.Max(m.ShoulderY + 0.012f, MathF.Max(q.Plan.Contact.Top(x0), q.Plan.Contact.Top(x0 - 0.035f) - 0.006f) + 0.020f), m.Shoulder.Z); outward = Vector3.Up; } break;
            case On.UpperArm: bone = across > 0 ? Bone.ArmR : Bone.ArmL; rest = Mirror(m.Shoulder.Lerp(m.Elbow, 0.45f), -across) + Mirror(new Vector3(m.ArmRadius * 0.8f, m.ArmRadius * 0.5f, 0), -across); outward = Vector3.Right * -across; break;
            case On.Cheek: bone = Bone.Head; rest = new Vector3(-across * 0.058f * Style.Head, q.Posing.Mouth.Y + 0.022f, q.Posing.Mouth.Z - 0.055f); outward = Vector3.Right * -across; break;
            case On.Chest: bone = Bone.Chest; rest = new Vector3(-across * 0.085f, m.ShoulderY - 0.13f, m.ChestFront); outward = Vector3.Back; break;
            case On.Waist: bone = Bone.Spine; rest = new Vector3(-across * MathF.Max(m.WaistHalf, MathF.Max(q.Plan.Contact.Half(m.WaistY + hand.At.Y), q.Plan.Contact.Half(m.WaistY + hand.At.Y - 0.04f)) + 0.014f), m.WaistY, 0); outward = Vector3.Right * -across; break;
            case On.Armpit: bone = Bone.Chest; rest = new Vector3(-across * m.ChestHalf, m.ShoulderY - 0.13f, 0); outward = Vector3.Right * -across; break;
            case On.Seat: bone = Bone.Hips; outward = new Vector3(0.1f, -0.55f, -0.83f); { float sy = m.HipY - 0.075f, sz = q.Plan.Contact.Back(m.SeatHalf * 0.45f, sy); rest = new Vector3(m.SeatHalf * 0.45f, sy, float.IsNaN(sz) ? -m.ChestBack : sz); } break;
            case On.Lap: { bone = Bone.LegL; Vector3 hip = j[Bone.LegL], knee = j[Bone.ShinL]; outward = Vector3.Back; rest = hip.Lerp(knee, 0.78f); rest.X -= 0.02f; float top = q.Plan.Contact.Front(rest.X, rest.Y); rest.Z = float.IsNaN(top) ? rest.Z + m.ThighRadius * 0.8f : top; } break;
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
        // (Hands held low are held where both reach with a bend left in the arm: beside someone much shorter that is higher up.)
        if (hand.At.Y < -0.2f)
        {
            at.Y += MathF.Max(0, MathF.Min(MathF.Max(Lowest(a, ga, at), Lowest(b, gb, at)), middle.Y - 0.16f * size) - (middle.Y + hand.At.Y * size));
        }
        Put(p, hand, at, Dir(hand.Fingers), Dir(hand.Palm), w);
    }

    /// <summary>How low someone's hand comes over a spot, the arm a little bent.</summary>
    static float Lowest(Puppet p, Vector3 root, Vector3 at)
    {
        float full = Arm(p) * 0.90f, off = new Vector2(at.X - root.X, at.Z - root.Z).Length() - 0.4f * p.Plan.Marks.Shoulder.X * Size(p);
        return root.Y + Shoulders(p) - 0.02f - MathF.Sqrt(MathF.Max(0.02f, full * full - off * off));
    }

    /// <summary>Bring the palm of a hand to a point of the world.</summary>
    void Put(Puppet p, PairHand hand, Vector3 at, Vector3 fingers, Vector3 palm, float w, Num? elbow = null)
    {
        var inv = p.Skeleton.AffineInverse(); var turn = inv.Basis.Orthonormalized();
        fingers = (turn * fingers).Normalized(); palm = (turn * palm).Normalized();
        palm = (palm - fingers * palm.Dot(fingers)).Normalized();
        // The wrist is a palm's length behind the point, and as far off it as a hand is thick.
        var wrist = inv * at - fingers * 0.075f - palm * 0.022f;
        // (Letting go, a hand does not run after a back that is on its way: what it leaves goes no faster than an arm that is let sink, as its owner has it.)
        ref var aim = ref _aims[RoleOf(p) * 2 + (hand.Side > 0 ? 0 : 1)]; var chest = p.Posing.Frames()[Bone.Chest]; var own = chest.AffineInverse(); var ownTurn = own.Basis.Orthonormalized(); float scale = Size(p);
        Vector3 w0 = own * wrist, f0 = (ownTurn * fingers).Normalized(), p0 = (ownTurn * palm).Normalized();
        if (aim.On && w < aim.W - 1e-4f)
        {
            w0 = aim.Wrist.MoveToward(w0, 1.1f * _reached / scale); f0 = Near(aim.Fingers, f0, 5 * _reached); p0 = Near(aim.Palm, p0, 5 * _reached);
            wrist = chest * w0; var turned = chest.Basis.Orthonormalized(); fingers = turned * f0; palm = turned * p0; palm = (palm - fingers * palm.Dot(fingers)).Normalized();
        }
        aim = (true, w, w0, f0, p0);
        p.Posing.ReachTo(hand.Side, wrist, fingers, palm, elbow ?? hand.Elbow, w, hand.Shape, _round[RoleOf(p) * 2 + (hand.Side > 0 ? 0 : 1)] ??= new() { Quick = hand.Sharp });
    }

    // ------------------------------------------------------------ the face

    /// <summary>The face for the moment, and what the eyes are on (a point of the world; null: nothing).</summary>
    public (string Face, Vector3? Look) Mien(Puppet p)
    {
        var part = Act.Role(RoleOf(p)); float t = Here - part.Late;
        var (face, gaze) = t > _seconds + 0.1f ? (part.After, Gaze.Them) : t < -0.35f ? (part.Before, Gaze.Them) : part.At(t);
        if (gaze == Gaze.None) return (face, null);
        if (gaze == Gaze.Them) return (face, Partner(p).Head);
        var ahead = (p.Space * p.Root).Basis.Z.Normalized(); var left = new Vector3(ahead.Z, 0, -ahead.X);
        return (face, p.Head + (gaze == Gaze.Down ? ahead * 0.9f + left * 0.12f + Vector3.Down * 0.5f : ahead * 1.6f + left * (RoleOf(p) == 0 ? 1.3f : -1.1f) + Vector3.Down * 0.1f));
    }
}

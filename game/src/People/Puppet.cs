using System;
using Godot;
using Hearth.Anim;
using Expression = Hearth.Anim.Expression;

namespace Hearth.People;

/// <summary>
/// A person's body in motion, without a node: it follows the sim's position (<see cref="Motion"/>),
/// plays the pose (<see cref="Animator"/>), stands the figure on what carries it and holds the standing
/// foot. <see cref="Person"/> copies the result to the scene; the motion meter and the tests drive it
/// with no engine at all.
/// </summary>
public sealed class Puppet
{
    public Motion Motion { get; private set; } = new();
    public Animator Anim { get; private set; } = null!;
    public Posing Posing { get; private set; } = null!;
    public BodyPlan Plan { get; private set; } = null!;

    /// <summary>The ground height (world) under a point.</summary>
    public Func<float, float, float> Ground = (_, _) => 0;
    /// <summary>How the ground under a foot slopes (metres up a metre along X and Z); zero on floors and treads, null: it is level everywhere.</summary>
    public Func<float, float, Vector2>? Slope;
    /// <summary>What the seat is measured from (world), when that is not the ground under each foot: sat out on a slope. Null: that ground.</summary>
    public float? SeatFloor;
    public float StillWalkSpeed = 1.4f, SeatHeight = 0.46f, BedHeight = 0.5f;
    /// <summary>Lying (Sleep): how far the pillow stands over the mattress top (metres; NaN: there is none to speak of).</summary>
    public float PillowRise { get => Posing.Pillow * Plan.Marks.Scale; set => Posing.Pillow = value / Plan.Marks.Scale; }
    /// <summary>
    /// Lie down on a bed as it is drawn (with <see cref="PoseKind.Sleep"/>, turned to its yaw): the back at its
    /// top, the head on its pillow, the feet on it. Returns where to stand for it.
    /// <paramref name="covered"/>: a duvet goes over them (<see cref="Duvet"/>).
    /// </summary>
    public Vector2 LieOn(in BedShape bed, float floor, bool covered = false)
    {
        Posing.Covered = covered; Posing.Toward = bed.Toward;
        _bed = bed; _over = bed.Top;
        BedHeight = bed.Top - floor;
        PillowRise = bed.Pillow - bed.Top;
        // (Lying, the crown is a little further from where they stand than its height over the hips: the head tips back.)
        float crown = (Plan.Marks.Crown - Plan.Marks.HipY) * Plan.Marks.Scale + Style.Of(0.05f, 0.03f, 0.02f); // (a drawn head is larger: less of the bed is let go over it)
        // (Past the ankles, the feet; not closer than knees bend.)
        // (The cover's end goes over the toes, and tucks in short of the board.)
        Posing.LegRoom = MathF.Max(covered ? 0.34f : 0.46f, bed.Length - crown - BedShape.Clear - (covered ? 0.25f : 0.13f));
        return bed.Lie(crown);
    }

    /// <summary>The bed they are in or getting into this frame, and the height of what they are on there (the world's).</summary>
    BedShape? _bed;
    float _over;

    /// <summary>No ankle in the mattress: between two poses, or on the way over its end, a leg went through it.</summary>
    void OverTheBed()
    {
        if (_bed is not { } bed) return;
        _bed = null;
        var way = new Vector2(MathF.Sin(bed.Yaw), MathF.Cos(bed.Yaw));
        float least = _over + 1.5f * Plan.Marks.AnkleRadius * Plan.Marks.Scale;
        for (int side = -1; side <= 1; side += 2)
        {
            var skeleton = Skeleton;
            var at = skeleton * Posing.Frames()[side > 0 ? Bone.FootL : Bone.FootR].Origin;
            float along = (new Vector2(at.X, at.Z) - bed.Head).Dot(way);
            float inside = Math.Clamp((bed.Length + 0.12f - along) / 0.2f, 0, 1), rise = (least - at.Y) * inside;
            if (rise > 1e-4f) Posing.PlaceFoot(side, skeleton.AffineInverse() * (at + new Vector3(0, rise, 0)));
        }
    }

    /// <summary>
    /// On the way into that bed or out of it, <paramref name="on"/> of the way (0..1) from standing at <paramref name="from"/>:
    /// sat up with the legs along it (<see cref="PoseKind.Sit"/>), where they will lie. <paramref name="top"/>: what they sit
    /// on (the cover they are on, or the mattress). Near the bed's foot the legs hang over it, and past that they stand:
    /// <paramref name="sits"/> says whether to be <see cref="PoseKind.Sit"/> there. Returns where to be.
    /// </summary>
    public Vector2 SitUpOn(in BedShape bed, float floor, bool covered, float top, Vector2 from, float on, bool leaving, out bool sits)
    {
        var lie = LieOn(bed, floor, covered);
        SeatHeight = top - floor; _over = top;
        var at = from.Lerp(lie, Mixer<int>.Smooth(on));
        // How far the hips are up the bed from its foot.
        float up = bed.Length - (at - bed.Head).Dot(new Vector2(MathF.Sin(bed.Yaw), MathF.Cos(bed.Yaw)));
        Posing.LegsUp = Mixer<int>.Smooth((up - 0.3f) / 0.35f);
        sits = up > (leaving ? 0.28f : -0.12f);
        return at;
    }
    /// <summary>What they are at with someone else, body to body (null: nothing).</summary>
    public Touch? Touch;
    /// <summary>A grown person's body. Whoever puts one in the world says so; until then nobody may be put at anything romantic (<see cref="People.Touch.May"/>).</summary>
    public bool Grown;
    /// <summary>A small child's own way of getting about and carrying on (null: anyone else).</summary>
    public Little? Little;
    public bool PlantFeet = true;
    /// <summary>What they do moves them about (over the rim of a bath): they do not walk for it.</summary>
    public bool Carried;
    /// <summary>They step up onto something, once, rather than climb a stair: the body goes up with the feet instead of easing after them (which over one high step is a crouch).</summary>
    public bool StepsUp;
    /// <summary>The cabin they stand in, whose sides no arm goes through (null: none).</summary>
    public Cabin? Within;
    public PoseKind Kind = PoseKind.Idle;
    public Vector3? LookTarget;

    /// <summary>What the person's node stands in (its parent's place in the world).</summary>
    public Transform3D Space = Transform3D.Identity;
    /// <summary>Where the person stands (in <see cref="Space"/>).</summary>
    public Transform3D Root = Transform3D.Identity;
    /// <summary>How far the figure is lifted from there to put the pose on what carries it.</summary>
    public float Lift;

    /// <summary>The skeleton's own space (body units) in the world.</summary>
    public Transform3D Skeleton => Space * Root * new Transform3D(Basis.FromScale(Vector3.One * Plan.Marks.Scale), new Vector3(0, Lift, 0));

    float _yaw, _wantYaw, _aimYaw, _visualY;
    /// <summary>How fast the heading's aim comes round (rad/s): the sim turns people in one step, and set straight at the new heading the body started so hard that the hands jumped.</summary>
    const float TurnRate = 14;
    Spring _turn, _base, _lift;
    bool _placed;
    Vector2 _target;

    public void Wear(Posing posing, BodyPlan plan, Animator anim)
    {
        Posing = posing;
        Plan = plan;
        Anim = anim;
    }

    /// <summary>Go on where another body of the same person is, as it is moving; that one is kept, to go back to (<see cref="Person.CarryOnFrom"/>).</summary>
    public void CarryOnFrom(Puppet other)
    {
        var (mine, theirs) = (Anim, other.Anim);
        theirs.Into(Posing, Plan); mine.Into(other.Posing, other.Plan);
        Wear(Posing, Plan, theirs); other.Wear(other.Posing, other.Plan, mine);
        Motion.CopyFrom(other.Motion);
        Same(other);
    }

    /// <summary>All there is to a body but its motion and its animator: where it stands and how, what bears it, the touch it is at.</summary>
    void Same(Puppet old)
    {
        (Kind, Ground, Slope, Space, Root, Lift) = (old.Kind, old.Ground, old.Slope, old.Space, old.Root, old.Lift);
        (StillWalkSpeed, SeatFloor, SeatHeight, BedHeight, PlantFeet, LookTarget, Little, Grown) = (old.StillWalkSpeed, old.SeatFloor, old.SeatHeight, old.BedHeight, old.PlantFeet, old.LookTarget, old.Little, old.Grown);
        CabTravel = old.CabTravel;
        (Carried, StepsUp, Within) = (old.Carried, old.StepsUp, old.Within);
        (_yaw, _wantYaw, _aimYaw, _visualY, _turn, _base, _lift) = (old._yaw, old._wantYaw, old._aimYaw, old._visualY, old._turn, old._base, old._lift);
        _came = old._came;
        (_placed, _target, _standing, _treads, _still, _bed, _over) = (old._placed, old._target, old._standing, old._treads, old._still, old._bed, old._over);
        Array.Copy(old._feet, _feet, _feet.Length);
        Posing.TakeFrom(old.Posing);
        _unbroken.TakeFrom(old._unbroken); (_was, _seen, _cuts, _shift, _shiftYaw, _shiftAt, _shiftLong, _beside, _apart) = (old._was, old._seen, old._cuts, old._shift, old._shiftYaw, old._shiftAt, old._shiftLong, old._beside, old._apart);
        old.Touch?.TakeOver(old, this);
    }

    public void SetPose(PoseKind kind, float t)
    {
        if (kind == Kind) return;
        Kind = kind;
        Anim?.Play(kind, t);
    }

    /// <summary>
    /// Be who another body was, from this frame on: a new figure of the same person, dressed otherwise or drawn in another style. Where it is and how it
    /// goes, what it was in the middle of, where its feet stand, and the touch it is at with someone else all come over; nobody jumps, and nobody is let
    /// go of. Asked once this body has been given its own posing (<see cref="Wear"/>); the other is not to be stepped again.
    /// </summary>
    public void TakeFrom(Puppet old)
    {
        Motion = old.Motion;
        Anim.TakeFrom(old.Anim);
        Same(old);
    }

    /// <summary>How far something has carried them, a car they sit in. Their hair and clothes go along with it and do not stream behind.</summary>
    public Vector3 CabTravel;

    readonly Unbroken _unbroken = new();
    // (Which touch it was the last time, 0 for none; and who with, for as long as they are there at all: a touch that is over, and a body that is gone, are let go of.)
    long _was, _seen; int _cuts; float _apart; WeakReference<Puppet>? _with; long Now => Touch?.Number ?? 0;
    Puppet? _beside { get => _with is not null && _with.TryGetTarget(out var p) ? p : null; set { if (value is null) _with = null; else if (_with is null) _with = new(value); else _with.SetTarget(value); } }
    Vector2 _shift; float _shiftYaw, _shiftAt = 1, _shiftLong = 1;

    /// <summary>The next <see cref="MoveTo"/> is not a way they go: they are there, turned so.</summary>
    public void Put() => _placed = false;

    public void MoveTo(float x, float z, float heading)
    {
        // (Put here, come in from a save or from another place: they are here, and nothing of what they were at is left.)
        if (!_placed) { _unbroken.Forget(); _shiftLong = 0; _beside = null; _was = _seen = Now; }
        // (Let go of in the middle of a touch, they do not stand where they would be of themselves in the next frame: they come back to it.)
        if (_placed && Now != _was && _was != 0 && Touch?.Follows(_was) != true)
        {
            var from = _target - new Vector2(x, z); float round = _wantYaw - heading; round -= MathF.Floor((round + MathF.PI) / MathF.Tau) * MathF.Tau;
            if (from.Length() < 1.2f && (from.Length() > 0.02f || MathF.Abs(round) > 0.1f)) (_shift, _shiftYaw, _shiftAt, _shiftLong) = (from, round, 0, 0.35f + 0.6f * from.Length() + 0.12f * MathF.Abs(round));
        }
        _was = Now;
        // (Let go of, they still stand against each other for a moment.)
        if (Touch is { } touch) (_beside, _apart) = (touch.Partner(this), 0);
        if (_shiftAt < _shiftLong) { float left = 1 - Mixer<int>.Smooth(_shiftAt / _shiftLong); (x, z, heading) = (x + _shift.X * left, z + _shift.Y * left, heading + _shiftYaw * left); }
        _target = new Vector2(x, z);
        _wantYaw = heading;
        if (_placed) return;
        _placed = true;
        Motion.Primed = false;
        Motion.Track(x, z, 0);
        _yaw = heading;
        _visualY = Ground(x, z);
        Replant();
    }

    /// <summary>One frame of a living figure.</summary>
    public void Step(float dt)
    {
        _shiftAt += dt;
        if (Touch is null && _beside is not null && (_apart += dt) > 1.5f) _beside = null;
        var from = new Vector2(Motion.X, Motion.Z);
        Motion.Track(_target.X, _target.Y, dt);
        // (Put somewhere else, not walked there: everything that eases starts again where it is now.)
        if (from.DistanceTo(new Vector2(Motion.X, Motion.Z)) > Motion.TrackSnap) { _yaw = _wantYaw; _visualY = Ground(Motion.X, Motion.Z); Replant(); _unbroken.Forget(); _seen = Now; }
        // (On a belt the ground goes by under them.)
        float speed = MathF.Max(Motion.Speed, Anim.Acts.Belt);
        // Idle and walk are the body's own choice, from how fast it is going.
        // (A step or two to someone, or back from them, is taken by the feet themselves: <see cref="Tread"/>.)
        if (Touch is { Act.Lifts: false } && Kind == PoseKind.Walk) SetPose(PoseKind.Idle, 0.25f);
        else if (Kind is PoseKind.Idle or PoseKind.Walk && Touch is null or { Act.Lifts: true })
        {
            // (Not while getting up: they are carried forward onto their feet, and walk from there.)
            var walkOrStand = Carried || Kind == PoseKind.Idle && Anim.Seated > 0.03f ? PoseKind.Idle : speed < Clips.WalkFrom + (Kind == PoseKind.Walk ? 0 : 0.08f) ? PoseKind.Idle : PoseKind.Walk;
            if (walkOrStand != Kind) SetPose(walkOrStand, walkOrStand == PoseKind.Walk ? 0.22f : 0.35f);
        }
        if (dt > 0)
        {
            float round = _wantYaw - _aimYaw;
            round -= MathF.Floor((round + MathF.PI) / (2 * MathF.PI)) * 2 * MathF.PI;
            _aimYaw += Math.Clamp(round, -TurnRate * dt, TurnRate * dt);
            _yaw = _turn.StepAngle(_aimYaw, 0.085f, dt);
        }
        Motion.Lean(_yaw, dt, Kind is PoseKind.Idle or PoseKind.Walk);
        Root = new Transform3D(new Basis(Quaternion.FromEuler(new Vector3(Motion.Pitch, _yaw, Motion.Roll))), new Vector3(Motion.X, _visualY, Motion.Z)); // YXZ, as the wrapper's order

        Anim.Hold = false;
        Anim.Look = LookAngles();
        Posing.FloorY = _standing ? -Lift / Plan.Marks.Scale : 0;
        Anim.Together = Touch is null ? null : _bend ??= layer => Touch?.Bend(this, layer);
        Anim.Calm = Touch is not null || Little is not null;
        Anim.Step(dt, speed, SeatHeight);
        Little?.Shape(this, dt);
        Touch?.Reach(this, dt);
        Posing.Room?.Clear(Posing, dt);
        // (A touch over, or another in its place that did not come out of it; one cut short; an arm that goes another way round.)
        if (_seen != 0 && (Now != _seen ? Touch?.Follows(_seen) != true : Touch!.Cuts != _cuts)) _unbroken.Break();
        else if (Touch?.Turns(this) is { } turns) { if (turns.Left) _unbroken.Break(1); if (turns.Right) _unbroken.Break(-1); }
        (_seen, _cuts) = (Now, Touch?.Cuts ?? 0);
        // (On their way to a seat or a bed too the feet are where the pose has them: told to sit or to lie while down on their heels for a child, the legs swung out from under the hips that were still on their way.)
        _unbroken.Step(Posing, Touch is not null, Kind is PoseKind.Idle or PoseKind.Talk or PoseKind.Walk or PoseKind.Sit or PoseKind.Lie or PoseKind.Sleep, Kind == PoseKind.Walk, dt);
        // (Last: whatever eases above, no arm goes through the sides of a cabin.)
        Posing.KeepIn(Within, Skeleton, dt);
        Stand(dt);
        OverTheBed();
    }

    /// <summary>A still: the pose at <paramref name="phase"/>, grounded, no motion. <see cref="Root"/> is where the caller put it.</summary>
    public void Still(float dt, float phase, float baseY)
    {
        Anim.Hold = true;
        Anim.Look = null;
        Anim.Cycles = phase / (2 * MathF.PI);
        Anim.Step(dt, Kind == PoseKind.Walk ? StillWalkSpeed : 0, SeatHeight);
        Posing.Room?.Clear(Posing);
        PutDown(baseY);
    }

    Action<PoseDelta>? _bend;

    float LowestSole(int side)
    {
        if (Posing.Sets is not { } s) return 0;
        if (side == 0) return MathF.Min(LowestSole(1), LowestSole(-1));
        var set = side > 0 ? s.SoleL : s.SoleR;
        return set.Empty ? 0 : Posing.Lowest(set).Y * Plan.Marks.Scale;
    }

    Vector3 Ankle(int side) => Posing.Frames()[side > 0 ? Bone.FootL : Bone.FootR].Origin * Plan.Marks.Scale;

    /// <summary>
    /// Put the posed figure on what carries it: standing, the soles on the ground, each foot on the ground
    /// under it where that is uneven (the leg on the higher ground bent at the knee); asleep, the seat on
    /// the mattress; seated, where the seat put it. <paramref name="baseY"/> is the world height this stands at.
    /// </summary>
    void PutDown(float baseY)
    {
        if (Kind == PoseKind.Sleep) { Lift = BedHeight - (Posing.Rests is { } rests ? Posing.Lowest(rests).Y * Plan.Marks.Scale : 0); return; }
        if (Kind is PoseKind.Sit or PoseKind.Lie) { Lift = 0; return; }
        float y = -LowestSole(0);
        if (PlantFeet && Kind != PoseKind.Walk)
        {
            float s = Plan.Marks.Scale;
            var at = Space * Root;
            Vector3 l = at * Ankle(1), r = at * Ankle(-1);
            float riseL = Ground(l.X, l.Z) - baseY;
            float riseR = Ground(r.X, r.Z) - baseY;
            if (MathF.Abs(riseL - riseR) > 0.003f)
            {
                Posing.PlantFeet(riseL / s, riseR / s);
                // (No sole below its own ground, and the lower one on it.)
                y = MathF.Max(riseL - LowestSole(1), riseR - LowestSole(-1));
            }
            else y += riseL;
        }
        // While standing up out of a seat (or sitting down) the hips ride between: the soles keep to the floor.
        Lift = y;
    }

    /// <summary>One foot against the ground: the height of what is under it (eased), and how far it is held from where the pose has it.</summary>
    /// <summary>The steepest ground a sole lies along (metres a metre): what people can still walk up.</summary>
    const float MostLean = 0.8f;
    /// <summary>How far the heel is behind the ankle, for each metre the toes are before it.</summary>
    const float HeelBack = 0.4f;
    struct Foot { public Spring Under; public Vector2 Slope, Over; public Vector2 Held, Go, At, Slip; public float On; public bool Stands;
        // Kept where it was set down (Tread): where, how it points, and the step it is taking (0..1; 1: none).
        public Vector2 Set, From, Goal; public float Yaw, YawFrom, YawGoal, Stride, Long, High, Turn;
        // How high a step has it, and what is left of that after the treading.
        public float Up; }
    readonly Foot[] _feet = new Foot[2];
    bool _standing;

    void Replant()
    {
        _turn = new Spring(_yaw); _aimYaw = _yaw;
        _base = new Spring(_visualY);
        _standing = _treads = false; // (nor is a foot on its way from where they were)
    }

    /// <summary>How far a held foot may be from the pose's own (metres): past it, it slides.</summary>
    const float MostHeld = 0.16f;

    /// <summary>
    /// Put the posed body on what carries it. The height is a blend by the poses in the mix (the soles on
    /// the ground, the seat on the mattress, or where the seat put it), so sitting down, lying down and
    /// getting up cross over with the pose. Upright, each foot is put on its own ground (a stair, a slope)
    /// and none goes under it; walking, the standing foot stays where it came down. Every correction is
    /// eased or grows from nothing: none can move a foot at once.
    /// </summary>
    void Stand(float dt)
    {
        float s = Plan.Marks.Scale;
        float up = 0, bed = 0, walk = 0, sum = 0;
        foreach (var e in Anim.Mix.Entries)
        {
            sum += e.Weight;
            if (e.State.Kind == PoseKind.Sleep) bed += e.Weight;
            else if (e.State.Kind is not (PoseKind.Sit or PoseKind.Lie)) up += e.Weight;
            if (e.State.Kind == PoseKind.Walk) walk += e.Weight;
        }
        if (sum > 0) { up /= sum; bed /= sum; walk /= sum; }
        up *= 1 - Posing.Borne;

        // The ground under each foot, a swinging foot's looked for a little ahead of it.
        var flat = Space * Root;
        Span<Vector3> ankle = stackalloc Vector3[2];
        Span<float> sole = stackalloc float[2];
        for (int f = 0; f < 2; f++) { ankle[f] = flat * Ankle(f == 0 ? 1 : -1); sole[f] = LowestSole(f == 0 ? 1 : -1); }
        float belt = Anim.Acts.Belt, speed = MathF.Max(Motion.Speed, belt), lower = MathF.Min(sole[0], sole[1]);
        var ahead = speed > 0.2f ? new Vector2(Motion.Vx, Motion.Vz) / speed * MathF.Min(0.16f, speed * 0.12f) : Vector2.Zero;
        var toe = new Vector2(MathF.Sin(_yaw), MathF.Cos(_yaw)) * (0.15f * s);
        for (int f = 0; f < 2; f++)
        {
            // (The whole shoe, heel to toe: with only the ankle looked at, toes went into the next tread.
            // A foot that is down keeps the tread it came down on.)
            float x = ankle[f].X + _feet[f].Held.X, z = ankle[f].Z + _feet[f].Held.Y;
            float under = Ground(x, z);
            // (On a slope the sole lies along it, heel to toe: over a bend in the ground it stands on both ends, or on the crest.)
            var slope = Slope?.Invoke(x, z) ?? Vector2.Zero;
            if (slope != Vector2.Zero || Slope?.Invoke(x + toe.X, z + toe.Y) is { } next && next != Vector2.Zero)
            {
                var along = toe / (0.15f * s);
                float front = Ground(x + toe.X, z + toe.Y), back = Ground(x - toe.X * HeelBack, z - toe.Y * HeelBack);
                slope += along * ((front - back) / (0.15f * s * (1 + HeelBack)) - along.Dot(slope));
                under = MathF.Max(under, back + (front - back) * HeelBack / (1 + HeelBack));
            }
            slope = slope.LimitLength(MostLean);
            slope = _standing ? _feet[f].Slope.Lerp(slope, 1 - MathF.Exp(-dt / 0.05f)) : slope;
            if (slope.LengthSquared() < 1e-6f) slope = Vector2.Zero;
            if (_standing && _feet[f].Stands && slope == Vector2.Zero) under = MathF.Max(under, _feet[f].On);
            else if (walk > 0.5f && slope == Vector2.Zero)
            {
                under = MathF.Max(under, MathF.Max(Ground(x + toe.X, z + toe.Y), Ground(x - toe.X * 0.4f, z - toe.Y * 0.4f)));
                if (sole[f] > lower + 0.03f) under = MathF.Max(under, Ground(x + toe.X + ahead.X, z + toe.Y + ahead.Y));
            }
            // (What is eased is a tread's edge. Up and down a slope the ground goes with the foot, or it would lag centimetres behind a stride.)
            float climb = under - _feet[f].On;
            if (_standing && (slope != Vector2.Zero || _feet[f].Slope != Vector2.Zero) && MathF.Abs(climb) < 1.2f * new Vector2(x, z).DistanceTo(_feet[f].Over) + 0.002f)
                _feet[f].Under.Value += climb;
            _feet[f].On = under;
            if (_standing) _feet[f].Under.Step(under, 0.045f, dt);
            else _feet[f] = new Foot { Under = new Spring(under), On = under, At = new Vector2(ankle[f].X, ankle[f].Z) };
            _feet[f].Slope = slope;
            _feet[f].Over = new Vector2(x, z);
        }
        // The body stands over the lower of the two; its height above eases, so a stride's heel does not jolt it.
        float ground = PlantFeet ? MathF.Min(_feet[0].Under.Value, _feet[1].Under.Value) : Ground(Motion.X, Motion.Z);
        ground = Mathf.Lerp(SeatFloor ?? Ground(Motion.X, Motion.Z), ground, up);
        var here = new Vector2(Motion.X, Motion.Z);
        if (_standing && PlantFeet) _base.Value += (_feet[0].Slope + _feet[1].Slope).Dot(here - _came) / 2 * up;
        _came = here;
        _visualY = _standing ? _base.Step(ground, StepsUp ? 0.02f : 0.07f, dt) : (_base = new Spring(ground)).Value;
        float stood = Root.Origin.Y;
        Root = new Transform3D(Root.Basis, new Vector3(Root.Origin.X, _visualY, Root.Origin.Z));
        float want = -lower * up;
        if (bed > 0) want += bed * (BedHeight - (Posing.Rests is { } rests ? Posing.Lowest(rests).Y * s : 0));
        Lift = _standing && walk > 0.01f ? _lift.Step(want, 0.03f, dt) : (_lift = new Spring(want)).Value;
        bool first = !_standing;
        _standing = true;
        // Sat on a slope each foot reaches for its own ground too, by as much of the pose as is sitting.
        float sat = SeatFloor is null || Posing.LegsUp > 0.5f ? 0 : Math.Max(0, 1 - up - bed);
        if (up + sat < 0.01f) { _feet[0].Held = _feet[1].Held = _feet[0].Go = _feet[1].Go = Vector2.Zero; _feet[0].Stands = _feet[1].Stands = false; return; }

        // In a touch, and after it until they walk off, a foot is where it was set down till it steps.
        bool treads = up > 0.98f && walk < 0.06f && Little is null && (_treads || Touch is { Act.Lifts: false });
        if (treads) Tread(ankle, dt, !_treads);
        else if (_treads) for (int f = 0; f < 2; f++) _feet[f].Go = _feet[f].Slip = Vector2.Zero;
        _treads = treads;
        int stands = treads || walk <= 0.5f || speed < 0.1f || Little is { OnFours: > 0.3f } ? -1 : sole[0] < sole[1] - 0.004f ? 0 : sole[1] < sole[0] - 0.004f ? 1 : _feet[1].Stands ? 1 : 0;
        var inv = (Space * Root * new Transform3D(Basis.Identity, new Vector3(0, Lift, 0))).AffineInverse();
        // The belt carries a foot that is down back with it.
        var going = new Vector2(MathF.Sin(_yaw), MathF.Cos(_yaw)) * -belt;
        for (int f = 0; f < 2; f++)
        {
            ref var foot = ref _feet[f];
            var at = new Vector2(ankle[f].X, ankle[f].Z);
            // (Caught in the middle of a step as the treading ends, it comes down and round, and is not there at once.)
            float fall = treads ? 1 : MathF.Exp(-dt / 0.05f), lifted = foot.Up = foot.Up * fall < 1e-4f ? 0 : foot.Up * fall; if (!treads) foot.Turn = MathF.Abs(foot.Turn * fall) < 1e-3f ? 0 : foot.Turn * fall;
            if (treads) { foot.Stands = foot.Stride >= 1; lifted = foot.Up = foot.Stride < 1 ? foot.High * MathF.Sin(MathF.PI * foot.Stride) : 0; }
            // (A foot near the ground is down; both are off it in a run's flight.)
            else if (f == stands && Lift + sole[f] < 0.02f)
            {
                // It stays where it is: what the pose moved it by this frame is taken back.
                // (Coming down it is brought to a stop from however fast it was going, in a few frames.)
                if (!first && dt > 0)
                {
                    foot.Slip *= MathF.Exp(-dt / Mathf.Lerp(0.025f, 0.015f, Math.Clamp(speed - 1.2f, 0, 1)));
                    var held = foot.Held;
                    foot.Held += foot.At - at + (foot.Slip + going) * dt;
                    foot.Go = (foot.Held - held) / dt;
                }
                foot.Stands = true;
                float l = foot.Held.Length();
                if (l > MostHeld) foot.Held *= MostHeld / l;
            }
            else
            {
                foot.Stands = false;
                var drawn = foot.At + foot.Held;
                // (Let go it goes on as it went and is drawn in to the pose's own: neither at once.)
                Spring x = new(foot.Held.X) { Velocity = foot.Go.X }, z = new(foot.Held.Y) { Velocity = foot.Go.Y };
                foot.Held = new Vector2(x.Step(0, 0.05f, dt), z.Step(0, 0.05f, dt));
                foot.Go = new Vector2(x.Velocity, z.Velocity);
                if (foot.Held.LengthSquared() < 1e-8f && foot.Go.LengthSquared() < 1e-6f) foot.Held = foot.Go = Vector2.Zero;
                foot.Slip = first || dt <= 0 ? Vector2.Zero : (at + foot.Held - drawn) / dt - going;
            }
            foot.At = at;
            float rise = PlantFeet ? foot.Under.Value - _visualY : 0;
            rise += MathF.Max(0, -(Lift + sole[f]) - 0.001f) + lifted;
            // How much of the slope the sole takes: all of it on the ground, none a hand's breadth over it.
            var lean = foot.Slope * Math.Clamp(1 - (Lift + sole[f] + lifted) / 0.12f, 0, 1);
            // (Heel up it stands on its toes, toes up on its heel: the ground there is another than under the ankle.)
            if (foot.Slope != Vector2.Zero)
            {
                var points = flat.Basis * Posing.Frames()[f == 0 ? Bone.FootL : Bone.FootR].Basis.Z;
                rise += (foot.Slope - lean).Dot(toe) * Mathf.Lerp(-HeelBack, 1, Mathf.SmoothStep(0.15f, -0.15f, points.Y));
            }
            if (MathF.Abs(rise) < 1e-5f && foot.Held == Vector2.Zero && foot.Turn == 0 && !treads && lean == Vector2.Zero) continue;
            // (Turned about the ankle a sole comes nearer the ground under it.)
            rise += (ankle[f].Y - flat.Origin.Y - sole[f]) * (MathF.Sqrt(1 + lean.LengthSquared()) - 1);
            // (The ankles were read before the body went up or down with the ground this frame. On stairs that frame has always been left out.)
            rise += (_visualY - stood) * Math.Clamp(foot.Slope.Length() / 0.1f, 0, 1);
            var target = new Vector3(at.X + foot.Held.X, ankle[f].Y + Lift + rise, at.Y + foot.Held.Y);
            Posing.LockFoot(f == 0 ? 1 : -1, inv * target / s, up + sat);
            if (treads || foot.Turn != 0 || lifted > 0) Posing.TurnFoot(f == 0 ? 1 : -1, foot.Turn, lifted * 1.8f);
            if (lean != Vector2.Zero)
            {
                var up3 = inv.Basis.Orthonormalized() * Vector3.Up;
                var normal = inv.Basis.Orthonormalized() * new Vector3(-lean.X, 1, -lean.Y).Normalized();
                Posing.LeanFoot(f == 0 ? 1 : -1, Quaternion.Identity.Slerp(new Quaternion(up3, normal), Math.Clamp(up + sat, 0, 1)));
            }
        }
    }

    bool _treads;
    float _still;
    Vector2 _came;

    /// <summary>
    /// Feet that stay: each is kept on the spot it was set down on, and turned as it was, whatever the body over it does. When
    /// that has gone too far from it (or has settled a little off it) it is lifted and set down where it belongs, one at a time.
    /// </summary>
    void Tread(ReadOnlySpan<Vector3> ankle, float dt, bool first)
    {
        Span<Vector2> want = stackalloc Vector2[2]; Span<float> way = stackalloc float[2], off = stackalloc float[2], posed = stackalloc float[2];
        var world = Space * Root;
        _still = Motion.Speed < 0.04f ? _still + dt : 0;
        for (int f = 0; f < 2; f++)
        {
            ref var foot = ref _feet[f];
            var at = new Vector2(ankle[f].X, ankle[f].Z);
            var toes = world.Basis * Posing.Frames()[f == 0 ? Bone.FootL : Bone.FootR].Basis.Z;
            posed[f] = MathF.Atan2(toes.X, toes.Z);
            (want[f], way[f]) = Touch?.FootSpot(this, f == 0 ? 1 : -1) is { } spot ? spot : (at, posed[f]);
            if (first) { foot.Set = at + foot.Held; foot.Yaw = posed[f]; foot.Stride = 1; }
            if (foot.Stride < 1)
            {
                bool fresh = foot.Stride <= 0; foot.Stride = MathF.Min(1, foot.Stride + dt / foot.Long);
                float u = Mixer<int>.Smooth((foot.Stride - 0.14f) / 0.72f); // (up before it goes, there before it is down)
                // (Where it comes down is settled while it is still up: a little ahead, if the body is on its way.)
                if (foot.Stride < 0.6f)
                {
                    var goal = want[f];
                    if (Touch?.FootSpot(this, f == 0 ? 1 : -1) is null) goal += (new Vector2(Motion.Vx, Motion.Vz) * ((1 - foot.Stride) * foot.Long * 0.7f)).LimitLength(0.12f);
                    // (Half way through a step the place it goes to moves no faster than a foot: a touch let go of there had it elsewhere in the next frame.)
                    if (fresh) (foot.Goal, foot.YawGoal) = (goal, way[f]);
                    else { foot.Goal = foot.Goal.MoveToward(goal, 1.8f * dt); foot.YawGoal += Math.Clamp(Round(way[f] - foot.YawGoal), -7 * dt, 7 * dt); }
                }
                foot.Set = foot.From.Lerp(foot.Goal, u); foot.Yaw = foot.YawFrom + Round(foot.YawGoal - foot.YawFrom) * u;
            }
            off[f] = (want[f] - foot.Set).Length() + MathF.Abs(Round(way[f] - foot.Yaw)) * 0.12f;
        }
        int next = off[0] >= off[1] ? 0 : 1; ref var step = ref _feet[next]; ref readonly var other = ref _feet[1 - next];
        float far = off[next];
        if (step.Stride >= 1 && (other.Stride >= 1 || other.Stride > 0.55f && far > 0.14f) && far > (_still > 0.12f ? 0.022f : 0.075f))
        {
            step.From = step.Set; step.YawFrom = step.Yaw; step.Stride = 0;
            step.Long = Math.Clamp(0.34f - far * 0.35f, 0.17f, 0.32f); step.High = Math.Clamp(0.028f + far * 0.2f, 0.03f, 0.08f);
        }
        for (int f = 0; f < 2; f++)
        {
            ref var foot = ref _feet[f];
            foot.Held = foot.Set - new Vector2(ankle[f].X, ankle[f].Z);
            foot.Turn = Round(foot.Yaw - posed[f]);
        }
    }

    static float Round(float a) => a - MathF.Floor((a + MathF.PI) / MathF.Tau) * MathF.Tau;

    /// <summary>What is round the body this frame, for the cloth and hair on it.</summary>
    public Around Around(Vector3 wind, float near = 1)
    {
        var world = Skeleton;
        world.Origin -= CabTravel;
        var seat = new Ledge();
        float floor = (Space * Root).Origin.Y;
        if (Kind == PoseKind.Sleep) seat = new Ledge { On = true, Top = floor + BedHeight, Edge = Ledge.Endless, Forward = System.Numerics.Vector3.UnitZ };
        else if (Kind == PoseKind.Sit)
        {
            if (Posing.LegsUp > 0.5f) return new Around { World = world, Scale = Plan.Marks.Scale, Other = _beside, Wind = wind, Seat = new Ledge { On = true, Top = floor + SeatHeight, Edge = Ledge.Endless, Forward = System.Numerics.Vector3.UnitZ }, Near = near };
            // (The seat ends a hand's breadth behind the knees, whatever it is: a chair, a stool, a sofa.)
            var g = Posing.Frames();
            var ahead = (Space * Root).Basis.Z.Normalized();
            // (In the frame the cloth is in, which has not been carried.)
            float knees = MathF.Min((world * g[Bone.ShinL].Origin).Dot(ahead), (world * g[Bone.ShinR].Origin).Dot(ahead));
            seat = new Ledge { On = true, Top = floor + SeatHeight, Edge = knees - 0.1f * Plan.Marks.Scale, Forward = BodyShell.Num(ahead) };
        }
        return new Around { World = world, Scale = Plan.Marks.Scale, Other = _beside, Wind = wind, Seat = seat, Near = near };
    }

    /// <summary>Where the head is (world), for others to look at.</summary>
    public Vector3 Head => Skeleton * (Posing.Frames()[Bone.Head].Origin + new Vector3(0, 0.08f, 0.05f));

    /// <summary>The look target as yaw and pitch from the head's forward, in the body's frame.</summary>
    (float, float)? LookAngles()
    {
        if (LookTarget is not { } target) return null;
        var local = (Space * Root).Basis.Inverse() * (target - Head);
        if (local.LengthSquared() < 0.01f) return null;
        return LookAt.Angles(local.X, local.Y, local.Z);
    }
}

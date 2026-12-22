using System;
using Godot;
using Hearth.Anim;
using Expression = Hearth.Anim.Expression;
using Hearth.People.LookData;

namespace Hearth.People;

/// <summary>
/// The drawn body's motion toward the sim's positions (Motion, trackMotion and leanMotion in
/// character.ts): an alpha-beta tracking filter on position and velocity, and a lean spring
/// driven by the change in velocity.
/// </summary>
public sealed class Motion
{
    public bool Primed;
    public float Tx, Tz, Still, X, Z, Vx, Vz, Ax, Az, Pitch, Roll, PitchV, RollV;

    public const float TrackSnap = 0.75f;
    const float StillAfter = 0.11f, TrackTime = 0.07f, LeanPerAccel = 0.012f, LeanMost = 0.11f, LeanStiff = 70, LeanDamp = 11;

    public static Motion Fresh(float x, float z) => new() { Primed = true, Tx = x, Tz = z, X = x, Z = z };

    void Reset(float x, float z) { var f = Fresh(x, z); Primed = true; Tx = x; Tz = z; Still = 0; X = x; Z = z; Vx = Vz = Ax = Az = Pitch = Roll = PitchV = RollV = 0; _ = f; }

    public void Track(float x, float z, float dt)
    {
        float gap = MathF.Sqrt((x - X) * (x - X) + (z - Z) * (z - Z));
        if (!Primed || gap > TrackSnap || !(dt > 0))
        {
            if (!Primed || gap > TrackSnap) Reset(x, z);
            return;
        }
        float h = MathF.Min(dt, 0.1f);
        Still = MathF.Sqrt((x - Tx) * (x - Tx) + (z - Tz) * (z - Tz)) < 1e-6f ? Still + h : 0;
        Tx = x; Tz = z;
        if (Still > StillAfter)
        {
            float ease0 = 1 - MathF.Exp(-h / TrackTime);
            float fade = MathF.Exp(-h / 0.05f);
            Ax += ((Vx * fade - Vx) / h - Ax) * (1 - MathF.Exp(-h / 0.12f));
            Az += ((Vz * fade - Vz) / h - Az) * (1 - MathF.Exp(-h / 0.12f));
            Vx *= fade; Vz *= fade;
            X += (x - X) * ease0; Z += (z - Z) * ease0;
            if (MathF.Sqrt((x - X) * (x - X) + (z - Z) * (z - Z)) < 0.002f) { X = x; Z = z; }
            return;
        }
        float alpha = 1 - MathF.Exp(-h / TrackTime);
        float beta = alpha * alpha / (2 - alpha);
        float px = X + Vx * h, pz = Z + Vz * h;
        float rx = x - px, rz = z - pz;
        float vx = Vx + beta / h * rx, vz = Vz + beta / h * rz;
        float ease = 1 - MathF.Exp(-h / 0.12f);
        Ax += ((vx - Vx) / h - Ax) * ease;
        Az += ((vz - Vz) / h - Az) * ease;
        Vx = vx; Vz = vz;
        X = px + alpha * rx; Z = pz + alpha * rz;
        if (MathF.Sqrt((x - X) * (x - X) + (z - Z) * (z - Z)) < 0.002f && MathF.Sqrt(vx * vx + vz * vz) < 0.05f) { X = x; Z = z; Vx = 0; Vz = 0; }
    }

    public void Lean(float yaw, float dt, bool free)
    {
        float h = Math.Clamp(dt, 0, 0.1f);
        if (h <= 0) return;
        float cos = MathF.Cos(yaw), sin = MathF.Sin(yaw);
        float forward = Ax * sin + Az * cos;
        float side = Ax * cos - Az * sin;
        float wantPitch = free ? Math.Clamp(forward * LeanPerAccel, -LeanMost, LeanMost) : 0;
        float wantRoll = free ? Math.Clamp(-side * LeanPerAccel, -LeanMost, LeanMost) : 0;
        int steps = Math.Max(1, (int)MathF.Ceiling(h / 0.01f));
        float k = h / steps;
        for (int i = 0; i < steps; i++)
        {
            PitchV += ((wantPitch - Pitch) * LeanStiff - PitchV * LeanDamp) * k;
            RollV += ((wantRoll - Roll) * LeanStiff - RollV * LeanDamp) * k;
            Pitch += PitchV * k;
            Roll += RollV * k;
        }
    }

    public float Speed => MathF.Sqrt(Vx * Vx + Vz * Vz);
}

/// <summary>
/// A person in the world: the API the rest of the game uses.
/// <list type="bullet">
/// <item><c>Person.Build(look)</c> makes the node with its figure.</item>
/// <item><c>MoveTo(x, z, heading)</c> gives the sim's position each tick; the drawn body follows with the tracking filter, leans, and walks at a pace matched to its speed.</item>
/// <item><c>SetPose(kind, t)</c> eases into a pose over t seconds (Idle and Walk are chosen from the speed).</item>
/// <item><c>Express(name, v)</c> sets a face move (jaw, smile, frown, browUp, browDown, pucker, blink).</item>
/// </list>
/// </summary>
/// <summary>
/// A person in the world: the API the rest of the game uses.
/// <list type="bullet">
/// <item><c>Person.Build(look)</c> makes the node with its figure.</item>
/// <item><c>MoveTo(x, z, heading)</c> gives the sim's position each tick; the drawn body follows with the tracking filter, leans, and walks at a pace matched to its speed.</item>
/// <item><c>SetPose(kind, t)</c> crossfades into a pose over t seconds (Idle and Walk are chosen from the speed).</item>
/// <item><c>Mood</c> is the resting face and posture (<see cref="FaceMap"/>); <c>React(slant)</c> a smile or a hurt look; <c>LookTarget</c> what the head turns to.</item>
/// <item><c>Express(name, v)</c> holds a face move at least at v (jaw, smile, frown, browUp, browDown, pucker, blink).</item>
/// </list>
/// The motion is the figure's <see cref="Animator"/>: keyframed clips over the body's own contact poses.
/// </summary>
public partial class Person : Node3D
{
    public Figure Figure { get; private set; } = null!;
    public Animator Anim { get; private set; } = null!;
    public Appearance Look { get; private set; } = null!;
    public readonly Motion Motion = new();
    /// <summary>The ground height under the person (the view sets it; default 0).</summary>
    public Func<float, float, float> Ground = (_, _) => 0;
    /// <summary>How much of the open wind reaches this person (0 indoors, 1 outside).</summary>
    public float Shelter = 1;
    /// <summary>The pace a still (Frozen) walking figure is drawn at, m/s.</summary>
    public float StillWalkSpeed = 1.4f;
    /// <summary>The idle's variation 0..3 (weight shift, hand on hip, a raised hand, the other leg).</summary>
    public int Manner { get => _manner; set { _manner = value; if (Anim is not null) Anim.Manner = value; } }
    int _manner;
    /// <summary>In a conversation (gestures, the face turned to the other).</summary>
    public bool Talking;
    /// <summary>Holding the floor in the conversation: the lips move and the hands talk.</summary>
    public bool Speaking;
    /// <summary>Eating: bites and chewing.</summary>
    public bool Eating;
    /// <summary>Seated: the seat's height above the floor (world metres), for Sit.</summary>
    public float SeatHeight = 0.46f;
    /// <summary>When true (the studio), the pose holds still at <see cref="Phase"/>; blink and sway stop.</summary>
    public bool Frozen;
    /// <summary>The resting face and the body's carriage, from the sim's emotion (<see cref="FaceMap.For"/>).</summary>
    public Expression Mood = FaceMap.For("content", 0.3f);
    /// <summary>What the person attends to (world point), or null to look ahead.</summary>
    public Vector3? LookTarget;
    /// <summary>A foot strikes the ground: which (1 left, -1 right) and where (world).</summary>
    public event Action<int, Vector3>? Footfall;

    /// <summary>Seconds between poses (0: every frame). The view sets it by how far away and how much in the picture the person is.</summary>
    public float Every;
    /// <summary>Too far for the face to show: its moves are left alone.</summary>
    public bool FaceHidden;
    float _waited;

    public PoseKind Kind { get; private set; } = PoseKind.Idle;
    /// <summary>A still's walk phase (radians through the cycle); the studio and the creator set it.</summary>
    public float Phase;
    float _yaw, _wantYaw, _visualY;
    bool _placed;
    float _blink = 2, _blinkHold, _blinkLen = 0.12f;
    Vector2 _glance, _look, _micro;
    float _glanceAt, _microAt;
    Expression _moodNow = FaceMap.For("content", 0.3f), _react;
    float _reactW, _reactT = 99, _faceTime;
    readonly float[] _face = new float[7];
    readonly float[] _manual = new float[7], _want = new float[7];
    /// <summary>Set by the bench: every person built from here on moves, blinks and glances the same way each run.</summary>
    public static int? Seed;
    readonly Random _rng = Seed is { } seed ? new Random(seed) : new Random();
    Babble _babble = new(1);

    public static Person Build(Appearance look)
    {
        var p = new Person { Name = "Person" };
        p.Rebuild(look);
        return p;
    }

    /// <summary>Build (or rebuild, when the look changes) the figure.</summary>
    public void Rebuild(Appearance look)
    {
        Look = look.Clone();
        if (Figure is not null) { RemoveChild(Figure); Figure.QueueFree(); }
        Figure = Figure.Build(Look);
        AddChild(Figure);
        int seed = _rng.Next();
        var anim = new Animator(Figure, seed) { Manner = _manner };
        anim.Footfall += side =>
        {
            if (Footfall is null || !IsInsideTree()) return;
            Footfall(side, GlobalTransform * Figure.Ankle(side));
        };
        if (Anim is not null) { anim.Play(Kind, 0); anim.Cycles = Anim.Cycles; }
        else anim.Play(Kind, 0);
        Anim = anim;
        _babble = new Babble(seed);
        _face[0] = Figure.RestJaw;
        _manual[0] = float.NegativeInfinity;
        _blink = 1.5f + (float)_rng.NextDouble() * 2;
        Anim.Hold = true;
        Anim.Step(0, 0, SeatHeight);
        Figure.ApplyPose();
        if (_held != null) AttachHeld();
    }

    /// <summary>
    /// Show a look that differs only in paint (colours, makeup) without a new figure: true when the
    /// figure was repainted in place, false when the look needs <see cref="Rebuild"/>.
    /// </summary>
    public bool Restyle(Appearance look)
    {
        if (Figure is null || Figure.Restyle(look.Clone()) is null) return false;
        Look = Figure.Look;
        return true;
    }

    /// <summary>
    /// Show a look on the figure in place where it can (paint, height, one shape key as a live morph):
    /// see <see cref="Figure.Edit"/>.
    /// </summary>
    public Figure.Edited Edit(Appearance look)
    {
        if (Figure is null) return Figure.Edited.Rebuild;
        var done = Figure.Edit(look.Clone());
        if (done == Figure.Edited.Done) Look = Figure.Look;
        return done;
    }

    /// <summary>Crossfade into a pose over <paramref name="t"/> seconds.</summary>
    public void SetPose(PoseKind kind, float t = 0.3f)
    {
        if (kind == Kind) return;
        Kind = kind;
        Anim?.Play(kind, t);
    }

    /// <summary>The sim's position and heading this tick (world metres, radians about up; 0 faces +z).</summary>
    public void MoveTo(float x, float z, float heading)
    {
        _target = new Vector2(x, z);
        _wantYaw = heading;
        if (!_placed)
        {
            _placed = true;
            Motion.Primed = false;
            Motion.Track(x, z, 0);
            _yaw = heading;
            _visualY = Ground(x, z);
        }
    }
    Vector2 _target;

    /// <summary>Hold a face move at least at <paramref name="v"/>: jaw, smile, frown, browUp, browDown, pucker, blink.</summary>
    public void Express(string name, float v)
    {
        int i = Array.IndexOf(HumanMorph.MoveNames, name);
        if (i < 0) throw new ArgumentException($"no face move {name}");
        _manual[i] = v;
        if (Frozen) Face(0);
    }

    /// <summary>React to something that just happened between people: a warm slant smiles (and may laugh), a cold one hurts.</summary>
    public void React(float slant)
    {
        var (face, w) = FaceMap.Reaction(slant);
        if (w <= 0) return;
        _react = face;
        _reactW = w;
        _reactT = 0;
        if (Kind is PoseKind.Sleep or PoseKind.Lie || Anim is null) return;
        if (slant > 0.25f) Anim.Gesture(Clips.Laugh, 0.8f);
        else if (slant < -0.25f) Anim.Gesture(Clips.Sigh, 0.9f);
    }

    /// <summary>Where the head is (world), for others to look at.</summary>
    public Vector3 HeadWorld
    {
        get
        {
            if (Figure?.Skeleton is not { } sk || !sk.IsInsideTree()) return GlobalPosition + new Vector3(0, 1.55f, 0);
            return sk.GlobalTransform * (sk.GetBoneGlobalPose(Bone.Head).Origin + new Vector3(0, 0.08f, 0.05f));
        }
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        Wind.Stir(dt);
        if (Figure is null) return;
        // (Nobody sees the pose of someone hidden; someone far off or out of the picture is posed less often.)
        if (!Frozen)
        {
            if (!Visible) return;
            _waited += dt;
            if (_waited < Every) return;
            dt = _waited;
            _waited = 0;
        }
        Figure.Posing.CarrySide = CarriesInFront && Kind is PoseKind.Idle or PoseKind.Walk or PoseKind.Talk ? HeldProps.For(_held)!.Hand : 0;
        Figure.Posing.CarryGrip = HeldProps.For(_held) is { Grip: > 0 };
        if (!Frozen) Step(dt);
        else Hold(dt);
        foreach (var swing in Figure.Swings) swing.Tick(dt, this);
        KeepHeldUpright();
    }

    /// <summary>The studio's still: the pose at <see cref="Phase"/>, grounded, no motion.</summary>
    void Hold(float dt)
    {
        Anim.Hold = true;
        Anim.Mood = Mood;
        Anim.Look = null;
        Anim.Cycles = Phase / (2 * MathF.PI);
        Anim.Step(dt, Kind == PoseKind.Walk ? StillWalkSpeed : 0, SeatHeight);
        Figure.ApplyPose();
        PutDown(GlobalPosition.Y);
        _moodNow = Mood;
        Face(0);
    }

    /// <summary>Lying (Sleep): the height of the mattress top above the person's ground (world metres).</summary>
    public float BedHeight = 0.5f;
    /// <summary>When the ground under the two feet differs (a step, a slope), each foot stands on its own ground.</summary>
    public bool PlantFeet = true;

    /// <summary>
    /// Put the posed figure on what carries it: standing, the soles on the ground, each foot on the ground
    /// under it where that is uneven (the leg on the higher ground bent at the knee); asleep, the seat on
    /// the mattress; seated, where the seat put it. <paramref name="baseY"/> is the world height this node stands at.
    /// </summary>
    void PutDown(float baseY)
    {
        if (Kind == PoseKind.Sleep) { Figure.Position = new Vector3(0, BedHeight - Figure.LowestSeat(), 0); return; }
        if (Kind is PoseKind.Sit or PoseKind.Lie) { Figure.Position = Vector3.Zero; return; }
        float y = -Figure.LowestSole();
        if (PlantFeet && Kind != PoseKind.Walk && IsInsideTree())
        {
            float s = Figure.Plan.Marks.Scale;
            var at = GlobalTransform;
            float riseL = Ground(ToWorld(at, Figure.Ankle(1)).X, ToWorld(at, Figure.Ankle(1)).Z) - baseY;
            float riseR = Ground(ToWorld(at, Figure.Ankle(-1)).X, ToWorld(at, Figure.Ankle(-1)).Z) - baseY;
            if (MathF.Abs(riseL - riseR) > 0.003f)
            {
                Figure.Posing.PlantFeet(riseL / s, riseR / s);
                Figure.ApplyPose();
                // (No sole below its own ground, and the lower one on it.)
                y = MathF.Max(riseL - Figure.LowestSole(1), riseR - Figure.LowestSole(-1));
            }
            else y += riseL;
        }
        // While standing up out of a seat (or sitting down) the hips ride between: the soles keep to the floor.
        Figure.Position = new Vector3(0, y, 0);
    }

    static Vector3 ToWorld(Transform3D at, Vector3 local) => at * local;

    /// <summary>How far each sole stands off the ground under it (world metres; left, right): 0 is planted.</summary>
    public (float left, float right) SoleGaps()
    {
        var at = Figure.GlobalTransform;
        float Gap(int side)
        {
            var ankle = at * Figure.Ankle(side);
            return at.Origin.Y + Figure.LowestSole(side) - Ground(ankle.X, ankle.Z);
        }
        return (Gap(1), Gap(-1));
    }

    void Step(float dt)
    {
        Motion.Track(_target.X, _target.Y, dt);
        float speed = Motion.Speed;
        // Idle and walk are the body's own choice, from how fast it is going.
        if (Kind is PoseKind.Idle or PoseKind.Walk)
        {
            var walkOrStand = speed < Clips.WalkFrom + (Kind == PoseKind.Walk ? 0 : 0.08f) ? PoseKind.Idle : PoseKind.Walk;
            if (walkOrStand != Kind) SetPose(walkOrStand, walkOrStand == PoseKind.Walk ? 0.22f : 0.35f);
        }
        float diff = Mathf.Wrap(_wantYaw - _yaw, -MathF.PI, MathF.PI);
        _yaw += diff * MathF.Min(1, dt * 10);
        float ground = Ground(Motion.X, Motion.Z);
        _visualY += (ground - _visualY) * MathF.Min(1, dt * 8);
        Motion.Lean(_yaw, dt, Kind is PoseKind.Idle or PoseKind.Walk);
        Position = new Vector3(Motion.X, _visualY, Motion.Z);
        Rotation = Vector3.Zero;
        Quaternion = Quaternion.FromEuler(new Vector3(Motion.Pitch, _yaw, Motion.Roll)); // YXZ, as the wrapper's order

        Anim.Hold = false;
        Anim.Mood = _moodNow;
        Anim.Talking = Talking;
        Anim.Speaking = Talking && Speaking;
        Anim.Eating = Eating;
        Anim.Look = LookAngles();
        Anim.Step(dt, speed, SeatHeight);
        Phase = Anim.Cycles * 2 * MathF.PI;
        Figure.ApplyPose();
        // The pose leaves the shoes a little above or below the ground: the lower sole is put on it.
        PutDown(_visualY);
        LockStance(dt);
        Face(dt);
    }

    // The standing foot, held where it came down while the body walks over it.
    int _stance;
    Vector3 _lock, _release;
    float _lockW, _releaseW;
    int _releaseSide;

    /// <summary>
    /// Foot locking: while walking, the lower foot is the standing one; where it came down it stays
    /// (two-bone IK pulls the ankle back to that spot), so the sole does not skate. The speed-matched
    /// cycle keeps the correction to a centimetre or two; a foot let go eases back to the clip.
    /// </summary>
    void LockStance(float dt)
    {
        bool walking = Kind == PoseKind.Walk && Anim.Mix.WeightOf(new Animator.State(PoseKind.Walk, 0)) > 0.6f && dt > 0;
        if (!walking || !IsInsideTree()) { _stance = 0; _lockW = 0; _releaseW = 0; return; }
        var at = Figure.GlobalTransform;
        var l = at * Figure.Ankle(1);
        var r = at * Figure.Ankle(-1);
        int lower = l.Y < r.Y - 0.004f ? 1 : r.Y < l.Y - 0.004f ? -1 : _stance;
        if (lower == 0) lower = l.Y <= r.Y ? 1 : -1;
        var ankle = lower > 0 ? l : r;
        if (lower != _stance)
        {
            if (_stance != 0) { _release = _lock; _releaseW = _lockW; _releaseSide = _stance; }
            _stance = lower;
            _lock = ankle;
            _lockW = 0;
        }
        // A lock too far from the pose (a turn, a stop) lets go and takes hold again where the foot is.
        var flatGap = new Vector2(_lock.X - ankle.X, _lock.Z - ankle.Z).Length();
        if (flatGap > 0.2f) { _lock = ankle; _lockW = 0; }
        _lockW = MathF.Min(1, _lockW + dt / 0.05f);
        _releaseW = MathF.Max(0, _releaseW - dt / 0.12f);
        float s = Figure.Plan.Marks.Scale;
        var inv = at.AffineInverse();
        void Hold(int side, Vector3 world, float w, Vector3 posed)
        {
            var target = new Vector3(world.X, posed.Y, world.Z);
            Figure.Posing.LockFoot(side, (inv * target) / s, w);
        }
        Hold(_stance, _lock, _lockW, ankle);
        if (_releaseW > 0) Hold(_releaseSide, _release, _releaseW * _releaseW, _releaseSide > 0 ? l : r);
        Figure.ApplyPose();
    }

    /// <summary>The look target as yaw and pitch from the head's forward, in the body's frame.</summary>
    (float, float)? LookAngles()
    {
        if (LookTarget is not { } target || !IsInsideTree()) return null;
        var head = HeadWorld;
        var local = GlobalTransform.Basis.Inverse() * (target - head);
        if (local.LengthSquared() < 0.01f) return null;
        return Hearth.Anim.LookAt.Angles(local.X, local.Y, local.Z);
    }

    /// <summary>
    /// The face this frame: the mood's face eased toward, a reaction laid over it, the lips moving in
    /// talk or chewing, the lids and the blinks, and the eyes leading the head toward what it looks at.
    /// </summary>
    void Face(float dt)
    {
        if (FaceHidden && !Frozen) return;
        _faceTime += dt;
        _moodNow = Expression.Lerp(_moodNow, Mood, 1 - MathF.Exp(-dt / 0.7f));
        bool asleep = Kind == PoseKind.Sleep;
        var face = asleep ? FaceMap.Table["asleep"] : _moodNow;
        _reactT += dt;
        float rw = FaceMap.ReactionEnvelope(_reactT) * _reactW;
        if (rw > 0 && !asleep) face = face.Over(_react, rw);

        var want = _want;
        want[6] = 0;
        want[1] = face.Smile; want[2] = face.Frown; want[3] = face.BrowUp; want[4] = face.BrowDown; want[5] = face.Pucker;
        want[0] = Figure.RestJaw + face.Jaw * 0.5f;
        if (asleep) want[0] = Figure.RestJaw + 0.07f;
        else if (Talking && Speaking && !Frozen)
        {
            var (jaw, round, wide) = _babble.Step(dt);
            want[0] = Figure.RestJaw + 0.08f + jaw * 0.5f;
            want[5] = MathF.Max(want[5], round * 0.55f);
            want[1] = want[1] * (1 - round * 0.6f) + wide * 0.22f;
            // The brows lift on the stressed syllables.
            want[3] = MathF.Max(want[3], jaw > 0.45f ? 0.25f * face.Energy : 0);
        }
        else if (Talking && !Frozen)
        {
            // Listening: a little smile, brows soft.
            want[1] = MathF.Max(want[1], 0.15f + 0.1f * face.Energy);
            want[3] = MathF.Max(want[3], 0.08f);
        }
        if (Eating && !Frozen && !(Anim?.Shots.Busy ?? false))
        {
            float chew = MathF.Max(0, MathF.Sin(_faceTime * 8.5f));
            want[0] = Figure.RestJaw + 0.05f + 0.16f * chew;
            want[5] = MathF.Max(want[5], 0.12f);
        }
        for (int i = 0; i < 6; i++) if (_manual[i] > float.NegativeInfinity && _manual[i] != 0) want[i] = MathF.Max(want[i], _manual[i]);
        if (_manual[0] > float.NegativeInfinity) want[0] = MathF.Max(want[0], _manual[0]);
        float ease = dt <= 0 ? 1 : MathF.Min(1, dt * 14);
        for (int i = 0; i < 6; i++)
        {
            _face[i] += (want[i] - _face[i]) * (i == 0 ? MathF.Min(1, ease * 1.6f) : ease);
            Figure.Express((HumanMove)i, _face[i]);
        }

        // Blinks: more often when tired or talking, sometimes with a glance; the lids hang by the mood.
        float closed = 0;
        if (!Frozen && !asleep)
        {
            _blink -= dt;
            if (_blink <= 0)
            {
                _blinkHold += dt;
                float u = _blinkHold / _blinkLen;
                closed = u < 0.4f ? u / 0.4f : MathF.Max(0, 1 - (u - 0.4f) / 0.6f);
                if (_blinkHold >= _blinkLen)
                {
                    float gap = (2.0f + (float)_rng.NextDouble() * 3.6f) * (1.1f - face.Lids * 0.5f) * (Talking ? 0.8f : 1);
                    // Now and then a double blink.
                    _blink = _rng.NextDouble() < 0.12 ? 0.18f : gap;
                    _blinkHold = 0;
                    _blinkLen = 0.1f + (float)_rng.NextDouble() * 0.06f + face.Lids * 0.08f;
                }
            }
        }
        float lids = asleep ? 1 : face.Lids * 0.8f;
        float manualBlink = _manual[6] > 0 ? _manual[6] : 0;
        Figure.Blink(MathF.Max(MathF.Max(lids + (1 - lids) * closed, manualBlink), 0));

        // The eyes: they get to a target before the head does, then saccade about it.
        _glanceAt -= dt * MathF.Max(0.2f, face.Saccades);
        if (_glanceAt <= 0 && !Frozen)
        {
            _glanceAt = Talking ? 0.7f + (float)_rng.NextDouble() * 1.5f : 0.5f + (float)_rng.NextDouble() * 2.2f;
            float wide = LookTarget is null ? (Talking ? 0.07f : 0.22f) : 0.06f;
            var next = new Vector2(((float)_rng.NextDouble() - 0.5f) * 2 * wide, ((float)_rng.NextDouble() - 0.5f) * wide * 0.7f);
            if ((next - _glance).Length() > 0.15f && _rng.NextDouble() < 0.35 && _blink > 0.3f) _blink = 0.01f;
            _glance = next;
        }
        _microAt -= dt;
        if (_microAt <= 0 && !Frozen)
        {
            _microAt = 0.15f + (float)_rng.NextDouble() * 0.35f;
            _micro = new Vector2(((float)_rng.NextDouble() - 0.5f) * 0.016f, ((float)_rng.NextDouble() - 0.5f) * 0.012f);
        }
        var lead = Vector2.Zero;
        if (Anim is { Look: { } aim } a)
        {
            var now = a.LookNow;
            lead = new Vector2(Math.Clamp(aim.Yaw - now.Yaw, -0.4f, 0.4f), -Math.Clamp(aim.Pitch - now.Pitch, -0.3f, 0.3f));
        }
        var target = _glance + lead + _micro;
        // A saccade is quick (most of the way in a frame or two).
        _look += (target - _look) * (dt <= 0 ? 1 : MathF.Min(1, dt * 28));
        Figure.Gaze(_look.X, asleep ? -0.3f : _look.Y - (Kind == PoseKind.Work ? 0.12f : 0) - face.Droop * 0.06f);
    }
}

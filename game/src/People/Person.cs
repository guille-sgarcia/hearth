using System;
using Godot;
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
public partial class Person : Node3D
{
    public Figure Figure { get; private set; } = null!;
    public Appearance Look { get; private set; } = null!;
    public readonly Motion Motion = new();
    /// <summary>The ground height under the person (the view sets it; default 0).</summary>
    public Func<float, float, float> Ground = (_, _) => 0;
    /// <summary>How much of the open wind reaches this person (0 indoors, 1 outside).</summary>
    public float Shelter = 1;
    /// <summary>The pace a still (Frozen) walking figure is drawn at, m/s.</summary>
    public float StillWalkSpeed = 1.4f;
    /// <summary>The idle's variation 0..3 (weight shift, hand on hip, a raised hand, the other leg).</summary>
    public int Manner;
    /// <summary>Talking moves the jaw in syllables over the expression.</summary>
    public bool Talking;
    /// <summary>Seated: the seat's height above the floor (world metres), for Sit.</summary>
    public float SeatHeight = 0.46f;
    /// <summary>When true (the studio), the pose holds still at <see cref="Phase"/>; blink and sway stop.</summary>
    public bool Frozen;

    public PoseKind Kind { get; private set; } = PoseKind.Idle;
    PoseKind _from = PoseKind.Idle;
    float _mix = 1, _mixTime = 0.3f;
    public float Phase;
    float _yaw, _wantYaw, _visualY;
    bool _placed;
    float _blink = 2, _blinkHold;
    Vector2 _glance, _look;
    float _glanceAt;
    readonly float[] _face = new float[7];
    readonly float[] _want = new float[7];
    readonly Random _rng = new();
    Quaternion[]? _kept;
    Vector3 _keptHips;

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
        _face[0] = _want[0] = Figure.RestJaw;
        _blink = 1.5f + (float)_rng.NextDouble() * 2;
        Figure.Posing.Pose(Kind, Phase, 0, Manner);
        Figure.ApplyPose();
    }

    /// <summary>Ease into a pose over <paramref name="t"/> seconds.</summary>
    public void SetPose(PoseKind kind, float t = 0.3f)
    {
        if (kind == Kind) return;
        _from = Kind;
        Kind = kind;
        _mixTime = MathF.Max(0.0001f, t);
        _mix = t <= 0 ? 1 : 0;
        _kept = null;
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

    /// <summary>Set a face move by name: jaw, smile, frown, browUp, browDown, pucker, blink.</summary>
    public void Express(string name, float v)
    {
        int i = Array.IndexOf(HumanMorph.MoveNames, name);
        if (i < 0) throw new ArgumentException($"no face move {name}");
        _want[i] = v;
        if (Frozen) { _face[i] = v; Figure.Express((HumanMove)i, v); }
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        Wind.Stir(dt);
        if (Figure is null) return;
        if (!Frozen) Step(dt);
        else Hold();
        foreach (var swing in Figure.Swings) swing.Tick(dt, this);
    }

    /// <summary>The studio's still: the pose at <see cref="Phase"/>, grounded, no motion.</summary>
    void Hold()
    {
        PoseNow(Kind == PoseKind.Walk ? StillWalkSpeed : 0);
        if (Kind == PoseKind.Sit) Figure.Posing.Seat(SeatHeight);
        Figure.ApplyPose();
        PutDown(GlobalPosition.Y);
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

    void PoseNow(float speed)
    {
        var posing = Figure.Posing;
        float stride = MathF.Min(1.4f, speed / Posing.WalkStrideSpeed);
        if (_mix < 1 && _kept is null)
        {
            posing.Pose(_from, Phase, stride, _from == PoseKind.Idle ? Manner : 0);
            _kept = new Quaternion[Bone.Count];
            for (int b = 0; b < Bone.Count; b++) _kept[b] = posing.R[b].Q;
            _keptHips = posing.HipsPos;
        }
        posing.Pose(Kind, Phase, stride, Kind == PoseKind.Idle ? Manner : 0);
        if (_mix < 1 && _kept is not null)
        {
            float m = _mix * _mix * (3 - 2 * _mix);
            for (int b = 0; b < Bone.Count; b++) posing.R[b].Q = _kept[b].Slerp(posing.R[b].Q, m);
            posing.HipsPos = _keptHips.Lerp(posing.HipsPos, m);
        }
    }

    void Step(float dt)
    {
        Motion.Track(_target.X, _target.Y, dt);
        float speed = Motion.Speed;
        // Idle and walk are the body's own choice, from how fast it is going.
        if (Kind is PoseKind.Idle or PoseKind.Walk)
        {
            var walkOrStand = speed < 0.35f ? PoseKind.Idle : PoseKind.Walk;
            if (walkOrStand != Kind) SetPose(walkOrStand, 0.25f);
        }
        if (_mix < 1) { _mix = MathF.Min(1, _mix + dt / _mixTime); if (_mix >= 1) _kept = null; }
        float diff = Mathf.Wrap(_wantYaw - _yaw, -MathF.PI, MathF.PI);
        _yaw += diff * MathF.Min(1, dt * 10);
        float ground = Ground(Motion.X, Motion.Z);
        _visualY += (ground - _visualY) * MathF.Min(1, dt * 8);
        Motion.Lean(_yaw, dt, Kind is PoseKind.Idle or PoseKind.Walk);
        Position = new Vector3(Motion.X, _visualY, Motion.Z);
        Rotation = Vector3.Zero;
        Quaternion = Quaternion.FromEuler(new Vector3(Motion.Pitch, _yaw, Motion.Roll)); // YXZ, as the wrapper's order
        Phase += dt * Figure.Posing.WalkRate(Kind == PoseKind.Walk ? speed : 0, 1);
        PoseNow(speed);
        if (Kind == PoseKind.Sit) Figure.Posing.Seat(SeatHeight);
        Figure.ApplyPose();
        // The pose leaves the shoes a little above or below the ground: the lower sole is put on it.
        PutDown(_visualY);

        // Blink, glance about, and the face's moves eased toward what is wanted.
        _blink -= dt;
        float closed = Kind == PoseKind.Sleep ? 1 : 0;
        if (_blink <= 0)
        {
            _blinkHold -= dt;
            closed = 1;
            if (_blinkHold <= 0) { _blink = 2.2f + (float)_rng.NextDouble() * 3.2f; _blinkHold = 0.11f; }
        }
        _glanceAt -= dt;
        if (_glanceAt <= 0)
        {
            _glanceAt = Talking ? 0.9f + (float)_rng.NextDouble() * 1.6f : 0.6f + (float)_rng.NextDouble() * 2.4f;
            float wide = Talking ? 0.07f : 0.24f;
            _glance = new Vector2(((float)_rng.NextDouble() - 0.5f) * 2 * wide, ((float)_rng.NextDouble() - 0.5f) * wide * 0.7f);
        }
        _look += (_glance - _look) * MathF.Min(1, dt * 22);
        Figure.Gaze(_look.X, Kind == PoseKind.Sleep ? -0.3f : _look.Y);
        var want = (float[])_want.Clone();
        if (Talking)
        {
            float t = Phase * 3.1f;
            float beat = MathF.Max(0, MathF.Sin(t) * 0.6f + MathF.Sin(t * 2.7f + 1.3f) * 0.4f);
            want[0] = Figure.RestJaw + 0.62f * beat;
            want[5] = MathF.Max(want[5], MathF.Max(0, MathF.Sin(t * 0.83f + 2)) * 0.45f);
            want[1] = MathF.Max(want[1], 0.3f);
        }
        float ease = MathF.Min(1, dt * 12);
        for (int i = 0; i < 6; i++)
        {
            _face[i] += (want[i] - _face[i]) * ease;
            Figure.Express((HumanMove)i, _face[i]);
        }
        Figure.Blink(MathF.Max(closed, _want[6]));
    }
}

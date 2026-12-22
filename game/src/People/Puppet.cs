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
    public readonly Motion Motion = new();
    public Animator Anim { get; private set; } = null!;
    public Posing Posing { get; private set; } = null!;
    public BodyPlan Plan { get; private set; } = null!;

    /// <summary>The ground height (world) under a point.</summary>
    public Func<float, float, float> Ground = (_, _) => 0;
    public float StillWalkSpeed = 1.4f, SeatHeight = 0.46f, BedHeight = 0.5f;
    public bool PlantFeet = true;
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

    float _yaw, _wantYaw, _visualY;
    bool _placed;
    Vector2 _target;

    public void Wear(Posing posing, BodyPlan plan, Animator anim)
    {
        Posing = posing;
        Plan = plan;
        Anim = anim;
    }

    public void SetPose(PoseKind kind, float t)
    {
        if (kind == Kind) return;
        Kind = kind;
        Anim?.Play(kind, t);
    }

    public void MoveTo(float x, float z, float heading)
    {
        _target = new Vector2(x, z);
        _wantYaw = heading;
        if (_placed) return;
        _placed = true;
        Motion.Primed = false;
        Motion.Track(x, z, 0);
        _yaw = heading;
        _visualY = Ground(x, z);
    }

    /// <summary>One frame of a living figure.</summary>
    public void Step(float dt)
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
        Root = new Transform3D(new Basis(Quaternion.FromEuler(new Vector3(Motion.Pitch, _yaw, Motion.Roll))), new Vector3(Motion.X, _visualY, Motion.Z)); // YXZ, as the wrapper's order

        Anim.Hold = false;
        Anim.Look = LookAngles();
        Anim.Step(dt, speed, SeatHeight);
        Posing.CarryProp();
        // The pose leaves the shoes a little above or below the ground: the lower sole is put on it.
        PutDown(_visualY);
        LockStance(dt);
    }

    /// <summary>A still: the pose at <paramref name="phase"/>, grounded, no motion. <see cref="Root"/> is where the caller put it.</summary>
    public void Still(float dt, float phase, float baseY)
    {
        Anim.Hold = true;
        Anim.Look = null;
        Anim.Cycles = phase / (2 * MathF.PI);
        Anim.Step(dt, Kind == PoseKind.Walk ? StillWalkSpeed : 0, SeatHeight);
        Posing.CarryProp();
        PutDown(baseY);
    }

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
        if (Kind == PoseKind.Sleep) { Lift = BedHeight - (Posing.Sets is { } sets && !sets.Seat.Empty ? Posing.Lowest(sets.Seat).Y * Plan.Marks.Scale : 0); return; }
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
        if (!walking) { _stance = 0; _lockW = 0; _releaseW = 0; return; }
        var at = Space * Root * new Transform3D(Basis.Identity, new Vector3(0, Lift, 0));
        var l = at * Ankle(1);
        var r = at * Ankle(-1);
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
        float s = Plan.Marks.Scale;
        var inv = at.AffineInverse();
        Hold(_stance, _lock, _lockW, ankle);
        if (_releaseW > 0) Hold(_releaseSide, _release, _releaseW * _releaseW, _releaseSide > 0 ? l : r);

        void Hold(int side, Vector3 world, float w, Vector3 posed) =>
            Posing.LockFoot(side, (inv * new Vector3(world.X, posed.Y, world.Z)) / s, w);
    }

    /// <summary>What is round the body this frame, for the cloth and hair on it.</summary>
    public Around Around(Vector3 wind, float near = 1)
    {
        var world = Skeleton;
        var seat = new Ledge();
        float floor = (Space * Root).Origin.Y;
        if (Kind == PoseKind.Sleep) seat = new Ledge { On = true, Top = floor + BedHeight, Edge = Ledge.Endless, Forward = System.Numerics.Vector3.UnitZ };
        else if (Kind == PoseKind.Sit)
        {
            // (The seat ends a hand's breadth behind the knees, whatever it is: a chair, a stool, a sofa.)
            var g = Posing.Frames();
            var ahead = (Space * Root).Basis.Z.Normalized();
            float knees = MathF.Min((world * g[Bone.ShinL].Origin).Dot(ahead), (world * g[Bone.ShinR].Origin).Dot(ahead));
            seat = new Ledge { On = true, Top = floor + SeatHeight, Edge = knees - 0.1f * Plan.Marks.Scale, Forward = BodyShell.Num(ahead) };
        }
        return new Around { World = world, Scale = Plan.Marks.Scale, Wind = wind, Seat = seat, Near = near };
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

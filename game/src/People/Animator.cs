using System;
using System.Collections.Generic;
using Godot;
using Hearth.Anim;
using Expression = Hearth.Anim.Expression;

namespace Hearth.People;

/// <summary>
/// A figure's animation tree. The base is a state machine of poses (idle, walk, sit, sleep, talk,
/// work), each the body's own contact pose from <see cref="Posing"/> (its arm hang, seat and hands at
/// a desk) with a keyframed clip from <see cref="Clips"/> playing over it; changing state crossfades
/// (<see cref="Mixer{T}"/>) while both keep running. The walk is the stroll, walk and run clips blended
/// by ground speed and played at the rate that keeps the standing foot still (<see cref="Gait"/>).
/// Over the base go additive layers: sitting down and standing up, one-shot gestures, the breath, the
/// mood's posture and the head turning toward what the person attends to. The feet are then stood on
/// the ground by <see cref="Person"/> (IK on uneven ground).
/// </summary>
public sealed class Animator
{
    public readonly record struct State(PoseKind Kind, int Variant);

    Posing P;
    public Mixer<State> Mix { get; private set; }
    public OneShots Shots { get; private set; } = new();
    readonly PoseDelta _d = new(), _layer = new();
    readonly Quaternion[] _acc = new Quaternion[Bone.Count];
    readonly Random _rng;
    float _thigh, _shank, _idleOffset;
    readonly Dictionary<int, (float Length, float Left, float Right)> _gaits = new();

    /// <summary>Walk cycles played so far (unwrapped; the fraction is where in the cycle the legs are).</summary>
    public float Cycles;
    float _breath, _exertion, _nextShot = 2, _nextShift = 8;
    Spring _lookYaw, _lookPitch, _lookOn;
    int _variant;
    PoseKind _kind = PoseKind.Idle;

    /// <summary>The mood's body language (slump, droop, energy), set by <see cref="Person"/>.</summary>
    public Expression Mood = Expression.Neutral;
    /// <summary>In a conversation; <see cref="Speaking"/>: holding the floor in it.</summary>
    public bool Talking, Speaking, Eating;
    /// <summary>The idle's own manner (a weight shift, a hand on the hip...): the variant it rests in.</summary>
    public int Manner;
    /// <summary>What they are at, played on the body.</summary>
    public ActPlayer Acts { get; private set; }
    /// <summary>What the head turns toward: yaw and pitch from the body's forward (radians), or null.</summary>
    public (float Yaw, float Pitch)? Look;
    /// <summary>The look as it is drawn now (yaw, pitch), for the eyes to lead it.</summary>
    public (float Yaw, float Pitch) LookNow => (_lookYaw.Value * _lookOn.Value, _lookPitch.Value * _lookOn.Value);
    /// <summary>A touch with someone else bends the body too, and stills its own habits (<see cref="Puppet.Touch"/>).</summary>
    public Action<PoseDelta>? Together;
    /// <summary>None of the body's own small habits now.</summary>
    public bool Calm;
    /// <summary>A still (the studio, the creator): the clips hold at their start, nothing is done on a whim, the breath holds.</summary>
    public bool Hold;
    /// <summary>A foot strikes the ground (1 left, -1 right) while walking.</summary>
    public event Action<int>? Footfall;

    public Animator(Posing posing, BodyPlan plan, int seed)
    {
        P = null!;
        Into(posing, plan);
        _rng = new Random(seed);
        Acts = new ActPlayer(seed ^ 0x5ac7);
        _turn = Apply;
        _idleOffset = (float)_rng.NextDouble();
        Mix = new Mixer<State>(new State(PoseKind.Idle, 0));
        for (int b = 0; b < Bone.Count; b++) _acc[b] = Quaternion.Identity;
        float Habit(int n) => MathF.Sin((seed % 9973) * 12.9898f * n + n * 4.1f);
        _own = new(Habit(1), Habit(2), Habit(3));
    }

    /// <summary>Pose this body from now on (the same person's, cut in other clothes).</summary>
    public void Into(Posing posing, BodyPlan plan)
    {
        P = posing;
        var j = plan.Joints;
        float s = plan.Marks.Scale;
        _thigh = (j[Bone.ShinL] - j[Bone.LegL]).Length() * s;
        _shank = (j[Bone.FootL] - j[Bone.ShinL]).Length() * s;
        _gaits.Clear();
    }

    /// <summary>
    /// Go on with what another body was doing, from the very moment it is at: a new figure for the same person (<see cref="Puppet.TakeFrom"/>).
    /// The clocks themselves come over, so the other must not be stepped again.
    /// </summary>
    public void TakeFrom(Animator old)
    {
        (Mix, Shots, Acts) = (old.Mix, old.Shots, old.Acts);
        (Cycles, _breath, _exertion, _nextShot, _nextShift, _nod) = (old.Cycles, old._breath, old._exertion, old._nextShot, old._nextShift, old._nod);
        (_lookYaw, _lookPitch, _lookOn, Look) = (old._lookYaw, old._lookPitch, old._lookOn, old.Look);
        (_variant, _kind, Manner, Mood) = (old._variant, old._kind, old.Manner, old.Mood);
        (Talking, Speaking, Eating, Calm, Hold, Afar) = (old.Talking, old.Speaking, old.Eating, old.Calm, old.Hold, old.Afar);
        Array.Copy(old._leans, _leans, _leans.Length);
        // (Its own small habits are the person's, not the figure's.)
        (_idleOffset, _own) = (old._idleOffset, old._own);
    }

    /// <summary>How far one walk cycle carries the body at this speed, and where in it each foot strikes.</summary>
    public (float Length, float Left, float Right) GaitAt(float speed)
    {
        int key = (int)MathF.Round(Math.Clamp(speed, 0.2f, 6) * 20);
        return _gaits.TryGetValue(key, out var g) ? g : _gaits[key] = Measure(key / 20f);
    }

    // (Apart from GaitAt: a method with a lambda allocates on every call, used or not.)
    (float Length, float Left, float Right) Measure(float v)
    {
        var d = new PoseDelta();
        var legs = Gait.LegsOf(t =>
        {
            d.Clear();
            Clips.Locomotion.Sample(v, t, d);
            return d;
        });
        float length = Gait.CycleLength(legs, _thigh, _shank);
        var (l, r) = Gait.Strikes(legs, _thigh, _shank);
        return (length, l, r);
    }

    /// <summary>Change the base state (an idle picks up its manner); the crossfade lasts <paramref name="seconds"/>.</summary>
    public void Play(PoseKind kind, float seconds)
    {
        if (kind == _kind && Mix.Current.Kind == kind) return;
        bool upright = kind is PoseKind.Idle or PoseKind.Walk or PoseKind.Talk;
        if (seconds > 0 && kind == PoseKind.Sit && _kind is (PoseKind.Idle or PoseKind.Walk or PoseKind.Talk)) Begin(Clips.SitDown, seconds, 1 - Seated);
        else if (seconds > 0 && upright && _kind == PoseKind.Sit) Begin(Clips.StandUp, seconds, Seated);
        _kind = kind;
        if (kind == PoseKind.Idle) _variant = Manner;
        // A gesture made standing does not carry into a walk or a bed.
        if (kind == PoseKind.Walk && !Acts.OnBelt || kind is PoseKind.Sleep or PoseKind.Lie) Shots.Cancel(0.25f);
        Mix.Play(new State(kind, kind == PoseKind.Idle ? _variant : 0), seconds);
    }

    public PoseKind Kind => _kind;

    /// <summary>How much of a seated or lying pose is still in the mix.</summary>
    public float Seated
    {
        get
        {
            float w = 0;
            foreach (var e in Mix.Entries) if (e.State.Kind is PoseKind.Sit or PoseKind.Sleep or PoseKind.Lie) w += e.Weight;
            return w;
        }
    }

    /// <summary>
    /// Pose the figure for this frame: advance the clocks by <paramref name="dt"/> (0 holds a still),
    /// at a ground <paramref name="speed"/>, seated at <paramref name="seat"/> metres when sitting.
    /// </summary>
    public void Step(float dt, float speed, float seat)
    {
        Mix.Tick(dt);
        Shots.Tick(dt);
        float walkW = 0;
        foreach (var e in Mix.Entries) if (e.State.Kind == PoseKind.Walk) walkW += e.Weight;
        if (walkW > 0 && dt > 0)
        {
            var gait = GaitAt(MathF.Max(speed, 0.4f));
            float from = Cycles;
            Cycles += dt * Gait.CycleRate(MathF.Max(speed, 0.4f), gait.Length);
            if (walkW > 0.5f && speed > Clips.WalkFrom)
            {
                if (Gait.Crossed(from, Cycles, gait.Left)) Footfall?.Invoke(1);
                if (Gait.Crossed(from, Cycles, gait.Right)) Footfall?.Invoke(-1);
            }
        }
        _exertion += (Math.Clamp((speed - 0.5f) / 3f, 0, 1) - _exertion) * MathF.Min(1, dt * (speed > 0.5f ? 0.15f : 0.05f));
        // (An act waits until the body has stopped and settled at it.)
        bool there = !Hold && Acts.OnBelt || !Hold && walkW < 0.05f && _kind is not (PoseKind.Walk or PoseKind.Sleep or PoseKind.Lie) && Mix.Current.Kind != PoseKind.Walk && (_kind == PoseKind.Sit) == (Seated > 0.5f);
        Acts.Step(dt, Shots, there, Talking);
        Behave(dt);

        // The base: every state still in the mix, posed and blended by its weight.
        float sum = 0, heaviest = -1;
        bool first = true;
        HandShape sl = HandShape.Relaxed, sr = HandShape.Relaxed;
        Vector3 hips = Vector3.Zero;
        foreach (var e in Mix.Entries)
        {
            if (e.Weight <= 1e-4f) continue;
            EvalState(e.State, Hold ? 0 : e.Time, speed, seat);
            sum += e.Weight;
            float t = e.Weight / sum;
            for (int b = 0; b < Bone.Count; b++) _acc[b] = first ? P.R[b].Q : _acc[b].Slerp(P.R[b].Q, t);
            hips = first ? P.HipsPos : hips.Lerp(P.HipsPos, t);
            first = false;
            if (e.Weight > heaviest) { heaviest = e.Weight; sl = P.ShapeL; sr = P.ShapeR; }
        }
        for (int b = 0; b < Bone.Count; b++) P.R[b].Q = _acc[b];
        P.HipsPos = hips;
        P.ShapeL = sl; P.ShapeR = sr;

        // The layers over it.
        _layer.Clear();
        Transitions(_layer, Hold ? 0 : dt);
        bool lying = _kind is PoseKind.Sleep or PoseKind.Lie;
        if (!lying || Shots.Busy) Shots.Sample(_layer);
        if (!Hold) _nod += dt;
        if (!Hold) _breath += dt * (lying ? 0.2f : 0.24f + 0.3f * _exertion);
        Clips.Breathe(_layer, _breath, lying ? 1.8f : (Speaking ? 0.7f : 1) * (1 + 1.6f * _exertion));
        if (!lying) Posture(_layer);
        Looking(_layer, dt, lying);
        Together?.Invoke(_layer);
        P.StandUpTo(_layer);
        P.Over(_layer, !lying, _turn);
        P.BearUp(_layer);
        for (int i = 0; i < 2; i++)
        {
            int side = i == 0 ? 1 : -1;
            P.HandTo(side, HandPlace.Neck, _layer.Neck[i], _layer[i == 0 ? Rig.HandL : Rig.HandR, 0]);
            P.HandTo(side, HandPlace.Heart, _layer.Heart[i], 0);
            P.HandTo(side, HandPlace.Mouth, _layer.Mouth[i], 0);
        }
        P.CarryProp();
        P.Reach(_layer.Aims);
    }

    void EvalState(State s, float time, float speed, float seat)
    {
        _d.Clear();
        switch (s.Kind)
        {
            case PoseKind.Walk:
                P.Neutral();
                Clips.Locomotion.Sample(MathF.Max(speed, 0.4f), Cycles, _d);
                Gaits(_d, speed);
                break;
            case PoseKind.Sit:
                P.Pose(PoseKind.Sit, 0);
                Clips.SitIdle.Sample(time / Clips.SitIdle.Seconds + _idleOffset, _d);
                break;
            case PoseKind.Sleep:
            case PoseKind.Lie:
                P.Pose(s.Kind, 0);
                Clips.SleepIdle.Sample(time / Clips.SleepIdle.Seconds + _idleOffset, _d);
                break;
            case PoseKind.Talk:
                P.Pose(PoseKind.Talk, 0);
                Clips.TalkIdle.Sample(time / Clips.TalkIdle.Seconds + _idleOffset, _d);
                break;
            case PoseKind.Work:
                P.Pose(PoseKind.Work, 0);
                Clips.WorkIdle.Sample(time / Clips.WorkIdle.Seconds + _idleOffset, _d);
                break;
            default:
                P.Pose(PoseKind.Idle, 0, 0, s.Variant);
                Clips.Idle.Sample(time / Clips.Idle.Seconds + _idleOffset, _d);
                break;
        }
        // (Standing, the body sways over feet that stay where they are.)
        P.Over(_d, s.Kind is PoseKind.Idle or PoseKind.Talk or PoseKind.Work, _turn);
        if (s.Kind == PoseKind.Sit) P.Seat(seat);
    }

    readonly Action<PoseDelta> _turn;

    /// <summary>Turn each bone by its offset about its parent's axes (YXZ), and move the hips.</summary>
    void Apply(PoseDelta d)
    {
        for (int b = 0; b < Bone.Count; b++)
        {
            float x = d.Rot[b * 3], y = d.Rot[b * 3 + 1], z = d.Rot[b * 3 + 2];
            if (x == 0 && y == 0 && z == 0) continue;
            P.R[b].Premultiply(BoneRot.FromEuler(new Vector3(x, y, z), "YXZ"));
        }
        P.HipsPos += new Vector3(d.Hx, d.Hy, d.Hz);
    }

    /// <summary>The lean of sitting down or standing up, on a clock of its own: the crossfade under it may be cut short or have three poses in it.</summary>
    struct Lean { public Clip? Clip; public float Time, Seconds, Weight, Leaving; }
    readonly Lean[] _leans = new Lean[2];

    void Begin(Clip clip, float seconds, float weight)
    {
        // (One going the other way fades out under it.)
        if (_leans[0].Clip is not null) { _leans[1] = _leans[0]; _leans[1].Leaving = 1; }
        _leans[0] = new Lean { Clip = clip, Seconds = MathF.Max(0.5f, seconds), Weight = weight, Leaving = -1 };
    }

    void Transitions(PoseDelta into, float dt)
    {
        for (int i = 0; i < _leans.Length; i++)
        {
            ref var l = ref _leans[i];
            if (l.Clip is null) continue;
            l.Time += dt;
            if (l.Leaving >= 0) l.Leaving -= dt / 0.2f;
            if (l.Time >= l.Seconds || (l.Leaving < 0 && i == 1)) { l = default; continue; }
            l.Clip.Sample(l.Time / l.Seconds, into, l.Weight * (l.Leaving < 0 ? 1 : Mixer<State>.Smooth(l.Leaving)));
        }
    }

    /// <summary>How far off whoever looks is: 0 close to, 1 across the street.</summary>
    public float Afar;
    /// <summary>1 a small child, 0 grown: they bounce.</summary>
    public float Youth;
    /// <summary>How angry the face is, for the body to be it too.</summary>
    float Cross => Math.Clamp((Mood.BrowDown - 0.45f) * 2.5f, 0, 1);

    /// <summary>How worn out, by the lids: a different thing from sorrow. Sorrow folds in on itself; this hangs loose, sways and nods.</summary>
    float Weary => Style.Step == 0 ? 0 : Math.Clamp((Mood.Lids - 0.2f) * 5, 0, 1) * Math.Clamp(Mood.Slump * 2, 0, 1);
    float _nod;
    /// <summary>How this person carries themselves: the chest, the chin, the head to one side (-1 to 1 each).</summary>
    System.Numerics.Vector3 _own;

    /// <summary>The walk by the mood and the years: a trudge with the arms hanging, a spring in the step, a stamp; a child's skip.</summary>
    void Gaits(PoseDelta d, float speed)
    {
        if (Style.Step == 0) return;
        float low = Math.Clamp(MathF.Max(Mood.Slump, Mood.Droop) * 1.2f, 0, 1), up = Math.Clamp(-Mood.Slump * 2.4f + (Mood.Energy - 1) * 1.2f, 0, 1), cross = Cross, w = Style.Of(0, 1, 1.25f), young = Youth;
        up *= 1 - cross; up = MathF.Min(1, up + 0.55f * young * (1 - low));
        float cycle = Cycles * MathF.Tau, beat = MathF.Cos(cycle * 2);
        float swing = 1 + (-0.55f * low + 0.45f * up + 0.35f * cross) * w;
        for (int side = 0; side < 2; side++)
        {
            int arm = side == 0 ? Rig.ArmL : Rig.ArmR, fore = arm + 1, leg = side == 0 ? Rig.LegL : Rig.LegR; float s = side == 0 ? 1 : -1;
            d[arm, 0] *= swing; d[fore, 0] = d[fore, 0] * (1 - 0.5f * low * w) - (0.35f * up + 0.45f * cross) * w * 0.6f;
            d[arm, 2] += s * (0.10f * up + 0.10f * cross + 0.10f * young) * w;
            // (Stamped, the knee comes higher; trudged, hardly up.)
            d[leg + 1, 0] *= 1 + (0.22f * cross + 0.25f * up - 0.18f * low) * w; d[leg, 0] *= 1 + (0.10f * cross + 0.10f * up) * w;
        }
        // Worn out they tip forward over their own feet and reel from side to side, the arms hanging straight down from the shoulders and
        // swinging as they will, the head rolling. Sorrow walks upright and small: the arms still and close, the head bowed.
        float weary = MathF.Min(1, Weary * w), sorry = low * (1 - weary), roll = MathF.Sin(cycle); low *= 1 - 0.75f * weary;
        d[Rig.Spine, 0] += 0.20f * weary; d[Rig.Chest, 0] += 0.10f * weary; d[Rig.Neck, 0] -= 0.22f * weary; d[Rig.Head, 0] -= 0.10f * weary;
        d[Rig.ArmL, 0] = d[Rig.ArmL, 0] * (1 + 0.9f * weary) - 0.34f * weary; d[Rig.ArmR, 0] = d[Rig.ArmR, 0] * (1 + 0.9f * weary) - 0.34f * weary;
        d[Rig.ForeL, 0] *= 1 - 0.8f * weary; d[Rig.ForeR, 0] *= 1 - 0.8f * weary; d[Rig.ShinL, 0] *= 1 - 0.15f * weary; d[Rig.ShinR, 0] *= 1 - 0.15f * weary;
        d[Rig.Spine, 2] += 0.11f * roll * weary; d[Rig.Head, 2] += (0.10f + 0.12f * MathF.Sin(cycle - 0.9f)) * weary; d.Hx += 0.03f * roll * weary;
        d[Rig.ArmL, 0] = d[Rig.ArmL, 0] * (1 - 0.5f * sorry) - 0.04f * sorry; d[Rig.ArmR, 0] = d[Rig.ArmR, 0] * (1 - 0.5f * sorry) - 0.04f * sorry;
        d[Rig.ForeL, 0] -= 0.12f * sorry; d[Rig.ForeR, 0] -= 0.12f * sorry; d[Rig.Neck, 0] += 0.04f * sorry; d[Rig.Head, 0] += 0.05f * sorry;
        d[Rig.Spine, 0] += (0.07f * low + 0.07f * cross - 0.03f * up) * w;
        d[Rig.Head, 0] += (0.06f * low - 0.03f * up + 0.03f * up * beat) * w; d[Rig.Head, 2] += 0.05f * young * MathF.Sin(cycle) * w;
        d[Rig.Chest, 1] *= 1 + (0.6f * up - 0.4f * low) * w; d[Rig.Spine, 2] += (0.03f * low + 0.035f * up) * MathF.Sin(cycle) * w;
        // (Up at the pass of the legs, down as each foot strikes.)
        d.Hy += (0.014f * up + 0.016f * young) * -beat * w * Math.Clamp(speed, 0, 1.4f) - 0.01f * low * w;
    }

    /// <summary>Slumped or upright, the head down or up: the mood carried in the body.</summary>
    void Posture(PoseDelta into)
    {
        // (Drawn people carry it plainly, plainer still from far off: across a room the back says it, not the mouth.)
        float loud = Style.Of(1, 2.1f, 2.6f) * (1 + (Style.Step == 0 ? 0 : 0.35f) * Afar);
        float s = Mood.Slump * loud, d = Mood.Droop * MathF.Min(1.1f, loud), cross = Cross * (loud - 1);
        if (_kind == PoseKind.Work) { s *= 0.4f; d *= 0.3f; cross *= 0.4f; }
        if (Together is not null) { s *= 0.3f; d *= 0.2f; cross *= 0.3f; }
        float weary = Weary * MathF.Min(1.3f, loud - 1) * (_kind == PoseKind.Work ? 0.4f : Together is not null ? 0.25f : 1);
        if (weary > 0)
        {
            // Hung from the shoulders, the belly forward and the head to one side; it sinks as they stand there, and comes up with a start.
            s *= 1 - 0.7f * MathF.Min(1, weary); d *= 1 - 0.7f * MathF.Min(1, weary);
            float u = _nod / 5.5f - MathF.Floor(_nod / 5.5f), sunk = u < 0.8f ? Mixer<State>.Smooth(u / 0.8f) : 1 - Mixer<State>.Smooth((u - 0.8f) / 0.07f), sway = MathF.Sin(_nod * 0.9f);
            into[Rig.Spine, 0] -= 0.05f * weary; into[Rig.Chest, 0] += 0.11f * weary;
            into[Rig.Neck, 0] += (0.02f + 0.07f * sunk) * weary; into[Rig.Head, 0] += (0.09f * sunk) * weary;
            into[Rig.Neck, 2] += 0.05f * weary; into[Rig.Head, 2] += (0.08f + 0.05f * sunk) * weary;
            if (_kind is PoseKind.Idle or PoseKind.Talk) { into.Hx += 0.014f * sway * weary; into[Rig.Spine, 2] += 0.03f * sway * weary; into.Hy -= 0.012f * weary; }
        }
        // The chest open and the chin up: the camera looks down on everyone, and a level head shows it only hair. Each by their own habit; the low less.
        if (Style.Step > 0 && _kind is PoseKind.Idle or PoseKind.Walk or PoseKind.Talk or PoseKind.Sit)
        {
            float open = (Together is null ? 1 : 0.35f) * (1 - 0.4f * Math.Clamp(Mood.Droop, 0, 1));
            into[Rig.Chest, 0] -= (0.035f + 0.012f * _own.X) * open; into[Rig.Neck, 0] -= (0.03f + 0.015f * _own.Y) * open; into[Rig.Head, 0] -= (0.045f + 0.02f * _own.Y) * open;
            into[Rig.Head, 2] += 0.030f * _own.Z * open; into[Rig.Head, 1] += 0.035f * _own.X * open;
        }
        // Angry: chest out over a lowered chin, the shoulders up and the elbows off the sides.
        into[Rig.Spine, 0] += 0.05f * cross; into[Rig.Chest, 0] -= 0.05f * cross; into[Rig.Neck, 0] += 0.09f * cross; into[Rig.Head, 0] += 0.02f * cross;
        if (_kind is PoseKind.Idle or PoseKind.Walk) { into[Rig.ArmL, 2] += 0.13f * cross; into[Rig.ArmR, 2] -= 0.13f * cross; into[Rig.ForeL, 0] -= 0.2f * cross; into[Rig.ForeR, 0] -= 0.2f * cross; }
        into[Rig.Spine, 0] += 0.045f * s;
        into[Rig.Chest, 0] += 0.035f * s;
        into[Rig.Neck, 0] += 0.03f * s + 0.07f * d;
        into[Rig.Head, 0] += 0.09f * d;
        into[Rig.ArmL, 0] -= 0.03f * MathF.Max(0, s);
        into[Rig.ArmR, 0] -= 0.03f * MathF.Max(0, s);
    }

    void Looking(PoseDelta into, float dt, bool lying)
    {
        float on = Look is null || lying ? 0 : 1;
        var (yaw, pitch) = Look ?? (0, 0);
        if (MathF.Abs(yaw) > LookAt.MostYaw) on = 0;
        // The head turns in about a quarter of a second, softer for a slow mood; it comes back slower.
        float half = 0.16f / MathF.Max(0.5f, Mood.Energy);
        if (on > 0)
        {
            _lookYaw.Step(yaw, half, dt);
            _lookPitch.Step(pitch, half, dt);
        }
        _lookOn.Step(on, on > _lookOn.Value ? 0.15f : 0.35f, dt);
        if (dt <= 0) { _lookYaw.Value = yaw; _lookPitch.Value = pitch; _lookOn.Value = on; }
        float w = Math.Clamp(_lookOn.Value, 0, 1);
        if (w <= 1e-3f) return;
        var (chest, neck, head, nx, hx) = LookAt.Share(_lookYaw.Value, _lookPitch.Value);
        if (_kind == PoseKind.Walk) chest *= 0.3f;
        into[Rig.Chest, 1] += chest * w;
        into[Rig.Neck, 1] += neck * w;
        into[Rig.Head, 1] += head * w;
        into[Rig.Neck, 0] += nx * w;
        into[Rig.Head, 0] += hx * w;
    }

    /// <summary>The small things a body does on its own: gestures in a talk, a bite, a weight shift, a stretch.</summary>
    void Behave(float dt)
    {
        if (dt <= 0 || Hold) return;
        if (Calm) { _nextShot = MathF.Max(_nextShot, 1.5f); _nextShift = MathF.Max(_nextShift, 2); return; }
        _nextShot -= dt * MathF.Max(0.4f, Mood.Energy);
        _nextShift -= dt;
        double roll = _rng.NextDouble();
        if (_kind == PoseKind.Idle && !Talking && !Acts.Busy && _nextShift <= 0 && Mix.Settled)
        {
            // Shift the weight to the other leg (and back, later).
            _nextShift = 7 + (float)_rng.NextDouble() * 9;
            int other = _variant == 3 ? (Manner == 3 ? 0 : Manner) : 3;
            _variant = other;
            Mix.Play(new State(PoseKind.Idle, other), 1.3f);
        }
        if (_nextShot > 0 || Shots.Busy) return;
        if (Acts.Busy || (Acts.Leads && !Talking)) { _nextShot = 1; return; }
        float energy = Math.Clamp(Mood.Energy, 0.4f, 1.5f);
        switch (_kind)
        {
            case PoseKind.Talk or PoseKind.Sit or PoseKind.Idle when Talking:
                if (Speaking)
                {
                    Shots.Play(Clips.Pick(Clips.Talking, roll), 0.6f + 0.4f * energy);
                    _nextShot = 0.6f + (float)_rng.NextDouble() * 2.2f;
                }
                else
                {
                    Shots.Play(Clips.Pick(Clips.Listening, roll), 0.8f);
                    _nextShot = 2 + (float)_rng.NextDouble() * 3;
                }
                break;
            case PoseKind.Sit or PoseKind.Idle when Eating:
                Shots.Play(Clips.Bite, 1, 0.4f, 0.4f);
                _nextShot = 2.2f + (float)_rng.NextDouble() * 2.5f;
                break;
            case PoseKind.Work:
                Shots.Play(roll < 0.7 ? Clips.LookUp : Clips.Stretch, 0.9f);
                _nextShot = 9 + (float)_rng.NextDouble() * 12;
                break;
            case PoseKind.Sleep:
                Shots.Play(Clips.Stir, 0.8f, 0.8f, 1);
                _nextShot = 18 + (float)_rng.NextDouble() * 25;
                break;
            case PoseKind.Idle when Mix.Settled:
                var c = Mood.Energy < 0.75f && roll < 0.5 ? Clips.RubNeck : Mood.Slump > 0.3f ? Clips.Sigh : Clips.Pick(Clips.Waiting, roll);
                Shots.Play(c, 0.85f);
                _nextShot = 10 + (float)_rng.NextDouble() * 14;
                break;
            case PoseKind.Sit when Mix.Settled:
                if (roll < 0.35) Shots.Play(Mood.Slump > 0.3f ? Clips.Sigh : Clips.Stretch, 0.6f);
                _nextShot = 12 + (float)_rng.NextDouble() * 14;
                break;
            default:
                _nextShot = 1;
                break;
        }
    }

    /// <summary>A gesture now (the studio, a reaction): played over the upper body.</summary>
    public void Gesture(Clip clip, float weight = 1)
    {
        Shots.Play(clip, weight);
        _nextShot = MathF.Max(_nextShot, clip.Seconds);
    }
}

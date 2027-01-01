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

    /// <summary>Where the sim's own path has them, smoothed (its place, the filter's idea of its speed, how fast that place went).</summary>
    float _px, _pz, _vx, _vz, _wentX, _wentZ;
    /// <summary>How fast the body goes.</summary>
    float _ux, _uz;

    public const float TrackSnap = 0.75f;
    const float StillAfter = 0.11f, TrackTime = 0.07f, StopTime = 0.1f, LeanPerAccel = 0.012f, LeanMost = 0.11f, LeanStiff = 70, LeanDamp = 11;
    // A body has weight: past a brisk walk it runs a little behind its place (seconds of what it goes faster than that),
    // which is the room it brakes in when the sim stops dead, and no foot can push it harder than this (m/s²).
    const float Brisk = 1.6f, Behind = 0.25f, MostPush = 13, CatchUp = 6;

    public void CopyFrom(Motion o)
    {
        (Primed, Tx, Tz, Still, X, Z, Vx, Vz, Ax, Az, Pitch, Roll, PitchV, RollV) = (o.Primed, o.Tx, o.Tz, o.Still, o.X, o.Z, o.Vx, o.Vz, o.Ax, o.Az, o.Pitch, o.Roll, o.PitchV, o.RollV);
        (_px, _pz, _vx, _vz, _wentX, _wentZ, _ux, _uz) = (o._px, o._pz, o._vx, o._vz, o._wentX, o._wentZ, o._ux, o._uz);
    }

    public static Motion Fresh(float x, float z) { var m = new Motion(); m.Reset(x, z); return m; }

    void Reset(float x, float z)
    {
        Primed = true; Tx = _px = X = x; Tz = _pz = Z = z;
        Still = _wentX = _wentZ = _vx = _vz = _ux = _uz = Vx = Vz = Ax = Az = Pitch = Roll = PitchV = RollV = 0;
    }

    public void Track(float x, float z, float dt)
    {
        float gap = MathF.Sqrt((x - _px) * (x - _px) + (z - _pz) * (z - _pz));
        if (!Primed || gap > TrackSnap || !(dt > 0))
        {
            if (!Primed || gap > TrackSnap) Reset(x, z);
            return;
        }
        float h = MathF.Min(dt, 0.1f);
        Follow(x, z, h);
        Carry(h);
    }

    /// <summary>The sim's path, smoothed.</summary>
    void Follow(float x, float z, float h)
    {
        Still = MathF.Sqrt((x - Tx) * (x - Tx) + (z - Tz) * (z - Tz)) < 1e-6f ? Still + h : 0;
        Tx = x; Tz = z;
        if (Still > StillAfter)
        {
            // (Settling from how the place was really moving: the filter's own idea of the speed lags it by a good deal in a sharp stop.)
            Spring sx = new(_px) { Velocity = _wentX }, sz = new(_pz) { Velocity = _wentZ };
            _px = sx.Step(x, StopTime, h); _pz = sz.Step(z, StopTime, h);
            _wentX = sx.Velocity; _wentZ = sz.Velocity;
            float fade = MathF.Exp(-h / 0.05f);
            _vx *= fade; _vz *= fade;
            if (MathF.Sqrt(_wentX * _wentX + _wentZ * _wentZ) < 0.02f && MathF.Sqrt((x - _px) * (x - _px) + (z - _pz) * (z - _pz)) < 0.001f) { _px = x; _pz = z; _vx = _vz = _wentX = _wentZ = 0; }
            return;
        }
        float alpha = 1 - MathF.Exp(-h / TrackTime);
        float beta = alpha * alpha / (2 - alpha);
        float px = _px + _vx * h, pz = _pz + _vz * h;
        float rx = x - px, rz = z - pz;
        _vx += beta / h * rx; _vz += beta / h * rz;
        _wentX = (px + alpha * rx - _px) / h; _wentZ = (pz + alpha * rz - _pz) / h;
        _px = px + alpha * rx; _pz = pz + alpha * rz;
    }

    /// <summary>The body after it: exactly there at a walk, with its own weight in a run and out of one.</summary>
    void Carry(float h)
    {
        float going = MathF.Sqrt(_ux * _ux + _uz * _uz), room = Behind * MathF.Max(0, going - Brisk);
        float gx = _px - X, gz = _pz - Z;
        if (room > 0) { gx -= _ux / going * room; gz -= _uz / going * room; }
        float gap = MathF.Sqrt(gx * gx + gz * gz);
        // (No faster toward its place than it can stop from.)
        float back = gap > 1e-6f ? MathF.Min(CatchUp, MathF.Sqrt(1.6f * MostPush / gap)) : 0;
        bool still = Still > StillAfter;
        float dx = (still && gap > 0.03f ? 0 : _wentX) + gx * back - _ux, dz = (still && gap > 0.03f ? 0 : _wentZ) + gz * back - _uz;
        float push = MathF.Sqrt(dx * dx + dz * dz), most = MostPush * h;
        if (push > most) { dx *= most / push; dz *= most / push; }
        _ux += dx; _uz += dz;
        X += _ux * h; Z += _uz * h;
        float vx = Vx + (_ux - Vx) * (1 - MathF.Exp(-h / 0.03f)), vz = Vz + (_uz - Vz) * (1 - MathF.Exp(-h / 0.03f));
        float ease = 1 - MathF.Exp(-h / 0.12f);
        Ax += ((vx - Vx) / h - Ax) * ease;
        Az += ((vz - Vz) / h - Az) * ease;
        Vx = vx; Vz = vz;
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
/// <item><c>Express(name, v)</c> sets a face move (jaw, smile, frown, browUp, browDown, pucker, blink, grin).</item>
/// </list>
/// </summary>
/// <summary>
/// A person in the world: the API the rest of the game uses.
/// <list type="bullet">
/// <item><c>Person.Build(look)</c> makes the node with its figure.</item>
/// <item><c>MoveTo(x, z, heading)</c> gives the sim's position each tick; the drawn body follows with the tracking filter, leans, and walks at a pace matched to its speed.</item>
/// <item><c>SetPose(kind, t)</c> crossfades into a pose over t seconds (Idle and Walk are chosen from the speed).</item>
/// <item><c>Mood</c> is the resting face and posture (<see cref="FaceMap"/>); <c>React(slant)</c> a smile or a hurt look; <c>LookTarget</c> what the head turns to.</item>
/// <item><c>Express(name, v)</c> holds a face move at least at v (jaw, smile, frown, browUp, browDown, pucker, blink, grin).</item>
/// </list>
/// The motion is the figure's <see cref="Animator"/>: keyframed clips over the body's own contact poses.
/// </summary>
public partial class Person : Node3D
{
    public Figure Figure { get; private set; } = null!;
    /// <summary>The step of the style (<see cref="Style"/>) this figure was cut at.</summary>
    public int DrawnAs = Style.Step;
    public Animator Anim { get; private set; } = null!;
    public Appearance Look { get; private set; } = null!;
    Sculpt.Way _way = Sculpt.Ways[0];
    /// <summary>The body in motion, without its nodes.</summary>
    public readonly Puppet Puppet = new();
    public Motion Motion => Puppet.Motion;
    /// <summary>The ground height under the person (the view sets it; default 0).</summary>
    public Func<float, float, float> Ground { get => Puppet.Ground; set => Puppet.Ground = value; }
    /// <summary>How that ground slopes (<see cref="Puppet.Slope"/>).</summary>
    public Func<float, float, Vector2>? Slope { get => Puppet.Slope; set => Puppet.Slope = value; }
    /// <summary>How much of the open wind reaches this person (0 indoors, 1 outside).</summary>
    public float Shelter = 1;
    /// <summary>The pace a still (Frozen) walking figure is drawn at, m/s.</summary>
    public float StillWalkSpeed { get => Puppet.StillWalkSpeed; set => Puppet.StillWalkSpeed = value; }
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
    public float SeatHeight { get => Puppet.SeatHeight; set => Puppet.SeatHeight = value; }
    /// <summary>When true (the studio), the pose holds still at <see cref="Phase"/>; blink and sway stop.</summary>
    public bool Frozen;
    /// <summary>A still's own touches: bones moved after the plain pose, and where the eyes look instead of straight ahead (a portrait's sitting).</summary>
    public Action<Posing>? Arrange;
    public Vector2? LookAway;
    /// <summary>The resting face and the body's carriage, from the sim's emotion (<see cref="FaceMap.For"/>).</summary>
    public Expression Mood = FaceMap.For("content", 0.3f);
    /// <summary>What the person attends to (world point), or null to look ahead.</summary>
    public Vector3? LookTarget { get => Puppet.LookTarget; set => Puppet.LookTarget = value; }
    /// <summary>A foot strikes the ground: which (1 left, -1 right) and where (world).</summary>
    public event Action<int, Vector3>? Footfall;

    /// <summary>Seconds between poses (0: every frame). The view sets it by how far away and how much in the picture the person is.</summary>
    public float Every;
    /// <summary>Too far for the face to show: its moves are left alone.</summary>
    public bool FaceHidden;
    /// <summary>How far off the eye is, 0 (a talk's distance and nearer) to 1 (as far as a face shows at all): the face and the body speak up with it.</summary>
    public float Afar;
    float _youth;
    float _waited;

    public PoseKind Kind => Puppet.Kind;
    /// <summary>A still's walk phase (radians through the cycle); the studio and the creator set it.</summary>
    public float Phase;
    float _blink = 2, _blinkHold, _blinkLen = 0.12f;
    Vector2 _glance, _look, _micro;
    float _glanceAt, _microAt;
    Expression _moodNow = FaceMap.For("content", 0.3f), _react;
    float _reactW, _reactT = 99, _faceTime;
    readonly float[] _face = new float[HumanMorph.MoveNames.Length];
    readonly float[] _manual = new float[HumanMorph.MoveNames.Length];
    /// <summary>Set by the bench: every person built from here on moves, blinks and glances the same way each run.</summary>
    public static int? Seed;
    readonly Random _rng = Seed is { } seed ? new Random(seed) : new Random();
    Babble _babble = new(1);

    /// <summary>A new figure of somebody who is there already goes on as they were: body, touch and face (<see cref="Puppet.TakeFrom"/>). The old one stops.</summary>
    public void TakeFrom(Person old)
    {
        old.SetProcess(false);
        Puppet.TakeFrom(old.Puppet);
        Transform = old.Transform;
        (Phase, Manner, _waited, Shelter, Talking, Speaking, Eating, Mood) = (old.Phase, old.Manner, 0, old.Shelter, old.Talking, old.Speaking, old.Eating, old.Mood);
        (_blink, _blinkHold, _blinkLen, _glance, _look, _micro, _glanceAt, _microAt) = (old._blink, old._blinkHold, old._blinkLen, old._glance, old._look, old._micro, old._glanceAt, old._microAt);
        (_moodNow, _react, _reactW, _reactT, _faceTime, _actFace, _actFaceOn) = (old._moodNow, old._react, old._reactW, old._reactT, old._faceTime, old._actFace, old._actFaceOn);
        Array.Copy(old._face, _face, _face.Length);
        (Trousers, _givenBack) = (old.Trousers, old._givenBack);
    }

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
        _youth = (float)Growth.Youth(Look);
        _way = Sculpt.WayOf(Look);
        if (Figure is not null) { RemoveChild(Figure); Figure.QueueFree(); }
        Figure = Figure.Build(Look);
        AddChild(Figure);
        int seed = _rng.Next();
        var anim = new Animator(Figure.Posing, Figure.Plan, seed) { Manner = _manner };
        anim.Footfall += Strikes;
        if (Anim is not null) { anim.Play(Kind, 0); anim.Cycles = Anim.Cycles; anim.Acts.Play(Anim.Acts.Act); }
        else anim.Play(Kind, 0);
        Anim = anim;
        Puppet.Wear(Figure.Posing, Figure.Plan, anim);
        _babble = new Babble(seed);
        _face[0] = Figure.RestJaw;
        _manual[0] = float.NegativeInfinity;
        _blink = 1.5f + (float)_rng.NextDouble() * 2;
        Anim.Hold = true;
        Anim.Step(0, 0, SeatHeight);
        Figure.ApplyPose();
        if (_held != null) AttachHeld();
    }

    void Strikes(int side)
    {
        if (Footfall is null || !IsInsideTree()) return;
        Footfall(side, GlobalTransform * Figure.Ankle(side));
    }

    /// <summary>
    /// Take over from the same person in other clothes, in mid-movement: where they are, the pose and what they are at go on
    /// in this figure, and the other is left with this one's. Nothing about the body jumps, only what is on it.
    /// </summary>
    public void CarryOnFrom(Person other)
    {
        Puppet.CarryOnFrom(other.Puppet);
        (Anim, other.Anim) = (Puppet.Anim, other.Puppet.Anim);
        foreach (var (person, from) in new[] { (this, other), (other, this) })
        {
            person.Anim.Footfall -= from.Strikes;
            person.Anim.Footfall += person.Strikes;
        }
        (Mood, _moodNow, _react, _reactW, _reactT, _faceTime) = (other.Mood, other._moodNow, other._react, other._reactW, other._reactT, other._faceTime);
        (_actFace, _actFaceOn, Trousers, _givenBack) = (other._actFace, other._actFaceOn, other.Trousers, other._givenBack);
        Array.Copy(other._face, _face, _face.Length);
        (_blink, _blinkHold, _blinkLen, _glance, _look) = (other._blink, other._blinkHold, other._blinkLen, other._glance, other._look);
        (Talking, Speaking, Eating, Shelter, Every, FaceHidden, Afar) = (other.Talking, other.Speaking, other.Eating, other.Shelter, other.Every, other.FaceHidden, other.Afar);
        Transform = other.Transform;
        // (What hangs from it was last moved somewhere else, or never.)
        foreach (var swing in Figure.Swings) swing.Restart();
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
    public void SetPose(PoseKind kind, float t = 0.3f) => Puppet.SetPose(kind, t);

    /// <summary>The sim's position and heading this tick (world metres, radians about up; 0 faces +z).</summary>
    public void MoveTo(float x, float z, float heading) => Puppet.MoveTo(x, z, heading);

    /// <summary>Hold a face move at least at <paramref name="v"/>: jaw, smile, frown, browUp, browDown, pucker, blink, grin.</summary>
    public void Express(string name, float v)
    {
        int i = Array.IndexOf(HumanMorph.MoveNames, name);
        if (i < 0) throw new ArgumentException($"no face move {name}");
        _manual[i] = v;
        if (Frozen) Face(0);
    }

    /// <summary>Feed live voice audio loudness and vowel lip shape so the mouth follows the sound.</summary>
    public void DriveMouth(float loudness, float round = -1f, float wide = -1f) => _babble.Drive(loudness, round, wide);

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
        Figure.Posing.Cradle = Figure.Posing.CarrySide != 0 && HeldProps.For(_held) is { Both: true };
        Figure.Posing.CarryGrip = HeldProps.For(_held) is { Grip: > 0 };
        if (_filmed) { KeepHeldUpright(); return; }
        if (!Frozen) Step(dt);
        else Hold(dt);
        Swing(dt, Wind.Now * Shelter);
        KeepHeldUpright();
    }

    /// <summary>Stand where <see cref="MoveTo"/> and <see cref="SetPose"/> have it now, posed and dressed, without waiting for the engine's next frame.</summary>
    public void Appear()
    {
        if (Figure is null || Frozen || _filmed) return;
        _waited = 0;
        Step(1 / 60f);
        Swing(1 / 60f, Wind.Now * Shelter);
        KeepHeldUpright();
        // (The engine draws what moves between where it was and where it is: for one picture they sat in the air half way to the sofa.)
        ResetPhysicsInterpolation();
    }

    readonly float[] _want = new float[HumanMorph.MoveNames.Length];
    bool _filmed;

    /// <summary>The studio's film: this one step now, at the film's own rate and in its own wind; the engine's frames no longer drive this person.</summary>
    public void Film(float dt, Vector3 wind, float x)
    {
        _filmed = true;
        Step(dt);
        Swing(dt, wind);
        Position = new Vector3(Position.X + x, Position.Y, Position.Z);
    }

    void Swing(float dt, Vector3 wind)
    {
        if (Figure.Swings.Count > 0 && Figure.Extra is { } extra)
        {
            extra.Body(Figure.Posing.Frames());
            // (A still is always worked out, and settles again on each new pose.)
            if (Frozen && (Kind != _heldKind || Phase != _heldPhase)) foreach (var swing in Figure.Swings) swing.Restart();
            _heldKind = Kind; _heldPhase = Phase;
            float near = Frozen || _filmed ? 1 : Worth(dt);
            _near.Value = near;
            var at = Puppet.Around(wind, near);
            foreach (var swing in Figure.Swings) swing.Tick(dt, extra, at);
            for (int b = 0; b < extra.Count; b++)
            {
                Figure.Skeleton.SetBonePoseRotation(Bone.Count + b, extra.Rot[b]);
                if (extra.Loose(b)) Figure.Skeleton.SetBonePosePosition(Bone.Count + b, extra.Pos[b]);
            }
        }
    }

    Nearness _near = new() { Value = 1 };
    PoseKind _heldKind;
    float _heldPhase;

    /// <summary>How much of the cloth's and hair's motion this person gets now: see <see cref="Nearness"/>.</summary>
    float Worth(float dt)
    {
        if (!IsInsideTree() || GetViewport()?.GetCamera3D() is not { } eye) return 1;
        if (!IsVisibleInTree()) return _near.Step(0, false, dt);
        var at = GlobalPosition + new Vector3(0, 0.9f, 0);
        var toward = at - eye.GlobalPosition;
        float zoom = eye.Projection == Camera3D.ProjectionType.Perspective ? MathF.Tan(eye.Fov * MathF.PI / 360) / 0.466f : eye.Size / 12;
        float far = eye.Projection == Camera3D.ProjectionType.Perspective ? toward.Length() * zoom : 12 * zoom;
        // (In front of the lens, with a body's room to spare at the edges; one just out of sight may walk back in.)
        bool seen = far < 3 || eye.IsPositionInFrustum(at) || eye.IsPositionInFrustum(at - toward.Normalized() * 1.2f) || eye.IsPositionInFrustum(at + eye.GlobalBasis.X * 0.9f) || eye.IsPositionInFrustum(at - eye.GlobalBasis.X * 0.9f)
            || eye.IsPositionInFrustum(at + Vector3.Up) || eye.IsPositionInFrustum(at - Vector3.Up);
        return _near.Step(far, seen, dt);
    }

    /// <summary>The studio's still: the pose at <see cref="Phase"/>, grounded, no motion.</summary>
    void Hold(float dt)
    {
        // (Stood as they were cut, whatever People's look is moved to meanwhile.)
        using var drawn = Style.Step == DrawnAs ? null : Style.For(DrawnAs);
        Anim.Mood = Mood;
        Puppet.Root = Transform;
        Puppet.Space = ParentSpace();
        Puppet.Still(dt, Phase, GlobalPosition.Y);
        Arrange?.Invoke(Figure.Posing);
        Figure.ApplyPose();
        Figure.Position = new Vector3(0, Puppet.Lift, 0);
        _moodNow = Mood;
        Face(0);
        if (LookAway is { } eyes) Figure.Gaze(eyes.X, eyes.Y);
    }

    Transform3D ParentSpace() => IsInsideTree() && GetParent() is Node3D parent ? parent.GlobalTransform : Transform3D.Identity;

    /// <summary>Lying (Sleep): the height of the mattress top above the person's ground (world metres).</summary>
    public float BedHeight { get => Puppet.BedHeight; set => Puppet.BedHeight = value; }
    /// <summary>Lying (Sleep): how far the pillow stands over that (metres; NaN: the head lies as the pose has it).</summary>
    public float PillowRise { get => Puppet.PillowRise; set => Puppet.PillowRise = value; }
    /// <summary>Lie down on a bed as it is drawn; <paramref name="floor"/> is the ground this stands on. Returns where to stand for it.</summary>
    public Vector2 LieOn(in BedShape bed, float floor, bool covered = false) => Puppet.LieOn(bed, floor, covered);
    /// <summary>Getting into that bed or out of it, sat up with the legs along it (<see cref="Puppet.SitUpOn"/>).</summary>
    public Vector2 SitUpOn(in BedShape bed, float floor, bool covered, float top, Vector2 from, float on, bool leaving, out bool sits) => Puppet.SitUpOn(bed, floor, covered, top, from, on, leaving, out sits);
    /// <summary>When the ground under the two feet differs (a step, a slope), each foot stands on its own ground.</summary>
    public bool PlantFeet { get => Puppet.PlantFeet; set => Puppet.PlantFeet = value; }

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
        Anim.Mood = _moodNow;
        Anim.Afar = Afar; Anim.Youth = _youth;
        Anim.Talking = Talking;
        Anim.Speaking = Talking && Speaking;
        Anim.Eating = Eating;
        Puppet.Space = ParentSpace();
        Puppet.Step(dt);
        Transform = Puppet.Root;
        Phase = Anim.Cycles * 2 * MathF.PI;
        Figure.ApplyPose();
        Figure.Position = new Vector3(0, Puppet.Lift, 0);
        ShowTools(dt);
        Face(dt);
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
        var face = asleep ? FaceMap.Table["asleep"] : Acted(_moodNow, dt);
        _reactT += dt;
        float rw = FaceMap.ReactionEnvelope(_reactT) * _reactW;
        if (rw > 0 && !asleep) face = face.Over(_react, rw);

        var want = _want; // (every entry a face can use is set afresh; the blink's is not used)
        want[6] = 0; want[7] = 0;
        want[1] = face.Smile; want[2] = face.Frown; want[3] = face.BrowUp; want[4] = face.BrowDown; want[5] = face.Pucker;
        want[0] = Figure.RestJaw + face.Jaw * 0.5f;
        // (At rest a face is a friendly one, unless something is the matter: a mouth only as it is made reads as a sulk from the camera's height.)
        if (!asleep) want[1] += (0.20f + 0.08f * Afar) * Math.Clamp(1 - (face.Frown + face.BrowDown) * 4, 0, 1) * (1 - face.Smile);
        if (asleep) want[0] = Figure.RestJaw + 0.07f;
        else if (((Talking && Speaking) || _babble.HasDrive) && !Frozen)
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
        if (Eating && !Frozen && !(Anim?.Shots.AtMouth ?? false))
        {
            float chew = MathF.Max(0, MathF.Sin(_faceTime * 8.5f));
            want[0] = Figure.RestJaw + 0.05f + 0.16f * chew;
            want[5] = MathF.Max(want[5], 0.12f);
        }
        // (Six metres off a smile is three pixels: what the face does is done more.)
        if (Style.Step > 0) { float more = 1 + 0.75f * Afar; for (int i = 1; i < 6; i++) want[i] = i == 5 ? want[i] : MathF.Min(i == 1 ? 1.08f : 1.25f, want[i] * more); }
        for (int i = 0; i < 6; i++) if (_manual[i] > float.NegativeInfinity && _manual[i] != 0) want[i] = MathF.Max(want[i], _manual[i]);
        if (_manual[0] > float.NegativeInfinity) want[0] = MathF.Max(want[0], _manual[0]);
        // (A real smile parts the lips: some people's sooner and further than others', and a pursed or a kissing mouth not at all.)
        if (!asleep) want[7] = MathF.Max(_manual[7], _way.Parted(want[1]) * Math.Clamp(1 - want[5] * 2.5f, 0, 1) * (Eating && !Frozen ? 0 : 1));
        float ease = dt <= 0 ? 1 : MathF.Min(1, dt * 14);
        for (int i = 0; i < 6; i++)
        {
            _face[i] += (want[i] - _face[i]) * (i == 0 ? MathF.Min(1, ease * 1.6f) : ease);
            Figure.Express((HumanMove)i, _face[i]);
        }
        _face[7] += (want[7] - _face[7]) * ease; Figure.Express(HumanMove.Grin, _face[7]);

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
        // (The eyes smile too: they narrow with it.)
        float lids = asleep ? 1 : MathF.Min(1, face.Lids * 0.8f + 0.14f * Math.Clamp(_face[1], 0, 1));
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
            lead = new Vector2(Math.Clamp(aim.Yaw - now.Yaw, -0.30f, 0.30f), -Math.Clamp(aim.Pitch - now.Pitch, -0.3f, 0.3f));
        }
        var target = _glance + lead + _micro;
        // (Past some twenty degrees nobody holds the eyes, the head goes: further round there was little but the white of them.)
        target.X = 0.36f * MathF.Tanh(target.X / 0.36f);
        // A saccade is quick (most of the way in a frame or two).
        _look += (target - _look) * (dt <= 0 ? 1 : MathF.Min(1, dt * 28));
        Figure.Gaze(_look.X, asleep ? -0.3f : _look.Y - (Kind == PoseKind.Work ? 0.12f : 0) - face.Droop * 0.06f);
    }
}

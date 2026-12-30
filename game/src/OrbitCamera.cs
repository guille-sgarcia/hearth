using Godot;
using Spring = Hearth.Anim.Spring;

namespace Hearth;

/// <summary>
/// The play camera: orbits a focus point at a chosen yaw, pitch and distance. The focus it is given
/// (<see cref="Focus"/>, the followed person) is chased by a critically damped spring, with a little
/// look-ahead the way the person walks, so the camera glides rather than sticks. It pulls in when a
/// wall stands between it and the focus (a sphere cast against the physics world, not a single ray);
/// only <see cref="SightMask"/> pulls it in, never the walls in <see cref="Ignore"/>. C turns on a
/// slow cinematic orbit; <see cref="Pull"/> frames two people for a few seconds as a talk starts, with
/// the background softly out of focus.
/// </summary>
public partial class OrbitCamera : Camera3D
{
    /// <summary>Where the camera wants to look (set every frame by the view).</summary>
    public Vector3 Focus { get; set; } = new(0, 1.2f, 0);
    public float Yaw { get; set; } = -1.752f;
    public float Pitch { get; set; } = 0.62f;
    public float Distance { get; private set; } = 6.2f;
    public float TargetDistance { get; set; } = 6.2f;
    public const float MinPull = 1.6f;
    /// <summary>The nearest a wall or a door may bring it (further off when it looks at a place rather than follows someone).</summary>
    public float Nearest { get; set; } = MinPull;
    public const float ZoomNear = 2.5f;
    public const float ZoomFar = 60f;
    /// <summary>What pulls the camera in: by default exterior walls and door leaves (see <c>LaneCollision</c>).</summary>
    public uint SightMask { get; set; } = 2 | 4;
    /// <summary>Bodies the sight ignores: the walls of the house the person is in or beside, which are cut instead.</summary>
    public Godot.Collections.Array<Rid> Ignore { get; set; } = new();
    /// <summary>A slow drift round the focus (C toggles it; a drag stops it).</summary>
    public bool Cinematic { get; set; }
    /// <summary>How quickly the camera catches the focus (seconds to halve the gap).</summary>
    public float FollowHalfLife { get; set; } = 0.22f;
    /// <summary>Seconds of the focus's motion the camera leads by.</summary>
    public float LookAhead { get; set; } = 0.45f;

    float _framed;
    bool _dragging, _primed;
    Spring _fx, _fy, _fz, _lx, _lz, _pull, _pitchBreath;
    Vector3 _lastFocus;
    Vector3 _pullAt;
    float _pullLeft;
    CameraAttributesPractical? _dof;

    public override void _Ready()
    {
        Fov = 50f;
        Near = 0.12f;
        Far = 600f;
        _framed = Distance;
    }

    /// <summary>For a few seconds, frame <paramref name="at"/> (the middle of a talk): closer in, a touch lower, the background soft.</summary>
    public void Pull(Vector3 at, float seconds = 4.5f)
    {
        if (Menu.Prefs.Now.ReducedMotion) return;
        _pullAt = at;
        _pullLeft = seconds;
    }

    /// <summary>How near <see cref="Approach"/> goes: a grown person is half as high as the picture there, seen from their own eyes' height.</summary>
    public const float CloseUp = 3.6f;
    const float ClosePitch = 0.17f;
    /// <summary>The height (and the way off) it came down from, for the wheel to go back to; no number: it did not.</summary>
    float _fromPitch = float.NaN, _fromFar;
    float _low = ClosePitch;
    float _toPitch = float.NaN, _toYaw = float.NaN;

    /// <summary>Down to someone's face: near, low, and in front of them (<paramref name="facing"/>, their yaw) where no wall is in the way. In bed they are looked at from above the foot of it.</summary>
    public void Approach(float facing, bool lying = false)
    {
        _low = lying ? 0.75f : ClosePitch;
        if (lying) facing += Mathf.Pi;
        Cinematic = false;
        if (float.IsNaN(_fromPitch)) (_fromPitch, _fromFar) = (Mathf.Max(Pitch, 0.45f), Mathf.Clamp(TargetDistance, 7.5f, 14f));
        TargetDistance = CloseUp;
        _toPitch = _low;
        _toYaw = Yaw + Mathf.AngleDifference(Yaw, Front(facing));
        if (!Menu.Prefs.Now.ReducedMotion) return;
        (Pitch, Yaw) = (_toPitch, _toYaw);
        _toPitch = _toYaw = float.NaN;
        Snap();
    }

    /// <summary>A little to one side of their face, the side nearer to where the camera is; further round when that is walled off.</summary>
    float Front(float facing)
    {
        var side = Mathf.AngleDifference(facing, Yaw) < 0 ? -1 : 1;
        float best = facing + 0.45f * side, room = -1;
        if (GetWorld3D()?.DirectSpaceState is not { } space) return best;
        foreach (var by in new[] { 0.45f, -0.45f, 0f, 0.9f, -0.9f, 1.4f, -1.4f })
        {
            var yaw = facing + by * side;
            _sight.Transform = new Transform3D(Basis.Identity, Focus);
            _sight.Motion = new Vector3(Mathf.Sin(yaw) * Mathf.Cos(_low), Mathf.Sin(_low), Mathf.Cos(yaw) * Mathf.Cos(_low)) * CloseUp;
            _sight.CollisionMask = SightMask;
            _sight.Exclude = _sightIgnore = Ignore;
            var hit = space.CastMotion(_sight);
            var free = hit.Length == 2 ? hit[0] : 1;
            if (free >= 1) return yaw;
            if (free > room) (best, room) = (yaw, free);
        }
        return best;
    }

    /// <summary>The wheel away from a close-up lifts the camera back to where it came from.</summary>
    void Rise()
    {
        if (float.IsNaN(_fromPitch)) return;
        var back = Mathf.Clamp((TargetDistance - CloseUp) / (_fromFar - CloseUp), 0, 1);
        _toPitch = Mathf.Lerp(_low, Mathf.Max(_low, _fromPitch), Mathf.SmoothStep(0, 1, back));
        if (back >= 1) _fromPitch = float.NaN;
    }

    /// <summary>Go to the framing asked for at once, with no glide.</summary>
    public void Snap()
    {
        Distance = _framed = TargetDistance;
        _primed = false;
        _pullLeft = 0;
        _pull = new Spring(0);
        _pitchBreath = new Spring(0);
    }

    public override void _UnhandledInput(InputEvent e)
    {
        switch (e)
        {
            case InputEventMouseButton b when b.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown:
                var step = b.ButtonIndex == MouseButton.WheelUp ? 0.88f : 1.14f;
                TargetDistance = Mathf.Clamp(TargetDistance * step, ZoomNear, ZoomFar);
                Rise();
                break;
            case InputEventMouseButton b when b.ButtonIndex is MouseButton.Right or MouseButton.Middle:
                _dragging = b.Pressed;
                if (b.Pressed) { Cinematic = false; _toPitch = _toYaw = _fromPitch = float.NaN; }
                break;
            case InputEventMouseMotion m when _dragging:
                Yaw -= m.Relative.X * 0.006f;
                Pitch = Mathf.Clamp(Pitch + m.Relative.Y * 0.005f, 0.12f, 1.45f);
                break;
            case InputEventKey when Menu.Prefs.Is(e, "orbit"):
                Cinematic = !Cinematic;
                GetViewport().SetInputAsHandled();
                break;
        }
    }

    readonly PhysicsShapeQueryParameters3D _sight = new() { Shape = new SphereShape3D { Radius = 0.3f } };
    Godot.Collections.Array<Rid>? _sightIgnore;

    public override void _Process(double delta)
    {
        var dt = (float)delta;
        // The focus, chased by a spring; a jump (a new person, a load) snaps.
        if (!_primed || Focus.DistanceTo(new Vector3(_fx.Value, _fy.Value, _fz.Value)) > 6f)
        {
            _fx = new Spring(Focus.X); _fy = new Spring(Focus.Y); _fz = new Spring(Focus.Z);
            _lx = new Spring(0); _lz = new Spring(0);
            _lastFocus = Focus;
            _primed = true;
        }
        var moved = dt > 0 ? (Focus - _lastFocus) / dt : Vector3.Zero;
        _lastFocus = Focus;
        var lead = new Vector2(moved.X, moved.Z) * LookAhead;
        if (lead.Length() > 1.2f) lead = lead.Normalized() * 1.2f;
        _lx.Step(lead.X, 0.6f, dt);
        _lz.Step(lead.Y, 0.6f, dt);
        // A talk starting: lean the frame to the pair for a while.
        _pullLeft -= dt;
        _pull.Step(_pullLeft > 0 ? 1 : 0, _pullLeft > 0 ? 0.5f : 0.9f, dt);
        float pull = Mathf.Clamp(_pull.Value, 0, 1);
        var aim = Focus + new Vector3(_lx.Value, 0, _lz.Value) * (1 - pull);
        aim = aim.Lerp(new Vector3(_pullAt.X, Focus.Y, _pullAt.Z), pull * 0.85f);
        _fx.Step(aim.X, FollowHalfLife, dt);
        _fy.Step(aim.Y, FollowHalfLife * 1.6f, dt);
        _fz.Step(aim.Z, FollowHalfLife, dt);
        var focus = new Vector3(_fx.Value, _fy.Value, _fz.Value);

        // On the way to a close-up, or back from one.
        if (!float.IsNaN(_toYaw))
        {
            Yaw = Mathf.Lerp(Yaw, _toYaw, Mathf.Min(1, dt * 5));
            if (Mathf.Abs(Yaw - _toYaw) < 0.002f) _toYaw = float.NaN;
        }
        if (!float.IsNaN(_toPitch))
        {
            Pitch = Mathf.Lerp(Pitch, _toPitch, Mathf.Min(1, dt * 5));
            if (Mathf.Abs(Pitch - _toPitch) < 0.002f) _toPitch = float.NaN;
        }

        if (Cinematic && !_dragging)
        {
            Yaw += dt * 0.05f;
            _pitchBreath.Step(Mathf.Sin(Time.GetTicksMsec() / 1000f * 0.11f) * 0.06f, 1.5f, dt);
        }
        else _pitchBreath.Step(0, 1, dt);

        Distance += (TargetDistance * (1 - 0.22f * pull) - Distance) * Mathf.Min(1f, dt * 8f);
        float pitch = Mathf.Clamp(Pitch - 0.08f * pull + _pitchBreath.Value, 0.1f, 1.45f);
        var planar = Mathf.Cos(pitch);
        var dir = new Vector3(Mathf.Sin(Yaw) * planar, Mathf.Sin(pitch), Mathf.Cos(Yaw) * planar);
        var limit = Distance;
        var space = GetWorld3D()?.DirectSpaceState;
        if (space is not null)
        {
            _sight.Transform = new Transform3D(Basis.Identity, focus);
            _sight.Motion = dir * Distance;
            _sight.CollisionMask = SightMask;
            if (!ReferenceEquals(_sightIgnore, Ignore)) _sight.Exclude = _sightIgnore = Ignore;
            var hit = space.CastMotion(_sight);
            if (hit.Length == 2 && hit[0] < 1f) limit = Mathf.Max(Nearest, hit[0] * Distance - 0.25f);
        }
        var gap = limit - _framed;
        // In fast toward a wall, back out gently.
        var rate = gap < -1.2f ? 9f : gap < 0 ? 5f : 1.6f;
        _framed += gap * Mathf.Min(1f, dt * rate);
        LookAtFromPosition(focus + dir * _framed, focus, Vector3.Up);
        Focusing(pull, _framed);
    }

    /// <summary>The background softens while a talk is framed (depth of field on the camera's own attributes).</summary>
    void Focusing(float pull, float distance)
    {
        if (pull < 0.02f)
        {
            if (_dof is not null && Attributes == _dof) { _dof.DofBlurFarEnabled = false; Attributes = null; }
            return;
        }
        if (_dof is null)
        {
            _dof = new CameraAttributesPractical { AutoExposureEnabled = false };
            // (The world's own attributes carry the exposure; copy it so the picture does not jump.)
            if (GetWorld3D()?.CameraAttributes is CameraAttributesPractical world)
            {
                _dof.ExposureMultiplier = world.ExposureMultiplier;
                _dof.ExposureSensitivity = world.ExposureSensitivity;
            }
        }
        Attributes = _dof;
        _dof.DofBlurFarEnabled = true;
        _dof.DofBlurFarDistance = distance + 2.5f;
        _dof.DofBlurFarTransition = 6f;
        _dof.DofBlurAmount = 0.06f * pull;
    }
}

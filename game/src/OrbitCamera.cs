using Godot;

namespace Hearth;

/// <summary>
/// The play camera: orbits a focus point at a chosen yaw, pitch and distance,
/// eases toward wheel zoom, and pulls in when a wall stands between it and the
/// focus (a sphere cast against the physics world, not a single ray). Only
/// <see cref="SightMask"/> pulls it in, never the walls in <see cref="Ignore"/>.
/// </summary>
public partial class OrbitCamera : Camera3D
{
    public Vector3 Focus { get; set; } = new(0, 1.2f, 0);
    public float Yaw { get; set; } = -1.752f;
    public float Pitch { get; set; } = 0.62f;
    public float Distance { get; private set; } = 6.2f;
    public float TargetDistance { get; set; } = 6.2f;
    public const float MinPull = 3.2f;
    public const float ZoomNear = 2.5f;
    public const float ZoomFar = 60f;
    /// <summary>What pulls the camera in: by default exterior walls and door leaves (see <c>LaneCollision</c>).</summary>
    public uint SightMask { get; set; } = 2 | 4;
    /// <summary>Bodies the sight ignores: the walls of the house the person is in or beside, which are cut instead.</summary>
    public Godot.Collections.Array<Rid> Ignore { get; set; } = new();
    float _framed;
    bool _dragging;

    public override void _Ready()
    {
        Fov = 50f;
        Near = 0.12f;
        Far = 600f;
        _framed = Distance;
    }

    public override void _UnhandledInput(InputEvent e)
    {
        switch (e)
        {
            case InputEventMouseButton b when b.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown:
                var step = b.ButtonIndex == MouseButton.WheelUp ? 0.88f : 1.14f;
                TargetDistance = Mathf.Clamp(TargetDistance * step, ZoomNear, ZoomFar);
                break;
            case InputEventMouseButton b when b.ButtonIndex is MouseButton.Right or MouseButton.Middle:
                _dragging = b.Pressed;
                break;
            case InputEventMouseMotion m when _dragging:
                Yaw -= m.Relative.X * 0.006f;
                Pitch = Mathf.Clamp(Pitch + m.Relative.Y * 0.005f, 0.12f, 1.45f);
                break;
        }
    }

    public override void _Process(double delta)
    {
        var dt = (float)delta;
        Distance += (TargetDistance - Distance) * Mathf.Min(1f, dt * 8f);
        var planar = Mathf.Cos(Pitch);
        var dir = new Vector3(Mathf.Sin(Yaw) * planar, Mathf.Sin(Pitch), Mathf.Cos(Yaw) * planar);
        var limit = Distance;
        var space = GetWorld3D()?.DirectSpaceState;
        if (space is not null)
        {
            var shape = new SphereShape3D { Radius = 0.25f };
            var query = new PhysicsShapeQueryParameters3D
            {
                Shape = shape,
                Transform = new Transform3D(Basis.Identity, Focus),
                Motion = dir * Distance,
                CollisionMask = SightMask,
                Exclude = Ignore,
            };
            var hit = space.CastMotion(query);
            if (hit.Length == 2 && hit[0] < 1f) limit = Mathf.Max(MinPull, hit[0] * Distance - 0.2f);
        }
        var gap = limit - _framed;
        var rate = gap < -1.2f ? 6f : gap < 0 ? 3.2f : 1.8f;
        _framed += gap * Mathf.Min(1f, dt * rate);
        LookAtFromPosition(Focus + dir * _framed, Focus, Vector3.Up);
    }
}

using System.Collections.Generic;
using Godot;

namespace Hearth.View;

/// <summary>
/// Front doors on sprung hinges. Each door node in the city sits on its hinge
/// line, so a turn about its own up axis swings the leaf. When anyone stands
/// within <see cref="Reach"/> of the hinge the door swings open; otherwise it
/// closes, overshooting a little and settling (<see cref="Swing"/>, the web
/// build's <c>swingDoor</c>). The leaf carries a kinematic body so the camera
/// and physics props meet it where it is drawn.
/// </summary>
public sealed class LaneDoors
{
    /// <summary>Hinge stiffness (1/s²) and damping (1/s): a quick swing with one small overshoot.</summary>
    public const float Stiff = 90f;
    public const float Damp = 11f;
    /// <summary>How near the hinge (m, on the ground) a body opens the door.</summary>
    public const float Reach = 2.3f;
    /// <summary>How far the door swings open (radians, inward).</summary>
    public const float Open = -1.15f;

    sealed class Door
    {
        public required Node3D Node;
        public required string Structure;
        public float Rest;
        /// <summary>-1 for the leaf of a pair that hangs on the other side, and so turns the other way.</summary>
        public float Hand = 1;
        public float Angle;
        public float Speed;
        public AnimatableBody3D? Body;
        public bool Opening, Open;
    }

    /// <summary>A door starts to open (true) or falls shut (false), at its hinge: for the sound.</summary>
    public static event System.Action<Vector3, bool>? Moved;

    readonly List<Door> _doors = new();

    /// <summary>The leaves' bodies, on <see cref="LaneCollision.DoorLayer"/>.</summary>
    public IEnumerable<AnimatableBody3D> Bodies
    {
        get
        {
            foreach (var d in _doors) if (d.Body is not null) yield return d.Body;
        }
    }

    public LaneDoors(LaneIndex lane)
    {
        foreach (var node in lane.Doors)
        {
            var door = new Door { Node = node, Structure = HearthMeta.Structure(node), Rest = node.Rotation.Y, Hand = HearthMeta.Num(node, "hearth_hand") == -1 ? -1 : 1 };
            door.Body = MakeBody(node);
            _doors.Add(door);
        }
    }

    /// <summary>A box round the leaf in the door's own frame, riding the hinge as it turns.</summary>
    static AnimatableBody3D? MakeBody(Node3D door)
    {
        Aabb? box = null;
        foreach (var child in door.GetChildren())
        {
            if (child is not MeshInstance3D mesh) continue;
            var local = mesh.Transform * mesh.GetAabb();
            box = box is null ? local : box.Value.Merge(local);
        }
        if (box is null) return null;
        var b = box.Value;
        var body = new AnimatableBody3D
        {
            Name = "DoorBody",
            SyncToPhysics = true,
            CollisionLayer = LaneCollision.DoorLayer,
            CollisionMask = 0,
        };
        body.AddChild(new CollisionShape3D
        {
            Shape = new BoxShape3D { Size = new Vector3(Mathf.Max(b.Size.X, 0.04f), Mathf.Max(b.Size.Y, 0.04f), Mathf.Max(b.Size.Z, 0.04f)) },
            Position = b.GetCenter(),
        });
        door.AddChild(body);
        return body;
    }

    /// <summary>
    /// One step of a door swinging on a sprung hinge toward <paramref name="target"/> (radians).
    /// Stable at any frame time: long frames are taken in short steps. A door does not swing on
    /// past its stop into the frame.
    /// </summary>
    public static (float Angle, float Speed) Swing(float angle, float speed, float target, float dt)
    {
        var a = angle;
        var v = float.IsFinite(speed) ? speed : 0f;
        var total = Mathf.Clamp(dt, 0f, 0.1f);
        var steps = Mathf.Max(1, Mathf.CeilToInt(total / 0.01f));
        var h = total / steps;
        for (var i = 0; i < steps; i++)
        {
            v += ((target - a) * Stiff - v * Damp) * h;
            a += v * h;
        }
        if (a > 0.04f)
        {
            a = 0.04f;
            v = Mathf.Min(0, v) * -0.3f;
        }
        return (a, v);
    }

    /// <summary>
    /// Swing every door toward open or shut. A door of the structure the person is inside is put
    /// away while the camera looks in from its street side (<paramref name="insideId"/>), as in play mode;
    /// a workplace's goes with its street wall, wherever the camera is.
    /// </summary>
    public void Update(IReadOnlyList<Vector3> bodies, string? insideId, Vector3 camera, float dt, WallCutaway? cutaway = null)
    {
        foreach (var door in _doors)
        {
            var at = door.Node.GlobalPosition;
            var open = false;
            foreach (var b in bodies)
            {
                if (new Vector2(b.X - at.X, b.Z - at.Z).Length() < Reach) { open = true; break; }
            }
            var hidden = insideId is not null && door.Structure == insideId && camera.Z < at.Z
                || cutaway?.FrontDown(door.Structure) == true;
            door.Node.Visible = !hidden;
            if (door.Body is not null) door.Body.ProcessMode = hidden ? Node.ProcessModeEnum.Disabled : Node.ProcessModeEnum.Inherit;
            var target = open && !hidden ? Open : 0f;
            if (!hidden && open && !door.Opening) Moved?.Invoke(at, true);
            door.Opening = open && !hidden;
            if (door.Angle < Open * 0.5f) door.Open = true;
            else if (door.Open && door.Angle > -0.04f && !door.Opening) { door.Open = false; Moved?.Invoke(at, false); }
            (door.Angle, door.Speed) = Swing(door.Angle, door.Speed, target, dt);
            var r = door.Node.Rotation;
            door.Node.Rotation = new Vector3(r.X, door.Rest + door.Angle * door.Hand, r.Z);
        }
    }
}

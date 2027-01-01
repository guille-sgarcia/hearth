using Godot;

namespace Hearth.Build;

/// <summary>
/// The free build camera: orbits a focus on the lot (right drag), pans it (middle drag, Shift with
/// right drag, or W A S D and the arrows, relative to the view), zooms with the wheel, and toggles
/// to a top-down plan (<see cref="TopDown"/>). Unlike the play camera it never pulls in for walls:
/// build mode cuts them instead. Everything eases, so a jump reads as a move.
/// </summary>
public partial class BuildCamera : Camera3D
{
    public Vector3 Focus { get; set; }
    public float Yaw { get; set; } = -0.5f;
    public float Pitch { get; set; } = 0.72f;
    public float Distance { get; set; } = 14f;
    public bool TopDown { get; set; }
    /// <summary>Keyboard panning is off while a text box or the HUD has the keys.</summary>
    /// <summary>Q/E camera orbit is yielded when BuildMode is cycling finishes on a ghost or selected piece.</summary>
    public bool AllowRotateKeys { get; set; } = true;

    Vector3 _focus;
    float _yaw, _pitch, _distance;
    bool _orbit, _pan;
    bool _snapped;

    public const float ZoomNear = 3f, ZoomFar = 70f;

    public override void _Ready()
    {
        Fov = 50f;
        Near = 0.1f;
        Far = 600f;
    }

    /// <summary>Jump straight to the goal (no ease), e.g. on entering build mode or for a still.</summary>
    public void Snap()
    {
        _focus = Focus;
        _yaw = Yaw;
        _pitch = GoalPitch;
        _distance = Distance;
        _snapped = true;
        Place();
    }

    float GoalPitch => TopDown ? 1.5f : Pitch;

    public override void _UnhandledInput(InputEvent e)
    {
        if (!Current) return;
        switch (e)
        {
            case InputEventMouseButton b when b.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown && b.Pressed:
                Distance = Mathf.Clamp(Distance * (b.ButtonIndex == MouseButton.WheelUp ? 0.88f : 1.14f), ZoomNear, ZoomFar);
                break;
            case InputEventMouseButton b when b.ButtonIndex == MouseButton.Right:
                _orbit = b.Pressed && !b.ShiftPressed;
                _pan = b.Pressed && b.ShiftPressed;
                break;
            case InputEventMouseButton b when b.ButtonIndex == MouseButton.Middle:
                _pan = b.Pressed;
                break;
            case InputEventMouseMotion m when _orbit:
                Yaw -= m.Relative.X * 0.006f;
                if (!TopDown) Pitch = Mathf.Clamp(Pitch + m.Relative.Y * 0.005f, 0.15f, 1.5f);
                break;
            case InputEventMouseMotion m when _pan:
                var scale = Distance * 0.0016f;
                Focus += (-Right() * m.Relative.X + Ahead() * m.Relative.Y) * scale;
                break;
        }
    }

    Vector3 Ahead() => new(-Mathf.Sin(Yaw), 0, -Mathf.Cos(Yaw));
    Vector3 Right() => new(Mathf.Cos(Yaw), 0, -Mathf.Sin(Yaw));

    public override void _Process(double delta)
    {
        if (!Current) return;
        var dt = (float)delta;
        if (Hearth.Hud.Glass.Nav.Has(GetViewport()) is not (Hearth.Hud.Glass.Nav.Holder.Field or Hearth.Hud.Glass.Nav.Holder.Sheet) && !Input.IsKeyPressed(Key.Ctrl))
        {
            var move = Vector3.Zero;
            // Arrow keys belong to BuildMode's world cursor; WASD pans the camera independently.
            if (Input.IsKeyPressed(Key.W)) move += Ahead();
            if (Input.IsKeyPressed(Key.S)) move -= Ahead();
            if (Input.IsKeyPressed(Key.D)) move += Right();
            if (Input.IsKeyPressed(Key.A)) move -= Right();
            if (AllowRotateKeys)
            {
                if (Input.IsKeyPressed(Key.Q)) Yaw += dt * 1.4f;
                if (Input.IsKeyPressed(Key.E)) Yaw -= dt * 1.4f;
            }
            if (move != Vector3.Zero) Focus += move.Normalized() * dt * Mathf.Max(4f, Distance * 0.9f);
        }
        if (!_snapped) Snap();
        var k = Mathf.Min(1f, dt * 9f);
        _focus += (Focus - _focus) * k;
        _yaw += (Yaw - _yaw) * k;
        _pitch += (GoalPitch - _pitch) * k;
        _distance += (Distance - _distance) * k;
        Place();
    }

    void Place()
    {
        var planar = Mathf.Cos(_pitch);
        var dir = new Vector3(Mathf.Sin(_yaw) * planar, Mathf.Sin(_pitch), Mathf.Cos(_yaw) * planar);
        var eye = _focus + dir * _distance;
        // Straight down needs an up that is not the view direction: the plan keeps the orbit's heading.
        LookAtFromPosition(eye, _focus, _pitch > 1.45f ? Ahead() : Vector3.Up);
    }
}

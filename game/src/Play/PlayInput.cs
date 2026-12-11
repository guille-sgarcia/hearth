using Godot;
using Hearth.Core.Building;
using Hearth.View;

namespace Hearth.Play;

/// <summary>
/// Play's keys and clicks (main.ts): a left click on a piece uses it, on a person names them to the
/// HUD, on the floor walks there; Tab plays the next person; Space or P holds the clock and 1, 2, 3
/// set its pace; F5 saves and F9 loads the one slot. The keyboard never walks the body (main.ts:
/// "these keys used to walk; they do nothing now"). The camera's right drag and wheel stay its own.
/// </summary>
public partial class PlayInput : Node
{
    readonly PlaySession _session;
    readonly LaneView _view;
    readonly PeopleView _people;
    readonly DebugOverlay _overlay;
    Vector2 _pressAt;
    bool _pressed;

    public PlayInput(PlaySession session, LaneView view, PeopleView people, DebugOverlay overlay)
    {
        _session = session;
        _view = view;
        _people = people;
        _overlay = overlay;
        Name = "PlayInput";
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left } button)
        {
            if (button.Pressed)
            {
                _pressed = true;
                _pressAt = button.Position;
            }
            else if (_pressed)
            {
                _pressed = false;
                if (button.Position.DistanceTo(_pressAt) < 6) ClickAt(button.Position);
            }
            return;
        }
        if (e is not InputEventKey { Pressed: true, Echo: false } key || key.CtrlPressed || key.AltPressed || key.MetaPressed) return;
        switch (key.Keycode)
        {
            case Key.Space or Key.P: _session.TogglePause(); break;
            case Key.Key1: _session.SetPaceIndex(1); break;
            case Key.Key2: _session.SetPaceIndex(2); break;
            case Key.Key3: _session.SetPaceIndex(3); break;
            case Key.F5: _session.QuickSave(); break;
            case Key.F9: _session.QuickLoad(); break;
            case Key.F3: _overlay.Visible = !_overlay.Visible; break;
            default: return;
        }
        GetViewport().SetInputAsHandled();
    }

    /// <summary>Tab plays the next person (Shift+Tab the one before) unless a HUD control has keyboard focus.</summary>
    public override void _ShortcutInput(InputEvent e)
    {
        if (e is not InputEventKey { Pressed: true, Echo: false, Keycode: Key.Tab } key || key.CtrlPressed || key.AltPressed) return;
        if (GetViewport().GuiGetFocusOwner() != null) return;
        _session.ControlNext(key.ShiftPressed ? -1 : 1);
        GetViewport().SetInputAsHandled();
    }

    /// <summary>What is under a screen point: a person, else a piece with offers, else the floor.</summary>
    public PlayClick Aim(Vector2 screen)
    {
        var camera = _view.Camera;
        string? person = null;
        var best = 34f;
        foreach (var (id, body) in _people.People())
        {
            if (id == _session.ControlledId) continue;
            foreach (var up in new[] { 0.5f, 1.0f, 1.45f })
            {
                var at = body.Position + new Vector3(0, up, 0);
                if (camera.IsPositionBehind(at)) continue;
                var gap = camera.UnprojectPosition(at).DistanceTo(screen);
                if (gap < best)
                {
                    best = gap;
                    person = id;
                }
            }
        }
        if (person != null) return new PlayClick { PersonId = person, Screen = screen };
        var piece = LanePick.At(camera, screen, _view.Lane);
        if (piece != null && _session.Snapshot.Objects.Exists((obj) => obj.Id == piece)) return new PlayClick { ObjectId = piece, Screen = screen };
        var from = camera.ProjectRayOrigin(screen);
        var to = from + camera.ProjectRayNormal(screen) * 120f;
        var hit = camera.GetWorld3D().DirectSpaceState.IntersectRay(PhysicsRayQueryParameters3D.Create(from, to, LaneCollision.WorldLayer));
        if (hit.Count == 0) return new PlayClick { Screen = screen };
        var p = (Vector3)hit["position"];
        var upstairs = p.Y > Stories.FinishedFloorY(1, AshLoft.ASH_WALL_TOP) - 0.6;
        return new PlayClick { Ground = (p.X, p.Z, upstairs ? 1 : 0), GroundPoint = p, Screen = screen };
    }

    void ClickAt(Vector2 screen) => _session.Clicked(Aim(screen));
}

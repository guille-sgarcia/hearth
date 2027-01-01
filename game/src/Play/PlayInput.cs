using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.Core.Building;
using Hearth.Core.Sim;
using Hearth.Hud;
using Hearth.Hud.Glass;
using Hearth.Menu;
using Hearth.View;

namespace Hearth.Play;

/// <summary>
/// Play's keys and clicks (main.ts): a left click on a piece uses it, on a person names them to the
/// HUD, on the floor walks there. The keys are the player's (<see cref="Prefs.Keys"/>): at first Tab plays
/// the next person, Space or P holds the clock and 1, 2, 3 set its pace, E uses what is at hand, W A S D
/// and the window's edge move the camera, Q and R turn it, G follows again, F5 saves and F9 loads the quick
/// save. The keyboard never walks the body. The camera's right drag and wheel stay its own.
/// </summary>
public partial class PlayInput : Node
{
    readonly PlaySession _session;
    readonly LaneView _view;
    readonly PeopleView _people;
    readonly DebugOverlay _overlay;
    Vector2 _pressAt;
    PlayClick? _pressOn;
    bool _pressed;

    /// <summary>The camera is to move this far over the ground (metres), its own way round.</summary>
    public event System.Action<Vector3>? Panned;
    /// <summary>The camera goes back to the played person.</summary>
    public event System.Action? Followed;
    /// <summary>The window's edges move the camera when the player's settings say so (never for a scripted player, whose pointer goes everywhere).</summary>
    public bool Edges { get; set; } = true;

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
                // (Taken now: until the button is let go of, people walk on and the camera follows.)
                _pressOn = Aim(button.Position);
            }
            else if (_pressed)
            {
                _pressed = false;
                if (button.Position.DistanceTo(_pressAt) < 6 && _pressOn is { } on) _session.Clicked(on);
                _pressOn = null;
            }
            return;
        }
        if (e is not InputEventKey { Pressed: true, Echo: false } key || key.CtrlPressed || key.AltPressed || key.MetaPressed) return;
        switch (Prefs.ActionOf(e))
        {
            case "pause": _session.TogglePause(); break;
            case "pace1": _session.SetPaceIndex(1); break;
            case "pace2": _session.SetPaceIndex(2); break;
            case "pace3": _session.SetPaceIndex(3); break;
            case "use": _session.Sim.SetControl(0, 0, interact: true); break;
            case "follow": Followed?.Invoke(); break;
            case "save": _session.QuickSave(); break;
            case "load": _session.QuickLoad(); break;
            case null when key.Keycode == Key.F3: _overlay.Visible = !_overlay.Visible; break;
            default: return;
        }
        GetViewport().SetInputAsHandled();
    }

    const float PanMetres = 9, Turn = 1.5f, Edge = 6;

    /// <summary>The camera's keys, while they are held, and the window's edges.</summary>
    public override void _Process(double delta)
    {
        if (Nav.Has(GetViewport()) is Nav.Holder.Field or Nav.Holder.Sheet || Creator.CreatorMode.IsOpen || Input.IsKeyPressed(Key.Ctrl) || Input.IsKeyPressed(Key.Alt) || Input.IsKeyPressed(Key.Meta)) return;
        static float Axis(string less, string more) => (Prefs.Held(more) ? 1 : 0) - (Prefs.Held(less) ? 1 : 0);
        var go = new Vector2(Axis("left", "right"), Axis("back", "forward"));
        if (Edges && Prefs.Now.EdgePan && !_pressed && GetWindow().HasFocus() && GetViewport().GuiGetHoveredControl() is null)
        {
            var (at, size) = (GetViewport().GetMousePosition(), GetViewport().GetVisibleRect().Size);
            if (new Rect2(Vector2.Zero, size).HasPoint(at))
            {
                go.X += (at.X > size.X - Edge ? 1 : 0) - (at.X < Edge ? 1 : 0);
                go.Y += (at.Y < Edge ? 1 : 0) - (at.Y > size.Y - Edge ? 1 : 0);
            }
        }
        var speed = (float)(Prefs.Now.PanSpeed * System.Math.Min(delta, 0.1));
        var turn = Axis("turnRight", "turnLeft");
        if (turn != 0) (_view.Camera.Yaw, _view.Camera.Cinematic) = (_view.Camera.Yaw + turn * Turn * speed, false);
        if (go == Vector2.Zero) return;
        // Further off, further a second: the street goes by at the same rate on the screen.
        var yaw = _view.Camera.Yaw;
        var ahead = new Vector3(-Mathf.Sin(yaw), 0, -Mathf.Cos(yaw));
        var side = new Vector3(Mathf.Cos(yaw), 0, -Mathf.Sin(yaw));
        Panned?.Invoke((ahead * go.Y + side * go.X).LimitLength(1) * PanMetres * speed * Mathf.Clamp(_view.Camera.TargetDistance / 10, 0.6f, 4));
    }

    /// <summary>Tab plays the next person (Shift+Tab the one before) unless a HUD control has keyboard focus.</summary>
    public override void _ShortcutInput(InputEvent e)
    {
        if (e is not InputEventKey key || !Prefs.Is(e, "next")) return;
        if (GetViewport().GuiGetFocusOwner() != null || Nav.Alone != null || Creator.CreatorMode.IsOpen) return;
        _session.ControlNext(key.ShiftPressed ? -1 : 1);
        GetViewport().SetInputAsHandled();
    }

    /// <summary>Who stands under a screen point (never the played person), or null.</summary>
    public string? PersonAt(Vector2 screen)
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
        return person;
    }

    /// <summary>Who is in the picture, as targets of a ring, the nearest to the played person first.</summary>
    public IReadOnlyList<string> Near()
    {
        if (_session.ControlledId is not { } me || _people.DrawnAt(me) is not { } from) return [];
        var camera = _view.Camera;
        var window = GetViewport().GetVisibleRect();
        var seen = new List<(string Id, float Far)>();
        foreach (var (id, body) in _people.People())
        {
            var chest = body.Position + new Vector3(0, 1, 0);
            if (id == me || camera.IsPositionBehind(chest) || !window.HasPoint(camera.UnprojectPosition(chest))) continue;
            seen.Add((SocialOffers.PERSON_TARGET + id, from.DistanceTo(body.Position)));
        }
        return seen.OrderBy((one) => one.Far).Select((one) => one.Id).ToList();
    }

    /// <summary>What is under a screen point: a person, else a piece with offers, else the floor.</summary>
    public PlayClick Aim(Vector2 screen)
    {
        var camera = _view.Camera;
        if (PersonAt(screen) is { } person) return new PlayClick { PersonId = person, Screen = screen };
        var piece = LanePick.At(camera, screen, _view.Lane);
        if (piece != null && _session.Snapshot.Objects.Exists((obj) => obj.Id == piece)) return new PlayClick { ObjectId = piece, Screen = screen };
        using var hit = LanePick.Ray(camera, screen);
        if (hit.Count == 0) return new PlayClick { Screen = screen };
        var p = (Vector3)hit["position"];
        var upstairs = p.Y > Stories.FinishedFloorY(1, AshLoft.ASH_WALL_TOP) - 0.6;
        return new PlayClick { Ground = (p.X, p.Z, upstairs ? 1 : 0), GroundPoint = p, Screen = screen };
    }

}

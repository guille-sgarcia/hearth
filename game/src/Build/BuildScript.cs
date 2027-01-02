using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;
using Hearth.Core.Building;

namespace Hearth.Build;

/// <summary>
/// Scripted build-mode operations for stills and checks, one a frame (see <c>BuildPreview</c>):
/// <c>tool:ID</c>, <c>cat:ID</c>, <c>hover:X,Z[,Y]</c>, <c>down:X,Z</c>, <c>up:X,Z</c>, <c>click:X,Z</c>,
/// <c>drag:X,Z&gt;X,Z</c> (pressed, not released), <c>key:K</c>, <c>story:N</c>, <c>walls:cut|down|up</c>,
/// <c>cam:top|orbit</c>, <c>view:YAW,PITCH[,DIST]</c>, <c>focus:X,Z</c>, <c>wait:N</c>, <c>shot:PATH</c>,
/// <c>scroll:PX</c> (the catalogue), <c>finish:SWATCH</c> (the selected piece), <c>rooms</c> (print the room scores),
/// <c>hud:off|on</c>, <c>stats</c> (print the frame's triangles and draws), <c>empty</c> (take every piece out), <c>lay:ID,X,Z[,DEGREES]</c> (stand a shelf piece there, unpaid),
/// <c>drawn</c> (the selected piece's nodes, heights, mark and tint), <c>print</c>, <c>done</c>, <c>cancel</c>.
/// </summary>
public sealed class BuildScript
{
    readonly BuildMode _build;
    readonly Queue<string> _ops = new();
    readonly System.Func<Viewport> _viewport;
    int _wait;

    public BuildScript(BuildMode build, System.Func<Viewport> viewport, string? script = null)
    {
        _build = build;
        _viewport = viewport;
        if (script != null) Add(script);
    }

    public int Count => _ops.Count + _wait;

    public void Add(string script)
    {
        foreach (var op in script.Split(';', System.StringSplitOptions.RemoveEmptyEntries | System.StringSplitOptions.TrimEntries)) _ops.Enqueue(op);
    }

    /// <summary>Run the next operation (or wait a frame). False when there is nothing left.</summary>
    public bool Step()
    {
        if (_wait > 0)
        {
            _wait--;
            return true;
        }
        if (_ops.Count == 0) return false;
        Run(_ops.Dequeue());
        return true;
    }

    void Save(string path)
    {
        _viewport().GetTexture().GetImage().SavePng(path);
        GD.Print($"[build] saved {path}");
    }

    static Vec2 Point(string text)
    {
        var parts = text.Split(',');
        return new Vec2(double.Parse(parts[0], CultureInfo.InvariantCulture), double.Parse(parts[1], CultureInfo.InvariantCulture));
    }

    /// <summary>The height of a scripted point: a third number (X,Z,Y) aims at that height (a wall face), else the floor.</summary>
    static double? Height(string text)
    {
        var parts = text.Split(',');
        return parts.Length > 2 ? double.Parse(parts[2], CultureInfo.InvariantCulture) : null;
    }

    void Mouse(string text, bool? press) => Mouse(Point(text), press, false, Height(text));

    void Mouse(Vec2 at, bool? press, bool shift = false, double? y = null) => Mouse(_build.ScreenOf(at, y), press, shift);

    void Mouse(Vector2 screen, bool? press, bool shift = false)
    {
        Input.WarpMouse(screen);
        if (press is { } down)
            Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = down, Position = screen, GlobalPosition = screen, ShiftPressed = shift });
        else
            Input.ParseInputEvent(new InputEventMouseMotion { Position = screen, GlobalPosition = screen, ShiftPressed = shift });
        Input.FlushBufferedEvents();
    }

    void Run(string op)
    {
        var colon = op.IndexOf(':');
        var name = colon < 0 ? op : op[..colon];
        var value = colon < 0 ? "" : op[(colon + 1)..];
        GD.Print($"[build] {op}");
        switch (name)
        {
            case "tool": _build.Choose(value); break;
            case "cat": _build.ShowCategory(value); break;
            case "diagram": _build.Hud.Diagram?.SwitchTab(value == "rooms"); break;
            case "hover": Mouse(value, null); break;
            case "down": Mouse(value, true); break;
            case "up": Mouse(value, false); break;
            case "click":
            {
                // One place on the screen: a hill laid by the press would lift the point, and the pointer with it.
                var screen = _build.ScreenOf(Point(value), Height(value));
                Mouse(screen, null);
                Mouse(screen, true);
                Mouse(screen, false);
                break;
            }
            case "drag":
            {
                var ends = value.Split('>');
                var a = Point(ends[0]);
                var b = Point(ends[1]);
                Mouse(a, null);
                Mouse(a, true);
                // The rest of the way over the next frames, so the throttle and the ghost see a real drag.
                var queued = new List<string>();
                for (var i = 1; i <= 4; i++)
                {
                    var t = i / 4.0;
                    queued.Add(string.Create(CultureInfo.InvariantCulture, $"hover:{a.X + (b.X - a.X) * t},{a.Z + (b.Z - a.Z) * t}"));
                }
                foreach (var rest in _ops) queued.Add(rest);
                _ops.Clear();
                foreach (var q in queued) _ops.Enqueue(q);
                break;
            }
            case "key":
                var key = OS.FindKeycodeFromString(value);
                Input.ParseInputEvent(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = true });
                Input.ParseInputEvent(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = false });
                Input.FlushBufferedEvents();
                break;
            case "stats":
                GD.Print($"[build] drawn {RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalPrimitivesInFrame)} triangles, {RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalDrawCallsInFrame)} draws");
                break;
            case "hud": _build.Hud.Visible = value != "off"; break;
            case "empty": _build.Empty(); break;
            case "lay":
            {
                var p = value.Split(',');
                if (_build.Lay(p[0], Point($"{p[1]},{p[2]}"), p.Length > 3 ? Mathf.DegToRad(float.Parse(p[3], CultureInfo.InvariantCulture)) : 0) is { } refused) GD.Print($"[build] {p[0]} refused: {refused}");
                break;
            }
            case "story": _build.SetLevel(int.Parse(value)); break;
            case "walls": _build.SetWalls(value); break;
            case "cam":
                if ((value == "top") != _build.Camera.TopDown) _build.ToggleCamera();
                _build.Camera.Snap();
                break;
            case "view":
            {
                var p = value.Split(',').Select((v) => float.Parse(v, CultureInfo.InvariantCulture)).ToArray();
                _build.Camera.Yaw = p[0];
                _build.Camera.Pitch = p[1];
                if (p.Length > 2) _build.Camera.Distance = p[2];
                _build.Camera.Snap();
                break;
            }
            case "focus":
            {
                var at = Point(value);
                _build.Camera.Focus = new Vector3((float)at.X, _build.Camera.Focus.Y, (float)at.Z);
                _build.Camera.Snap();
                break;
            }
            case "wait": _wait = int.Parse(value); break;
            case "scroll":
                if (_build.Hud.CardScroll is { } scroll) scroll.ScrollVertical = int.Parse(value);
                break;
            case "shot":
                Save(value);
                break;
            case "print":
                GD.Print($"[build] money {_build.Money}, spent {_build.Spent}, undo {_build.CanUndo}, tip '{_build.Hud.TipText}', toasts [{string.Join(" | ", _build.Hud.Toasts)}], furniture {_build.Session.Model.Furniture.Count}, walls {_build.Session.Model.Walls.Count}");
                break;
            case "finish": _build.SetFinish(value); break;
            case "drawn": GD.Print($"[build] {_build.DrawnLine()}"); break;
            case "rooms":
                foreach (var room in _build.RoomScoresNow)
                    GD.Print($"[build] room s{room.Story} {room.Title} {room.Score} :: {Hearth.Core.Building.RoomScores.FactorLine(room, 6)}");
                GD.Print($"[build] {_build.HomeLine()}");
                break;
            case "done": _build.Done(); break;
            case "cancel": _build.Cancel(); break;
        }
    }
}

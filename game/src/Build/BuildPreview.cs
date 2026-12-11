using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;
using Hearth.Core.Building;
using Hearth.Core.Sim;
using Hearth.View;
using World = Hearth.Core.Sim.World;

namespace Hearth.Build;

/// <summary>
/// <c>scenes/BuildPreview.tscn</c>: Cinder Lane with the sim's <c>createWorld(7)</c>, build mode
/// opened on Ash House (Mira stands in it, so it is adopted). Command line (after <c>--</c>):
/// <list type="bullet">
/// <item><c>--shot=PATH</c> run the script, settle, save a PNG and quit; <c>--frames=N</c> settle frames (default 40).</item>
/// <item><c>--tool=ID</c> arm a hand (move, wall, room, sample, finish, clear, turn) or a shelf card (bed, door, roof-hip, ...).</item>
/// <item><c>--script=OPS</c> operations separated by <c>;</c>, one a frame: <c>tool:ID</c>, <c>cat:ID</c>,
/// <c>hover:X,Z</c>, <c>down:X,Z</c>, <c>up:X,Z</c>, <c>click:X,Z</c>, <c>drag:X,Z&gt;X,Z</c> (pressed, not released),
/// <c>key:R</c> (a Godot key name), <c>story:N</c>, <c>walls:cut|down|up</c>, <c>cam:top|orbit</c>,
/// <c>view:YAW,PITCH,DISTANCE</c>, <c>focus:X,Z</c>, <c>wait:N</c>, <c>shot:PATH</c> (a still now), <c>print</c>, <c>done</c>, <c>cancel</c>.
/// X and Z are household metres (Ash House is adopted at the city origin, so city metres).</item>
/// <item><c>--hour=H</c>, <c>--picture=low|medium|high</c>.</item>
/// </list>
/// </summary>
public partial class BuildPreview : Node3D
{
    readonly Dictionary<string, string> _args = new();
    readonly Queue<string> _ops = new();
    BuildMode _build = null!;
    World _world = null!;
    string? _shot;
    int _settle = 40;
    int _frame;
    int _wait;
    int _settled = -1;
    bool _entered;

    public override void _Ready()
    {
        foreach (var arg in OS.GetCmdlineUserArgs())
        {
            var s = arg.TrimStart('-');
            var eq = s.IndexOf('=');
            if (eq < 0) _args[s] = "1"; else _args[s[..eq]] = s[(eq + 1)..];
        }
        _args.TryGetValue("shot", out _shot);
        if (_args.TryGetValue("frames", out var f)) _settle = int.Parse(f);
        var state = new LaneState { Hour = 11f };
        if (_args.TryGetValue("hour", out var h)) state.Hour = float.Parse(h, CultureInfo.InvariantCulture);
        var picture = PictureSettings.Load();
        if (_args.TryGetValue("picture", out var q) && PictureSettings.TryParse(q, out var quality)) picture.Quality = quality;

        var air = new Atmosphere { Name = "Atmosphere", Hour = state.Hour };
        AddChild(air);
        var city = GD.Load<PackedScene>("res://models/cinder-lane.glb").Instantiate<Node3D>();
        city.Name = "CinderLane";
        AddChild(city);

        _world = Worlds.CreateWorld(7);
        var player = _world.Agents.First((agent) => agent.Role == "player");
        var feet = new Vector3((float)player.X, 0.34f, (float)player.Z);
        state.Player = feet;
        state.Bodies.Add(feet);

        var camera = new OrbitCamera { Name = "PlayCamera" };
        var view = new LaneView(state, city, air, camera) { ProcessPriority = -10 };
        AddChild(view);
        AddChild(camera);
        camera.Focus = feet + new Vector3(0, LaneView.LifeHeight, 0);
        camera.Current = true;
        picture.Apply(GetViewport(), air.Env, air.Sun);

        _build = new BuildMode();
        AddChild(_build);
        _build.Closed += (changed) => GD.Print($"[build] closed, changed: {changed}");
        if (_args.TryGetValue("script", out var script))
            foreach (var op in script.Split(';', System.StringSplitOptions.RemoveEmptyEntries | System.StringSplitOptions.TrimEntries)) _ops.Enqueue(op);
        if (_args.TryGetValue("tool", out var tool)) _ops.Enqueue("tool:" + tool);
    }

    public override void _Process(double delta)
    {
        _frame++;
        if (!_entered)
        {
            // One frame for the lane to index itself and stand its walls.
            if (_frame < 2) return;
            var view = GetNode<LaneView>("LaneView");
            _build.Enter(_world, GetNode<Camera3D>("PlayCamera"), view);
            _entered = true;
            GD.Print($"[build] entered: {_world.Building.Walls.Count} walls, {_world.Building.Roofs.Count} roofs, {_world.Building.Stairs.Count} stairs, money {_build.Money}");
            return;
        }
        if (_wait > 0)
        {
            _wait--;
            return;
        }
        if (_ops.Count > 0)
        {
            Run(_ops.Dequeue());
            return;
        }
        if (_shot == null) return;
        if (_build.Hud.Pictures.Busy) return;
        if (_settled < 0) _settled = _frame;
        if (_frame - _settled < _settle) return;
        Save(_shot);
        GetTree().Quit();
        var pid = OS.GetProcessId();
        _ = System.Threading.Tasks.Task.Delay(20000).ContinueWith(_ => OS.Kill(pid));
        _shot = null;
    }

    void Save(string path)
    {
        GetViewport().GetTexture().GetImage().SavePng(path);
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

    void Mouse(Vec2 at, bool? press, bool shift = false, double? y = null)
    {
        var screen = _build.ScreenOf(at, y);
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
            case "hover": Mouse(value, null); break;
            case "down": Mouse(value, true); break;
            case "up": Mouse(value, false); break;
            case "click":
                Mouse(value, null);
                Mouse(value, true);
                Mouse(value, false);
                break;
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
            case "shot":
                Save(value);
                break;
            case "print":
                GD.Print($"[build] money {_build.Money}, spent {_build.Spent}, undo {_build.CanUndo}, tip '{_build.Hud.TipText}', toasts [{string.Join(" | ", _build.Hud.Toasts)}], furniture {_world.Building.Furniture.Count}, walls {_world.Building.Walls.Count}");
                break;
            case "done": _build.Done(); break;
            case "cancel": _build.Cancel(); break;
        }
    }
}

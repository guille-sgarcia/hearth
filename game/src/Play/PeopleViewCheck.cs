using System;
using System.Collections.Generic;
using System.Diagnostics;
using Godot;
using Hearth.Core.Sim;
using Hearth.Core.Sim.Look;
using Hearth.View;
using CoreLook = Hearth.Core.Sim.Appearance;

namespace Hearth.Play;

/// <summary>
/// <c>scenes/PeopleViewCheck.tscn</c>: the play view's people (<see cref="PeopleView"/>) on a plain floor,
/// fed made-up snapshots instead of the sim (the full play scene is too big for the render machine).
/// Two residents are cut, then one is recoloured and given a book, the other changes weight, and it
/// prints how each change was shown (in place, a morph, or a new figure) and how long it took:
/// <code>godot --path . res://scenes/PeopleViewCheck.tscn -- [--shot=out.png]</code>
/// </summary>
public partial class PeopleViewCheck : Node3D
{
    PeopleView _view = null!;
    readonly LaneState _state = new();
    readonly List<(string Id, CoreLook Look, double X)> _agents = new();
    string? _shot;
    int _step, _frames;
    long _frame;
    Stopwatch? _clock;
    int _builtBefore;
    string? _held;

    public override void _Ready()
    {
        foreach (var arg in OS.GetCmdlineUserArgs())
            if (arg.StartsWith("--shot=")) _shot = arg["--shot=".Length..];
        AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-50, 30, 0), ShadowEnabled = true });
        AddChild(new WorldEnvironment { Environment = new Godot.Environment { BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = new Color(0.7f, 0.72f, 0.75f), AmbientLightSource = Godot.Environment.AmbientSource.Color, AmbientLightColor = new Color(0.6f, 0.6f, 0.62f) } });
        AddChild(new MeshInstance3D { Mesh = new PlaneMesh { Size = new Vector2(8, 8) }, MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.8f, 0.79f, 0.76f) } });
        AddChild(new Camera3D { Position = new Vector3(0, 1.3f, 3.4f), RotationDegrees = new Vector3(-10, 0, 0), Fov = 40, Current = true });
        _view = new PeopleView(threaded: true);
        AddChild(_view);
        var a = CoreLook.FromRender(LookData.DEFAULT_RENDER.Clone((v) => v));
        var b = CoreLook.FromRender(LookData.DEFAULT_RENDER.Clone((v) => v));
        b.Set("frame", "masculine");
        b.Set("hair", "crop");
        _agents.Add(("ada", a, -0.45));
        _agents.Add(("tom", b, 0.45));
    }

    SimSnapshot Snapshot()
    {
        var snap = new SimSnapshot();
        foreach (var (id, look, x) in _agents)
            snap.Agents.Add(new AgentSnapshot(id, id, "resident", x, 0, 0, 0, null, null, null, null, 1, 1, 1, 1, 1, 1, 1, 0, "content", null, null, look)
            {
                Held = id == "ada" ? _held : null,
            });
        return snap;
    }

    public override void _Process(double delta)
    {
        _frame++;
        _view.Sync(Snapshot(), "ada", Vector3.Zero, _state);
        _frames++;
        switch (_step)
        {
            case 0 when _view.Built == 2 && _view.BuildQueue == 0 && _frames > 5:
            {
                _builtBefore = Count();
                // A colour (and a book in hand) on Ada, a weight on Tom: one look object each, as the sim swaps them.
                var a = CoreLook.FromRender(_agents[0].Look.ToRender());
                a.Set("top", "#2f6f4f");
                a.Set("hairColor", "#c9a35b");
                var b = CoreLook.FromRender(_agents[1].Look.ToRender());
                b.Set("weight", 0.85);
                _agents[0] = ("ada", a, _agents[0].X);
                _agents[1] = ("tom", b, _agents[1].X);
                _clock = Stopwatch.StartNew();
                int editsBefore = _view.Edits;
                _view.Sync(Snapshot(), "ada", Vector3.Zero, _state);
                GD.Print($"CHECK change taken in {_clock.Elapsed.TotalMilliseconds:0.0} ms on the main thread; shown in place: {_view.Edits - editsBefore} (of 2); queued for a cut: {_view.BuildQueue}");
                _step = 1;
                _frames = 0;
                break;
            }
            case 1 when _view.BuildQueue == 0 && _frames > 5:
                GD.Print($"CHECK the exact cut behind the morph landed {_clock!.Elapsed.TotalMilliseconds:0} ms after the change; figures cut since the change: {Count() - _builtBefore} (only the weight's)");
                _step = 2;
                _frames = 0;
                break;
            case 2 when _frames > 3:
            {
                var c = Stopwatch.StartNew();
                _held = "book";
                _view.Sync(Snapshot(), "ada", Vector3.Zero, _state);
                GD.Print($"CHECK a book put in hand in {c.Elapsed.TotalMilliseconds:0.0} ms (the prop's first load included)");
                _step = 3;
                _frames = 0;
                break;
            }
            case 3 when _frames > 20:
                if (_shot != null) GetViewport().GetTexture().GetImage().SavePng(_shot);
                GD.Print("CHECK done");
                GetTree().Quit();
                break;
        }
        if (_frame > 4000) GetTree().Quit(1);
    }

    int Count() => _view.Cut;
}

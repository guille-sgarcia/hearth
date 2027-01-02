using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Godot;
using Hearth.Core.Sim;
using Hearth.Core.Sim.Look;
using Hearth.People;
using Hearth.View;
using CoreLook = Hearth.Core.Sim.Appearance;

namespace Hearth.Play;

/// <summary>
/// <c>scenes/PeopleViewCheck.tscn</c>: the play view's people (<see cref="PeopleView"/>) on a plain floor,
/// fed made-up snapshots instead of the sim (the full play scene is too big for the render machine).
/// Two residents are cut, then one is recoloured and given a book, the other changes weight, and it
/// prints how each change was shown (in place, a morph, or a new figure) and how long it took:
/// <code>godot --path . res://scenes/PeopleViewCheck.tscn -- [--shot=out.png] [--who=ada]</code>
/// </summary>
public partial class PeopleViewCheck : Node3D
{
    PeopleView _view = null!;
    readonly LaneState _state = new();
    readonly List<(string Id, CoreLook Look, double X)> _agents = new();
    string? _shot;
    /// <summary>Whose weight changes: Tom's (1), or Ada's (0, the most to morph: long hair).</summary>
    int _who = 1;
    int _step, _frames;
    long _frame;
    Stopwatch? _clock;
    int _builtBefore;
    string? _held;

    public override void _Ready()
    {
        foreach (var arg in OS.GetCmdlineUserArgs())
            if (arg.StartsWith("--shot=")) _shot = arg["--shot=".Length..];
            else if (arg == "--who=ada") _who = 0;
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

    /// <summary>Prints when the changed figure first follows its new shape: the wait a player sees.</summary>
    void WatchMorph()
    {
        if (_clock == null || _morphSeen) return;
        _frameTimes += $" {_clock.Elapsed.TotalMilliseconds:0}";
        foreach (var (id, person) in _view.People())
            if (id == _agents[_who].Id && person.Figure.Live is { Attached: true } live)
            {
                _morphSeen = true;
                GD.Print($"CHECK the morph is on {_clock.Elapsed.TotalMilliseconds:0} ms after the change (worker {live.PrepareMs:0} ms: {live.Stages}; swap {live.AttachMs:0.0} ms); frames since at{_frameTimes} ms; a frame before the change took {_usual:0} ms");
                GD.Print($"CHECK arrays kept packed, MB a figure: {string.Join(", ", _packedOf.Select(b => $"{b / 1048576.0:0.0}"))}; packing took {_packMs:0} ms of the last build");
            }
    }
    bool _morphSeen;
    string _frameTimes = "";
    readonly List<double> _idle = new();
    readonly Stopwatch _lap = Stopwatch.StartNew();
    double _usual;
    /// <summary>Seconds with everyone built before the change, so the frames are the usual ones.</summary>
    float _settle = 3;
    double _packMs;
    readonly List<int> _packedOf = new();

    /// <summary>What each figure's packed arrays hold, bytes.</summary>
    void WeighPacked()
    {
        foreach (var (_, person) in _view.People())
            _packedOf.Add(person.FindChildren("*", nameof(MeshInstance3D), true, false).OfType<MeshInstance3D>()
                .Sum(mi => mi.Mesh is ArrayMesh m && MeshSource.PackedOf(m) is { } p ? p.Size : 0));
    }

    public override void _Process(double delta)
    {
        _frame++;
        _view.Sync(Snapshot(), "ada", Vector3.Zero, _state);
        _frames++;
        // (Off the clock: the engine caps the delta of a slow frame.)
        _idle.Add(_lap.Elapsed.TotalMilliseconds);
        _lap.Restart();
        WatchMorph();
        switch (_step)
        {
            case 0 when _view.Built == 2 && _view.BuildQueue == 0 && _frames > 5 && (_settle -= (float)delta) < 0:
            {
                _builtBefore = Count();
                WeighPacked();
                _packMs = Prof.Spent.GetValueOrDefault("pack");
                _usual = _idle.TakeLast(5).Average();
                // A colour (and a book in hand) on one, a weight on the other: one look object each, as the sim swaps them.
                var (paint, shape) = (_agents[1 - _who], _agents[_who]);
                var a = CoreLook.FromRender(paint.Look.ToRender());
                a.Set("top", "#2f6f4f");
                a.Set("hairColor", "#c9a35b");
                var b = CoreLook.FromRender(shape.Look.ToRender());
                b.Set("weight", 0.85);
                _agents[1 - _who] = (paint.Id, a, paint.X);
                _agents[_who] = (shape.Id, b, shape.X);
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
        if (_frame > 4000) WayOut.Quit(GetTree(), 1);
    }

    int Count() => _view.Cuts;
}

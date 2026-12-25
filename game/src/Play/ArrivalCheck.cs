using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Godot;
using Hearth.Core.Sim;
using Hearth.People;
using Hearth.View;

namespace Hearth.Play;

/// <summary>
/// <c>scenes/ArrivalCheck.tscn</c>: the lane's residents come in on a plain floor through <see cref="PeopleView"/>, as
/// they do in the game, while every frame's main-thread work is timed: the renderer's queued calls (what other
/// threads asked of it runs on this one), the view's own work and the collector's pauses. Then the camera
/// stands at a few distances, and says what is drawn and what the card holds there:
/// <code>godot --path . --resolution 480x270 res://scenes/ArrivalCheck.tscn -- [--people=6] [--shot=out.png] [--figure-cache=off] [--stands=14,3.4] [--shades=off] [--beards] [--pieces] [--work] [--trace] [--surfaces]</code>
/// </summary>
public partial class ArrivalCheck : Node3D
{
    PeopleView _view = null!;
    readonly LaneState _state = new();
    readonly SimSnapshot _snap = new();
    Camera3D _camera = null!;
    string? _shot;
    /// <summary>Everyone wears a full beard (--beards): what a beard read from disk makes of the face's moves.</summary>
    bool _beards;
    int _count = 6, _frames, _stand = -1, _standing;
    readonly List<(double Total, double Queue, double Sync, double Pause)> _times = new();
    /// <summary>Metres from the row: across the street, by the gate, close, and off again.</summary>
    static float[] Stands = [34, 14, 3.4f, 34];
    readonly List<double> _walk = new();
    double _begun, _cpu, _bytes, _pipes, _stood;

    public override void _Ready()
    {
        foreach (var arg in OS.GetCmdlineUserArgs())
        {
            var at = arg.IndexOf('=');
            var (key, value) = at < 0 ? (arg, "") : (arg[..at], arg[(at + 1)..]);
            switch (key)
            {
                case "--people": _count = int.Parse(value); break;
                case "--stands": Stands = Array.ConvertAll(value.Split(','), v => float.Parse(v, System.Globalization.CultureInfo.InvariantCulture)); break;
                case "--shot": _shot = value; break;
                case "--figure-cache" when value == "off": FigureCache.Off = true; break;
                case "--figure-lods" when value == "off": FigureMesh.NoLods = true; break;
                case "--surfaces": FigureMesh.CheckSurfaces = true; break;
                case "--shades" when value == "off": FigureShade.Off = true; break;
                case "--beards": _beards = true; break;
                case "--pieces": FigureCut.Counting = true; break;
                case "--work": Prof.Work = new(); break;
                case "--trace": Prof.Trace = new(); break;
                case "--warm" when value == "off": FigureShaders.Off = true; break;
                case "--timings": PeopleView.Timings = true; break;
            }
        }
        AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-50, 30, 0), ShadowEnabled = true, DirectionalShadowMaxDistance = 60 });
        AddChild(new WorldEnvironment { Environment = new Godot.Environment { BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = new Color(0.7f, 0.72f, 0.75f), AmbientLightSource = Godot.Environment.AmbientSource.Color, AmbientLightColor = new Color(0.6f, 0.6f, 0.62f) } });
        AddChild(new MeshInstance3D { Mesh = new PlaneMesh { Size = new Vector2(60, 60) }, MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.8f, 0.79f, 0.76f) } });
        _camera = new Camera3D { Fov = 40, Current = true };
        AddChild(_camera);
        Stand(Stands[0]);
        var world = Worlds.CreateLane(7);
        var x = -(_count - 1) * 0.35;
        foreach (var agent in world.Agents.Take(_count))
        {
            if (_beards) agent.Appearance.Set("facialHair", "full");
            _snap.Agents.Add(new AgentSnapshot(agent.Id, agent.Id, "resident", x, 0, 0, 0, null, null, null, null, 1, 1, 1, 1, 1, 1, 1, 0, "content", null, null, agent.Appearance));
            x += 0.7;
        }
        _view = new PeopleView(threaded: true);
        AddChild(_view);
        RenderingServer.ViewportSetMeasureRenderTime(GetViewport().GetViewportRid(), true);
        _begun = Godot.Time.GetTicksMsec();
        _cpu = Process.GetCurrentProcess().TotalProcessorTime.TotalSeconds;
        _bytes = GC.GetTotalAllocatedBytes();
    }

    void Stand(float away)
    {
        _camera.Position = new Vector3(0, 0.95f + away * 0.06f, away);
        _camera.LookAt(new Vector3(0, 0.9f, 0));
    }

    public override void _Process(double delta)
    {
        var pause = GC.GetTotalPauseDuration();
        var clock = Stopwatch.StartNew();
        RenderingServer.ForceSync();
        var queue = clock.Elapsed.TotalMilliseconds;
        _view.Sync(_snap, "", Vector3.Zero, _state);
        var total = clock.Elapsed.TotalMilliseconds;
        _frames++;
        var row = (total, queue, total - queue, (GC.GetTotalPauseDuration() - pause).TotalMilliseconds);
        if (_stand < 0)
        {
            if (_frames > 3) _times.Add(row);
            if (Prof.Trace is { } trace)
            {
                var pipes = Performance.GetMonitor(Performance.Monitor.PipelineCompilationsMesh) + Performance.GetMonitor(Performance.Monitor.PipelineCompilationsSurface) + Performance.GetMonitor(Performance.Monitor.PipelineCompilationsDraw);
                if (total > 8) GD.Print($"STALL {total:0} ms ({queue:0} queued), {pipes - _pipes} pipelines, after: {string.Join(", ", trace)}");
                _pipes = pipes;
                trace.Clear();
            }
            if (_view.Built < _view.Agents || _view.BuildQueue > 0 || _view.Agents == 0) return;
            GD.Print($"ARRIVE {_view.Built} in after {Godot.Time.GetTicksMsec() - _begun:0} ms, {_times.Count} frames; processor time {Process.GetCurrentProcess().TotalProcessorTime.TotalSeconds - _cpu:0.0} s, {(GC.GetTotalAllocatedBytes() - _bytes) / (1 << 20):0} MB allocated");
            if (Prof.Work != null) GD.Print($"ARRIVE processor ms by lap: {Prof.WorkReport()}");
            Tell("main thread", _times.Select(t => t.Total));
            Tell("  queued for the renderer", _times.Select(t => t.Queue));
            Tell("  the view's own", _times.Select(t => t.Sync));
            Tell("  collector's pauses", _times.Select(t => t.Pause));
            GD.Print($"ARRIVE {FigureMesh.Held}");
            _stand = 0;
            _standing = 0;
            return;
        }
        _walk.Add(total);
        // A while at each stand, for whatever comes closer or goes to land.
        if (_standing++ == 0) _stood = Godot.Time.GetTicksMsec();
        if (_standing < 25 || (_view.BuildQueue > 0 && _standing < 400)) return;
        // (At the last one, for what was only wanted close by to be let go.)
        if (_stand == Stands.Length - 1 && Godot.Time.GetTicksMsec() - _stood < 7000) return;
        var port = GetViewport().GetViewportRid();
        int Info(RenderingServer.ViewportRenderInfoType type, RenderingServer.ViewportRenderInfo what) => RenderingServer.ViewportGetRenderInfo(port, type, what);
        if (_beards) foreach (var (id, person) in _view.People()) GD.Print($"BEARD {id} at {Stands[_stand]} m: {person.Figure!.MovesWorn} moves");
        GD.Print($"STAND {Stands[_stand]} m: {Info(RenderingServer.ViewportRenderInfoType.Visible, RenderingServer.ViewportRenderInfo.DrawCallsInFrame)} draws, {Info(RenderingServer.ViewportRenderInfoType.Visible, RenderingServer.ViewportRenderInfo.PrimitivesInFrame)} triangles; shadows {Info(RenderingServer.ViewportRenderInfoType.Shadow, RenderingServer.ViewportRenderInfo.DrawCallsInFrame)} draws, {Info(RenderingServer.ViewportRenderInfoType.Shadow, RenderingServer.ViewportRenderInfo.PrimitivesInFrame)} triangles; video {RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.VideoMemUsed) >> 20} MB (buffers {RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.BufferMemUsed) >> 20}); worst main-thread frame here {_walk.Max():0.0} ms");
        if (_shot != null) GetViewport().GetTexture()?.GetImage()?.SavePng(_shot.Replace(".png", $"-{_stand}.png"));
        _walk.Clear();
        _standing = 0;
        if (++_stand < Stands.Length) { Stand(Stands[_stand]); return; }
        FigureCache.Settle();
        GD.Print("ARRIVE done");
        SetProcess(false);
        GetTree().Quit();
    }

    static void Tell(string what, IEnumerable<double> times)
    {
        var all = times.OrderByDescending(t => t).ToArray();
        GD.Print($"ARRIVE {what}: worst {string.Join(", ", all.Take(8).Select(t => $"{t:0.0}"))} ms; over 8 ms {all.Count(t => t > 8)}, over 30 ms {all.Count(t => t > 30)}, middle {all[all.Length / 2]:0.00}");
    }
}

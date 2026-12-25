using System.Collections.Generic;
using Godot;

namespace Hearth.Play;

/// <summary>F3: frames a second, the sim's substep time, how many people, the figure build queue, and the last notices.</summary>
public partial class DebugOverlay : CanvasLayer
{
    readonly PlaySession _session;
    readonly PeopleView _people;
    readonly MemoryProbe? _memory;
    readonly Label _label = new();
    readonly Queue<string> _lines = new();
    double _tick;

    public DebugOverlay(PlaySession session, PeopleView people, MemoryProbe? memory = null)
    {
        _memory = memory;
        _session = session;
        _people = people;
        Name = "Debug";
        Layer = 50;
        Visible = false;
        session.Notice += (line) =>
        {
            _lines.Enqueue(line);
            while (_lines.Count > 4) _lines.Dequeue();
        };
    }

    public override void _Ready()
    {
        _label.Position = new Vector2(12, 10);
        _label.AddThemeColorOverride("font_color", Colors.White);
        _label.AddThemeColorOverride("font_outline_color", Colors.Black);
        _label.AddThemeConstantOverride("outline_size", 4);
        AddChild(_label);
    }

    public override void _Process(double delta)
    {
        if (!Visible) return;
        _tick -= delta;
        if (_tick > 0) return;
        _tick = 0.25;
        var snap = _session.Snapshot;
        var minute = snap.Minute % 1440;
        var who = _session.Controlled is { } c ? $"{c.Name} ({c.Action ?? "idle"}{(c.Queue.Length > 0 ? ", then " + string.Join(", ", c.Queue) : "")})" : "nobody";
        _label.Text =
            $"{Engine.GetFramesPerSecond():0} fps   {RenderingServer.GetVideoAdapterName()}\n" +
            $"sim {_session.Sim.SubstepMs:0.00} ms/substep   {snap.Substeps} substeps   day {snap.Day:0} {(int)(minute / 60):00}:{(int)(minute % 60):00}   x{snap.TimeScale:0.#}\n" +
            $"{snap.Agents.Count} agents   {_people.Built} drawn   {_people.BuildQueue} in build queue\n" +
            $"playing {who}\n" +
            (_memory != null ? _memory.Line() + "\n" : "") +
            string.Join("\n", _lines);
    }
}

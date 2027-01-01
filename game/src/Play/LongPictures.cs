using System;
using System.Diagnostics;
using System.Linq;
using Godot;

namespace Hearth.Play;

/// <summary>For a run with <c>--verbose</c>: a line for each picture that took long, with where the time went and how many shaders were made in it.</summary>
public sealed partial class LongPictures : Node
{
    const double LONG = 200;

    static readonly (string Name, Performance.Monitor Monitor)[] Made =
    {
        ("canvas", Performance.Monitor.PipelineCompilationsCanvas), ("mesh", Performance.Monitor.PipelineCompilationsMesh), ("surface", Performance.Monitor.PipelineCompilationsSurface),
        ("draw", Performance.Monitor.PipelineCompilationsDraw), ("special", Performance.Monitor.PipelineCompilationsSpecialization)
    };

    readonly double[] _before = new double[Made.Length];
    long _start, _draw, _drawn;
    int _collected;

    public override void _Ready()
    {
        Name = "LongPictures";
        ProcessMode = ProcessModeEnum.Always;
        // (Before everything else of the frame.)
        ProcessPriority = int.MinValue;
        RenderingServer.FramePreDraw += Draw;
        RenderingServer.FramePostDraw += Drawn;
    }

    public override void _ExitTree()
    {
        RenderingServer.FramePreDraw -= Draw;
        RenderingServer.FramePostDraw -= Drawn;
    }

    void Draw() => _draw = Stopwatch.GetTimestamp();
    void Drawn() => _drawn = Stopwatch.GetTimestamp();

    public override void _Process(double delta)
    {
        var now = Stopwatch.GetTimestamp();
        static double Ms(long from, long to) => (to - from) * 1000.0 / Stopwatch.Frequency;
        var all = Ms(_start, now);
        var old = (double[])_before.Clone();
        for (var i = 0; i < Made.Length; i++) _before[i] = Performance.GetMonitor(Made[i].Monitor);
        var collected = GC.CollectionCount(2);
        // (No picture was drawn in between: nothing to tell apart.)
        if (_start != 0 && all > LONG && _draw > _start && _drawn > _draw)
            GD.Print(FormattableString.Invariant($"Long picture: {all:0} ms: the game's own part {Ms(_start, _draw):0}, drawing {Ms(_draw, _drawn):0}, after it {Ms(_drawn, now):0}; full collections {collected - _collected}; shaders made: ")
                + string.Join(", ", Made.Select((one, i) => FormattableString.Invariant($"{one.Name} {_before[i] - old[i]:0}"))));
        (_start, _collected) = (now, collected);
    }
}

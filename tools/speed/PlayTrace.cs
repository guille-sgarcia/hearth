using System;
using System.Collections.Generic;
using System.IO;
using Godot;

namespace Hearth.Play;

// Included only in the comparison exports. Keep disk writes out of sampled frames.
public partial class PlayTrace : Node
{
    readonly record struct Sample(double Seconds, double Wall, double Gpu, double Cpu, double Pause, int DrawCompiles, float Scale);
    readonly List<Sample> _samples = new(90000);
    ulong _start, _last;
    double _pause;
    int _draws;
    Rid _view;
    public override void _Ready()
    {
        _view = GetViewport().GetViewportRid();
        RenderingServer.ViewportSetMeasureRenderTime(_view, true);
        _start = _last = Godot.Time.GetTicksUsec();
        _pause = GC.GetTotalPauseDuration().TotalMilliseconds;
        _draws = Draws();
    }

    static int Draws() => (int)Performance.GetMonitor(Performance.Monitor.PipelineCompilationsDraw);

    public override void _Process(double delta)
    {
        ulong now = Godot.Time.GetTicksUsec();
        double seconds = (now - _start) / 1e6;
        var pause = GC.GetTotalPauseDuration().TotalMilliseconds;
        int draws = Draws();
        _samples.Add(new(seconds, (now - _last) / 1000.0,
            RenderingServer.ViewportGetMeasuredRenderTimeGpu(_view),
            Performance.GetMonitor(Performance.Monitor.TimeProcess) * 1000,
            pause - _pause, draws - _draws, GetViewport().Scaling3DScale));
        (_last, _pause, _draws) = (now, pause, draws);
        if (seconds < 600) return;
        using var writer = new StreamWriter(System.Environment.GetEnvironmentVariable("HEARTH_TRACE")!);
        writer.WriteLine("seconds,wall_ms,gpu_ms,process_ms,gc_ms,draw_compiles,scale");
        foreach (var s in _samples)
            writer.WriteLine(FormattableString.Invariant($"{s.Seconds:F6},{s.Wall:F3},{s.Gpu:F3},{s.Cpu:F3},{s.Pause:F3},{s.DrawCompiles},{s.Scale:F3}"));
        SetProcess(false);
        GetTree().Quit();
    }
}

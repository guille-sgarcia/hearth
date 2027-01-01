using System;
using Godot;

namespace Hearth.View;

/// <summary>Says each frame that held the picture up, and what went on in it (<c>--timings</c>): the collector's stops, pipelines the card was made to ready, the scripts' own part.</summary>
public partial class LongFrames : Node
{
    const int Long = 50;
    static readonly RenderingServer.RenderingInfo[] Pipes = [RenderingServer.RenderingInfo.PipelineCompilationsCanvas, RenderingServer.RenderingInfo.PipelineCompilationsMesh, RenderingServer.RenderingInfo.PipelineCompilationsSurface, RenderingServer.RenderingInfo.PipelineCompilationsDraw, RenderingServer.RenderingInfo.PipelineCompilationsSpecialization];

    /// <summary>It is being said (nothing is put together for it else).</summary>
    public static bool On { get; private set; }
    static readonly System.Collections.Generic.List<string> Doing = new();
    /// <summary>A part that can take a while did this in this frame, since then (microseconds; main thread).</summary>
    public static void Did(string what, ulong since) { if (On) Doing.Add($"{what} {(Time.GetTicksUsec() - since) / 1000.0:0.0}"); }

    readonly ulong[] _pipes = new ulong[Pipes.Length];
    ulong _at;
    double _stopped;
    int _full;
    long _made, _compiled;
    double _jit;
    ulong _scripts;

    /// <summary>The last of all to run in a frame: what comes after it is the picture, not the scripts.</summary>
    partial class Last : Node
    {
        public ulong At;
        public Last() => (ProcessMode, ProcessPriority, ProcessPhysicsPriority) = (ProcessModeEnum.Always, 100000, 100000);
        public override void _Process(double delta) => At = Time.GetTicksUsec();
        public Action? Stepped;
        public override void _PhysicsProcess(double delta) => Stepped?.Invoke();
    }
    readonly Last _last = new();

    public LongFrames() => (Name, ProcessMode, ProcessPriority, ProcessPhysicsPriority) = ("LongFrames", ProcessModeEnum.Always, -1000, -1000);
    public override void _Ready()
    {
        On = true;
        _last.Stepped = Stepped;
        AddChild(_last);
        RenderingServer.FramePreDraw += Before;
        RenderingServer.FramePostDraw += After;
    }

    public override void _ExitTree()
    {
        On = false;
        RenderingServer.FramePreDraw -= Before;
        RenderingServer.FramePostDraw -= After;
    }
    ulong _drawn, _drew;
    ulong _off, _end, _stepped, _physics;
    int _steps;
    /*TMP*/ (int n, double ms, double scr, double dr, double gap, double gpu) _t; long _own, _all; int _g0; double _p0;
    void Before() => _off = ((_drawn = Time.GetTicksUsec()) - _last.At) / 1000;
    void After() => _drew = ((_end = Time.GetTicksUsec()) - _drawn) / 1000;
    public override void _PhysicsProcess(double delta) => (_stepped, _steps) = (Time.GetTicksUsec(), _steps + 1);
    void Stepped() { if (_stepped > 0) _physics += (Time.GetTicksUsec() - _stepped) / 1000; _stepped = 0; }

    public override void _Process(double delta)
    {
        var now = Time.GetTicksUsec();
        var ms = _at == 0 ? 0 : (now - _at) / 1000;
        _scripts = _last.At > _at ? (_last.At - _at) / 1000 : 0;
        _at = now;
        var jit = System.Runtime.JitInfo.GetCompilationTime(currentThread: true).TotalMilliseconds;
        var (stopped, full, made, compiled) = (GC.GetTotalPauseDuration().TotalMilliseconds, GC.CollectionCount(2), GC.GetTotalAllocatedBytes(), System.Runtime.JitInfo.GetCompiledMethodCount());
        var pipes = "";
        for (var i = 0; i < Pipes.Length; i++)
        {
            var count = RenderingServer.GetRenderingInfo(Pipes[i]);
            if (count != _pipes[i]) pipes += $" {Pipes[i].ToString()["PipelineCompilations".Length..].ToLowerInvariant()} {count - _pipes[i]}";
            _pipes[i] = count;
        }
        if (ms >= Long)
            GD.Print($"Long frame at {now / 1e6:0.0} s: {ms} ms; the collector stopped all for {stopped - _stopped:0} ({full - _full} full), scripts {_scripts}, what they put off {_off}, drawing {_drew}, then {(_end > 0 ? (now - _end) / 1000 : 0)} until the next (physics {_steps} steps, {_physics}), compiling on this thread {jit - _jit:0}, {(made - _made) >> 20} MB made, {compiled - _compiled} methods compiled, pipelines:{(pipes == "" ? " none" : pipes)}; {(Doing.Count == 0 ? "no part of ours said anything" : string.Join(", ", Doing))}");
        /*TMP*/ { if (_t.n == 0) RenderingServer.ViewportSetMeasureRenderTime(GetViewport().GetViewportRid(), true); _t.n++; _t.ms += ms; _t.scr += _scripts; _t.dr += _drew; _t.gap += _end > 0 ? (now - _end) / 1000.0 : 0; _t.gpu += RenderingServer.ViewportGetMeasuredRenderTimeGpu(GetViewport().GetViewportRid());
        if (_t.ms > 1000) { var own = GC.GetAllocatedBytesForCurrentThread(); var (g0, pause) = (GC.CollectionCount(0), GC.GetTotalPauseDuration().TotalMilliseconds);
        GD.Print($"Long avg at {now / 1e6:0.0}: {_t.n} frames {_t.ms / _t.n:0.0} ms, scripts {_t.scr / _t.n:0.0}, drawing {_t.dr / _t.n:0.0}, gap {_t.gap / _t.n:0.0}, gpu {_t.gpu / _t.n:0.0}; gcs {g0 - _g0} pause {pause - _p0:0}; own KB/frame {(own - _own) / 1024 / _t.n}, all {(made - _all) / 1024 / _t.n}");
        (_own, _all, _g0, _p0) = (own, made, g0, pause); _t = (1, 0, 0, 0, 0, 0); } }
        (_drew, _off, _end, _steps, _physics) = (0, 0, 0, 0, 0);
        Doing.Clear();
        (_stopped, _full, _made, _compiled, _jit) = (stopped, full, made, compiled, jit);
    }
}

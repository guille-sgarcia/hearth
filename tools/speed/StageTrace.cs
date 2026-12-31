using System;
using System.Buffers.Text;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using Godot;
using Microsoft.Win32.SafeHandles;

namespace Hearth;

// Linux diagnostic export only. No file writes until sampling is over.
internal static class StageTrace
{
    internal static readonly bool Enabled = System.Environment.GetEnvironmentVariable("SPEED_STAGES") == "1";
    static readonly SafeFileHandle? Sched = Enabled ? File.OpenHandle("/proc/thread-self/schedstat") : null;
    static readonly SafeFileHandle? Io = Enabled ? File.OpenHandle("/proc/thread-self/io") : null;
    readonly record struct Point(long Time, long Cpu, long Ready, long Read, long Written);
    readonly record struct SpanCost(string Name, double Wall, double Cpu, double Ready, long Read, long Written);
    static readonly List<SpanCost> Events = new(64000);
    static readonly List<(string Name, int Frame, int Start, int End)> Frames = new(6000);
    static readonly List<(float Texture, float Buffer, float Pipelines)> Memory = new(6000);
    static readonly bool Sample = System.Environment.GetEnvironmentVariable("SPEED_NATIVE") == "1";
    [System.Runtime.InteropServices.DllImport("hearthprofile")]
    static extern int sample_begin();
    [System.Runtime.InteropServices.DllImport("hearthprofile")]
    static extern void sample_frame(int frame);
    [System.Runtime.InteropServices.DllImport("hearthprofile")]
    static extern void sample_end(string path);
    internal static void Resources()
    {
        if (!Enabled) return;
        static float P(Performance.Monitor metric) => (float)Performance.GetMonitor(metric);
        Memory.Add((P(Performance.Monitor.RenderTextureMemUsed), P(Performance.Monitor.RenderBufferMemUsed),
            P(Performance.Monitor.PipelineCompilationsDraw) + P(Performance.Monitor.PipelineCompilationsMesh) +
            P(Performance.Monitor.PipelineCompilationsSurface) + P(Performance.Monitor.PipelineCompilationsSpecialization)));
    }
    static Point _at;
    static int _start, _thread;
    static string _stage = "init";

    static long Field(ReadOnlySpan<byte> data, ReadOnlySpan<byte> key)
    {
        int at = data.IndexOf(key);
        return at >= 0 && Utf8Parser.TryParse(data[(at + key.Length)..], out long value, out _) ? value : 0;
    }

    static Point Read(bool disk)
    {
        Span<byte> buf = stackalloc byte[512];
        int n = RandomAccess.Read(Sched!, buf, 0);
        Utf8Parser.TryParse(buf[..n], out long cpu, out int skip);
        Utf8Parser.TryParse(buf[(skip + 1)..n], out long ready, out _);
        long read = _at.Read, written = _at.Written;
        if (disk)
        {
            n = RandomAccess.Read(Io!, buf, 0);
            read = Field(buf[..n], "read_bytes: "u8);
            written = Field(buf[..n], "write_bytes: "u8);
        }
        return new(Stopwatch.GetTimestamp(), cpu, ready, read, written);
    }

    internal static void Begin()
    {
        if (!Enabled) return;
        _thread = System.Environment.CurrentManagedThreadId;
        if (Sample) GD.Print($"native sampling status {sample_begin()}");
        _at = Read(true);
        RenderingServer.FramePreDraw += Pre;
        RenderingServer.FramePostDraw += Post;
    }

    static void Pre() => Mark("draw", true);
    static void Post() => Mark("after_draw", true);

    internal static void Mark(string next, bool disk = false)
    {
        if (!Enabled || _thread != System.Environment.CurrentManagedThreadId) return;
        var now = Read(disk);
        Events.Add(new(_stage, Stopwatch.GetElapsedTime(_at.Time, now.Time).TotalMilliseconds,
            (now.Cpu - _at.Cpu) / 1e6, (now.Ready - _at.Ready) / 1e6,
            now.Read - _at.Read, now.Written - _at.Written));
        _at = now;
        _stage = next;
    }

    internal readonly struct Scope : IDisposable
    {
        readonly string _previous;
        public Scope(string name) { _previous = _stage; Mark(name, name is "sound" or "audio_load" or "arrive" or "replace"); }
        public void Dispose() => Mark(_previous, _stage is "sound" or "audio_load" or "arrive" or "replace");
    }

    internal static void Boundary(string? name, int frame)
    {
        if (!Enabled) return;
        if (Sample) sample_frame(frame + 1);
        Mark("bench", true);
        if (name != null) Frames.Add((name, frame, _start, Events.Count));
        _start = Events.Count;
    }

    internal static void Finish(string path)
    {
        if (!Enabled) return;
        if (Sample) sample_end(path + ".native.csv");
        using (var mem = new StreamWriter(path + ".resources.csv"))
        {
            mem.WriteLine("frame,texture,buffer,pipelines");
            for (int i = 0; i < Memory.Count; i++)
                mem.WriteLine(FormattableString.Invariant($"{i},{Memory[i].Texture:F0},{Memory[i].Buffer:F0},{Memory[i].Pipelines:F0}"));
        }
        RenderingServer.FramePreDraw -= Pre;
        RenderingServer.FramePostDraw -= Post;
        using var file = new StreamWriter(path + ".stages.csv");
        file.WriteLine("stop,frame,stage,wall,cpu,runnable,read_bytes,write_bytes");
        foreach (var f in Frames)
        for (int i = f.Start; i < f.End; i++)
        {
            var e = Events[i];
            file.WriteLine(FormattableString.Invariant($"{f.Name},{f.Frame},{e.Name},{e.Wall:F4},{e.Cpu:F4},{e.Ready:F4},{e.Read},{e.Written}"));
        }
    }
}

using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace Hearth.People;

/// <summary>
/// The figure cut spreads over every core, and the picture's own thread must not queue behind it. The threads that work
/// on figures say so here once each, and from then on give way to the picture (on Linux by their niceness, which .NET's
/// thread priority leaves alone; elsewhere by that priority).
/// </summary>
public static class Quiet
{
    [ThreadStatic] static bool _done;

    [DllImport("libc", EntryPoint = "gettid")] static extern int ThreadId();
    [DllImport("libc", EntryPoint = "setpriority")] static extern int SetPriority(int which, uint who, int nice);

    public static void Here()
    {
        if (_done) return;
        _done = true;
        // (Never the picture's own thread, which cuts figures itself in a few tools.)
        if (Godot.OS.GetThreadCallerId() == Godot.OS.GetMainThreadId()) return;
        try
        {
            Thread.CurrentThread.Priority = ThreadPriority.BelowNormal;
            if (OperatingSystem.IsLinux()) SetPriority(0, (uint)ThreadId(), 10);
        }
        catch (Exception e) when (e is EntryPointNotFoundException or DllNotFoundException or ThreadStateException) { }
    }

    /// <summary>The pool's threads at hand too, before a cut takes them.</summary>
    public static void Pool()
    {
        int cores = System.Environment.ProcessorCount;
        for (int i = 0; i < cores * 2; i++) Task.Run(Here);
        Here();
    }
}

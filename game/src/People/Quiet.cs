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
    [ThreadStatic] static int _gentle;
    static volatile int _want;

    [DllImport("libc", EntryPoint = "gettid")] static extern int ThreadId();
    [DllImport("libc", EntryPoint = "setpriority")] static extern int SetPriority(int which, uint who, int nice);

    [DllImport("libSystem.dylib", EntryPoint = "pthread_set_qos_class_self_np")] static extern int SetQuality(uint kind, int offset);

    /// <summary>
    /// Nobody is waiting for what is being cut (a figure that takes the place of one already there): on a Mac its threads then keep to
    /// what the picture leaves over, which a thread's priority alone does not see to there. Said before <see cref="Pool"/>.
    /// </summary>
    public static bool Gentle { set => _want = value ? 1 : 0; }

    public static void Here()
    {
        if (_gentle != _want && OperatingSystem.IsMacOS())
        {
            _gentle = _want;
            // (Utility, or as any thread is born.)
            try { SetQuality(_gentle == 1 ? 0x11u : 0x15u, 0); }
            catch (Exception e) when (e is EntryPointNotFoundException or DllNotFoundException) { }
        }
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

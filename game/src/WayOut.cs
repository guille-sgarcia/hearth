using System;
using System.Diagnostics;
using System.Threading;
using Godot;

namespace Hearth;

/// <summary>
/// The game closing. Work on other threads (a figure being cut, one being read back) makes meshes and textures through the
/// renderer, which answers other threads only while the main one keeps it going: once the main loop is over such a thread
/// waits for ever, and the engine's own end waits for it. So the main thread keeps answering a moment while they finish; and
/// if the end still hangs, with every save written, the process is ended from outside.
/// </summary>
public static class WayOut
{
    static volatile bool _closing;
    /// <summary>The game is closing: work not begun yet is nobody's.</summary>
    public static bool Closing => _closing;

    /// <summary>From here on nothing new is begun, and a hung end is cut short.</summary>
    public static void Begin()
    {
        if (_closing) return;
        _closing = true;
        if (OS.IsStdOutVerbose()) GD.Print("Way out");
        People.Figure.Closing = true;
        EndIn(20);
    }
    /// <summary>The code the game was asked to end with.</summary>
    public static int Code;

    /// <summary>
    /// If the engine is still here after so many seconds, the process ends without it: with the code it was to end with, and with nothing run on the way.
    /// (Not by <c>OS.Kill</c>: that asks an engine that may be half gone, and crashed.)
    /// </summary>
    static void EndIn(int seconds) => new Thread(() =>
    {
        Thread.Sleep(seconds * 1000);
        End();
    }) { IsBackground = true, Name = "Hearth way out" }.Start();

    public static void End()
    {
        if (OperatingSystem.IsWindows()) TerminateProcess(-1, (uint)Code);
        else
        {
            // (What was printed last; but not for ever, if somebody holds it.)
            var write = new Thread(() => _ = fflush(0)) { IsBackground = true };
            write.Start();
            write.Join(500);
            _exit(Code);
        }
    }
    [System.Runtime.InteropServices.DllImport("kernel32")] static extern bool TerminateProcess(nint process, uint code);
    [System.Runtime.InteropServices.DllImport("libc")] static extern void _exit(int code);
    [System.Runtime.InteropServices.DllImport("libc")] static extern int fflush(nint file);

    /// <summary>Answer the other threads until this is done and all the work beside is, eight seconds at the most.</summary>
    public static void Settle(Func<bool> done)
    {
        var clock = Stopwatch.StartNew();
        while (!(done() && Beside.Resting) && clock.ElapsedMilliseconds < 8000)
        {
            RenderingServer.ForceSync();
            Thread.Sleep(2);
        }
        if (!(done() && Beside.Resting)) GD.Print("Way out: something was still being made");
    }

    /// <summary>The textures all surfaces share are kept by the code, not by the scene: hand them back before the renderer counts what is left.</summary>
    public static void HandBack()
    {
        View.Grain.Drop();
        People.Surfaces.SurfaceMaps.Drop();
        People.SkinRelief.Drop();
        // (What C# has let go of but not yet collected still holds its own textures.)
        GC.Collect();
        GC.WaitForPendingFinalizers();
    }

    /// <summary>
    /// The very last: the engine now closes the C# side by freeing every object still held, and the finalizer must not be freeing others beside it
    /// (the engine looks at an object once more after giving it up). So everything let go of goes now, and nothing is collected after.
    /// </summary>
    public static void Still()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        try { GC.TryStartNoGCRegion(64L << 20); } catch (Exception error) when (error is InvalidOperationException or ArgumentOutOfRangeException) { }
        GC.WaitForPendingFinalizers();
        // Everything of the player's is written. What the engine may still wait for is a shader the card's driver is making: on a first start, closed
        // soon, that was twenty seconds with a dead window, and a crash after it.
        EndIn(4);
    }
}

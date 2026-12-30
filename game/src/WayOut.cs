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
        var pid = OS.GetProcessId();
        new Thread(() => { Thread.Sleep(20000); OS.Kill(pid); }) { IsBackground = true, Name = "Hearth way out" }.Start();
    }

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

    /// <summary><c>--abrupt</c>: leave <see cref="Still"/> out, to see what it is worth.</summary>
    public static bool Abrupt;

    /// <summary>
    /// The very last: the engine now closes the C# side by freeing every object still held, and the finalizer must not be freeing others beside it
    /// (the engine looks at an object once more after giving it up). So everything let go of goes now, and nothing is collected after.
    /// </summary>
    public static void Still()
    {
        if (Abrupt) return;
        GC.Collect();
        GC.WaitForPendingFinalizers();
        try { GC.TryStartNoGCRegion(64L << 20); } catch (InvalidOperationException) { }
        GC.WaitForPendingFinalizers();
    }
}

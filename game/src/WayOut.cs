using System;
using System.Collections;
using System.Diagnostics;
using System.Reflection;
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

    static volatile bool _told;
    /// <summary>The system has told the game to end (log-out, restart, <c>kill</c>): it saves the day and goes, and asks nothing.</summary>
    public static bool Told => _told;
    /// <summary>The system's word, however it came.</summary>
    public static void Tell() => _told = true;
    static readonly System.Collections.Generic.List<IDisposable> _heeding = new();

    /// <summary>
    /// Hear the system's word to end. Unheard, .NET answers it with <c>exit()</c> on a thread of its own: that takes the engine down under the main thread,
    /// the two then wait for each other for ever, and the day is not saved. (Windows has no such word for a game with a window, and a Mac logs out another way: <see cref="LogOff"/>.)
    /// </summary>
    public static void Heed()
    {
        if (OperatingSystem.IsWindows() || _heeding.Count > 0) return;
        foreach (var signal in new[] { System.Runtime.InteropServices.PosixSignal.SIGTERM, System.Runtime.InteropServices.PosixSignal.SIGINT, System.Runtime.InteropServices.PosixSignal.SIGHUP })
            _heeding.Add(System.Runtime.InteropServices.PosixSignalRegistration.Create(signal, (word) => { word.Cancel = true; _told = true; }));
    }

    /// <summary>From here on nothing new is begun, and a hung end is cut short.</summary>
    public static void Begin()
    {
        if (_closing) return;
        _closing = true;
        if (OS.IsStdOutVerbose()) GD.Print("Way out");
        People.Figure.Closing = true;
        EndIn(20);
    }
    /// <summary>The code of a game whose end hung and was cut short. Nothing of the player's is lost by it, but it is no good end, and nobody who counts ends may take it for one.</summary>
    public const int CUT_SHORT = 86;
    /// <summary>A test's: the end hangs, as an engine that waits for ever (<c>--hang-at-end</c>).</summary>
    public static bool Hang;

    /// <summary>
    /// If the engine is still here after so many seconds, the process ends without it: with <see cref="CUT_SHORT"/>, a line that says so, and with nothing run on the way.
    /// (Not by <c>OS.Kill</c>: that asks an engine that may be half gone, and crashed.)
    /// </summary>
    public static void EndIn(int seconds)
    {
        var note = System.IO.Path.Combine(ProjectSettings.GlobalizePath("user://"), "way-out.txt");
        var game = AppVersion.Full;
        new Thread(() =>
        {
            Thread.Sleep(seconds * 1000);
            var line = $"Way out: cut short. The game had nothing left to do and was still there after {seconds} s; exit {CUT_SHORT}";
            // (Not by the engine's own printing, which may be what hangs; and not for ever.)
            var tell = new Thread(() =>
            {
                try { Console.Error.WriteLine(line); Console.Error.Flush(); } catch (Exception) { /* (Nobody listens.) */ }
                try { System.IO.File.AppendAllText(note, FormattableString.Invariant($"{DateTime.UtcNow:u} {game}: {line}\n")); } catch (Exception) { /* (Nor is there a place for it.) */ }
            }) { IsBackground = true };
            tell.Start();
            tell.Join(1000);
            End(CUT_SHORT);
        }) { IsBackground = true, Name = "Hearth way out" }.Start();
    }

    /// <summary>End the process now, with nothing run on the way.</summary>
    public static void End(int code)
    {
        if (OperatingSystem.IsWindows()) TerminateProcess(-1, (uint)code);
        else
        {
            // (What was printed last; but not for ever, if somebody holds it.)
            var write = new Thread(() => _ = fflush(0)) { IsBackground = true };
            write.Start();
            write.Join(500);
            _exit(code);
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
        View.TelevisionView.Drop();
        View.LampView.Drop();
        People.Surfaces.SurfaceMaps.Drop();
        People.SkinRelief.Drop();
        People.Parts.Drop();
        DropInterface();
        // (What C# has let go of but not yet collected still holds its own textures.)
        GC.Collect();
        GC.WaitForPendingFinalizers();
    }

    /// <summary>
    /// What the interface keeps for good: its styles, letters, pictures and shaders. They stand in some sixty fields beside the parts that use them, and
    /// one more is soon added; so they are looked for, not listed. (Only what is a resource; the nodes that show them have left the tree and hold their own.)
    /// </summary>
    static void DropInterface()
    {
        foreach (var type in typeof(WayOut).Assembly.GetTypes())
        {
            if (type.ContainsGenericParameters || type.Namespace is not { } space || !(space.StartsWith("Hearth.Hud") || space.StartsWith("Hearth.Menu") || space.StartsWith("Hearth.Build"))) continue;
            foreach (var field in type.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            {
                if (field.IsLiteral || !Holds(field.FieldType)) continue;
                try
                {
                    var kept = field.GetValue(null);
                    if (kept is Resource one) one.Dispose();
                    else if (kept is IDictionary many) { foreach (var value in many.Values) (value as Resource)?.Dispose(); if (!many.IsReadOnly) many.Clear(); }
                    else if (kept is IEnumerable all) foreach (var value in all) (value as Resource)?.Dispose();
                    if (!field.IsInitOnly && !field.FieldType.IsValueType) field.SetValue(null, null);
                }
                catch (Exception error) { GD.Print($"Way out: {type.Name}.{field.Name} was not handed back ({error.Message})"); }
            }
        }
    }

    /// <summary>A resource, or an array, list or table of them.</summary>
    static bool Holds(Type kind)
    {
        if (typeof(Resource).IsAssignableFrom(kind)) return true;
        if (kind.IsArray) return typeof(Resource).IsAssignableFrom(kind.GetElementType());
        return kind.IsGenericType && typeof(IEnumerable).IsAssignableFrom(kind) && Array.Exists(kind.GetGenericArguments(), typeof(Resource).IsAssignableFrom);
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
        if (Hang) Thread.Sleep(Timeout.Infinite);
    }
}

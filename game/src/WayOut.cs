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
/// waits for ever, and the engine's own end waits for it. So the main thread keeps answering a moment while they finish. Then,
/// with everything of the player's written, the game ends its own process and leaves the memory to the system: the engine would hand thousands of shaders back
/// to the driver one by one, which on Windows held the window for longer than four seconds. (<see cref="Full"/>: the engine's whole end, for a test.)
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
        EndIn(Math.Max(20, Full + 20));
    }
    /// <summary>The code of a game whose end hung and was cut short. Nothing of the player's is lost by it, but it is no good end, and nobody who counts ends may take it for one.</summary>
    public const int CUT_SHORT = 86;
    /// <summary>A test's: the end hangs, as an engine that waits for ever (<c>--hang-at-end</c>).</summary>
    public static bool Hang;

    /// <summary>A test's: the engine takes everything down itself, and may take so many seconds for it (<c>--full-end</c>, or <c>--full-end=60</c>). What it says of things left over, and how it falls, is only seen so.</summary>
    public static int Full;

    static int _code;
    /// <summary>
    /// End the game, and with this code. (Whoever ends it with another code than 0 does it here: the engine keeps the code to itself, and <see cref="Still"/> has to end with the same.)
    /// </summary>
    public static void Quit(SceneTree tree, int code)
    {
        _code = code;
        tree.Quit(code);
    }

    /// <summary>
    /// If the engine is still here after so many seconds, the process ends without it: with <see cref="CUT_SHORT"/>, a line that says so, and with nothing run on the way.
    /// (Not by <c>OS.Kill</c>: that asks an engine that may be half gone, and crashed.)
    /// </summary>
    public static void EndIn(int seconds)
    {
        var (note, game) = (Note, AppVersion.Full);
        new Thread(() =>
        {
            Thread.Sleep(seconds * 1000);
            CutShort($"The game had nothing left to do and was still there after {seconds} s", note, game);
        }) { IsBackground = true, Name = "Hearth way out" }.Start();
    }

    static string Note => System.IO.Path.Combine(ProjectSettings.GlobalizePath("user://"), "way-out.txt");

    /// <summary>End the process without the engine, with <see cref="CUT_SHORT"/> and a line of why.</summary>
    static void CutShort(string why, string note, string game)
    {
        var line = $"Way out: cut short. {why}; exit {CUT_SHORT}";
        // (Not by the engine's own printing, which may be what hangs; and not for ever.)
        var tell = new Thread(() =>
        {
            try { Console.Error.WriteLine(line); Console.Error.Flush(); } catch (Exception) { /* (Nobody listens.) */ }
            try { System.IO.File.AppendAllText(note, FormattableString.Invariant($"{DateTime.UtcNow:u} {game}: {line}\n")); } catch (Exception) { /* (Nor is there a place for it.) */ }
        }) { IsBackground = true };
        tell.Start();
        tell.Join(1000);
        End(CUT_SHORT);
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
        if (Full > 0) Drain();
    }

    /// <summary>
    /// The engine's workers must have an empty queue before the engine ends them. It asks each to say when there is nothing left to do; one that looks
    /// while something is still queued says nothing, goes to sleep, and is not woken when the queue has run empty, and the engine waits for its word for
    /// ever (Godot 4.7.2, <c>WorkerThreadPool::exit_languages_threads</c>). After a build's first start that was so every time: the finer forms of the shaders in the
    /// picture are still being made then, a few at once and the rest in the queue. They are let through here; the queue is first come, first served,
    /// so when one of ours has had its turn, nothing from before is left in it. Where the shaders did not come ready-made that can take a minute: nobody waits so long
    /// for a window to close, and the engine's own end would never come, so after four seconds (or as many as <see cref="Full"/> gives) the process is ended here and says why.
    /// </summary>
    static void Drain()
    {
        var clock = Stopwatch.StartNew();
        var turn = false;
        var ours = WorkerThreadPool.AddTask(Callable.From(() => Volatile.Write(ref turn, true)), false, "Hearth is the last in the queue");
        while (!Volatile.Read(ref turn) && clock.ElapsedMilliseconds < Full * 1000)
        {
            RenderingServer.ForceSync();
            Thread.Sleep(2);
        }
        if (!Volatile.Read(ref turn)) CutShort($"Shaders were still in the making after {Full} s, and the engine cannot end before they are done", Note, AppVersion.Full);
        WorkerThreadPool.WaitForTaskCompletion(ours);
        if (clock.ElapsedMilliseconds > 250) GD.Print($"Way out: waited {clock.ElapsedMilliseconds / 1000.0:0.0} s for shaders in the making");
    }

    /// <summary>The player has closed the game and everything is saved: the window goes now, whatever is still tidied up behind it.</summary>
    public static void Hide()
    {
        if (Full > 0 || DisplayServer.GetName() == "headless") return;
        if (OperatingSystem.IsWindows()) ShowWindow((nint)DisplayServer.WindowGetNativeHandle(DisplayServer.HandleType.WindowHandle), 0);
        // (No other system gives Godot's main window a way to vanish. On a Mac nothing is waited for after this but our own last figures.)
        else if (OperatingSystem.IsLinux()) DisplayServer.WindowSetMode(DisplayServer.WindowMode.Minimized);
    }
    [System.Runtime.InteropServices.DllImport("user32")] static extern bool ShowWindow(nint window, int how);

    /// <summary>How long the shaders still being made are waited for, in milliseconds. (What is not in the file is made again at the next start.)</summary>
    const int KEEP_FOR = 3000;

    /// <summary>
    /// What the driver made of the shaders is kept in a file for the next start (Vulkan only). The engine writes it whenever it has grown by three megabytes, and what came after
    /// that at its own end, which does not come here. So it is made to write now: it looks at every pipeline that is made, so one is, of a shader that does nothing, while the
    /// setting says that any growth is enough. Its worker writes over the old file: nobody ends the process in the middle of that, as half a file is no file to the next start.
    /// </summary>
    public static void KeepShaders()
    {
        if (Full > 0) return;
        if (RenderingServer.GetRenderingDevice() is not { } device || RenderingServer.GetCurrentRenderingDriverName() != "vulkan") return;
        const string GROWN = "rendering/rendering_device/pipeline_cache/save_chunk_size_mb";
        var folder = System.IO.Path.Combine(ProjectSettings.GlobalizePath("user://"), "vulkan");
        try
        {
            var clock = Stopwatch.StartNew();
            var before = Files(folder);
            var normal = ProjectSettings.GetSetting(GROWN);
            using var code = device.ShaderCompileSpirVFromSource(new RDShaderSource { SourceCompute = "#version 450\nlayout(local_size_x = 1) in;\nvoid main() {}\n" });
            var shader = device.ShaderCreateFromSpirV(code);
            ProjectSettings.SetSetting(GROWN, 0.000001);
            device.ComputePipelineCreate(shader);
            ProjectSettings.SetSetting(GROWN, normal);
            // The writing is a task of the engine's, and those are begun in turn: once ours has been, it is written, or is being written, or there was nothing new.
            var turn = false;
            WorkerThreadPool.AddTask(Callable.From(() => Volatile.Write(ref turn, true)), false, "Hearth is the last in the queue");
            long turned = -1;
            while (clock.ElapsedMilliseconds < KEEP_FOR)
            {
                RenderingServer.ForceSync();
                Thread.Sleep(2);
                if (turned < 0 && Volatile.Read(ref turn)) turned = clock.ElapsedMilliseconds;
                if (turned < 0) continue;
                var now = Files(folder);
                if (now != before ? Whole(folder) : clock.ElapsedMilliseconds - turned > 150) break;
            }
            // (Begun late, on a slow disk: seldom, and never for ever. One nobody is writing any more was cut another time: the engine throws it away.)
            var (last, still) = ("", Stopwatch.StartNew());
            while (!Whole(folder) && still.ElapsedMilliseconds < 1000 && clock.ElapsedMilliseconds < 8000)
            {
                Thread.Sleep(5);
                if (Files(folder) is var now && now != last) { last = now; still.Restart(); }
            }
            if (OS.IsStdOutVerbose() || clock.ElapsedMilliseconds > 500)
                GD.Print(FormattableString.Invariant($"Way out: the shaders' file {(Files(folder) == before ? "had nothing new" : "is written")}{(turned < 0 ? ", with more still in the making" : "")}, {clock.ElapsedMilliseconds / 1000.0:0.00} s"));
        }
        catch (Exception error) when (error is System.IO.IOException or UnauthorizedAccessException) { /* (Then the next start makes some shaders again.) */ }
    }

    static string Files(string folder)
    {
        if (!System.IO.Directory.Exists(folder)) return "";
        var text = new System.Text.StringBuilder();
        foreach (var file in new System.IO.DirectoryInfo(folder).GetFiles("*.cache")) text.Append(file.Name).Append(' ').Append(file.Length).Append(' ').Append(file.LastWriteTimeUtc.Ticks).Append(';');
        return text.ToString();
    }

    /// <summary>Whether each of the files is as long as it says it is.</summary>
    static bool Whole(string folder)
    {
        if (!System.IO.Directory.Exists(folder)) return true;
        foreach (var path in System.IO.Directory.GetFiles(folder, "*.cache"))
        {
            try
            {
                // (The engine may have it open for writing.)
                using var file = new System.IO.FileStream(path, System.IO.FileMode.Open, System.IO.FileAccess.Read, System.IO.FileShare.ReadWrite | System.IO.FileShare.Delete);
                if (!Core.View.ShaderFile.Whole(file)) return false;
            }
            catch (System.IO.IOException) { return false; }
        }
        return true;
    }

    /// <summary>The textures all surfaces share are kept by the code, not by the scene: hand them back before the renderer counts what is left.</summary>
    public static void HandBack()
    {
        if (Full <= 0) return;
        Play.DrawnHouse.Drop();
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
    /// The very last. Everything of the player's is written, and nothing of ours runs any more: the process ends here, with the code it was to end with.
    /// For the engine's own end: it now closes the C# side by freeing every object still held, and the finalizer must not be freeing others beside it
    /// (the engine looks at an object once more after giving it up). So everything let go of goes now, and nothing is collected after.
    /// </summary>
    public static void Still()
    {
        if (Full <= 0)
        {
            EndIn(4);
            if (Hang) Thread.Sleep(Timeout.Infinite);
            End(_code);
        }
        GC.Collect();
        GC.WaitForPendingFinalizers();
        try { GC.TryStartNoGCRegion(64L << 20); } catch (Exception error) when (error is InvalidOperationException or ArgumentOutOfRangeException) { }
        GC.WaitForPendingFinalizers();
        // Everything of the player's is written, and the engine's workers have nothing left to do (Drain). Should it wait for something all the same, not for ever.
        EndIn(Full);
        if (Hang) Thread.Sleep(Timeout.Infinite);
    }
}

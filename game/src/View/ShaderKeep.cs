using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using Godot;
using Hearth.Core.View;

namespace Hearth.View;

/// <summary>
/// What the driver made of the shaders is kept in a file for the next start (Vulkan only: <c>user://vulkan</c>). The engine writes it when it has grown by three megabytes, and what came after
/// that at its own end, which the game does not wait for (<see cref="WayOut"/>). Writing costs one long picture, 40 to 70 ms on a laptop, wherever it is done from. So it is written when nobody can see
/// that: in a pause, when the building tools, the creator or another day are opened, while the window is not the one in front; and, if none of these came, when the game is closed and out of sight.
/// The engine cannot be asked to write, but it looks at every pipeline that is made whether the file has grown enough: so one is made, of a shader that does nothing, while the setting says
/// that any growth is enough. The writing is then a task of the engine's workers.
/// </summary>
public static class ShaderKeep
{
    const string GROWN = "rendering/rendering_device/pipeline_cache/save_chunk_size_mb";
    /// <summary>Seconds without a new shader until they count as made, and after a moment nobody sees in which it may still be written.</summary>
    const double CALM = 3, MOMENT = 0.3;
    /// <summary>How long a closed game waits for the shaders still being made, in milliseconds. (Those that are not done are made at the next start.)</summary>
    const int WAIT = 5000;

    static bool? _able;
    static bool Able => _able ??= RenderingServer.GetCurrentRenderingDriverName() == "vulkan" && RenderingServer.GetRenderingDevice() is not null;
    static string Folder => Path.Combine(ProjectSettings.GlobalizePath("user://"), "vulkan");

    static double _look, _calm, _moment, _made = -1, _kept = -1;
    static Turn? _turn;
    static Rid _shader;

    static double Made()
    {
        double all = 0;
        for (var one = Performance.Monitor.PipelineCompilationsCanvas; one <= Performance.Monitor.PipelineCompilationsSpecialization; one++) all += Performance.GetMonitor(one);
        return all;
    }

    /// <summary>A task of ours in the engine's queue. It is first come, first served: when ours has had its turn, all from before is done or being done.</summary>
    sealed class Turn
    {
        public readonly long Number;
        volatile bool _come;
        public bool Come => _come;
        public Turn() => Number = WorkerThreadPool.AddTask(Callable.From(() => _come = true), false, "Hearth is the last in the queue");
    }

    /// <summary>Something opens that takes a long picture of its own: one more is not seen.</summary>
    public static void Moment() => _moment = MOMENT;

    /// <summary>Every frame.</summary>
    /// <param name="unseen">Play stands still, or nobody is looking.</param>
    public static void Play(double delta, bool unseen)
    {
        unseen |= _moment > 0;
        _moment -= delta;
        // (Looked at each second, and at once when it may be written.)
        if ((_look += delta) < 1 && !(unseen && _turn is { Come: true }) || !Able) return;
        (var passed, _look) = (_look, 0);
        var made = Made();
        if (made != _made) { (_made, _calm, _turn) = (made, 0, null); return; }
        _calm += passed;
        // (Nothing new since the last writing: nothing to do.)
        if (_calm < CALM || made == _kept) return;
        _turn ??= new Turn();
        if (!unseen || !_turn.Come) return;
        Write();
        (_kept, _turn) = (made, null);
        if (OS.IsStdOutVerbose()) GD.Print($"Shaders kept: {made:0} made so far");
    }

    static void Write()
    {
        var device = RenderingServer.GetRenderingDevice();
        if (!_shader.IsValid)
        {
            using var source = new RDShaderSource { SourceCompute = "#version 450\nlayout(local_size_x = 1) in;\nvoid main() {}\n" };
            using var code = device.ShaderCompileSpirVFromSource(source);
            _shader = device.ShaderCreateFromSpirV(code);
        }
        var normal = ProjectSettings.GetSetting(GROWN);
        ProjectSettings.SetSetting(GROWN, 0.000001);
        var pipeline = device.ComputePipelineCreate(_shader);
        ProjectSettings.SetSetting(GROWN, normal);
        if (pipeline.IsValid) device.FreeRid(pipeline);
    }

    /// <summary>
    /// The game is closed, saved and out of sight. What was made since the last writing is written, and what is still being made is waited for a few seconds. Not when the system waits for
    /// us, nor when the player has started the game again: but nobody ends the process in the middle of the file.
    /// </summary>
    public static void Close()
    {
        if (!Able) return;
        try
        {
            var clock = Stopwatch.StartNew();
            var before = Files();
            var more = Made() != _kept;
            if (more && !WayOut.Told && !Faults.AnotherOpen)
            {
                using (var own = Process.GetCurrentProcess())
                    try { own.PriorityClass = ProcessPriorityClass.BelowNormal; } catch (Exception) { /* (Then it is as quick as before.) */ }
                // (The engine numbers its tasks one after another: the one between these two of ours is its writing. None: nothing was new, or it was still writing what was new before; then it
                // is asked again a moment later. More than one: another thread asked for something too, and which is ours cannot be told.)
                Turn turn;
                long Ask() { var one = new Turn(); Write(); turn = new Turn(); return turn.Number - one.Number == 2 ? one.Number + 1 : -1; }
                var writing = Ask();
                long looked = 0;
                var again = 3;
                // (Out of time it goes, but not once the writing has begun.)
                while (clock.ElapsedMilliseconds < (turn.Come && writing >= 0 ? WAIT + 3000 : WAIT))
                {
                    RenderingServer.ForceSync();
                    Thread.Sleep(2);
                    if (clock.ElapsedMilliseconds - looked > 250)
                    {
                        looked = clock.ElapsedMilliseconds;
                        if (!turn.Come && (WayOut.Told || Faults.AnotherOpen)) break;
                    }
                    if (!turn.Come) continue;
                    if (writing >= 0)
                    {
                        if (WorkerThreadPool.IsTaskCompleted(writing)) break;
                        continue;
                    }
                    if (again-- == 0) break;
                    Thread.Sleep(40);
                    writing = Ask();
                }
                more = !turn.Come;
            }
            else more = false;
            // (One nobody is writing any more was cut another time: the engine throws it away.)
            var (last, still) = ("", Stopwatch.StartNew());
            while (!Whole() && still.ElapsedMilliseconds < 1000 && clock.ElapsedMilliseconds < WAIT + 3000)
            {
                Thread.Sleep(5);
                if (Files() is var now && now != last) { last = now; still.Restart(); }
            }
            if (OS.IsStdOutVerbose() || clock.ElapsedMilliseconds > 500)
                GD.Print(FormattableString.Invariant($"Way out: {clock.ElapsedMilliseconds / 1000.0:0.00} s for the shaders' file, {(Files() == before ? "which had nothing new" : "written")}{(more ? "; some were still in the making" : "")}"));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { /* (Then the next start makes some shaders again.) */ }
    }

    public static void Drop()
    {
        if (_shader.IsValid) RenderingServer.GetRenderingDevice()?.FreeRid(_shader);
        _shader = default;
    }

    static string Files()
    {
        if (!Directory.Exists(Folder)) return "";
        var text = new StringBuilder();
        foreach (var file in new DirectoryInfo(Folder).GetFiles("*.cache")) text.Append(file.Name).Append(' ').Append(file.Length).Append(' ').Append(file.LastWriteTimeUtc.Ticks).Append(';');
        return text.ToString();
    }

    /// <summary>Whether each of the files is as long as it says it is.</summary>
    static bool Whole()
    {
        if (!Directory.Exists(Folder)) return true;
        foreach (var path in Directory.GetFiles(Folder, "*.cache"))
        {
            try
            {
                // (The engine may have it open for writing.)
                using var file = new FileStream(path, FileMode.Open, System.IO.FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                if (!ShaderFile.Whole(file)) return false;
            }
            catch (IOException) { return false; }
        }
        return true;
    }
}

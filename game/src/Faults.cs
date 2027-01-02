using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Godot;
using Hearth.Core.Menu;

namespace Hearth;

/// <summary>
/// Hears what breaks and writes it down (<see cref="ProblemReports"/>, <c>user://problems</c>): an exception nobody caught, in a
/// frame, on a thread or in a task left alone; an error the game itself reports; and, on the next start, that the last run
/// ended without closing. The game goes on where it can.
/// </summary>
public static partial class Faults
{
    static ProblemReports? _reports;
    static string _machine = "";
    static volatile bool _over;

    static readonly object _telling = new();
    static Action<string, bool>? _listener;
    static readonly System.Collections.Generic.List<(string File, bool LastRun)> _untold = new();

    /// <summary>Hear of each report: its file, and whether it is about the run before this one. What was written before anybody listened is told at once. From any thread; null: nobody listens any more.</summary>
    public static void Listen(Action<string, bool>? listener)
    {
        (string File, bool LastRun)[] waiting;
        lock (_telling)
        {
            _listener = listener;
            if (listener == null) return;
            waiting = _untold.ToArray();
            _untold.Clear();
        }
        foreach (var (file, lastRun) in waiting) listener(file, lastRun);
    }

    /// <param name="watchTheEnd">Notice on the next start if this run never closed (not for stills and scripts, which are often ended from outside).</param>
    public static void Begin(bool watchTheEnd)
    {
        if (_reports != null) return;
        var folder = ProjectSettings.GlobalizePath("user://");
        // (Asked now: a report may be written from a thread that must not ask the renderer.)
        _machine = $"Hearth {AppVersion.Full}, Godot {Engine.GetVersionInfo()["string"]}\n{OS.GetDistributionName()} {OS.GetVersion()}, {OS.GetProcessorName()}, {OS.GetProcessorCount()} threads\n"
            + $"{RenderingServer.GetVideoAdapterName()}, {RenderingServer.GetVideoAdapterApiVersion()}";
        _reports = new ProblemReports(folder, () => $"{_machine}\nPicture: {View.PictureSettings.Applied}\nMemory: {System.Environment.WorkingSet >> 20} MB");
        OS.AddLogger(new Ear());
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Tell("The game stopped", e.ExceptionObject.ToString() ?? "");
        TaskScheduler.UnobservedTaskException += (_, e) => Tell("A task failed", e.Exception.ToString());
        if (watchTheEnd && _reports.Began()) Tell("The last run ended without closing", LastLog(), lastRun: true);
    }

    /// <summary>The player has the game open a second time.</summary>
    public static bool AnotherOpen => _reports?.AnotherOpen() == true;

    /// <summary>The day is saved and the window goes: from here on the next start has nothing to say of this one, even if the system does not wait for the rest. What breaks is still written down.</summary>
    public static void Closed() => _reports?.Ended();

    /// <summary>The game closes as it should.</summary>
    public static void End()
    {
        _over = true;
        _reports?.Ended();
    }

    static void Tell(string what, string details, bool lastRun = false)
    {
        if (_over || _reports?.Write(what, details) is not { } file) return;
        Action<string, bool>? listener;
        lock (_telling)
        {
            listener = _listener;
            if (listener == null) _untold.Add((file, lastRun));
        }
        try { listener?.Invoke(file, lastRun); }
        catch (Exception) { /* (Nobody to tell.) */ }
    }

    /// <summary>The end of what the last run wrote to its log. (Godot keeps the log of each of the last few runs.)</summary>
    static string LastLog()
    {
        try
        {
            var folder = new DirectoryInfo(ProjectSettings.GlobalizePath("user://logs"));
            // (The newest is this run's.)
            if (!folder.Exists || folder.GetFiles("*.log").OrderByDescending((file) => file.LastWriteTimeUtc).Skip(1).FirstOrDefault() is not { } log) return "(It left no log.)";
            return $"{log.Name}, its end:\n{string.Join('\n', File.ReadLines(log.FullName).TakeLast(ProblemReports.LINES))}";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return $"(Its log could not be read: {error.Message})"; }
    }

    /// <summary>Godot's own messages and errors, C#'s exceptions among them. Called from any thread; it must not print.</summary>
    sealed partial class Ear : Logger
    {
        public override void _LogMessage(string message, bool error) => _reports?.Heard(message.TrimEnd());

        public override void _LogError(string function, string file, int line, string code, string rationale, bool editorNotify, int errorType, Godot.Collections.Array<ScriptBacktrace> scriptBacktraces)
        {
            var text = string.IsNullOrEmpty(rationale) ? code : rationale;
            var warning = errorType == (int)ErrorType.Warning;
            _reports?.Heard($"{(warning ? "WARNING" : "ERROR")}: {text}  ({function}, {file}:{line})");
            // (The engine grumbles about many things that hurt nobody: only what comes from the game's own code is a fault.)
            if (warning || !(text.Contains("Exception") || file.EndsWith(".cs", StringComparison.Ordinal))) return;
            var trace = new StringBuilder(text).Append($"\n{function}, {file}:{line}");
            foreach (var one in scriptBacktraces ?? new()) if (one != null && !one.IsEmpty()) trace.Append('\n').Append(one.Format());
            Tell("Something in the game failed", trace.ToString());
        }
    }
}

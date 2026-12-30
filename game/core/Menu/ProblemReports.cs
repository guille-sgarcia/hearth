using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace Hearth.Core.Menu;

/// <summary>
/// When something in the game breaks, a text file about it in <c>problems/</c> beside the saves, for the player to send to
/// whoever can mend it. Nothing is sent anywhere. It holds the game's version, the machine, what broke and the last lines the
/// game said; the player's home folder is written as "~". The same fault is written once a run, and only the newest
/// <see cref="KEPT"/> files stay. Any thread may call it.
/// </summary>
public sealed class ProblemReports
{
    public const string FOLDER = "problems";
    public const int KEPT = 10, A_RUN = 5, LINES = 120;
    const string RUNNING = "running.txt";

    readonly string root, home;
    readonly Func<string> about;
    readonly object gate = new();
    readonly Queue<string> said = new();
    readonly HashSet<string> seen = new(StringComparer.Ordinal);
    int written;

    /// <param name="directory">The game's data directory.</param>
    /// <param name="about">The version and the machine, some lines; asked once a report is written.</param>
    public ProblemReports(string directory, Func<string> about, string? home = null)
    {
        (root, this.about) = (directory, about);
        this.home = home ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    }

    public string Folder => Path.Combine(root, FOLDER);

    /// <summary>A line the game said: the last of them go into a report.</summary>
    public void Heard(string line)
    {
        lock (gate)
        {
            said.Enqueue(line.Length > 600 ? line[..600] + "…" : line);
            while (said.Count > LINES) said.Dequeue();
        }
    }

    /// <summary>Write down that this broke. The file, or null when it was written already, there were enough this run, or the disk would not have it.</summary>
    public string? Write(string what, string details, DateTime? now = null)
    {
        lock (gate)
        {
            // (Its first two lines tell one fault from another; what follows may name a different person or place each time.)
            var kind = what + "\n" + string.Join('\n', details.Split('\n').Take(2));
            if (written >= A_RUN || !seen.Add(kind)) return null;
            try
            {
                var at = now ?? DateTime.UtcNow;
                Directory.CreateDirectory(Folder);
                var name = $"problem-{at.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)}";
                var path = Path.Combine(Folder, name + ".txt");
                for (var n = 2; File.Exists(path); n++) path = Path.Combine(Folder, $"{name}-{n}.txt");
                string machine;
                try { machine = about(); }
                catch (Exception error) { machine = $"(The machine could not be described: {error.Message})"; }
                var text = $"{what}\n{at.ToString("u", CultureInfo.InvariantCulture)}\n{machine.TrimEnd()}\n\n{details.TrimEnd()}\n\nBefore it:\n{string.Join('\n', said)}\n";
                File.WriteAllText(path, Scrub(text), new UTF8Encoding(false));
                written++;
                foreach (var old in new DirectoryInfo(Folder).GetFiles("problem-*.txt").OrderByDescending((file) => file.Name, StringComparer.Ordinal).Skip(KEPT)) old.Delete();
                return path;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return null; }
        }
    }

    string Scrub(string text) => home.Length < 4 ? text : text.Replace(home, "~").Replace(home.Replace('\\', '/'), "~");

    // ---- A run that never ended

    /// <summary>
    /// The game begins: a mark is left that <see cref="Ended"/> takes away. True when the last run's mark is still there: it
    /// stopped without closing (a crash, a power cut, or it was ended from outside).
    /// </summary>
    public bool Began()
    {
        try
        {
            var path = Path.Combine(root, RUNNING);
            var left = File.Exists(path) && !StillRunning(File.ReadAllText(path));
            Directory.CreateDirectory(root);
            File.WriteAllText(path, Environment.ProcessId.ToString(CultureInfo.InvariantCulture));
            return left;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>(Two at once: the other one has not crashed.) A number used again by another program counts as crashed all the same.</summary>
    static bool StillRunning(string mark)
    {
        if (!int.TryParse(mark, NumberStyles.None, CultureInfo.InvariantCulture, out var id) || id == Environment.ProcessId) return false;
        try
        {
            using var other = System.Diagnostics.Process.GetProcessById(id);
            using var own = System.Diagnostics.Process.GetCurrentProcess();
            return other.ProcessName == own.ProcessName;
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { return false; }
    }

    public void Ended()
    {
        try { File.Delete(Path.Combine(root, RUNNING)); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }
}

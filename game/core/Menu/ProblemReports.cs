using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Hearth.Core.Menu;

/// <summary>
/// When something in the game breaks, a text file about it in <c>problems/</c> beside the saves, for the player to send to
/// whoever can mend it. Nothing is sent anywhere. It holds the game's version, the machine, what broke and the last lines the
/// game said; the player's home folder is written as "~", however it is spelt. The same fault is written once a run, and only the newest
/// <see cref="KEPT"/> files stay. Any thread may call it.
/// </summary>
public sealed class ProblemReports
{
    public const string FOLDER = "problems";
    public const int KEPT = 10, A_RUN = 5, LINES = 120;
    /// <summary>A copy of the game that is open: <c>running-NUMBER.txt</c>. (Versions before had one <c>running.txt</c> for all.)</summary>
    const string RUNNING = "running";

    readonly string root;
    readonly Regex[] homes;
    bool marked;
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
        homes = Homes(home ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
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

    string Scrub(string text)
    {
        foreach (var one in homes) text = one.Replace(text, "$1~");
        return text;
    }

    /// <summary>
    /// The ways the home folder and its owner's name get into a path: in any capitals, with strokes of either kind, doubled as
    /// JSON has them, with %20 for a space; the name as a folder somewhere else; and any owner's folder at all, which takes in
    /// Windows' short names (ADALOV~1). The name by itself is let be: somebody on the lane may have it.
    /// </summary>
    static Regex[] Homes(string home)
    {
        const RegexOptions how = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
        const string stroke = @"[\\/]+";
        static string Spelt(string part) => Regex.Escape(part).Replace("\\ ", "(?:\\ |%20)");
        var parts = home.Split(new[] { '\\', '/' }, StringSplitOptions.RemoveEmptyEntries);
        var found = new List<Regex>();
        if (parts.Length >= 2)
        {
            found.Add(new Regex($"()(?:{stroke})?{string.Join(stroke, parts.Select(Spelt))}(?![\\w-])", how));
            found.Add(new Regex($"({stroke}){Spelt(parts[^1])}(?![\\w-])", how));
        }
        found.Add(new Regex($@"({stroke}(?:users|home){stroke})(?!~|shared\b|public\b)[^\\/\s""':<>|]+", how));
        return found.ToArray();
    }

    // ---- A run that never ended

    /// <summary>A copy's mark: its number, and when it began (numbers are used again).</summary>
    public static string Mark(Process one) => $"{one.Id.ToString(CultureInfo.InvariantCulture)}\n{one.StartTime.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture)}";

    string Own => Path.Combine(root, $"{RUNNING}-{Environment.ProcessId.ToString(CultureInfo.InvariantCulture)}.txt");

    /// <summary>
    /// The game begins: a mark of this copy is left that <see cref="Ended"/> takes away. True when there is one of a copy that
    /// is not open any more: it stopped without closing (a crash, a power cut, or it was ended from outside).
    /// </summary>
    public bool Began()
    {
        var left = false;
        try
        {
            Directory.CreateDirectory(root);
            foreach (var path in Directory.GetFiles(root, $"{RUNNING}*.txt"))
            {
                if (path != Own && StillRunning(File.ReadAllText(path))) continue;
                left = true;
                File.Delete(path);
            }
            using var own = Process.GetCurrentProcess();
            File.WriteAllText(Own, Mark(own));
            marked = true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        return left;
    }

    static bool StillRunning(string mark)
    {
        var lines = mark.Split('\n');
        if (lines.Length < 2 || !int.TryParse(lines[0], NumberStyles.None, CultureInfo.InvariantCulture, out var id) || !DateTime.TryParse(lines[1], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var began)) return false;
        try
        {
            using var other = Process.GetProcessById(id);
            // (Linux works a start out from the clock, and not to the same moment each time.)
            return Math.Abs((other.StartTime.ToUniversalTime() - began).TotalSeconds) < 5;
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException) { return false; }
    }

    /// <summary>Whether another copy that left its mark is open now.</summary>
    public bool AnotherOpen()
    {
        try { return Directory.Exists(root) && Directory.GetFiles(root, $"{RUNNING}-*.txt").Any((path) => path != Own && StillRunning(File.ReadAllText(path))); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>The game closes as it should: this copy's own mark goes. One that left none takes nobody else's away.</summary>
    public void Ended()
    {
        if (!marked) return;
        try { File.Delete(Own); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using Hearth.Core.Sim;

namespace Hearth.Core.Menu;

/// <summary>What a slot shows without opening the whole save. Kept beside it as <c>ID.card.json</c>, and read out of the save when that is missing or stale.</summary>
public sealed record SaveCard
{
    /// <summary>The name the player gave it; empty for the quick save and the autosaves.</summary>
    public string Title { get; init; } = "";
    public string Household { get; init; } = "";
    public string Person { get; init; } = "";
    public double Day { get; init; } = 1;
    public double Minute { get; init; }
    /// <summary>"Spring 3, Wednesday".</summary>
    public string Date { get; init; } = "";
    /// <summary>When it was written, ISO 8601, UTC.</summary>
    public string SavedAt { get; init; } = "";
    /// <summary>How long the save is: a card whose save has another length is not believed.</summary>
    public long Bytes { get; init; }
}

public enum SaveKind { Quick, Auto, Named }

/// <summary>One saved game in the list.</summary>
/// <param name="Damaged">Neither the save nor the one before it reads.</param>
/// <param name="Earlier">The save itself does not read; this is the one before it.</param>
public sealed record SaveSlot(string Id, SaveKind Kind, SaveCard Card, bool Damaged, bool Earlier, string? Thumb, DateTime SavedAt)
{
    /// <summary>What to call it: the player's name for it, else what it is.</summary>
    public string Label => Card.Title.Length > 0 ? Card.Title : Kind switch
    {
        SaveKind.Quick => "Quick save",
        SaveKind.Auto => "Autosave",
        _ => Card.Household.Length > 0 ? Card.Household : "Saved game",
    };
}

/// <summary>
/// The saved games. Named ones and the autosaves are files in <c>saves/</c>; the quick save is the one
/// <c>save.json</c> the game has always kept (<see cref="AppSave"/>), so a save from before there were slots
/// is simply there. Each write goes to a temporary file first and keeps the save it replaces, so a damaged
/// or half-written file falls back to the one before.
/// </summary>
public sealed class SaveSlots
{
    public const string FOLDER = "saves";
    public const string QUICK = "quick";
    public const string AUTO = "auto-";
    public const int AUTOSAVES = 3;
    const string CARD = ".card.json";

    readonly string root;
    readonly object gate = new();

    /// <param name="directory">The game's data directory (where <c>save.json</c> is).</param>
    public SaveSlots(string directory) => root = directory;

    string Folder => Path.Combine(root, FOLDER);
    string FileOf(string id) => id == QUICK ? Path.Combine(root, AppSave.FILE_NAME) : Path.Combine(Folder, Checked(id) + ".json");
    string CardOf(string id) => Path.Combine(Folder, Checked(id) + CARD);
    string ThumbOf(string id) => Path.Combine(Folder, Checked(id) + ".png");

    static string Checked(string id) =>
        id.Length is > 0 and <= 64 && id.All((c) => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '-') ? id : throw new ArgumentException($"Not a save slot: {id}");

    public static SaveKind KindOf(string id) => id == QUICK ? SaveKind.Quick : id.StartsWith(AUTO, StringComparison.Ordinal) ? SaveKind.Auto : SaveKind.Named;

    // ---- Reading

    /// <summary>Every saved game, the newest first. A file that is none of ours, or a temporary one, is passed over.</summary>
    public List<SaveSlot> List()
    {
        lock (gate)
        {
            var ids = new HashSet<string>(StringComparer.Ordinal);
            var quick = FileOf(QUICK);
            if (File.Exists(quick) || File.Exists(quick + SafeFile.BACKUP)) ids.Add(QUICK);
            if (Directory.Exists(Folder))
            {
                foreach (var path in Directory.EnumerateFiles(Folder))
                {
                    var name = Path.GetFileName(path);
                    if (name.EndsWith(SafeFile.BACKUP, StringComparison.Ordinal)) name = name[..^SafeFile.BACKUP.Length];
                    if (!name.EndsWith(".json", StringComparison.Ordinal) || name.EndsWith(CARD, StringComparison.Ordinal)) continue;
                    var id = name[..^".json".Length];
                    if (id.Length is > 0 and <= 64 && id != QUICK && id.All((c) => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '-')) ids.Add(id);
                }
            }
            return ids.Select(Look).OrderByDescending((slot) => slot.SavedAt).ThenBy((slot) => slot.Id, StringComparer.Ordinal).ToList();
        }
    }

    /// <summary>The newest one that reads, for Continue; null when there is none.</summary>
    public SaveSlot? Newest() => List().FirstOrDefault((slot) => !slot.Damaged);

    public SaveSlot? Find(string id) => List().FirstOrDefault((slot) => slot.Id == id);

    SaveSlot Look(string id)
    {
        var path = FileOf(id);
        var thumb = File.Exists(ThumbOf(id)) ? ThumbOf(id) : null;
        var kept = KeptCard(id);
        if (kept != null && File.Exists(path) && Ends(path, kept.Bytes)) return new SaveSlot(id, KindOf(id), kept, false, false, thumb, When(kept, path));
        foreach (var (file, earlier) in new[] { (path, false), (path + SafeFile.BACKUP, true) })
        {
            if (!File.Exists(file) || Describe(TextOf(file)) is not { } card) continue;
            // (The player's name for it outlives the card's other facts.)
            return new SaveSlot(id, KindOf(id), card with { Title = kept?.Title ?? "" }, false, earlier, earlier ? null : thumb, When(card, file));
        }
        return new SaveSlot(id, KindOf(id), kept ?? new SaveCard(), true, false, thumb, File.Exists(path) ? File.GetLastWriteTimeUtc(path) : DateTime.MinValue);
    }

    static DateTime When(SaveCard card, string file) =>
        DateTime.TryParse(card.SavedAt, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var at) ? at : File.GetLastWriteTimeUtc(file);

    /// <summary>A file of the length its card says, that opens and closes like a save: a cut or blanked one does not.</summary>
    static bool Ends(string path, long bytes)
    {
        try
        {
            using var file = File.OpenRead(path);
            if (file.Length != bytes || bytes < 2) return false;
            if (file.ReadByte() != '{') return false;
            file.Seek(-1, SeekOrigin.End);
            return file.ReadByte() == '}';
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    static string TextOf(string path)
    {
        try { return File.ReadAllText(path, Encoding.UTF8); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return ""; }
    }

    SaveCard? KeptCard(string id)
    {
        try
        {
            var path = CardOf(id);
            return File.Exists(path) ? Clean(JsonSerializer.Deserialize<SaveCard>(File.ReadAllText(path, Encoding.UTF8), Json)) : null;
        }
        catch (Exception error) when (error is JsonException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    // (A card written by hand may hold nulls where the type says none.)
    static SaveCard? Clean(SaveCard? card) => card == null ? null : card with
    {
        Title = card.Title ?? "", Household = card.Household ?? "", Person = card.Person ?? "", Date = card.Date ?? "", SavedAt = card.SavedAt ?? "",
        Day = double.IsFinite(card.Day) ? card.Day : 1, Minute = double.IsFinite(card.Minute) ? card.Minute : 0,
    };

    /// <summary>
    /// Open a saved game with <paramref name="open"/> (<see cref="SaveFormat.LoadWorld"/>), which throws on one it cannot
    /// read: then the save before it is tried. Null when there is no such slot; throws when neither reads.
    /// </summary>
    public (T World, bool Earlier)? Open<T>(string id, Func<string, T> open)
    {
        string? now, before;
        lock (gate)
        {
            var path = FileOf(id);
            now = File.Exists(path) ? TextOf(path) : null;
            before = File.Exists(path + SafeFile.BACKUP) ? TextOf(path + SafeFile.BACKUP) : null;
        }
        if (now == null && before == null) return null;
        if (now != null)
        {
            try { return (open(now), false); }
            catch (Exception) when (before != null) { }
            catch (Exception error) { throw new InvalidDataException("This save is damaged and cannot be opened", error); }
        }
        try { return (open(before!), true); }
        catch (Exception error) { throw new InvalidDataException("This save is damaged, and so is the one before it", error); }
    }

    // ---- Writing

    /// <summary>A free id for a new named save.</summary>
    public string NewId()
    {
        lock (gate)
        {
            for (var n = 1; ; n++)
            {
                var id = $"save-{n}";
                if (!File.Exists(FileOf(id)) && !File.Exists(FileOf(id) + SafeFile.BACKUP)) return id;
            }
        }
    }

    /// <summary>The autosave to write next: an unused one, else a damaged one, else the oldest.</summary>
    public string NextAuto()
    {
        var used = List().Where((slot) => slot.Kind == SaveKind.Auto).ToDictionary((slot) => slot.Id);
        var ids = Enumerable.Range(1, AUTOSAVES).Select((n) => $"{AUTO}{n}").ToList();
        return ids.FirstOrDefault((id) => !used.ContainsKey(id)) ?? ids.OrderBy((id) => used[id].Damaged ? 0 : 1).ThenBy((id) => used[id].SavedAt).First();
    }

    /// <summary>Write a save into a slot, with its card and (when there is one) its picture, a PNG.</summary>
    public void Write(string id, string text, SaveCard card, byte[]? thumb = null)
    {
        var data = new UTF8Encoding(false).GetBytes(text);
        lock (gate)
        {
            var path = FileOf(id);
            // Only a save that reads is worth keeping as the one before: a damaged one must not push a good one out.
            var sound = File.Exists(path) && (KeptCard(id) is { } kept && Ends(path, kept.Bytes) || Describe(TextOf(path)) != null);
            SafeFile.Write(path, data, backup: sound);
            // (The save is safe by now; the rest only dresses the list.)
            WriteCard(id, card with { Bytes = data.Length });
            if (thumb != null) SafeFile.Write(ThumbOf(id), thumb);
            else File.Delete(ThumbOf(id));
        }
    }

    void WriteCard(string id, SaveCard card) => SafeFile.Write(CardOf(id), JsonSerializer.SerializeToUtf8Bytes(card, Json));

    public void Rename(string id, string title)
    {
        lock (gate) WriteCard(id, Look(id).Card with { Title = Title(title) });
    }

    /// <summary>Remove a saved game and all that goes with it.</summary>
    public void Delete(string id)
    {
        lock (gate)
        {
            foreach (var path in new[] { FileOf(id), FileOf(id) + SafeFile.BACKUP, CardOf(id), ThumbOf(id) })
                if (File.Exists(path)) File.Delete(path);
        }
    }

    /// <summary>A name as it is kept: one line, no odd characters, not endless.</summary>
    public static string Title(string text)
    {
        var line = string.Join(' ', new string((text ?? "").Select((c) => char.IsControl(c) ? ' ' : c).ToArray()).Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return line.Length > 40 ? line[..40].TrimEnd() : line;
    }

    // ---- What is in a save

    public static SaveCard Describe(World world, DateTime? now = null)
    {
        var player = world.Agents.FirstOrDefault((agent) => agent.Role == "player");
        return new SaveCard
        {
            Household = world.Households.FirstOrDefault((home) => home.Id == player?.HouseholdId)?.Name ?? "",
            Person = player?.Name ?? "",
            Day = world.Clock.Day,
            Minute = world.Clock.Minute,
            Date = DateText(world.Clock.Day, Seasons.SeasonDaysOf(world)),
            SavedAt = (now ?? DateTime.UtcNow).ToString("o", CultureInfo.InvariantCulture),
        };
    }

    /// <summary>The card read out of a save's own text; null when it is not a whole save.</summary>
    public static SaveCard? Describe(string text)
    {
        try
        {
            using var document = JsonDocument.Parse(text);
            var top = document.RootElement;
            if (top.ValueKind != JsonValueKind.Object || !top.TryGetProperty("world", out var world) || world.ValueKind != JsonValueKind.Object) return null;
            if (!world.TryGetProperty("agents", out var agents) || agents.ValueKind != JsonValueKind.Array) return null;
            var clock = Part(world, "clock");
            var (day, minute) = (Number(clock, "day", 1), Number(clock, "minute", 0));
            string person = "", homeId = "", home = "";
            foreach (var agent in agents.EnumerateArray())
            {
                if (Word(agent, "role") != "player") continue;
                (person, homeId) = (Word(agent, "name"), Word(agent, "householdId"));
                break;
            }
            if (world.TryGetProperty("households", out var homes) && homes.ValueKind == JsonValueKind.Array)
                foreach (var one in homes.EnumerateArray())
                    if (Word(one, "id") == homeId) { home = Word(one, "name"); break; }
            return new SaveCard
            {
                Household = home, Person = person, Day = day, Minute = minute, SavedAt = Word(top, "savedAt"), Bytes = Encoding.UTF8.GetByteCount(text),
                Date = DateText(day, Seasons.CleanSeasonDays(Number(Part(world, "town"), "seasonDays", Seasons.DEFAULT_SEASON_DAYS))),
            };
        }
        catch (JsonException)
        {
            return null;
        }
    }

    static string DateText(double day, double seasonDays)
    {
        var date = Seasons.DateOf(day, seasonDays);
        return $"{date.Name} {date.DayOfSeason}, {date.Weekday}";
    }

    static JsonElement Part(JsonElement of, string key) => of.ValueKind == JsonValueKind.Object && of.TryGetProperty(key, out var part) ? part : default;
    static string Word(JsonElement of, string key) => Part(of, key) is { ValueKind: JsonValueKind.String } word ? word.GetString() ?? "" : "";
    static double Number(JsonElement of, string key, double otherwise) => Part(of, key) is { ValueKind: JsonValueKind.Number } number && number.TryGetDouble(out var value) && double.IsFinite(value) ? value : otherwise;

    static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true };
}

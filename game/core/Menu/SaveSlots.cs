using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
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
    /// <summary>How long the save is.</summary>
    public long Bytes { get; init; }
    /// <summary>The SHA-256 of the save: a card whose save has another is not believed. Empty on cards from before there was one.</summary>
    public string Hash { get; init; } = "";
    /// <summary>The game it is a day of (<see cref="World.Game"/>).</summary>
    public string Game { get; init; } = "";
    /// <summary>When the file was last written, as the disk says it (UTC ticks): while that and its length stay, it is not read again to be shown. 0 on cards from before it was said.</summary>
    public long Written { get; init; }
    /// <summary>The picture beside it is this day's. Null on cards from before it was said.</summary>
    public bool? Pictured { get; init; }
}

public enum SaveKind { Quick, Auto, Named }

/// <summary>One saved game in the list.</summary>
/// <param name="Damaged">Neither the save nor the one before it reads.</param>
/// <param name="Earlier">The save itself does not read; this is the one before it.</param>
public sealed record SaveSlot(string Id, SaveKind Kind, SaveCard Card, bool Damaged, bool Earlier, string? Thumb, DateTime SavedAt)
{
    /// <summary>Another program holds the file just now: what is in it cannot be told.</summary>
    public bool Held { get; init; }
    /// <summary>Which save this is, beside its slot: the SHA-256 of what is in the file ("none": no file, "?": not to be read just now and not known).</summary>
    public string Mark { get; init; } = "";
    /// <summary>And of the one before it: its name and SHA-256 when that is the one shown, else its length and time.</summary>
    public string Before { get; init; } = "";
    /// <summary>What to call it: the player's name for it, else what it is.</summary>
    public string Label => Card.Title.Length > 0 ? Card.Title : Kind switch
    {
        SaveKind.Quick => "Quick save",
        SaveKind.Auto => "Autosave",
        _ => Card.Household.Length > 0 ? Card.Household : "Saved game",
    };
}

/// <summary>What was to be done to a save was asked about another one: its slot was written, removed or used again since. Nothing was done.</summary>
public sealed class SaveChangedException() : IOException("This save has changed since you were shown it, so it was left alone. Look at it again before you choose");

/// <summary>
/// The saved games, files in <c>saves/</c>. Each game (<see cref="World.Game"/>) has autosaves (<c>auto-GAME-1</c>..<c>3</c>)
/// and a quick save (<c>quick-GAME</c>) of its own; the player's named ones are <c>save-1</c> and on. What was there before games
/// had names stays and opens: the one <c>save.json</c> beside the folder (<see cref="QUICK"/>) and <c>auto-1</c>..<c>3</c>. All
/// are written and opened by <see cref="AppSave"/>: whole on the disk first, the save it replaces kept, and a damaged one
/// passed over for the one before. Several copies of the game may use the folder at once: they write one after another.
/// </summary>
public sealed class SaveSlots
{
    public const string FOLDER = "saves";
    /// <summary>The one quick save all games once shared, still opened, never written by the game any more.</summary>
    public const string QUICK = "quick";
    public const string AUTO = "auto-";
    public const int AUTOSAVES = 3;
    const string CARD = ".card.json";

    readonly string root;
    /// <summary>One change at a time. (Reading waits for nobody: a save is always whole, and the screen must not stand still for a slow disk.)</summary>
    readonly object gate = new();

    /// <param name="directory">The game's data directory (where <c>save.json</c> is).</param>
    public SaveSlots(string directory) => root = directory;

    string Folder => Path.Combine(root, FOLDER);
    /// <summary>Where a slot is and what its files are called, as <see cref="AppSave"/> asks.</summary>
    (string Directory, string Name) Place(string id) => id == QUICK ? (root, AppSave.NAME) : (Folder, Checked(id));
    string FileOf(string id, string end = ".json") => Path.Combine(Place(id).Directory, Place(id).Name + end);
    string CardOf(string id) => Path.Combine(Folder, Checked(id) + CARD);
    string ThumbOf(string id) => Path.Combine(Folder, Checked(id) + ".png");

    static bool Ours(string id) => id.Length is > 0 and <= 64 && id.All((c) => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '-');
    static string Checked(string id) => Ours(id) ? id : throw new ArgumentException($"Not a save slot: {id}");
    List<string> BeforeOf(string id) => AppSave.Before(Place(id).Directory, Place(id).Name);
    bool Exists(string id) => File.Exists(FileOf(id)) || File.Exists(FileOf(id, AppSave.PREVIOUS)) || BeforeOf(id).Count > 0;

    public static SaveKind KindOf(string id) => id == QUICK || id.StartsWith(QUICK + "-", StringComparison.Ordinal) ? SaveKind.Quick : id.StartsWith(AUTO, StringComparison.Ordinal) ? SaveKind.Auto : SaveKind.Named;

    // ---- Reading

    /// <summary>
    /// Every saved game, the newest first. A file that is none of ours, or a temporary one, is passed over. Never throws for
    /// what the disk will not let be read: what can be shown is shown.
    /// </summary>
    public List<SaveSlot> List() => List(out _);

    /// <param name="trouble">Why the saves could not be listed, in a sentence for the player; null when they could.</param>
    public List<SaveSlot> List(out string? trouble)
    {
        trouble = null;
        var ids = new HashSet<string>(StringComparer.Ordinal);
        if (Exists(QUICK)) ids.Add(QUICK);
        string[] files = [];
        try { if (Directory.Exists(Folder)) files = Directory.GetFiles(Folder); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            trouble = "The folder with your saved games cannot be read just now, so they are not listed. They have not been touched. Another program may be using the folder, or its permissions have changed";
        }
        foreach (var path in files)
        {
            var name = Path.GetFileName(path);
            var end = name.EndsWith(AppSave.PREVIOUS, StringComparison.Ordinal) ? AppSave.PREVIOUS : ".json";
            if (!name.EndsWith(end, StringComparison.Ordinal)) continue;
            // (A card, a damaged one put aside and anything else still has a dot in what is left.)
            var id = name[..^end.Length];
            if (id != QUICK && Ours(id)) ids.Add(id);
        }
        return ids.Select(Look).OrderByDescending((slot) => slot.SavedAt).ThenBy((slot) => slot.Id, StringComparer.Ordinal).ToList();
    }

    /// <summary>The newest one that reads, for Continue; null when there is none.</summary>
    public SaveSlot? Newest() => List().FirstOrDefault((slot) => !slot.Damaged);

    public SaveSlot? Find(string id) => Ours(id) && Exists(id) ? Look(id) : null;

    SaveSlot Look(string id)
    {
        var path = FileOf(id);
        var kept = KeptCard(id);
        var (now, old) = (File.Exists(path) ? kept is { Hash.Length: > 0 } ? kept.Hash : "?" : "none", FactsOf(id));
        string? Thumb() => File.Exists(ThumbOf(id)) ? ThumbOf(id) : null;
        SaveSlot Shown(SaveCard card, string file, bool earlier, string? thumb) => new(id, KindOf(id), card, false, earlier, thumb, When(card, file)) { Mark = now, Before = old };
        try
        {
            if (File.Exists(path))
            {
                // (The file as this card's save left it. Damage that keeps both its length and its time, and another save with both, are found before anything is done with it: Same.)
                if (kept is { Hash.Length: > 0, Written: not 0 } && Facts(path) == (kept.Bytes, kept.Written) && !Belied(path, kept)) return Shown(kept, path, false, kept.Pictured == false ? null : Thumb());
                var hash = kept?.Hash is { Length: > 0 } said ? kept.Bytes == new FileInfo(path).Length ? said : "" : null;
                (now, var card) = Read(path, hash);
                if (now == hash) return Shown(kept!, path, false, kept!.Pictured == false ? null : Thumb());
                // (The player's name for it outlives the card's other facts; a picture is only believed with its card.)
                if (card != null) return Shown(card with { Title = kept?.Title ?? "" }, path, false, hash == null && kept?.Bytes == card.Bytes ? Thumb() : null);
            }
            foreach (var before in BeforeOf(id))
            {
                var (own, older) = Read(before, "");
                if (older != null) old = $"{Path.GetFileName(before)} {own}";
                if (older != null) return Shown(older with { Title = kept?.Title ?? "" }, before, true, null);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Not to be read is not damaged: what is known of it is shown.
            return Shown(kept ?? new SaveCard(), path, false, kept == null || kept.Pictured == false ? null : Thumb()) with { Held = true };
        }
        return new SaveSlot(id, KindOf(id), kept ?? new SaveCard(), true, false, null, File.Exists(path) ? File.GetLastWriteTimeUtc(path) : DateTime.MinValue) { Mark = now, Before = old };
    }

    static (long Length, long Written) Facts(string path)
    {
        var file = new FileInfo(path);
        return file.Exists ? (file.Length, file.LastWriteTimeUtc.Ticks) : (-1, 0);
    }

    string FactsOf(string id) => Facts(FileOf(id, AppSave.PREVIOUS)) is var (length, written) ? FormattableString.Invariant($"{length}:{written}") : "";

    /// <summary>
    /// The slot still holds the save the player was shown: the file is read for it, whatever its length and time say, for a folder that is put
    /// back or brought in step by another program may have another save there with both. (Ask it under <see cref="Alone"/> before changing anything.)
    /// </summary>
    /// <param name="spoilt">It will do that the save shown has been damaged since: what is asked for goes by the one before it, or leaves that where it is.</param>
    void Same(SaveSlot shown, bool spoilt = false)
    {
        var path = FileOf(shown.Id);
        var (length, written) = Facts(path);
        var bytes = length < 0 ? null : SafeFile.Patiently(() => File.ReadAllBytes(path));
        var own = bytes == null ? "none" : HashOf(bytes);
        if (own != shown.Mark)
        {
            // (So that the list, made again, shows what is there and not what the card says.)
            if (bytes != null) lock (seen) seen[Path.GetFullPath(path)] = new Seen(length, new DateTime(written, DateTimeKind.Utc), own, CardIn(bytes, ""), true);
            if (!spoilt || bytes == null || shown.Mark.Length != own.Length || AppSave.Whole(bytes)) throw new SaveChangedException();
        }
        if (shown.Before.Split(' ') is not [var name, var hash])
        {
            if (FactsOf(shown.Id) != shown.Before) throw new SaveChangedException();
            return;
        }
        var before = Path.Combine(Path.GetDirectoryName(path)!, Path.GetFileName(name));
        if (File.Exists(before) && HashOf(SafeFile.Patiently(() => File.ReadAllBytes(before))) == hash) return;
        lock (seen) seen.Remove(Path.GetFullPath(before));
        throw new SaveChangedException();
    }

    /// <summary>The file has been read since and is not the one its card is of, though its length and time say so.</summary>
    static bool Belied(string path, SaveCard kept)
    {
        lock (seen) return seen.TryGetValue(Path.GetFullPath(path), out var known) && (known.Length, known.Written.Ticks) == (kept.Bytes, kept.Written) && known.Hash != kept.Hash;
    }

    /// <summary>What was found in a file, for as long as it is the same file.</summary>
    readonly record struct Seen(long Length, DateTime Written, string Hash, SaveCard? Card, bool Asked);
    // (One for all: the menus go on with what was read as the game started.)
    static readonly Dictionary<string, Seen> seen = new(StringComparer.Ordinal);

    /// <summary>
    /// A file's checksum and, when that is not the one its card has (<paramref name="hash"/>), the card out of its text: null when
    /// it is no whole save. A save with a check of its own goes by that. One without, that its card does not know or that stands
    /// in for another, must open; one from before there were checksums (null) need only read as a save. Each file is looked into once and not again until it changes.
    /// </summary>
    (string Hash, SaveCard? Card) Read(string path, string? hash)
    {
        path = Path.GetFullPath(path);
        var file = new FileInfo(path);
        var (length, written) = (file.Length, file.LastWriteTimeUtc);
        lock (seen)
            if (seen.TryGetValue(path, out var known) && known.Length == length && known.Written == written && (known.Asked || known.Hash == hash)) return (known.Hash, known.Card);
        var bytes = File.ReadAllBytes(path);
        var own = HashOf(bytes);
        var asked = own != hash;
        var card = asked ? CardIn(bytes, hash) : null;
        // (Written this moment, it may be written again within the clock's own step: then it is looked at once more.)
        lock (seen)
        {
            if (DateTime.UtcNow - written > TimeSpan.FromSeconds(2)) seen[path] = new Seen(length, written, own, card, asked);
            else seen.Remove(path);
        }
        return (own, card);
    }

    static SaveCard? CardIn(byte[] bytes, string? hash) => SaveCheck.Of(bytes) is var check && (check == SaveCheck.State.Good || check == SaveCheck.State.None && (hash == null || AppSave.Loads(bytes)))
        ? Describe(Encoding.UTF8.GetString(bytes)) : null;

    static string HashOf(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    static DateTime When(SaveCard card, string file) =>
        DateTime.TryParse(card.SavedAt, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var at) ? at : File.GetLastWriteTimeUtc(file);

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
        Title = card.Title ?? "", Household = card.Household ?? "", Person = card.Person ?? "", Date = card.Date ?? "", SavedAt = card.SavedAt ?? "", Hash = card.Hash ?? "", Game = card.Game ?? "",
        Day = double.IsFinite(card.Day) ? card.Day : 1, Minute = double.IsFinite(card.Minute) ? card.Minute : 0,
    };

    /// <summary>
    /// Open a saved game, or the one before it when it cannot be read (<paramref name="say"/> tells the player). Null when
    /// there is no such slot; throws <see cref="InvalidDataException"/> when neither reads. A named save older than another
    /// named one of its game is another way that game went: it goes on under a name of its own (the same each time), so the
    /// two do not take each other's autosaves.
    /// </summary>
    public World? Open(string id, Action<string>? say = null)
    {
        var world = AppSave.OpenSave(Place(id).Directory, say, Place(id).Name);
        if (world == null || KindOf(id) != SaveKind.Named || Find(id) is not { } slot) return world;
        if (List().Any((other) => other.Kind == SaveKind.Named && !other.Damaged && other.Card.Game == world.Game && other.SavedAt > slot.SavedAt)) world.Game = GameFrom($"{world.Game} {slot.Card.SavedAt}");
        return world;
    }

    /// <summary>Open the save the player was shown; throws <see cref="SaveChangedException"/> when its slot holds another by now.</summary>
    public World? Open(SaveSlot shown, Action<string>? say = null)
    {
        Same(shown, spoilt: true);
        var world = Open(shown.Id, say);
        // (Another copy of the game may have written while this one read.)
        Same(shown, spoilt: true);
        return world;
    }

    /// <summary>
    /// What "load the quick save" means in this game: its own, or the old shared one when that is of this game and newer. With
    /// neither, the shared one of <paramref name="other"/> game, which is not to be opened without asking.
    /// </summary>
    public SaveSlot? QuickFor(string game, out bool other)
    {
        other = false;
        var (own, shared) = (Find(QuickOf(game)), Find(QUICK));
        if (shared != null && shared.Card.Game == game && (own == null || shared.SavedAt > own.SavedAt)) return shared;
        if (own != null) return own;
        other = shared != null;
        return shared;
    }

    // ---- Writing

    /// <summary>How long another copy of the game may take over its save before this one gives up, in milliseconds.</summary>
    public int Patience { get; init; } = 10000;

    /// <summary>One change to the saves at a time, in this copy of the game and in any other. (The system lets go of a copy that dies.)</summary>
    T Alone<T>(Func<T> work)
    {
        lock (gate)
        {
            Directory.CreateDirectory(root);
            FileStream? claim = null;
            for (var clock = System.Diagnostics.Stopwatch.StartNew(); claim == null;)
            {
                try { claim = new FileStream(Path.Combine(root, "saves.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
                catch (IOException error)
                {
                    if (clock.ElapsedMilliseconds >= Patience) throw new IOException("another copy of the game is busy with the saves", error);
                    Thread.Sleep(20);
                }
            }
            using (claim) return work();
        }
    }

    /// <summary>A free id for a new named save. (To write in it at once, <see cref="WriteNew"/>: another copy of the game may take it.)</summary>
    public string NewId()
    {
        for (var n = 1; ; n++)
        {
            var id = $"save-{n}";
            if (!Exists(id)) return id;
        }
    }

    /// <summary>A name for a game, of the letters a slot's id may have. No two are alike.</summary>
    public static string NewGame() => Guid.NewGuid().ToString("N")[..12];

    /// <summary>A name for a game made out of something it has: the same each time.</summary>
    public static string GameFrom(string text) => HashOf(Encoding.UTF8.GetBytes(text))[..12];

    /// <summary>A name that will do for a game.</summary>
    public static bool IsGame(string? name) => name is { Length: >= 4 and <= 40 } && Ours(name);

    /// <summary>The world's own name for its autosaves; it is given one when it has none that would do.</summary>
    public static string GameOf(World world) => IsGame(world.Game) ? world.Game! : world.Game = NewGame();

    /// <summary>The slot of this game's quick save.</summary>
    public static string QuickOf(string game) => $"{QUICK}-{game}";

    /// <summary>The autosave this game writes next: an unused one, else a damaged one, else its oldest. Never another game's.</summary>
    public string NextAuto(string game)
    {
        // (Asked one by one: a folder that cannot be listed must not look like an empty one.)
        var ids = Enumerable.Range(1, AUTOSAVES).Select((n) => $"{AUTO}{game}-{n}").ToList();
        var used = ids.Select(Find).OfType<SaveSlot>().ToDictionary((slot) => slot.Id);
        return ids.FirstOrDefault((id) => !used.ContainsKey(id)) ?? ids.OrderBy((id) => used[id].Damaged ? 0 : 1).ThenBy((id) => used[id].SavedAt).First();
    }

    /// <summary>
    /// Write a save into a slot, with its card and (when there is one) its picture, a PNG. It returns once the save is on the
    /// disk and throws when it is not; a card or a picture that could not be written is no failure, the list does without.
    /// </summary>
    /// <param name="over">The save the player chose to write over: throws <see cref="SaveChangedException"/> when the slot holds another by now.</param>
    public void Write(string id, string text, SaveCard card, byte[]? thumb = null, SaveSlot? over = null)
    {
        Checked(id);
        Alone(() =>
        {
            if (over != null) Same(over.Id == id ? over : throw new ArgumentException($"{over.Id} is not {id}"), spoilt: true);
            return Put(id, text, card, thumb);
        });
    }

    /// <summary>Write a new named save. Its id.</summary>
    public string WriteNew(string text, SaveCard card, byte[]? thumb = null) => Alone(() => Put(NewId(), text, card, thumb));

    /// <summary>Write this game's next autosave. Its id.</summary>
    public string WriteAuto(string game, string text, SaveCard card, byte[]? thumb = null) => Alone(() => Put(NextAuto(game), text, card, thumb));

    string Put(string id, string text, SaveCard card, byte[]? thumb)
    {
        var known = KeptCard(id)?.Hash;
        var bytes = AppSave.WriteSave(Place(id).Directory, text, Place(id).Name, string.IsNullOrEmpty(known) ? null : (old) => HashOf(old) == known);
        // The save is safe by now; the rest only dresses the list.
        var pictured = thumb != null && Dress(() => SafeFile.Write(ThumbOf(id), thumb));
        if (!pictured) Dress(() => File.Delete(ThumbOf(id)));
        Dress(() => WriteCard(id, card with { Bytes = bytes.Length, Written = Facts(FileOf(id)).Written, Hash = HashOf(bytes), Pictured = pictured }));
        return id;
    }

    static bool Dress(System.Action work)
    {
        try { work(); return true; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return false; }
    }

    void WriteCard(string id, SaveCard card) => SafeFile.Write(CardOf(id), JsonSerializer.SerializeToUtf8Bytes(card, Json));

    /// <summary>Give the save the player was shown another name; throws <see cref="SaveChangedException"/> when its slot holds another by now.</summary>
    public void Rename(SaveSlot shown, string title) => Alone(() =>
    {
        Same(shown);
        WriteCard(shown.Id, Look(shown.Id).Card with { Title = Title(title) });
        return true;
    });

    /// <summary>
    /// Remove the save the player was shown, and all that goes with it; throws <see cref="SaveChangedException"/> when its slot
    /// holds another by now. (There is no removing by a slot's name alone: names are used again.)
    /// </summary>
    public void Delete(SaveSlot shown)
    {
        var id = Checked(shown.Id);
        Alone(() =>
        {
            Same(shown);
            // (".v2": the copy kept of a save from before homes had lots.)
            foreach (var path in AppSave.Files(Place(id).Directory, Place(id).Name).Append(CardOf(id)).Append(ThumbOf(id)))
                if (File.Exists(path)) File.Delete(path);
            return true;
        });
    }

    /// <summary>A name as it is kept: one line, no odd characters, not endless.</summary>
    public static string Title(string text)
    {
        var line = string.Join(' ', new string((text ?? "").Select((c) => char.IsControl(c) ? ' ' : c).ToArray()).Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return line.Length > 40 ? line[..40].TrimEnd() : line;
    }

    /// <summary>"just now", "20 minutes ago", "yesterday", "12 days ago".</summary>
    public static string Ago(DateTime then, DateTime now)
    {
        var gone = now - then;
        static string Of(double count, string what) => $"{(long)count} {what}{((long)count == 1 ? "" : "s")} ago";
        return gone.TotalMinutes < 1 ? "just now" : gone.TotalHours < 1 ? Of(gone.TotalMinutes, "minute") : gone.TotalDays < 1 ? Of(gone.TotalHours, "hour")
            : gone.TotalDays < 2 ? "yesterday" : Of(gone.TotalDays, "day");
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
            Game = world.Game ?? "",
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
                Game = IsGame(Word(world, "game")) ? Word(world, "game") : GameFrom(text),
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
        return FormattableString.Invariant($"{date.Name} {date.DayOfSeason}, {date.Weekday}");
    }

    static JsonElement Part(JsonElement of, string key) => of.ValueKind == JsonValueKind.Object && of.TryGetProperty(key, out var part) ? part : default;
    static string Word(JsonElement of, string key) => Part(of, key) is { ValueKind: JsonValueKind.String } word ? word.GetString() ?? "" : "";
    static double Number(JsonElement of, string key, double otherwise) => Part(of, key) is { ValueKind: JsonValueKind.Number } number && number.TryGetDouble(out var value) && double.IsFinite(value) ? value : otherwise;

    static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true };
}

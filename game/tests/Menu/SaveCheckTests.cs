using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Hearth.Core.Menu;
using Hearth.Core.Sim;
using Xunit;
using Xunit.Abstractions;

namespace Hearth.Core.Tests.Menu;

/// <summary>A save's own check (<see cref="SaveCheck"/>), questions about a save that is another by the time they are answered, and a list that neither stands still nor breaks.</summary>
public sealed class SaveCheckTests : IDisposable
{
    readonly string dir = Path.Combine(Path.GetTempPath(), "hearth-check-" + Guid.NewGuid().ToString("N"));
    readonly SaveSlots slots;
    readonly ITestOutputHelper output;
    static readonly DateTime Start = new(2026, 5, 1, 9, 0, 0, DateTimeKind.Utc);

    public SaveCheckTests(ITestOutputHelper output) => (this.output, slots) = (output, new SaveSlots(dir));
    public void Dispose() { if (Directory.Exists(dir)) Directory.Delete(dir, true); }

    static World Lane(double day = 1)
    {
        var world = Worlds.CreateLane(7);
        (world.Clock.Day, world.Clock.Minute, world.Game) = (day, 600, "thisgame");
        return world;
    }

    static string TextOf(World world, int minutesLater = 0) => SaveFormat.SaveWorld(world, Start.AddMinutes(minutesLater).ToString("o"));
    void Put(string id, World world, int minutesLater = 0, SaveSlots? by = null, SaveSlot? over = null) =>
        (by ?? slots).Write(id, TextOf(world, minutesLater), SaveSlots.Describe(world, Start.AddMinutes(minutesLater)), null, over);
    string PathOf(string id, string end = ".json") => Path.Combine(dir, "saves", id + end);

    // ---- The save's own check

    /// <summary>One digit in the file is another: still JSON, still a world, and not the day that was saved.</summary>
    void ChangeDay(string id, int was, int now)
    {
        var text = File.ReadAllText(PathOf(id));
        var changed = text.Replace($"\"day\":{was},", $"\"day\":{now},");
        Assert.NotEqual(text, changed);
        Assert.Equal(text.Length, changed.Length);
        File.WriteAllText(PathOf(id), changed);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AChangedDigitIsFoundAndNeverPushesOutTheCleanSave(bool card)
    {
        Put("save-1", Lane(1));
        Put("save-1", Lane(2), 10);
        ChangeDay("save-1", 2, 9);
        if (!card) File.Delete(PathOf("save-1", ".card.json"));
        var said = new List<string>();
        Assert.Equal(1, slots.Open("save-1", said.Add)!.Clock.Day);
        Assert.Contains("one before it", Assert.Single(said));
        var shown = Assert.Single(slots.List());
        Assert.Equal((true, false, 1d), (shown.Earlier, shown.Damaged, shown.Card.Day));
        var damaged = File.ReadAllBytes(PathOf("save-1"));
        Put("save-1", Lane(3), 20);
        Assert.Equal(damaged, File.ReadAllBytes(PathOf("save-1", AppSave.DAMAGED)));
        File.WriteAllText(PathOf("save-1"), "{");
        Assert.Equal(1, slots.Open("save-1")!.Clock.Day);
    }

    [Fact]
    public void EveryChangedByteIsFound()
    {
        var good = Encoding.UTF8.GetBytes(SaveCheck.Seal(TextOf(Lane(2))));
        Assert.Equal(SaveCheck.State.Good, SaveCheck.Of(good));
        // (The first and the last bytes one by one, where the check itself is; then all through the save.)
        var places = Enumerable.Range(0, 120).Concat(Enumerable.Range(good.Length - 40, 40)).Concat(Enumerable.Range(0, 200).Select((n) => (int)((long)good.Length * n / 200)));
        foreach (var at in places)
        {
            var bad = (byte[])good.Clone();
            bad[at] ^= 1;
            Assert.Equal(SaveCheck.State.Broken, SaveCheck.Of(bad));
            Assert.False(AppSave.Loads(bad));
        }
        // Cut off, at either end or both, or with something after it.
        Assert.False(AppSave.Loads(good[..^1]));
        Assert.False(AppSave.Loads(good[..(good.Length / 2)]));
        Assert.False(AppSave.Loads(good[1..]));
        Assert.Equal(SaveCheck.State.Broken, SaveCheck.Of(good.Append((byte)' ').ToArray()));
    }

    [Fact]
    public void ASaveWithItsCheckIsStillJsonAndTheSameWorld()
    {
        var text = TextOf(Lane(4));
        var kept = SaveCheck.Seal(text);
        Assert.Equal(kept, SaveCheck.Seal(kept));
        using (var json = JsonDocument.Parse(kept)) Assert.True(json.RootElement.TryGetProperty("schemaVersion", out _));
        Assert.Equal(SaveFormat.SaveWorld(SaveFormat.LoadWorld(text), Start.ToString("o")), SaveFormat.SaveWorld(SaveFormat.LoadWorld(kept), Start.ToString("o")));
    }

    [Fact]
    public void ASaveFromBeforeThereWasACheckOpensAndIsKeptWhenItIsReplaced()
    {
        Directory.CreateDirectory(Path.Combine(dir, "saves"));
        File.WriteAllText(PathOf("save-1"), TextOf(Lane(5)));
        Assert.Equal((5d, false, false), (slots.Find("save-1")!.Card.Day, slots.Find("save-1")!.Damaged, slots.Find("save-1")!.Earlier));
        Assert.Equal(5, slots.Open(slots.Find("save-1")!)!.Clock.Day);
        Put("save-1", Lane(6), 10);
        File.WriteAllText(PathOf("save-1"), "{");
        Assert.Equal(5, slots.Open("save-1")!.Clock.Day);
    }

    // ---- A question is about the save the player saw

    /// <summary>What another copy of the game may do to a slot while a question about it is open.</summary>
    void Meanwhile(string what)
    {
        var other = new SaveSlots(dir);
        var there = other.Find("save-1")!;
        switch (what)
        {
            case "written over": Put("save-1", Lane(6), 10, other); break;
            case "another game in its place":
                other.Delete(there);
                Assert.Equal("save-1", other.WriteNew(TextOf(Lane(6), 10), SaveSlots.Describe(Lane(6), Start.AddMinutes(10))));
                break;
            case "removed": other.Delete(there); break;
            // (The card is only its dress, and may be late or lost.)
            case "written over, no card": Put("save-1", Lane(6), 10, other); File.Delete(PathOf("save-1", ".card.json")); break;
        }
    }

    [Theory]
    [InlineData("written over")]
    [InlineData("another game in its place")]
    [InlineData("removed")]
    [InlineData("written over, no card")]
    public void NothingIsDoneToASaveThatIsAnotherByNow(string what)
    {
        Put("save-1", Lane(1));
        var shown = Assert.Single(slots.List());
        Meanwhile(what);
        Dictionary<string, byte[]> Files() => Directory.GetFiles(Path.Combine(dir, "saves")).ToDictionary((path) => path, File.ReadAllBytes);
        var before = Files();
        Assert.Throws<SaveChangedException>(() => slots.Delete(shown));
        Assert.Throws<SaveChangedException>(() => slots.Rename(shown, "Mine"));
        Assert.Throws<SaveChangedException>(() => slots.Open(shown));
        Assert.Throws<SaveChangedException>(() => Put("save-1", Lane(9), 20, over: shown));
        var after = Files();
        Assert.Equal(before.Keys.Order(), after.Keys.Order());
        Assert.All(before, (file) => Assert.Equal(file.Value, after[file.Key]));
        // The list, made again, is of what is there, and that can be answered.
        if (what == "removed") { Assert.Empty(slots.List()); return; }
        var now = Assert.Single(slots.List());
        Assert.Equal(6, slots.Open(now)!.Clock.Day);
        slots.Rename(now, "Mine");
        Assert.Equal("Mine", slots.Find("save-1")!.Label);
        Put("save-1", Lane(7), 30, over: slots.Find("save-1"));
        slots.Delete(slots.Find("save-1")!);
        Assert.Empty(slots.List());
    }

    /// <summary>Another whole save in a file, of the same length and with the same time (a folder put back, or brought in step by another program).</summary>
    static void Swap(string path, World world)
    {
        var (length, time) = (new FileInfo(path).Length, File.GetLastWriteTimeUtc(path));
        File.WriteAllText(path, SaveCheck.Seal(TextOf(world)));
        File.SetLastWriteTimeUtc(path, time);
        Assert.Equal((length, time), (new FileInfo(path).Length, File.GetLastWriteTimeUtc(path)));
    }

    [Theory]
    [InlineData("delete")]
    [InlineData("rename")]
    [InlineData("open")]
    [InlineData("write over")]
    public void AnotherSaveOfTheSameLengthAndTimeIsNotTheOneShown(string what)
    {
        Put("save-1", Lane(1));
        // (Not of this moment: the list trusts an older file's length and time.)
        File.SetLastWriteTimeUtc(PathOf("save-1"), Start);
        var shown = Assert.Single(slots.List());
        var next = Lane(6);
        next.Game = "nextgame";
        Swap(PathOf("save-1"), next);
        void Do(SaveSlot slot)
        {
            if (what == "delete") slots.Delete(slot);
            else if (what == "rename") slots.Rename(slot, "Mine");
            else if (what == "open") Assert.Equal(6, slots.Open(slot)!.Clock.Day);
            else Put("save-1", Lane(9), 20, over: slot);
        }
        var files = Directory.GetFiles(Path.Combine(dir, "saves")).ToDictionary((path) => path, File.ReadAllBytes);
        Assert.Throws<SaveChangedException>(() => Do(shown));
        Assert.Equal(files.Keys.Order(), Directory.GetFiles(Path.Combine(dir, "saves")).Order());
        Assert.All(files, (file) => Assert.Equal(file.Value, File.ReadAllBytes(file.Key)));
        // Looked at again it is shown as what it is, and then it can be done.
        var now = Assert.Single(slots.List());
        Assert.Equal((6d, "nextgame"), (now.Card.Day, now.Card.Game));
        Do(now);
    }

    [Fact]
    public void AnotherSaveThatStandsInForADamagedOneIsNotTheOneShown()
    {
        Put("save-1", Lane(1));
        Put("save-1", Lane(2), 10);
        File.WriteAllText(PathOf("save-1"), "{");
        File.SetLastWriteTimeUtc(PathOf("save-1", ".previous.json"), Start);
        var shown = slots.Find("save-1")!;
        Assert.Equal((true, 1d), (shown.Earlier, shown.Card.Day));
        Swap(PathOf("save-1", ".previous.json"), Lane(6));
        Assert.Throws<SaveChangedException>(() => slots.Delete(shown));
        Assert.Throws<SaveChangedException>(() => slots.Open(shown));
        var now = slots.Find("save-1")!;
        Assert.Equal((true, 6d), (now.Earlier, now.Card.Day));
        slots.Delete(now);
        Assert.Empty(slots.List());
    }

    [Fact]
    public void ASaveDamagedSinceItWasShownIsNotRemovedUnseen()
    {
        Put("save-1", Lane(1));
        Put("save-1", Lane(2), 10);
        var shown = slots.Find("save-1")!;
        var time = File.GetLastWriteTimeUtc(PathOf("save-1"));
        ChangeDay("save-1", 2, 9);
        File.SetLastWriteTimeUtc(PathOf("save-1"), time);
        Assert.Throws<SaveChangedException>(() => slots.Delete(shown));
        var now = slots.Find("save-1")!;
        Assert.Equal((true, 1d), (now.Earlier, now.Card.Day));
        // Writing over it takes nothing that was good.
        Put("save-1", Lane(3), 20, over: shown);
        File.WriteAllText(PathOf("save-1"), "{");
        Assert.Equal(1, slots.Open("save-1")!.Clock.Day);
    }

    [Fact]
    public void AnAutosaveThatTookTheShownOnesPlaceIsLeftAlone()
    {
        for (var n = 0; n < SaveSlots.AUTOSAVES; n++) slots.WriteAuto("thisgame", TextOf(Lane(n + 1), n), SaveSlots.Describe(Lane(n + 1), Start.AddMinutes(n)));
        var oldest = slots.List().Last();
        var id = slots.WriteAuto("thisgame", TextOf(Lane(8), 50), SaveSlots.Describe(Lane(8), Start.AddMinutes(50)));
        Assert.Equal(oldest.Id, id);
        Assert.Throws<SaveChangedException>(() => slots.Delete(oldest));
        Assert.Throws<SaveChangedException>(() => slots.Open(oldest));
        Assert.Equal(8, slots.Open(slots.Newest()!)!.Clock.Day);
    }

    [Fact]
    public async Task ADayIsNotWrittenOverASaveThatIsAnotherByNow()
    {
        Put("save-1", Lane(1));
        var shown = slots.Find("save-1")!;
        Meanwhile("written over");
        var desk = new SaveDesk(slots);
        var day = Task.FromResult(new SaveDesk.Day("thisgame", TextOf(Lane(3), 20), SaveSlots.Describe(Lane(3))));
        Assert.Contains("has changed since you were shown it", await desk.Keep(day, "save-1", "", null, shown));
        Assert.Equal(6, slots.Open("save-1")!.Clock.Day);
        Assert.Null(await desk.Keep(day, "save-1", "", null, slots.Find("save-1")));
        Assert.Equal(3, slots.Open("save-1")!.Clock.Day);
    }

    // ---- The list

    [Fact]
    public void AFolderThatCannotBeListedIsSaidAndStopsNothing()
    {
        if (!OperatingSystem.IsWindows() && Environment.UserName == "root") return;
        Put("save-1", Lane(1));
        slots.WriteAuto("thisgame", TextOf(Lane(2)), SaveSlots.Describe(Lane(2), Start));
        var folder = Path.Combine(dir, "saves");
        void Icacls(params string[] rest) { using var run = Process.Start(new ProcessStartInfo("icacls", rest.Prepend(folder)) { RedirectStandardOutput = true })!; run.StandardOutput.ReadToEnd(); run.WaitForExit(); Assert.Equal(0, run.ExitCode); }
        var mode = OperatingSystem.IsWindows() ? default : File.GetUnixFileMode(folder);
        if (OperatingSystem.IsWindows()) Icacls("/deny", "*S-1-1-0:(RD)");
        else File.SetUnixFileMode(folder, UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        try
        {
            Assert.ThrowsAny<UnauthorizedAccessException>(() => Directory.GetFiles(folder));
            Assert.Empty(slots.List(out var trouble));
            Assert.Contains("cannot be read just now", trouble);
            Assert.Contains("not been touched", trouble);
            Assert.Null(slots.Newest());
            // An autosave does not take the place of one that is there and only not listed.
            Assert.Equal("auto-thisgame-2", slots.NextAuto("thisgame"));
            // And a save can still be opened by its name (a quick load).
            Assert.Equal(1, slots.Open("save-1")!.Clock.Day);
        }
        finally
        {
            if (OperatingSystem.IsWindows()) Icacls("/remove:d", "*S-1-1-0");
            else File.SetUnixFileMode(folder, mode);
        }
        Assert.Equal(2, slots.List(out var none).Count);
        Assert.Null(none);
    }

    [Fact]
    public void AFileAsItsSaveLeftItIsShownWithoutBeingReadAndCheckedWhenItIsOpened()
    {
        Put("save-1", Lane(1));
        Put("save-1", Lane(2), 10);
        var time = File.GetLastWriteTimeUtc(PathOf("save-1"));
        ChangeDay("save-1", 2, 9);
        File.SetLastWriteTimeUtc(PathOf("save-1"), time);
        var shown = Assert.Single(slots.List());
        Assert.Equal((2d, false), (shown.Card.Day, shown.Earlier));
        var said = new List<string>();
        Assert.Equal(1, slots.Open(shown, said.Add)!.Clock.Day);
        Assert.Single(said);
    }

    [Fact]
    public void FortySavesAreListedInAFrameOrTwo()
    {
        // (As long as a save is after some weeks of play.)
        var text = TextOf(Lane(1));
        text = $"{{\"room\":\"{new string('x', Math.Max(0, 110_000 - text.Length))}\",{text[1..]}";
        for (var n = 1; n <= 40; n++) slots.Write($"save-{n}", text, SaveSlots.Describe(Lane(1), Start.AddMinutes(n)));
        var size = new FileInfo(PathOf("save-1")).Length;
        double Best(bool read)
        {
            var best = double.MaxValue;
            for (var n = 0; n < 5; n++)
            {
                // (A folder nobody has listed yet, as when the game starts.)
                var copy = Path.Combine(dir, $"copy-{read}-{n}");
                Directory.CreateDirectory(Path.Combine(copy, "saves"));
                foreach (var path in Directory.GetFiles(Path.Combine(dir, "saves"))) File.Copy(path, Path.Combine(copy, "saves", Path.GetFileName(path)));
                // (Cards from before they said when: every file is read and hashed once, as all were.)
                if (read) foreach (var path in Directory.GetFiles(Path.Combine(copy, "saves"), "*.card.json")) File.WriteAllText(path, File.ReadAllText(path).Replace("\"written\":", "\"was\":", StringComparison.OrdinalIgnoreCase));
                var clock = Stopwatch.StartNew();
                Assert.Equal(40, new SaveSlots(copy).List().Count);
                best = Math.Min(best, clock.Elapsed.TotalMilliseconds);
            }
            return best;
        }
        var (all, quick) = (Best(true), Best(false));
        output.WriteLine($"Listing 40 saves of {size / 1024} KB: every file read and hashed {all:0.0} ms, by size and time {quick:0.0} ms");
        // (Generous: a busy test machine. The menu asks on another thread all the same.)
        Assert.True(quick < 250, $"{quick} ms");
    }
}

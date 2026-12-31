using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Hearth.Core.Menu;
using Hearth.Core.Sim;
using Xunit;

namespace Hearth.Core.Tests.Menu;

/// <summary>What must never happen to a player's day: the cases a critic lost one in (another program holding the file, damage that keeps the length, two copies of the game, a late disk).</summary>
public sealed class SaveTrustTests : IDisposable
{
    readonly string dir = Path.Combine(Path.GetTempPath(), "hearth-trust-" + Guid.NewGuid().ToString("N"));
    readonly SaveSlots slots;
    static readonly DateTime Start = new(2026, 5, 1, 9, 0, 0, DateTimeKind.Utc);

    public SaveTrustTests() => slots = new SaveSlots(dir);
    public void Dispose() { if (Directory.Exists(dir)) Directory.Delete(dir, true); }

    static World Lane(double day = 1)
    {
        var world = Worlds.CreateLane(7);
        (world.Clock.Day, world.Clock.Minute, world.Game) = (day, 600, "thisgame");
        return world;
    }

    static string TextOf(World world, int minutesLater = 0) => SaveFormat.SaveWorld(world, Start.AddMinutes(minutesLater).ToString("o"));
    void Put(string id, World world, int minutesLater = 0, byte[]? thumb = null, SaveSlots? by = null) =>
        (by ?? slots).Write(id, TextOf(world, minutesLater), SaveSlots.Describe(world, Start.AddMinutes(minutesLater)), thumb);

    string PathOf(string id, string end = ".json") => Path.Combine(dir, "saves", id + end);

    /// <summary>Another program has the file, and lets nobody else at it (a virus scanner, a cloud folder).</summary>
    static FileStream Hold(string path) => new(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

    /// <summary>The same number of bytes, and no longer JSON in the middle.</summary>
    static void Spoil(string path)
    {
        var data = File.ReadAllBytes(path);
        for (var n = 0; n < 400; n++) data[data.Length / 2 + n] = (byte)'#';
        File.WriteAllBytes(path, data);
    }

    // ---- The backup changes only once the new save stands

    [Fact]
    public void ASaveThatCannotTakeItsPlaceLeavesTheBackupAlone()
    {
        Put("save-1", Lane(1));
        Put("save-1", Lane(2), 10);
        // (From before saves had a check of their own: then it is asked whether it is known, which is the moment between the reading and the moves.)
        File.WriteAllText(PathOf("save-1"), TextOf(Lane(2), 10));
        var (now, before) = (File.ReadAllBytes(PathOf("save-1")), File.ReadAllBytes(PathOf("save-1", ".previous.json")));
        // (The old one is read; then its place cannot be taken: a folder of that name, as good as a file held open on Windows.)
        Assert.ThrowsAny<Exception>(() => AppSave.WriteSave(Path.Combine(dir, "saves"), TextOf(Lane(3), 20), "save-1", (_) =>
        {
            File.Delete(PathOf("save-1"));
            Directory.CreateDirectory(Path.Combine(PathOf("save-1"), "held"));
            return true;
        }));
        Directory.Delete(PathOf("save-1"), true);
        Assert.Equal(before, File.ReadAllBytes(PathOf("save-1", ".previous.json")));
        Assert.Empty(Directory.GetFiles(Path.Combine(dir, "saves"), "*.tmp"));
        File.WriteAllBytes(PathOf("save-1"), now);
        Put("save-1", Lane(3), 30);
        Assert.Equal(now, File.ReadAllBytes(PathOf("save-1", ".previous.json")));
    }

    /// <summary>Only Windows keeps others from replacing a file that is open.</summary>
    sealed class OnWindowsAttribute : FactAttribute
    {
        public OnWindowsAttribute() { if (!OperatingSystem.IsWindows()) Skip = "Windows only"; }
    }

    [OnWindows]
    public void ASaveHeldForReadingLeavesTheBackupAlone()
    {
        Put("save-1", Lane(1));
        Put("save-1", Lane(2), 10);
        var (now, before) = (File.ReadAllBytes(PathOf("save-1")), File.ReadAllBytes(PathOf("save-1", ".previous.json")));
        using (new FileStream(PathOf("save-1"), FileMode.Open, FileAccess.Read, FileShare.Read))
            Assert.ThrowsAny<Exception>(() => Put("save-1", Lane(3), 20));
        Assert.Equal(now, File.ReadAllBytes(PathOf("save-1")));
        Assert.Equal(before, File.ReadAllBytes(PathOf("save-1", ".previous.json")));
        Assert.Empty(Directory.GetFiles(Path.Combine(dir, "saves"), "*.tmp"));
        Put("save-1", Lane(3), 30);
        Assert.Equal(now, File.ReadAllBytes(PathOf("save-1", ".previous.json")));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void TheSaveThatWasReplacedIsKeptWhenTheBackupsPlaceIsHeld(int saves)
    {
        Put("save-1", Lane(1));
        // (A folder of that name: as good as a backup held open on Windows.)
        using (Blocked(PathOf("save-1", ".previous.json"), new byte[] { 1 }))
        {
            for (var n = 1; n <= saves; n++) Put("save-1", Lane(1 + n), 10 * n);
            var good = File.ReadAllBytes(PathOf("save-1"));
            Assert.Equal(1 + saves, slots.Open("save-1")!.Clock.Day);
            File.WriteAllText(PathOf("save-1"), "{");
            var shown = Assert.Single(slots.List());
            Assert.Equal((true, (double)saves), (shown.Earlier, shown.Card.Day));
            Assert.Equal(saves, slots.Open(shown)!.Clock.Day);
            File.WriteAllBytes(PathOf("save-1"), good);
        }
        // Once the place is free the next save's predecessor takes it, and nothing is left over.
        File.Delete(PathOf("save-1", ".previous.json"));
        Put("save-1", Lane(8), 60);
        Assert.Equal(["save-1.card.json", "save-1.json", "save-1.previous.json"], Directory.GetFiles(Path.Combine(dir, "saves")).Select(Path.GetFileName).Order(StringComparer.Ordinal));
        File.WriteAllText(PathOf("save-1"), "{");
        Assert.Equal(1 + saves, slots.Open("save-1")!.Clock.Day);
    }

    [Fact]
    public void ADamagedSaveIsKeptAsideWhenThatPlaceIsHeldAndAllGoWithTheSlot()
    {
        Put("save-1", Lane(1));
        using (Blocked(PathOf("save-1", AppSave.DAMAGED), new byte[] { 1 }))
        using (Blocked(PathOf("save-1", ".previous.json"), new byte[] { 1 }))
        {
            Put("save-1", Lane(2), 10);
            Spoil(PathOf("save-1"));
            var spoilt = File.ReadAllBytes(PathOf("save-1"));
            Put("save-1", Lane(3), 20);
            Assert.Contains(Directory.GetFiles(Path.Combine(dir, "saves")), (path) => File.ReadAllBytes(path).AsSpan().SequenceEqual(spoilt));
            File.WriteAllText(PathOf("save-1"), "{");
            Assert.Equal(1, slots.Open("save-1")!.Clock.Day);
            slots.Delete(slots.Find("save-1")!);
            Assert.Empty(Directory.GetFiles(Path.Combine(dir, "saves")));
            Assert.Empty(slots.List());
        }
    }

    [OnWindows]
    public void TheSaveThatWasReplacedIsKeptWhenAnotherProgramHoldsTheBackup()
    {
        Put("save-1", Lane(1));
        Put("save-1", Lane(2), 10);
        using (new FileStream(PathOf("save-1", ".previous.json"), FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Put("save-1", Lane(3), 20);
            File.WriteAllText(PathOf("save-1"), "{");
            Assert.Equal(2, slots.Open("save-1")!.Clock.Day);
        }
    }

    // ---- Unreadable is not damaged

    [Fact]
    public void ASaveAnotherProgramHoldsStaysWhereItIs()
    {
        Put("save-1", Lane(1));
        Put("save-1", Lane(2), 10);
        var before = File.ReadAllBytes(PathOf("save-1"));
        using (Hold(PathOf("save-1"))) Assert.ThrowsAny<IOException>(() => Put("save-1", Lane(3), 20));
        Assert.Equal(before, File.ReadAllBytes(PathOf("save-1")));
        Assert.False(File.Exists(PathOf("save-1", AppSave.DAMAGED)));
        Assert.Equal(2, slots.Open("save-1")!.Clock.Day);
        Assert.DoesNotContain(Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories), (file) => file.EndsWith(".tmp"));
    }

    [Fact]
    public async Task ASaveHeldForAMomentIsWaitedFor()
    {
        Put("save-1", Lane(1));
        var held = Hold(PathOf("save-1"));
        var freed = Task.Run(async () => { await Task.Delay(300); held.Dispose(); });
        Put("save-1", Lane(2), 10);
        await freed;
        Assert.Equal(2, slots.Open("save-1")!.Clock.Day);
        File.Delete(PathOf("save-1"));
        Assert.Equal(1, slots.Open("save-1")!.Clock.Day);
    }

    [Fact]
    public void AHeldSaveIsNeitherShownAsDamagedNorOpenedAsTheOneBefore()
    {
        Put("save-1", Lane(1));
        Put("save-1", Lane(2), 10);
        using (Hold(PathOf("save-1")))
        {
            var slot = slots.Find("save-1")!;
            Assert.Equal((false, false, 2), (slot.Damaged, slot.Earlier, slot.Card.Day));
            Assert.ThrowsAny<IOException>(() => slots.Open("save-1"));
        }
        Assert.Equal(2, slots.Open("save-1")!.Clock.Day);
    }

    // ---- Damage of the same length

    [Fact]
    public void DamageThatKeepsTheLengthNeverTakesTheGoodOnesPlace()
    {
        Put("save-1", Lane(1));
        Put("save-1", Lane(2), 10);
        Spoil(PathOf("save-1"));
        var shown = slots.Find("save-1")!;
        Assert.Equal((true, 1), (shown.Earlier, shown.Card.Day));
        Put("save-1", Lane(3), 20);
        // The new save's own damage: the one before must still be the good first day, not the spoilt second.
        File.WriteAllText(PathOf("save-1"), "{");
        Assert.Equal(1, slots.Open("save-1")!.Clock.Day);
    }

    [Fact]
    public void DamageTheListCouldReadIsStillFoundByTheLoader()
    {
        Put("save-1", Lane(1));
        Put("save-1", Lane(2), 10);
        // (Whole JSON of the same length, and no world.)
        var path = PathOf("save-1");
        File.WriteAllText(path, File.ReadAllText(path).Replace("\"objects\":[", "\"abjects\":["));
        Put("save-1", Lane(3), 20);
        File.WriteAllText(path, "{");
        Assert.Equal(1, slots.Open("save-1")!.Clock.Day);
    }

    // ---- The card and the picture only dress the list

    [Fact]
    public void ASaveIsASuccessWhenOnlyItsCardAndPictureFail()
    {
        // (Two days of the same length: the old card's length still fits the new save.)
        Put("save-1", Lane(4), 0, new byte[] { 1 });
        foreach (var end in new[] { ".card.json", ".png" })
        {
            var kept = File.ReadAllBytes(PathOf("save-1", end));
            using (Blocked(PathOf("save-1", end))) Put("save-1", Lane(5), 10, new byte[] { 2 });
            Assert.Equal(5, slots.Open("save-1")!.Clock.Day);
            Assert.Equal(5, slots.Find("save-1")!.Card.Day);
            Assert.NotEqual(kept, Array.Empty<byte>());
            // The picture is the old day's: better none.
            if (end == ".png") Assert.Null(slots.Find("save-1")!.Thumb);
        }
    }

    /// <summary>The file can be read and not replaced: a folder with something in it stands where the new one must go, and the old bytes come back after.</summary>
    static IDisposable Blocked(string path, byte[]? after = null)
    {
        var old = after ?? File.ReadAllBytes(path);
        File.Delete(path);
        Directory.CreateDirectory(path);
        File.WriteAllText(Path.Combine(path, "x"), "");
        return new After(() => { Directory.Delete(path, true); File.WriteAllBytes(path, old); });
    }

    sealed class After(System.Action then) : IDisposable { public void Dispose() => then(); }

    // ---- Which game a save is of

    [Fact]
    public void AnOldSaveWithoutAGameIsTheSameGameEachTimeItIsOpened()
    {
        var (first, second) = (Lane(1), Lane(2));
        first.Game = second.Game = null;
        Put("save-1", first);
        Put("save-2", second, 10);
        string Of(string id) => SaveSlots.GameOf(slots.Open(id)!);
        Assert.Equal(Of("save-1"), Of("save-1"));
        Assert.NotEqual(Of("save-1"), Of("save-2"));
    }

    [Fact]
    public void TwoWaysOneGameWentKeepAutosavesOfTheirOwn()
    {
        Put("save-1", Lane(1));
        Put("save-2", Lane(5), 10);
        // The one that was gone on with is the game itself; the older one taken up again is another way it went.
        var (older, newer) = (slots.Open("save-1")!, slots.Open("save-2")!);
        Assert.Equal("thisgame", newer.Game);
        Assert.NotEqual("thisgame", SaveSlots.GameOf(older));
        // Taken up a second time it is that same other way, not a third.
        Assert.Equal(older.Game, slots.Open("save-1")!.Game);
        // And its own latest day goes on being it.
        Put(slots.NextAuto(older.Game!), older, 20);
        Assert.Equal(older.Game, slots.Open(slots.Newest()!.Id)!.Game);
    }

    [Fact]
    public void EachGameHasAQuickSaveAndTheOldSharedOneIsAskedAbout()
    {
        AppSave.WriteSave(dir, TextOf(Lane(9)));
        // In the game it is of, the old one is simply the quick save; in another it is that other game's.
        Assert.Equal((SaveSlots.QUICK, false), (slots.QuickFor("thisgame", out var other)!.Id, other));
        Assert.Equal((SaveSlots.QUICK, true), (slots.QuickFor("othergame", out other)!.Id, other));
        // Both games save twice: neither touches the other's, nor the old one.
        foreach (var (game, day) in new[] { ("thisgame", 10), ("othergame", 20), ("othergame", 21) })
        {
            var world = Lane(day);
            world.Game = game;
            Put(SaveSlots.QuickOf(game), world, day);
        }
        Assert.Equal((10d, false), (slots.Open(slots.QuickFor("thisgame", out other)!.Id)!.Clock.Day, other));
        Assert.Equal((21d, false), (slots.Open(slots.QuickFor("othergame", out other)!.Id)!.Clock.Day, other));
        Assert.Equal(9, slots.Open(SaveSlots.QUICK)!.Clock.Day);
        Assert.All(slots.List(), (slot) => Assert.Equal("Quick save", slot.Label));
        Assert.Null(new SaveSlots(Path.Combine(dir, "nobody")).QuickFor("thisgame", out other));
    }

    // ---- Two copies of the game

    [Fact]
    public async Task TwoCopiesOfTheGameNeverWriteTheSameSave()
    {
        var copies = new[] { new SaveSlots(dir), new SaveSlots(dir), new SaveSlots(dir) };
        var text = TextOf(Lane(2));
        var card = SaveSlots.Describe(Lane(2), Start);
        var ids = await Task.WhenAll(copies.SelectMany((copy) => Enumerable.Range(0, 4).Select((_) => Task.Run(() => copy.WriteNew(text, card)))));
        Assert.Equal(12, ids.Distinct().Count());
        Assert.All(slots.List(), (slot) => Assert.False(slot.Damaged || slot.Earlier));
    }
}

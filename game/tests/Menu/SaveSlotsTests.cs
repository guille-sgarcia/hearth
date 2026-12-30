using System;
using System.IO;
using System.Linq;
using System.Text;
using Hearth.Core.Menu;
using Hearth.Core.Sim;
using Xunit;

namespace Hearth.Core.Tests.Menu;

public sealed class SaveSlotsTests : IDisposable
{
    readonly string dir = Path.Combine(Path.GetTempPath(), "hearth-slots-" + Guid.NewGuid().ToString("N"));
    readonly SaveSlots slots;
    static readonly DateTime Start = new(2026, 5, 1, 9, 0, 0, DateTimeKind.Utc);

    public SaveSlotsTests() => slots = new SaveSlots(dir);
    public void Dispose() { if (Directory.Exists(dir)) Directory.Delete(dir, true); }

    static World Lane(double day = 1, double minute = 600)
    {
        var world = Worlds.CreateLane(7);
        (world.Clock.Day, world.Clock.Minute) = (day, minute);
        return world;
    }

    void Put(string id, World world, int minutesLater = 0, string title = "", byte[]? thumb = null)
    {
        var at = Start.AddMinutes(minutesLater);
        slots.Write(id, SaveFormat.SaveWorld(world, at.ToString("o")), SaveSlots.Describe(world, at) with { Title = title }, thumb);
    }

    string PathOf(string id) => Path.Combine(dir, "saves", id + ".json");

    [Fact]
    public void ANewFolderHasNothingToContinue()
    {
        Assert.Empty(slots.List());
        Assert.Null(slots.Newest());
        Assert.Null(slots.Open("save-1"));
    }

    [Fact]
    public void ASlotShowsWhoWhenAndItsPicture()
    {
        Put(slots.NewId(), Lane(5, 1230), title: "Before the move", thumb: new byte[] { 1, 2, 3 });
        var slot = Assert.Single(slots.List());
        Assert.Equal(("save-1", SaveKind.Named, "Before the move"), (slot.Id, slot.Kind, slot.Label));
        Assert.Equal((5, 1230), (slot.Card.Day, slot.Card.Minute));
        Assert.Equal("Mira Ellison", slot.Card.Person);
        Assert.NotEmpty(slot.Card.Household);
        Assert.NotEmpty(slot.Card.Date);
        Assert.Equal(new byte[] { 1, 2, 3 }, File.ReadAllBytes(slot.Thumb!));
        Assert.False(slot.Damaged);
        Assert.Equal("save-2", slots.NewId());
        Assert.Equal(5, slots.Open(slot.Id)!.Clock.Day);
    }

    [Fact]
    public void AnOldSingleSaveIsFoundAndSaysTheSameAsItsWorld()
    {
        var world = Lane(3, 700);
        AppSave.WriteSave(dir, SaveFormat.SaveWorld(world, Start.ToString("o")));
        var slot = Assert.Single(slots.List());
        Assert.Equal((SaveSlots.QUICK, SaveKind.Quick, "Quick save"), (slot.Id, slot.Kind, slot.Label));
        // Read out of its text, the card is what the world would have said of itself.
        Assert.Equal(SaveSlots.Describe(world, Start) with { Bytes = slot.Card.Bytes, SavedAt = slot.Card.SavedAt, Game = slot.Card.Game }, slot.Card);
        Assert.Equal(Start, slot.SavedAt);
        Assert.Equal(3, slots.Open(SaveSlots.QUICK)!.Clock.Day);
    }

    [Fact]
    public void TheNewestThatReadsIsTheOneToContinue()
    {
        Put("save-1", Lane(1), 0);
        Put(SaveSlots.QUICK, Lane(2), 10);
        Put("auto-1", Lane(3), 20);
        Assert.Equal(new[] { "auto-1", SaveSlots.QUICK, "save-1" }, slots.List().Select((s) => s.Id));
        File.WriteAllText(PathOf("auto-1"), "{\"schemaVersion\":2,\"wor");
        Assert.Equal(SaveSlots.QUICK, slots.Newest()!.Id);
        Assert.True(slots.Find("auto-1")!.Damaged);
        Assert.Throws<InvalidDataException>(() => slots.Open("auto-1"));
    }

    [Theory]
    [InlineData("half")]
    [InlineData("empty")]
    [InlineData("zeros")]
    [InlineData("gone")]
    [InlineData("other")]
    public void ADamagedSaveFallsBackToTheOneBefore(string harm)
    {
        Put("save-1", Lane(1), 0, "Mine");
        Put("save-1", Lane(2), 10, "Mine");
        var path = PathOf("save-1");
        var data = File.ReadAllBytes(path);
        switch (harm)
        {
            case "half": File.WriteAllBytes(path, data[..(data.Length / 2)]); break;
            case "empty": File.WriteAllBytes(path, Array.Empty<byte>()); break;
            case "zeros": File.WriteAllBytes(path, new byte[data.Length]); break;
            // (The power went between the two renames.)
            case "gone": File.Delete(path); break;
            case "other": File.WriteAllText(path, "{\"a\":1}"); break;
        }
        var slot = Assert.Single(slots.List());
        Assert.True(slot.Earlier);
        Assert.False(slot.Damaged);
        Assert.Equal((1, "Mine"), (slot.Card.Day, slot.Label));
        string? said = null;
        Assert.Equal(1, slots.Open("save-1", (line) => said = line)!.Clock.Day);
        if (harm != "gone") Assert.NotNull(said);
        // Opened, the slot still stands, and saving in it again is an ordinary save.
        Assert.Equal((1, "Mine"), (slots.Find("save-1")!.Card.Day, slots.Find("save-1")!.Label));
        Put("save-1", Lane(3), 20);
        Assert.Equal((3, false), (slots.Find("save-1")!.Card.Day, slots.Find("save-1")!.Earlier));
    }

    [Fact]
    public void ADamagedSaveNeverPushesTheGoodOneOut()
    {
        Put("save-1", Lane(1), 0);
        Put("save-1", Lane(2), 10);
        File.WriteAllText(PathOf("save-1"), "{");
        Put("save-1", Lane(3), 20);
        Assert.Equal(3, slots.Open("save-1")!.Clock.Day);
        File.WriteAllText(PathOf("save-1"), "{");
        Assert.Equal(1, slots.Open("save-1")!.Clock.Day);
    }

    [Fact]
    public void AHalfWrittenTemporaryFileIsPassedOverAndNoneIsLeft()
    {
        Put("save-1", Lane(1));
        File.WriteAllText(PathOf("save-1") + ".0123.tmp", "{\"schema");
        Assert.Single(slots.List());
        File.Delete(PathOf("save-1") + ".0123.tmp");
        Put("save-1", Lane(2));
        Assert.DoesNotContain(Directory.EnumerateFiles(Path.Combine(dir, "saves")), (f) => f.EndsWith(".tmp"));
    }

    [Fact]
    public void ABackupThatCannotBeReplacedDoesNotUndoTheSave()
    {
        Put("save-1", Lane(1));
        // A folder in the way of the one before, which changes last: by then the new day stands.
        Directory.CreateDirectory(PathOf("save-1").Replace(".json", ".previous.json"));
        File.WriteAllText(Path.Combine(PathOf("save-1").Replace(".json", ".previous.json"), "x"), "");
        Put("save-1", Lane(2));
        Assert.Equal(2, slots.Open("save-1")!.Clock.Day);
        Assert.Empty(Directory.GetFiles(Path.Combine(dir, "saves"), "*.tmp"));
    }

    [Fact]
    public void AStaleOrBrokenCardIsReadAgainFromTheSave()
    {
        Put("save-1", Lane(4), title: "Kept");
        var card = Path.Combine(dir, "saves", "save-1.card.json");
        File.WriteAllText(card, File.ReadAllText(card).Replace("\"day\": 4", "\"day\": 9").Replace("\"bytes\": ", "\"bytes\": 1"));
        Assert.Equal((4, "Kept"), (slots.Find("save-1")!.Card.Day, slots.Find("save-1")!.Label));
        foreach (var broken in new[] { "", "{", "null", "[]", "{\"title\":null,\"household\":null}" })
        {
            File.WriteAllText(card, broken);
            Assert.Equal(4, slots.Find("save-1")!.Card.Day);
        }
    }

    [Fact]
    public void AutosavesGoRoundAndNeverTouchTheNamedOnes()
    {
        Put("save-1", Lane(1), 0);
        for (var n = 1; n <= 5; n++) Put(slots.NextAuto("ash1"), Lane(n + 1), n * 10);
        var autos = slots.List().Where((s) => s.Kind == SaveKind.Auto).ToList();
        Assert.Equal(new double[] { 6, 5, 4 }, autos.Select((s) => s.Card.Day));
        Assert.Equal(1, slots.Find("save-1")!.Card.Day);
        File.WriteAllText(PathOf(autos[0].Id), "");
        File.Delete(PathOf(autos[0].Id).Replace(".json", ".previous.json"));
        Assert.Equal(autos[0].Id, slots.NextAuto("ash1"));
    }

    [Fact]
    public void EachGameKeepsAutosavesOfItsOwn()
    {
        // (One from before games had names, too.)
        Put("auto-1", Lane(9), 0);
        var (first, second) = (Lane(), Lane());
        Assert.NotEqual(SaveSlots.GameOf(first), SaveSlots.GameOf(second));
        void Auto(World world, double day, int at) { world.Clock.Day = day; Put(slots.NextAuto(SaveSlots.GameOf(world)), world, at); }
        for (var n = 1; n <= 2; n++) Auto(first, n, n);
        for (var n = 1; n <= 6; n++) Auto(second, 20 + n, 10 + n);
        Assert.Equal(new double[] { 26, 25, 24, 2, 1, 9 }, slots.List().Select((s) => s.Card.Day));
        Assert.All(slots.List(), (s) => Assert.Equal(SaveKind.Auto, s.Kind));
        // Taken up again from its save, it is the same game still.
        var again = slots.Open(slots.List().First((s) => s.Card.Day == 2).Id)!;
        Assert.Equal(first.Game, again.Game);
        Auto(again, 3, 30);
        Assert.Equal(new double[] { 3, 26, 25, 24, 2, 1, 9 }, slots.List().Select((s) => s.Card.Day));
    }

    [Theory]
    [InlineData("../../save"), InlineData("A B"), InlineData(""), InlineData("x")]
    public void AGameNamedOddlyIsNamedAgain(string name)
    {
        var world = Lane();
        world.Game = name;
        world = SaveFormat.LoadWorld(SaveFormat.SaveWorld(world));
        Assert.NotEqual(name, SaveSlots.GameOf(world));
        Assert.StartsWith("auto-", slots.NextAuto(SaveSlots.GameOf(world)));
    }

    [Fact]
    public void ASlotCanBeRenamedAndRemoved()
    {
        Put("save-1", Lane(1), thumb: new byte[] { 1 });
        Put("save-1", Lane(2), thumb: new byte[] { 1 });
        slots.Rename(slots.Find("save-1")!, "  The \n new\tname ");
        Assert.Equal(("The new name", 2), (slots.Find("save-1")!.Label, slots.Find("save-1")!.Card.Day));
        slots.Delete(slots.Find("save-1")!);
        Assert.Empty(slots.List());
        Assert.Empty(Directory.EnumerateFiles(Path.Combine(dir, "saves")));
    }

    [Theory]
    [InlineData("../save")]
    [InlineData("")]
    [InlineData("a/b")]
    [InlineData("A")]
    public void AnIdIsOnlyEverAFileOfOurs(string id)
    {
        Assert.Throws<ArgumentException>(() => slots.Write(id, "{}", new SaveCard()));
        Assert.Throws<ArgumentException>(() => slots.Delete(new SaveSlot(id, SaveKind.Named, new SaveCard(), false, false, null, default)));
    }

    [Theory]
    [InlineData(-5, "just now")]
    [InlineData(1, "1 minute ago")]
    [InlineData(59, "59 minutes ago")]
    [InlineData(150, "2 hours ago")]
    [InlineData(1500, "yesterday")]
    [InlineData(1440 * 12, "12 days ago")]
    public void HowLongAgoIsSaidInWords(int minutes, string said) => Assert.Equal(said, SaveSlots.Ago(Start, Start.AddMinutes(minutes)));

    [Fact]
    public void TheFileOnDiskIsTheSaveItself()
    {
        var world = Lane(2);
        Put("save-1", world, 0);
        Assert.Equal(SaveCheck.Seal(SaveFormat.SaveWorld(world, Start.ToString("o"))), File.ReadAllText(PathOf("save-1"), Encoding.UTF8));
    }
}

using System.Collections.Generic;
using Hearth.Core.Sim;
using Hearth.Core.Sim.Look;
using Xunit;

namespace Hearth.Core.Tests.Sim;

/// <summary>The creator's saved looks kept in the save slot (the world's <c>looks</c>) as well as on disk.</summary>
public class LooksInSaveTests
{
    const string LIBRARY = "{\"version\":1,\"entries\":[{\"id\":\"a\",\"name\":\"Ada for the wedding\"}]}";

    [Fact]
    public void TheLibraryRidesInTheSaveAndAnOldSaveHasNone()
    {
        var world = Worlds.CreateWorld(3);
        var old = SaveFormat.SaveWorld(world, "2026-12-20T00:00:00.000Z");
        Assert.DoesNotContain("\"looks\"", old);
        Assert.Null(SaveFormat.LoadWorld(old).Looks);

        world.Looks = LIBRARY;
        var saved = SaveFormat.SaveWorld(world, "2026-12-20T00:00:00.000Z");
        Assert.Equal(LIBRARY, SaveFormat.LoadWorld(saved).Looks);
        // (The TypeScript's saves never had it.)
        Assert.DoesNotContain("\"looks\"", SaveFormat.SaveWorld(world, "2026-12-20T00:00:00.000Z", typeScriptOnly: true));
    }

    sealed class Memory : ILibraryStore
    {
        public string? Text;
        public string? Read() => Text;
        public void Write(string text) => Text = text;
    }

    [Fact]
    public void TheSlotStoreReadsTheSaveFirstAndWritesBoth()
    {
        var file = new Memory { Text = "file" };
        var kept = new List<string>();
        var none = new SlotLibraryStore(file, null, kept.Add);
        Assert.Equal("file", none.Read());
        var store = new SlotLibraryStore(file, "slot", kept.Add);
        Assert.Equal("slot", store.Read());
        store.Write("new");
        Assert.Equal("new", store.Read());
        Assert.Equal("new", file.Text);
        Assert.Equal(new[] { "new" }, kept);
    }

    [Fact]
    public void SavedLooksGoThroughTheLibraryIntoTheSlot()
    {
        var world = Worlds.CreateWorld(3);
        var store = new SlotLibraryStore(new Memory(), world.Looks, (text) => world.Looks = text);
        var look = Hearth.Core.Creator.CreatorDraft.FreshLook("feminine", 11);
        LookLibrary.SaveToLibrary(store, SavedLook.Person("Gran Edie", look, "Edie Marsh"), new System.DateTimeOffset(2026, 12, 20, 9, 0, 0, System.TimeSpan.Zero));
        Assert.NotNull(world.Looks);
        var loaded = SaveFormat.LoadWorld(SaveFormat.SaveWorld(world, "2026-12-20T00:00:00.000Z"));
        var again = new SlotLibraryStore(new Memory(), loaded.Looks, (_) => { });
        Assert.Contains("Gran Edie", again.Read());
    }
}

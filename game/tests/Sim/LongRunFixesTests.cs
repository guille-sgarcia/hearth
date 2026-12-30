using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Sim;
using Xunit;

namespace Hearth.Core.Tests.Sim;

/// <summary>Faults that twenty casts left running for a month turned up, each on its own.</summary>
[Collection("Walk field")]
public class LongRunFixesTests
{
    static World Copy(World w) => SaveFormat.LoadWorld(SaveFormat.SaveWorld(w, "x"));
    static Agent P(World w, string id) => w.Agents.First((a) => a.Id == id);

    static World Lane()
    {
        var w = Worlds.CreateLane(5);
        Life.Ensure(w);
        return w;
    }

    [Fact]
    public void WhoeverIsGoneIsGoneFromTheOddsAndEndsTooAsALoadWouldHaveIt()
    {
        var w = Lane();
        var works = w.Life!.Works ??= new WorksState();
        works.Repairs.Add(new Repair { Id = "job-9", HomeId = "orchard", For = "hugo", Label = "sink", Marks = 5, Until = 9e6 });
        works.Table["orchard"] = "fine";
        (w.Life.Purse ??= new HomeBook()).Had["orchard:treat"] = 1;
        w.Life.Renovations = new() { new Renovation { House = "moss-house", After = 2, Seen = { "hugo", "nia" } } };
        Director.StateOf(w).Later.Add(new StoryLater { Id = "s1", Kind = "records", Answer = "ask", Me = "nia", Other = "hugo", Due = 9e6 });
        Passing.Die(w, P(w, "hugo"));
        Assert.Empty(works.Repairs);
        Assert.False(works.Table.ContainsKey("orchard"));
        Assert.Equal(new[] { "nia" }, w.Life.Renovations[0].Seen);
        Assert.Empty(w.Life.Story!.Later);
        Assert.Null(Soak.Difference(SaveFormat.SaveWorld(w, "x"), SaveFormat.SaveWorld(Copy(w), "x")));
    }

    [Fact]
    public void AGiftIsOffEverybodysOwnFigureAtOnce()
    {
        var w = Lane();
        var (mira, jonah) = (P(w, "mira"), P(w, "jonah"));
        SocialModel.Nudge(w, "nia", "mira", ("friendship", 70), ("familiarity", 60), ("trust", 60));
        var before = mira.Money;
        Life.OnAccepted(w, mira, P(w, "nia"), "gift");
        var purse = w.Economy.Households.First((home) => home.Id == "ash").Marks;
        Assert.True(purse < before);
        Assert.Equal((purse, purse), (mira.Money, jonah.Money));
    }

    [Fact]
    public void AShutCounterIsNotStoodAtAllNight()
    {
        var w = Lane();
        var nia = P(w, "nia");
        (nia.X, nia.Z, nia.Action, nia.Channels) = (25.6, 11.15, null, null);
        (nia.Needs.Purpose, nia.Needs.Energy, nia.Needs.Hunger) = (0, 86, 80);
        foreach (var minute in new[] { 30, 120, 240 })
        {
            w.Clock.Minute = minute;
            for (var i = 0; i < 12; i++) Assert.NotEqual("green-counter", Decisions.ChooseIntent(w, nia).ObjectId);
        }
    }

    [Fact]
    public void ALineThatGathersSeveralIsReadBackAsItself()
    {
        var w = Lane();
        var first = Journal.Note(w, "visit", 20, "Nia called at Ash House, and Mira asked them in", "mira", "nia")!;
        w.Life!.Journal!.Days.Add(new JournalDay
        {
            Day = 1, Household = "ash",
            Lines = { new JournalEntry { Id = first.Id, Day = 1, Minute = 900, Kind = "visit", Text = "Nia and Ren came by Ash House.", Who = new() { "mira", "nia", "ren" }, Weight = 20, Of = new() { first.Id, "j99" } } },
        });
        Assert.Equal("Nia and Ren came by Ash House.", Copy(w).Life!.Journal!.Days[^1].Lines[0].Text);
    }
}

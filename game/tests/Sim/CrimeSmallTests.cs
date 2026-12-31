using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Sim;
using Xunit;
using Xunit.Abstractions;

namespace Hearth.Core.Tests.Sim;

/// <summary>The small cases (core/Sim/Crime: Scrapes, Settling, SmallWork): each out of something that is truly so, settled by the same evidence as a big one, and gone when they are turned off.</summary>
public class CrimeSmallTests
{
    readonly ITestOutputHelper output;
    public CrimeSmallTests(ITestOutputHelper output) => this.output = output;

    const string TOWN = Crime.TOWN;
    static Agent P(World world, string id) => CrimeSample.P(world, id);
    static CrimeState S(World world) => world.Life!.Crime!;

    static World Lane(double seed = 7)
    {
        var world = CrimeSample.Lane(seed);
        Crime.SetDark(world, "off");
        Crime.SetPetty(world, true);
        return world;
    }

    static void Put(World world, string id, double x, double z)
    {
        var agent = P(world, id);
        Actions.CancelAction(world, agent);
        (agent.X, agent.Z, agent.Story) = (x, z, 0);
    }

    static void Marks(World world, string id, double to) => Life.Spend(world, P(world, id), Life.PurseOf(world, P(world, id)) - to);

    /// <summary>Everybody but these two is far off, and Soren (idle, and short) is alone in Hugo's house. The clock goes on until he has done it, or for a month.</summary>
    static (World World, Case? Case) Alone(string who, string where, double purse, string[] traits)
    {
        var world = Lane();
        foreach (var agent in world.Agents) Put(world, agent.Id, 25, 0);
        var thief = P(world, who);
        thief.Life!.Traits = traits.ToList();
        Marks(world, who, purse);
        Marks(world, where, 200);
        var door = Households.DoorStep(P(world, where).HomeChunkId)!.Value;
        var chunk = Layout.StructureById(P(world, where).HomeChunkId)!;
        foreach (var at in new[] { ((chunk.MinX + chunk.MaxX) / 2, (chunk.MinZ + chunk.MaxZ) / 2) }) Put(world, who, at.Item1, at.Item2);
        S(world).SmallAt = -10000;
        for (var n = 0; n < 48 * 30 && S(world).Cases.Count == 0; n++)
        {
            world.Clock.Minute = 600 + n % 16 * 30;
            if (n % 16 == 15) world.Clock.Day += 1;
            Trail.Minute(world, S(world), Life.Now(world));
            Scrapes.HalfHour(world, S(world), Life.Now(world));
        }
        return (world, S(world).Cases.Find((item) => item.Doer == who));
    }

    [Fact]
    public void SomebodyShortOfMoneyTakesItAndItIsTrulyGone()
    {
        var (world, item) = Alone("soren", "hugo", 8, new[] { "lazy", "jealous" });
        Assert.NotNull(item);
        Assert.Equal("theft", item!.Kind);
        output.WriteLine(Crime.Title(world, item));
        Assert.True(Life.PurseOf(world, P(world, "soren")) > 8 || item.What!.Contains("from") && !item.What.Contains("marks"));
        if (item.What!.Contains("marks")) Assert.Equal(200 - item.Marks!.Value, Life.PurseOf(world, P(world, "hugo")));
        Assert.All(S(world).Clues, (clue) => Assert.NotEqual("", clue.Source));
    }

    [Theory]
    [InlineData(200, "lazy")]
    [InlineData(8, "generous")]
    public void NobodyTakesAnythingWithoutTheNeedAndTheNature(double purse, string trait)
    {
        var (_, item) = Alone("soren", "hugo", purse, new[] { trait });
        Assert.NotEqual("theft", item?.Kind);
    }

    /// <summary>A theft as it is left, told to the police.</summary>
    static (World World, Case Case) Stolen()
    {
        var (world, item) = Alone("soren", "hugo", 8, new[] { "lazy", "jealous" });
        Crime.Reported(world, item!, "hugo");
        return (world, item!);
    }

    [Fact]
    public void ItTakesSomethingInHandToSettleIt()
    {
        var (world, item) = Stolen();
        Assert.Equal("Soren is not a suspect", Settling.May(world, item.Id, "soren", "word", TOWN));
        Assert.Null(Detecting.Name(world, item.Id, "soren", TOWN));
        Assert.Equal("Nothing points at Soren by name yet", Settling.May(world, item.Id, "soren", "word", TOWN));
        Assert.Equal("open", item.State);
    }

    [Fact]
    public void TheConstableWorksItOutFromTheFileAndItIsMadeGood()
    {
        var (world, item) = Stolen();
        for (var n = 0; n < 60 && item.State == "open"; n++)
        {
            if (Crime.File(world, item.Id) is not { } file || SmallWork.Leads(world, file, TOWN).FirstOrDefault() is not { } lead) break;
            output.WriteLine($"{lead.Task} {lead.Target} {lead.Topic}");
            Casework.Do(world, item.Id, lead, Sleuth.Town, TOWN);
            // (An hour between things; the next day, others have come home.)
            world.Clock.Minute = Math.Min(1200, world.Clock.Minute + 20);
        }
        Assert.Equal("solved", item.State);
        Assert.Equal("guilty", item.Suspects.Find((row) => row.Who == "soren")?.State);
        if (item.Settled == "amends" && item.What!.Contains("marks")) Assert.Equal(200, Life.PurseOf(world, P(world, "hugo")));
        // Hugo knows now who it was; nobody sits in a cell for it.
        Assert.Contains(P(world, "hugo").Memory, (memory) => memory.Kind == "robbed" && memory.About == "soren");
        Assert.Empty(S(world).Custody);
    }

    [Fact]
    public void WhoeverHasNothingToDoWithItSaysSoAndIsLeftAloneUntilThereIsMore()
    {
        var (world, item) = Stolen();
        Crime.Leave(world, new Clue { CaseId = item.Id, Kind = "seen", Shows = "chance", Strength = 0.9, Points = "adele", Maker = "adele", Holder = "mira", Source = "sight", Text = "I saw Adele there", Place = item.Place });
        Detecting.Ask(world, item.Id, "mira", TOWN, "saw", "calm", 1);
        Detecting.Name(world, item.Id, "adele", TOWN);
        Assert.Contains("says it was not them", Settling.Do(world, item.Id, "adele", "word", TOWN));
        Assert.Equal("open", item.State);
        Assert.Contains("something more", Settling.May(world, item.Id, "adele", "word", TOWN));
    }

    [Fact]
    public void NobodySettlesItWithTheirOwnHousehold()
    {
        var (world, item) = Stolen();
        Crime.Leave(world, new Clue { CaseId = item.Id, Kind = "seen", Shows = "chance", Strength = 0.9, Points = "soren", Maker = "soren", Holder = "mira", Source = "sight", Text = "I saw Soren there", Place = item.Place });
        Detecting.Ask(world, item.Id, "mira", TOWN, "saw", "calm", 1);
        Detecting.Name(world, item.Id, "soren", TOWN);
        Life.Relocate(world, P(world, "nia"), P(world, "soren").HouseholdId);
        Assert.Contains("one of their own", Settling.May(world, item.Id, "soren", "word", "nia"));
        Assert.Null(Settling.May(world, item.Id, "soren", "word", "ren"));
    }

    [Fact]
    public void ALostThingIsLookedForAndHandedBack()
    {
        var world = Lane();
        var item = Crime.Happened(world, "lost", "cinder-green", 30, 10, 0, "nia", null, "Nia's purse");
        item.Marks = 6;
        var had = Life.PurseOf(world, P(world, "nia"));
        Crime.Leave(world, new Clue { CaseId = item.Id, Kind = "thing", Strength = 0.85, Source = "deed", Text = "Nia's purse, in the grass", Place = "cinder-green", Spot = "cinder-green/ground" });
        Crime.Reported(world, item, "nia");
        Assert.Equal("It has not been found yet", Settling.Return(world, item.Id, TOWN));
        Assert.Single(Detecting.Search(world, item.Id, "cinder-green/ground", TOWN, 25, 0.2).Found);
        Assert.Null(Settling.Return(world, item.Id, TOWN));
        Assert.Equal(had + 6, Life.PurseOf(world, P(world, "nia")));
        Assert.Equal("returned", Crime.File(world, item.Id)!.Settled);
        Assert.Equal("Lost: Nia's purse", Crime.File(world, item.Id)!.Title);
    }

    [Fact]
    public void ACadetIsGivenLostThingsAndAConstableTheRest()
    {
        var world = Lane();
        world.Town!.Costs = true;
        PoliceDay.Register(world);
        var me = world.Agents.First((agent) => agent.Role == "player");
        Careers.TakeOn(world, me, Careers.Police);
        var lost = Crime.Happened(world, "lost", "cinder-green", 30, 10, 0, "nia", null, "Nia's keys");
        var noise = Crime.Happened(world, "noise", "birch-house", 0, 5, 0, "hugo", "adele", "music from Birch House");
        Crime.Reported(world, lost, "nia");
        Crime.Reported(world, noise, "hugo");
        List<string> Board() => Crime.Files(world).SelectMany((file) => SmallWork.Choices(world, me, file)).Where((row) => !row.Choice.NoteOnly).Select((row) => row.File).Distinct().ToList();
        Assert.Equal(new[] { lost.Id }, Board());
        Careers.StepUp(world, me);
        Assert.Equal(new[] { lost.Id, noise.Id }.OrderBy((id) => id), Board().OrderBy((id) => id));
    }

    [Fact]
    public void TurningThemOffLeavesNothingOfThem()
    {
        var (world, item) = Stolen();
        Settling.Do(world, item.Id, "soren", "word", TOWN);
        Crime.SetPetty(world, false);
        Assert.Empty(S(world).Cases);
        Assert.Empty(S(world).Clues);
        Assert.DoesNotContain(world.Agents.SelectMany((agent) => agent.Memory), (memory) => (memory.Kind ?? "").StartsWith("petty_", StringComparison.Ordinal));
        Assert.DoesNotContain(world.Agents.SelectMany((agent) => agent.Life!.Moodlets), (moodlet) => moodlet.Id.StartsWith("petty:", StringComparison.Ordinal));
    }

    [Fact]
    public void ASmallCaseIsSavedAsItStands()
    {
        var (world, item) = Stolen();
        Detecting.Name(world, item.Id, "soren", TOWN);
        item.Suspects[0].Denied = 31;
        var text = SaveFormat.SaveWorld(world, "x");
        var back = SaveFormat.LoadWorld(text);
        Assert.Null(Soak.Difference(text, SaveFormat.SaveWorld(back, "x")));
        Assert.Equal(item.Marks, back.Life!.Crime!.Cases[0].Marks);
        Assert.Equal(31, back.Life.Crime.Cases[0].Suspects[0].Denied);
    }

    [Fact]
    public void NoChildEverHasAPartInIt()
    {
        var world = Lane();
        foreach (var agent in world.Agents.Where((agent) => agent.Role != "player")) { agent.Life!.Traits = new() { "hot-headed", "lazy", "bookish" }; Marks(world, agent.Id, 25); agent.Needs.Energy = 30; }
        var young = world.Agents.First((agent) => agent.Role != "player");
        young.Life!.Stage = "child";
        young.Life.Years = 8;
        for (var n = 0; n < 48 * 40; n++)
        {
            world.Clock.Minute = n % 48 * 30;
            if (n % 48 == 47) world.Clock.Day += 1;
            S(world).SmallAt = -10000;
            Trail.Minute(world, S(world), Life.Now(world));
            Scrapes.Minute(world, S(world), Life.Now(world));
            Scrapes.HalfHour(world, S(world), Life.Now(world));
        }
        output.WriteLine($"{S(world).Cases.Count} cases");
        if (Grown.Is(young)) return;
        Assert.DoesNotContain(S(world).Cases, (item) => item.Doer == young.Id || item.Victim == young.Id || item.ReportedBy == young.Id);
        Assert.DoesNotContain(S(world).Clues, (clue) => clue.Holder == young.Id || clue.Points == young.Id);
    }
}

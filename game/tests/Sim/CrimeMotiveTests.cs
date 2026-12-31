using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Sim;
using Xunit;
using Xunit.Abstractions;

namespace Hearth.Core.Tests.Sim;

/// <summary>Motive and sworn enemies (core/Sim/Crime/Brooding): from true causes only, over days, by nature, and with a way back.</summary>
public class CrimeMotiveTests
{
    readonly ITestOutputHelper output;
    public CrimeMotiveTests(ITestOutputHelper output) => this.output = output;

    static Agent P(World world, string id) => CrimeSample.P(world, id);

    internal static World Lane(string dark = "everyone", double seed = 7)
    {
        var world = CrimeSample.Lane(seed);
        Assert.True(Crime.SetDark(world, dark));
        return world;
    }

    internal static void Nature(World world, string id, params string[] traits) => P(world, id).Life!.Traits = traits.ToList();

    /// <summary>These two have been enemies this many days.</summary>
    internal static PairBond Feud(World world, string a, string b, double days)
    {
        foreach (var (from, to) in new[] { (a, b), (b, a) })
        {
            var row = SocialModel.Feelings(world, from, to);
            (row.Resentment, row.Friendship, row.Trust, row.Familiarity) = (88, 4, 4, 60);
        }
        var (lo, hi) = Hearth.Core.Sim.Relationships.PairKey(a, b);
        var bond = Life.BondOf(world, a, b);
        if (bond == null) world.Life!.Bonds.Add(bond = new PairBond { A = lo, B = hi, Stage = "acquaintance" });
        (bond.Feud, bond.EnemiesSince) = ("enemies", Life.Now(world) - days * 1440);
        return bond;
    }

    /// <summary>One was with the other, who has just been seen kissing a third.</summary>
    internal static void Cheated(World world, string me, string partner, string other)
    {
        foreach (var id in new[] { me, partner, other }) P(world, id).AgeYears = 32;
        Life.Couple(world, P(world, me), P(world, partner), "dating");
        Reactions.Jealous(world, P(world, me), P(world, partner), P(world, other), true, true, null);
        foreach (var id in new[] { partner, other }) SocialModel.Feelings(world, me, id).Resentment = 80;
    }

    /// <summary>Brooding alone, for so many days: the lane itself stands still.</summary>
    static void Brood(World world, double days)
    {
        for (var i = 0; i < days * 4; i++)
        {
            world.Clock.Minute += 360;
            if (world.Clock.Minute >= 1440) (world.Clock.Minute, world.Clock.Day) = (world.Clock.Minute - 1440, world.Clock.Day + 1);
            foreach (var agent in world.Agents) Memories.FadeMemories(agent, 360);
            Brooding.Step(world, Crime.StateOf(world));
        }
    }

    [Fact]
    public void NobodyHasAMotiveWithoutAWrong()
    {
        var world = Lane();
        // Everybody hates everybody, and nothing has ever happened between them.
        foreach (var row in world.Society.Feelings) (row.Resentment, row.Friendship) = (100, 1);
        foreach (var agent in world.Agents) agent.Memory.Clear();
        Brood(world, 3);
        Assert.Empty(world.Life!.Crime!.Grudges);
        // A flirt is not a betrayal, a refusal is not a wrong.
        Life.Couple(world, P(world, "maren"), P(world, "soren"), "dating");
        Reactions.Jealous(world, P(world, "maren"), P(world, "soren"), P(world, "tess"), false, true, null);
        Life.Remember(world, P(world, "maren"), "proposal_refused", "Soren turned down Maren's proposal", "soren", -0.9, 95);
        Life.Remember(world, P(world, "maren"), "date_refused", "Hugo would rather stay friends", "hugo", -0.9, 95);
        foreach (var by in new[] { "soren", "tess", "hugo" }) Assert.True(Brooding.Level(world, P(world, "maren"), by).Level < 14);
    }

    [Fact]
    public void BeingCheatedOnGrowsOverDaysAndFadesAgain()
    {
        var world = Lane();
        Nature(world, "maren", "jealous", "grudge-holder");
        Cheated(world, "maren", "soren", "tess");
        Brood(world, 0.25);
        var first = Brooding.GrudgeOf(world, "maren", "soren")!.Heat;
        Assert.InRange(first, 1, 20);
        var text = Brooding.GrudgeOf(world, "maren", "soren")!.Text;
        var heat = new List<double>();
        for (var day = 0; day < 110; day++) { if (day == 60) foreach (var bond in world.Life!.Bonds) (bond.Feud, bond.Sworn) = ("", null); /* (as on a living lane by then) */ Brood(world, 1); heat.Add(Brooding.GrudgeOf(world, "maren", "soren")?.Heat ?? 0); }
        output.WriteLine(string.Join(" ", heat.Select((h) => h.ToString("0"))));
        Assert.True(heat.Max() >= Brooding.RESOLVED && heat.IndexOf(heat.Max()) >= 2, "it takes days, and gets there");
        Assert.True(heat[^1] < Brooding.SHOWS, "and time wears it down");
        Assert.True(heat[20] > Brooding.SHOWS, "but not in a week or two: it was a real wrong");
        // The cause that is given is the true one.
        Assert.Contains("kissed", text);
    }

    [Fact]
    public void TheSameTwoAgainAndAKissHeardOfCountToo()
    {
        var world = Lane();
        foreach (var id in new[] { "maren", "soren", "tess" }) P(world, id).AgeYears = 32;
        Life.Couple(world, P(world, "maren"), P(world, "soren"), "dating");
        void Flirt() => Reactions.Jealous(world, P(world, "maren"), P(world, "soren"), P(world, "tess"), false, true, null);
        Flirt();
        // (Once is a flirt: it stings, and is no motive.)
        Assert.All(Wrongs.Of(world, P(world, "maren")).Where((wrong) => wrong.Kind == "cheated"), (wrong) => Assert.True(wrong.Force < 0.5));
        Assert.True(Brooding.Level(world, P(world, "maren"), "soren").Level < 14);
        world.Clock.Day += 2;
        Flirt();
        Assert.Equal(new[] { "soren", "tess" }, Wrongs.Of(world, P(world, "maren")).Where((wrong) => wrong.Kind == "cheated" && wrong.Force >= 0.5).Select((wrong) => wrong.By).Distinct().Order());

        var other = Lane();
        foreach (var id in new[] { "maren", "soren", "tess" }) P(other, id).AgeYears = 32;
        Life.Couple(other, P(other, "maren"), P(other, "soren"), "dating");
        var seen = Life.Remember(other, P(other, "nia"), "saw_couple", "Saw Soren and Tess kissing", "soren", -0.5, 52);
        seen.Participants = new() { "nia", "soren", "tess" };
        var told = Life.Remember(other, P(other, "maren"), "heard", "Nia saw Soren and Tess kissing", "soren", -0.3, 26, null, "nia", seen.Id);
        told.Told = "saw_couple";
        Assert.DoesNotContain(Wrongs.Of(other, P(other, "maren")), (wrong) => wrong.Kind == "cheated");
        Reactions.OnHeard(other, P(other, "maren"), P(other, "nia"), seen);
        Assert.Equal(new[] { "soren", "tess" }, Wrongs.Of(other, P(other, "maren")).Where((wrong) => wrong.Kind == "cheated").Select((wrong) => wrong.By).Order());
    }

    /// <summary>Who did it is the sim's one rule; a memory that cannot say who is never held against anybody.</summary>
    [Fact]
    public void AMemoryThatNamesNobodyIsNoMotive()
    {
        var world = Lane();
        var me = P(world, "maren");
        Memory Betrayed(params string[] people)
        {
            var memory = Life.Remember(world, me, "betrayed_secret", $"A secret got out {people.Length}", "tess", -0.9, 85);
            memory.Participants = people.ToList();
            return memory;
        }
        bool Holds(Memory memory) => Wrongs.Of(world, me).Exists((wrong) => wrong.MemoryId == memory.Id && wrong.By == "tess" && wrong.Kind == "betrayed");
        Assert.True(Holds(Betrayed("tess", "nia", "maren")));
        me.Memory.Clear();
        foreach (var people in new[] { Array.Empty<string>(), new[] { "maren" }, new[] { "nia", "tess", "maren" } })
        {
            var memory = Betrayed(people);
            Assert.True(SocialStories.Unattributed(memory));
            Assert.DoesNotContain(Wrongs.Of(world, me), (wrong) => wrong.MemoryId == memory.Id);
            me.Memory.Clear();
        }
        // And what one did oneself is not held against the other.
        var mine = Life.Remember(world, me, "insult", "Maren insulted Tess", "tess", -0.7, 70);
        mine.Participants = new() { "maren", "tess" };
        Assert.DoesNotContain(Wrongs.Of(world, me), (wrong) => wrong.MemoryId == mine.Id);
    }

    [Fact]
    public void ItShowsInWhatTheyFeel()
    {
        var world = Lane();
        Nature(world, "maren", "jealous", "grudge-holder");
        Cheated(world, "maren", "soren", "tess");
        Brood(world, 4);
        Assert.Contains(P(world, "maren").Life!.Moodlets, (moodlet) => moodlet.Label.StartsWith("Can't stop thinking", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("forgiving", "hot-headed")]
    [InlineData("generous", "family-minded")]
    [InlineData("generous", "anxious")]
    public void KindAndCalmPeopleNeverGetThere(string one, string two)
    {
        var world = Lane();
        Nature(world, "maren", one, two);
        Cheated(world, "maren", "soren", "tess");
        Feud(world, "maren", "tess", 40);
        for (var day = 0; day < 12; day++)
        {
            Brood(world, 1);
            foreach (var row in world.Life!.Crime!.Grudges.Where((row) => row.Who == "maren")) Assert.True(row.Heat < Brooding.DARK, $"{one}, {two}: {row.Heat:0}");
            foreach (var other in new[] { "soren", "tess" }) Assert.NotNull(Plots.MayBegin(world, P(world, "maren"), P(world, other)));
        }
    }

    [Fact]
    public void HotHeadsGetThereSoonerAndSorryAndFriendsHelp()
    {
        double After(double days, string[] nature, Action<World>? also = null)
        {
            var world = Lane();
            Nature(world, "maren", nature);
            Feud(world, "maren", "tess", 9);
            Brood(world, days);
            also?.Invoke(world);
            Brood(world, 0.5);
            return Brooding.GrudgeOf(world, "maren", "tess")?.Heat ?? 0;
        }
        var hot = After(2, new[] { "hot-headed", "loner" });
        Assert.True(hot > After(2, new[] { "playful", "lazy" }) + 10);
        Assert.True(After(2, new[] { "hot-headed", "loner" }, (world) => { world.Clock.Minute += 1; Life.Remember(world, P(world, "maren"), "confided", "Talked properly with Nia", "nia", 0.6, 52); }) < hot - 2);
    }

    [Fact]
    public void ARepairedWrongIsHardlyOne()
    {
        var world = Lane();
        Nature(world, "maren", "jealous", "grudge-holder");
        Cheated(world, "maren", "soren", "tess");
        var before = Brooding.Level(world, P(world, "maren"), "soren").Level;
        foreach (var memory in P(world, "maren").Memory.Where((memory) => memory.Kind == "jealous")) memory.Repaired = true;
        Assert.True(Brooding.Level(world, P(world, "maren"), "soren").Level < before * 0.4);
    }

    [Fact]
    public void ALongFeudMakesSwornEnemiesAndAnApologyEndsIt()
    {
        var world = Lane();
        Nature(world, "maren", "grudge-holder", "hot-headed");
        var bond = Feud(world, "maren", "tess", 8);
        Brood(world, 3);
        Assert.NotNull(bond.Sworn);
        Assert.Contains("enemies", bond.SwornOver);
        Assert.Equal("Sworn enemies", Life.PairLabel(world, "tess", "maren"));
        foreach (var id in new[] { "maren", "tess" }) Assert.Contains(P(world, id).Memory, (memory) => memory.Kind == "dark_sworn");
        // It is saved, and it does not go by itself in a day or two.
        Assert.NotNull(Life.BondOf(SaveFormat.LoadWorld(SaveFormat.SaveWorld(world)), "maren", "tess")!.Sworn);
        Brood(world, 2);
        Assert.NotNull(bond.Sworn);
        world.Clock.Minute += 5;
        Life.Remember(world, P(world, "tess"), "apologized", "Said sorry to Maren", "maren", 0.2, 30);
        var sore = SocialModel.Feelings(world, "maren", "tess").Resentment;
        Brood(world, 0.25);
        Assert.Null(bond.Sworn);
        Assert.True(SocialModel.Feelings(world, "maren", "tess").Resentment < sore);
    }

    [Fact]
    public void ItGoesQuietAfterLongEnoughWithNothingNew()
    {
        var world = Lane();
        Nature(world, "maren", "grudge-holder", "hot-headed");
        var bond = Feud(world, "maren", "tess", 8);
        Brood(world, 3);
        Assert.NotNull(bond.Sworn);
        Brood(world, Brooding.SWORN_QUIET + 1);
        Assert.Null(bond.Sworn);
    }

    [Fact]
    public void OffAndOnlyMeKeepNothingOfIt()
    {
        foreach (var dark in new[] { "off", "mine" })
        {
            var world = Lane(dark);
            Nature(world, "maren", "grudge-holder", "hot-headed");
            var bond = Feud(world, "maren", "tess", 8);
            for (var i = 0; i < 20; i++) { world.Clock.Minute += 360; Brooding.Step(world, Crime.StateOf(world)); }
            Assert.Empty(world.Life!.Crime!.Grudges);
            Assert.Null(bond.Sworn);
            Assert.DoesNotContain(P(world, "maren").Life!.Moodlets, (moodlet) => moodlet.Id.StartsWith("dark:", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void NoChildHasOrIsAMotive()
    {
        var world = Lane();
        Nature(world, "maren", "grudge-holder", "hot-headed");
        Feud(world, "maren", "tess", 8);
        var child = P(world, "tess");
        (child.AgeYears, child.Life!.Stage) = (15, "teen");
        Brood(world, 4);
        Assert.DoesNotContain(world.Life!.Crime!.Grudges, (row) => row.Who == "tess" || row.Target == "tess");
        Assert.Null(Life.BondOf(world, "maren", "tess")!.Sworn);
    }
}

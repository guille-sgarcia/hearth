using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Economy;
using Hearth.Core.Js;
using Hearth.Core.Sim;
using Xunit;
using Xunit.Abstractions;
using Time = Hearth.Core.Sim.Time;
using World = Hearth.Core.Sim.World;

namespace Hearth.Core.Tests.Sim;

/// <summary>
/// The story director (core/Sim/Story): each situation comes only of facts that are so, every answer does something and
/// is remembered, results come days later, quiet days are quiet, and nothing comes round again soon.
/// </summary>
[Collection("Walk field")]
public class SituationsTests
{
    readonly ITestOutputHelper output;
    public SituationsTests(ITestOutputHelper output) => this.output = output;

    static Agent P(World w, string id) => w.Agents.First((a) => a.Id == id);
    static World Copy(World w) => SaveFormat.LoadWorld(SaveFormat.SaveWorld(w, "x"));

    static World Lane(double seed = 3)
    {
        var w = Worlds.CreateLane(seed);
        Life.Ensure(w);
        foreach (var agent in w.Agents) (agent.Action, agent.Channels, agent.Queue) = (null, null, new List<QueuedUse>());
        w.Society.Groups.Clear();
        w.Clock.Day = 12;
        w.Clock.Minute = 12 * 60;
        w.Life!.Minute = Math.Floor(Life.Now(w));
        // (Nothing of its own accord while one is being tried.)
        Director.StateOf(w).NextAt = 1e9;
        return w;
    }

    static void Like(World w, string a, string b, double by)
    {
        SocialModel.Nudge(w, a, b, ("friendship", by), ("familiarity", by), ("trust", by / 2));
        SocialModel.Nudge(w, b, a, ("friendship", by), ("familiarity", by), ("trust", by / 2));
    }

    static void Purse(World w, string id, double marks, double arrears = 0)
    {
        var home = P(w, id).HouseholdId;
        w.Economy = w.Economy with { Households = w.Economy.Households.Select((h) => h.Id == home ? h with { Marks = marks, Arrears = arrears, Envelopes = Money.Allocate(marks, h.BudgetShares) } : h).ToList() };
        foreach (var one in w.Agents.Where((a) => a.HouseholdId == home)) one.Money = marks;
    }

    static void Learn(World w, string id, string skill, double points)
    {
        var who = P(w, id);
        who.Skills = (who.Skills ?? new()).Where((s) => s.Id != skill).Append(new Skill { Id = skill, Part = Skills.PART, Tick = points }).ToList();
    }

    static Memory Holds(World w, string who, string kind, string? about, double slant, double daysAgo, string text = "Something that happened")
    {
        var memory = Life.Remember(w, P(w, who), kind, text, about, slant, 70);
        memory.Day -= daysAgo;
        return memory;
    }

    static PairBond Bond(World w, string a, string b)
    {
        if (Life.BondOf(w, a, b) is { } had) return had;
        var (lo, hi) = string.CompareOrdinal(a, b) < 0 ? (a, b) : (b, a);
        var bond = new PairBond { A = lo, B = hi, Stage = "friend" };
        w.Life!.Bonds.Add(bond);
        return bond;
    }

    static void Romance(World w, string a, string b, string kind)
    {
        foreach (var (from, to) in new[] { (a, b), (b, a) }) SocialModel.Nudge(w, from, to, ("attraction", 60), ("friendship", 45), ("familiarity", 50), ("closeness", 50));
        (Bond(w, a, b).Romance, Bond(w, a, b).RomanceSince) = (kind, Life.Now(w) - 9 * 1440);
    }

    static void Weather(World w, string kind)
    {
        for (var day = 2.0; day < 200; day++)
            for (var minute = 9 * 60 + 10; minute < 20 * 60; minute += 180)
                if (Weathers.WeatherAt(w.Seed, day, minute, Seasons.SeasonDaysOf(w)).Kind == kind) { (w.Clock.Day, w.Clock.Minute) = (day, minute); w.Life!.Minute = Math.Floor(Life.Now(w)); return; }
    }

    static TownEvent Over(World w, string? host, string kind, params string[] came)
    {
        var item = new TownEvent { Id = "ev-test", Kind = kind, Title = kind == "market" ? "Saturday market" : "Supper at Birch House", Place = "Cinder Green", Venue = "cinder-green", Day = w.Clock.Day - 1, Start = 600, End = 700, HostId = host, State = "over", Came = came.ToList() };
        if (host != null) item.Invited = new() { "mira", "nia" };
        w.Town!.Events.Add(item);
        return item;
    }

    static void HomeNow(World w, string id)
    {
        var who = P(w, id);
        var door = Commute.HomeDoor(who);
        (who.X, who.Z) = (door.X, door.Z);
    }

    static string Child(World w, string parent, double years, string name)
    {
        var id = Expect.Give(w, parent, null, years, name)!;
        var youth = P(w, id).Life!.Youth ??= new Youth();
        (youth.SchoolDays, youth.Grade) = (6, 40);
        return id;
    }

    /// <summary>The facts each situation is about, and nothing else. Whoever answers is Mira unless it says so.</summary>
    static readonly Dictionary<string, Func<World, string>> FACTS = new()
    {
        ["confidence"] = (w) => { Holds(w, "mira", "confided", "adele", 0.5, 2); Like(w, "nia", "mira", 45); Like(w, "nia", "adele", 30); return "mira"; },
        ["same_evening"] = (w) => { Like(w, "mira", "adele", 60); Like(w, "mira", "nia", 60); return "mira"; },
        ["peacemaker"] = (w) => { Like(w, "mira", "adele", 40); Like(w, "mira", "nia", 40); Bond(w, "adele", "nia").Feud = "rivals"; return "mira"; },
        ["loan"] = (w) => { Purse(w, "mira", 100); Purse(w, "nia", 3); Like(w, "mira", "nia", 30); return "mira"; },
        ["found_purse"] = (w) => { Purse(w, "adele", 60); Over(w, null, "market", "mira", "adele"); return "mira"; },
        ["nobody_came"] = (w) => { Over(w, "adele", "supper", "adele"); return "mira"; },
        ["rumour"] = (w) => { var told = Holds(w, "mira", "heard", "adele", -0.4, 1, "Nia says Adele was rude to them"); (told.Heard, told.From, told.Told) = ("nia", "m999", "offended"); return "mira"; },
        ["storm"] = (w) => { Weather(w, "storm"); foreach (var a in w.Agents) HomeNow(w, a.Id); return "mira"; },
        ["snow"] = (w) => { Weather(w, "snow"); return "mira"; },
        ["newcomer"] = (w) => { Family.PersonOf(w, "nia")!.Came = w.Clock.Day - 2; foreach (var row in w.Society.Feelings) row.Familiarity = 5; return "mira"; },
        ["late_lamp"] = (w) => { P(w, "nia").Needs.Social = 12; Like(w, "mira", "nia", 30); return "mira"; },
        ["mend_theirs"] = (w) => { Learn(w, "mira", "handiness", 45); Like(w, "mira", "adele", 30); Like(w, "mira", "ren", 30); (w.Life!.Works ??= new WorksState()).Broken["birch-stereo"] = w.Clock.Day; Purse(w, "adele", 60); return "mira"; },
        ["pupil"] = (w) => { Learn(w, "mira", "cooking", 62); foreach (var a in w.Agents) if (a.Id != "mira") { Learn(w, a.Id, "cooking", 2); Like(w, "mira", a.Id, 30); Purse(w, a.Id, 40); } return "mira"; },
        ["pavilion"] = (w) => { w.Town!.Seen.StormDay = w.Clock.Day - 1; Purse(w, "mira", 200); return "mira"; },
        ["records"] = (_) => "mira",
        ["old_row"] = (w) => { Holds(w, "mira", "argument", "adele", -0.7, 6, "Adele picked a fight with me"); SocialModel.Nudge(w, "mira", "adele", ("resentment", 40)); return "mira"; },
        ["bad_name"] = (w) => { foreach (var id in new[] { "nia", "adele", "ren" }) Holds(w, id, "snubbed", "mira", -0.5, 1, "Mira looked straight through me"); return "mira"; },
        ["two_cooks"] = (w) => { Learn(w, "mira", "cooking", 50); Learn(w, "nia", "cooking", 50); return "mira"; },
        ["relative"] = (w) => { Purse(w, "mira", 80); return "mira"; },
        ["illness"] = (w) => { P(w, "mira").Needs.Energy = 20; Like(w, "mira", "nia", 60); return "mira"; },
        ["keepsake"] = (w) => { w.Life!.Family!.People.Add(new TreePerson { Id = "edie", Name = "Edie Ellison", Frame = "feminine", Died = 4, Aged = 81 }); w.Life.Family.Keepsakes.Add(new Keepsake { From = "edie", Holder = "mira", What = "brass compass", Day = 4 }); return "mira"; },
        ["chores"] = (w) => { w.Life!.Tidy["ash"] = 12; (P(w, "mira").Traits.Neatness, P(w, "jonah").Traits.Neatness) = (0.9, 0.1); return "mira"; },
        ["house_row"] = (w) => { Life.Relocate(w, P(w, "nia"), "ash"); Life.Relocate(w, P(w, "soren"), "ash"); SocialModel.Nudge(w, "nia", "soren", ("resentment", 50)); SocialModel.Nudge(w, "soren", "nia", ("resentment", 50)); return "mira"; },
        ["rent"] = (w) => { Purse(w, "mira", 0, 14); Purse(w, "nia", 90); Like(w, "mira", "nia", 50); return "mira"; },
        ["teen_work"] = (w) => { Child(w, "mira", 15, "Wilf"); return "mira"; },
        ["grief_day"] = (w) =>
        {
            w.Life!.Family!.People.Add(new TreePerson { Id = "edie", Name = "Edie Ellison", Frame = "feminine", Died = 2, Aged = 81 });
            foreach (var id in new[] { "mira", "nia" }) Holds(w, id, "grief", null, -0.9, 9).About = "edie";
            return "mira";
        },
        ["promise"] = (w) => { w.Life!.Promises.Add(new Promise { From = "mira", To = "nia", Due = Life.Now(w) + 900 }); return "mira"; },
        ["poach"] = (w) => { foreach (var skill in Skills.IDS) Learn(w, "mira", skill, 90); return "mira"; },
        ["rival_post"] = (w) => { Learn(w, "nia", "writing", 90); return "mira"; },
        ["note"] = (w) => { Romance(w, "mira", "ren", "attracted"); SocialModel.Nudge(w, "ren", "mira", ("attraction", 20)); return "mira"; },
        ["ex"] = (w) => { Romance(w, "nia", "ren", "ex"); Romance(w, "nia", "soren", "partners"); return "nia"; },
        ["jealous"] = (w) => { Romance(w, "nia", "soren", "partners"); Like(w, "nia", "ren", 60); return "nia"; },
        ["matchmaker"] = (w) => { foreach (var id in new[] { "nia", "soren" }) Like(w, "adele", id, 50); SocialModel.Nudge(w, "nia", "soren", ("attraction", 40)); SocialModel.Nudge(w, "soren", "nia", ("attraction", 40)); return "adele"; },
        ["supper_for_two"] = (w) => { Romance(w, "nia", "soren", "dating"); return "nia"; },
        ["baby_night"] = (w) => { Expect.Give(w, "mira", null, 1, "Dot"); return "mira"; },
        ["borrowed_arms"] = (w) => { Expect.Give(w, "nia", null, 1, "Dot"); P(w, "nia").Needs.Energy = 20; Like(w, "mira", "nia", 40); return "mira"; },
        ["orchard"] = (w) => { Child(w, "mira", 9, "Wilf"); return "mira"; },
        ["report"] = (w) => { Child(w, "mira", 11, "Wilf"); return "mira"; },
        ["dare"] = (w) => { Child(w, "nia", 11, "Dot"); return Child(w, "mira", 10, "Wilf"); },
        ["den"] = (w) => { var dot = Child(w, "nia", 9, "Dot"); var wilf = Child(w, "mira", 10, "Wilf"); Like(w, dot, wilf, 45); return wilf; },
        ["answers"] = (w) => { Child(w, "nia", 12, "Dot"); return Child(w, "mira", 12, "Wilf"); },
    };

    public static IEnumerable<object[]> Kinds() => Situations.ALL.Select((def) => new object[] { def.Id });

    [Fact]
    public void ThereAreAtLeastThirtyEachWithACauseTwoAnswersAndAResult()
    {
        Assert.True(Situations.ALL.Length >= 30, $"{Situations.ALL.Length}");
        Assert.Equal(Situations.ALL.Length, Situations.ALL.Select((def) => def.Id).Distinct().Count());
        Assert.Equal(Situations.ALL.Select((def) => def.Id).OrderBy((id) => id), FACTS.Keys.OrderBy((id) => id));
        foreach (var def in Situations.ALL)
        {
            Assert.True(def.Answers.Length >= 2, def.Id);
            Assert.Equal(def.Answers.Length, def.Answers.Select((answer) => answer.Id).Distinct().Count());
            Assert.All(def.Answers, (answer) => Assert.True(answer.Later != null, $"{def.Id}/{answer.Id} comes to nothing"));
            Assert.All(def.Answers, (answer) => Assert.True(answer.Days.From >= 1 && answer.Days.To >= answer.Days.From));
        }
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void EachComesOfItsFactsAndEveryAnswerIsCarriedOutAndRemembered(string kind)
    {
        // (Without the facts it does not come up; a few of them are about things the classic lane always has.)
        var bare = Lane();
        if (kind is not ("records" or "rival_post" or "poach" or "same_evening" or "matchmaker" or "relative" or "late_lamp")) Assert.All(bare.Agents, (a) => Assert.False(Director.Start(Copy(bare), kind, a.Id), $"{kind} came up for {a.Id} with nothing behind it"));

        var w = Lane();
        var id = FACTS[kind](w);
        foreach (var agent in w.Agents) agent.Role = agent.Id == id ? "player" : "resident";
        // (Somebody grown is played: a child's situation is their household's to answer.)
        if (!Grown.Is(P(w, id))) foreach (var agent in w.Agents) agent.Role = agent.HouseholdId == P(w, id).HouseholdId && Grown.Is(agent) && w.Agents.First((a) => a.HouseholdId == agent.HouseholdId && Grown.Is(a)) == agent ? "player" : "resident";
        var first = Copy(w);
        Assert.True(Director.Start(first, kind, id), $"{kind} does not come up on its own facts");
        var card = Director.Waiting(first)!;
        Assert.Equal((kind, id), (card.Kind, card.Me));
        Assert.InRange(card.Choices.Count, 2, 4);
        output.WriteLine($"{card.Title}\n  because: {card.Cause}\n  {card.Text}");
        foreach (var text in new[] { card.Title, card.Cause, card.Text }.Concat(card.Choices.SelectMany((c) => new[] { c.Label, c.Hint }))) Reads(text);
        // It is still there after a save, and says the same.
        Assert.Equal(card.Text, Director.Waiting(Copy(first))!.Text);

        foreach (var choice in card.Choices)
        {
            var world = Copy(first);
            var ask = Director.Waiting(world)!;
            var (ok, line) = Director.Answer(world, ask.Id, choice.Id);
            Assert.True(ok, $"{kind}/{choice.Id}: {line}");
            Reads(line);
            Assert.Null(world.Life!.Story!.Open.FirstOrDefault());
            Assert.False(Director.Answer(world, ask.Id, choice.Id).Ok);
            var past = world.Life.Story.Past[^1];
            Assert.Equal((kind, choice.Id, line), (past.Kind, past.Answer, past.Line));
            Assert.Contains(world.Life.Journal!.Today, (entry) => entry.Kind == "story");
            // Days later.
            var later = Assert.Single(world.Life.Story.Later);
            Assert.True(later.Due - Life.Now(world) > 600, $"{kind}/{choice.Id} comes back the same day");
            var before = Life.Now(world);
            world = Copy(world);
            (world.Clock.Day, world.Clock.Minute) = (Math.Floor(later.Due / 1440), 12 * 60 - 2);
            world.Life!.Minute = Math.Floor(Life.Now(world));
            foreach (var row in world.Life.Story!.Later) row.Due = Math.Min(row.Due, Life.Now(world));
            for (var i = 0; i < 40 && world.Life.Story.Later.Any((row) => row.Answer == choice.Id); i++) SimLoop.Simulate(world, 10);
            var came = world.Life.Story.Past.First((row) => row.Id == past.Id).Came;
            Assert.False(string.IsNullOrEmpty(came), $"{kind}/{choice.Id} came to nothing");
            Reads(came!);
            Assert.True(world.Agents.Any((a) => a.Memory.Any((m) => m.Notable && m.Day * 1440 + m.Minute > before + 600)) || kind == "relative", $"nobody remembers {kind}/{choice.Id}");
            output.WriteLine($"  [{choice.Label}] {line}.\n      {came}.");
            Assert.Equal(0, Grown.Guard(world));
            Assert.Null(Soak.Difference(SaveFormat.SaveWorld(world, "x"), SaveFormat.SaveWorld(Copy(world), "x")));
        }
    }

    /// <summary>A line fit to be read: whole, with names in it and no holes.</summary>
    static void Reads(string text)
    {
        Assert.False(string.IsNullOrWhiteSpace(text));
        foreach (var hole in new[] { "{", "}", "someone", "Somebody's Somebody", "  ", "..", " ,", "NaN" }) Assert.DoesNotContain(hole, text);
        Assert.False(text.EndsWith('.') && text.EndsWith("..", StringComparison.Ordinal));
        Assert.True(char.IsUpper(text[0]) || text[0] == '"' || char.IsDigit(text[0]), text);
    }

    [Fact]
    public void ARelativeWhoIsAskedReallyComes()
    {
        var w = Lane();
        var id = FACTS["relative"](w);
        Assert.True(Director.Start(w, "relative", id));
        var heads = w.Agents.Count;
        Assert.True(Director.Answer(w, Director.Waiting(w)!.Id, "come").Ok);
        var row = w.Life!.Story!.Later[0];
        (w.Clock.Day, w.Clock.Minute, row.Due) = (w.Clock.Day + 1, 12 * 60 - 2, 1);
        w.Life.Minute = Math.Floor(Life.Now(w));
        SimLoop.Simulate(w, 80);
        Assert.Equal(heads + 1, w.Agents.Count);
        var cousin = w.Agents[^1];
        Assert.Equal((row.What, "ash"), (cousin.Name, cousin.HouseholdId));
        Assert.True(SocialModel.IsKin(w, cousin.Id, id));
        Assert.Equal("ash", w.Economy.Households.Single((home) => home.MemberIds.Contains(cousin.Id)).Id);
        // And there is more to come of it.
        Assert.Contains(w.Life.Story.Later, (one) => one.Answer == "settled");
    }

    [Fact]
    public void LeftAloneTheyAnswerByTheirNature()
    {
        string Does(double sociability, double diligence)
        {
            var w = Lane();
            FACTS["confidence"](w);
            var mira = P(w, "mira");
            (mira.Traits.Sociability, mira.Traits.Diligence) = (sociability, diligence);
            foreach (var agent in w.Agents) agent.Role = agent.Id == "hugo" ? "player" : "resident";
            Assert.True(Director.Start(w, "confidence", "mira"));
            Assert.Null(Director.Waiting(w));
            return w.Life!.Story!.Past[^1].Answer;
        }
        Assert.Equal("keep", Does(0.1, 0.95));
        Assert.NotEqual("keep", Does(0.95, 0.05));
    }

    [Fact]
    public void ThePlayerHasADayAndThenTheyDoAsTheyWould()
    {
        var w = Lane();
        var id = FACTS["late_lamp"](w);
        Assert.True(Director.Start(w, "late_lamp", id));
        Assert.False(Director.Start(w, "records", id));
        SimLoop.Simulate(w, 600);
        Assert.NotNull(Director.Waiting(w));
        w.Life!.Story!.Open[0].Until = Life.Now(w);
        SimLoop.Simulate(w, 10);
        Assert.Null(Director.Waiting(w));
        Assert.Equal("late_lamp", w.Life.Story.Past[^1].Kind);
        Assert.False(Director.Answer(w, "s1", "knock").Ok);
    }

    [Fact]
    public void QuietDaysAreQuietAndNothingComesRoundAgainSoon()
    {
        var days = 0;
        foreach (var seed in new[] { 2, 9 })
        {
            var w = Casts.CreateLane(seed);
            foreach (var agent in w.Agents) agent.Role = "resident";
            w.Agents.First((a) => Grown.Is(a)).Role = "player";
            w.Clock.TimeScale = Time.PACE_SCALE[3];
            var from = Life.Now(w);
            while (Life.Now(w) < from + 24 * 1440)
            {
                SimLoop.Simulate(w, 20);
                if (Director.Waiting(w) is { } card) Assert.True(Director.Answer(w, card.Id, card.Choices[^1].Id).Ok);
            }
            var past = w.Life!.Story!.Past;
            output.WriteLine($"seed {seed}: {string.Join(", ", past.Select((row) => $"{row.Day:0} {row.Kind}"))}");
            Assert.InRange(past.Count, 6, 18);
            Assert.All(past.GroupBy((row) => row.Day), (day) => Assert.Single(day));
            Assert.Equal(past.Count, past.Select((row) => row.Kind).Distinct().Count());
            // At least a third of the days have nothing new in them, and somewhere there are two together.
            var with = past.Select((row) => row.Day).ToHashSet();
            var quiet = Enumerable.Range(1, 24).Where((day) => !with.Contains(day)).ToList();
            Assert.True(quiet.Count >= 8, $"{quiet.Count} quiet days");
            Assert.Contains(quiet, (day) => quiet.Contains(day + 1));
            for (var i = 1; i < past.Count; i++) Assert.NotEqual(past[i - 1].Me, past[i].Me);
            // Most of what was done has already come to something.
            Assert.True(past.Count((row) => row.Came != null) >= past.Count / 2);
            days += past.Count((row) => LifeGoals.Played(w, w.Agents.FirstOrDefault((a) => a.Id == row.Me) ?? w.Agents[0]));
        }
        Assert.True(days >= 3, $"{days} for the played household");
    }

    [Fact]
    public void ADamagedStoryIsPutRightNotTrusted()
    {
        var w = Lane();
        FACTS["late_lamp"](w);
        Director.Start(w, "late_lamp", "mira");
        var story = w.Life!.Story!;
        story.Later.Add(new StoryLater { Id = "s7", Kind = "late_lamp", Answer = "nonsense", Me = "mira", Due = 5 });
        story.Later.Add(new StoryLater { Id = "s8", Kind = "late_lamp", Answer = "knock", Me = "nobody", Due = 5 });
        story.Later.Add(new StoryLater { Id = "s9", Kind = "work:bakery.starter", Answer = "first", Me = "jonah", Due = 5 });
        story.Endings.Add(new StoryEnding { Who = "gone", Name = "", Text = "how it was", Key = "cook", Day = 3 });
        (story.NextAt, story.NextId) = (double.NaN, double.NaN);
        var read = Copy(w).Life!.Story!;
        Assert.Single(read.Open);
        Assert.Equal("s9", Assert.Single(read.Later).Id);
        Assert.Equal("Somebody", Assert.Single(read.Endings).Name);
        Assert.Equal((0, 10), (read.NextAt, read.NextId));
        // A save from before there were stories opens, and grows them.
        w.Life.Story = null;
        var old = Copy(w);
        Assert.Null(old.Life!.Story);
        SimLoop.Simulate(old, 10);
        Assert.NotNull(old.Life.Story);
    }
}

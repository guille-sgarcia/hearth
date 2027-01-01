using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Economy;
using Hearth.Core.Js;
using Hearth.Core.Menu;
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

    static void Near(World w, string id, double x, double z)
    {
        var who = P(w, id);
        (who.X, who.Z, who.Story, who.Action, who.Channels) = (x, z, 0, null, null);
    }

    /// <summary>Nobody's hands but their own.</summary>
    static void Off(World w, string id) => w.Economy = w.Economy with { Households = w.Economy.Households.Select((h) => h with { Employments = h.Employments.Where((job) => job.CharacterId != id).ToList() }).ToList() };

    static string Secret(World w, string holder, string of)
    {
        Holds(w, holder, "trusted_with_secret", of, 0.6, 2, $"{of} trusted me with something");
        return holder;
    }

    /// <summary>The facts each situation is about, and nothing else. Whoever answers is Mira unless it says so.</summary>
    static readonly Dictionary<string, Func<World, string>> FACTS = new()
    {
        ["confidence"] = (w) => { Like(w, "nia", "mira", 45); Like(w, "nia", "adele", 30); return Secret(w, "mira", "adele"); },
        ["late_lamp"] = (w) => { P(w, "nia").Needs.Social = 12; Like(w, "mira", "nia", 30); Like(w, "nia", "ren", 30); return "mira"; },
        ["peacemaker"] = (w) => { Like(w, "mira", "adele", 40); Like(w, "mira", "nia", 40); foreach (var (a, b) in new[] { ("adele", "nia"), ("nia", "adele") }) SocialModel.Nudge(w, a, b, ("resentment", 40)); Bond(w, "adele", "nia").Feud = "rivals"; return "mira"; },
        ["loan"] = (w) => { Purse(w, "mira", 100); Purse(w, "nia", 3); Like(w, "mira", "nia", 30); return "mira"; },
        ["found_purse"] = (w) => { Purse(w, "adele", 60); Over(w, null, "market", "mira", "adele"); return "mira"; },
        ["nobody_came"] = (w) => { Over(w, "adele", "supper", "adele"); return "mira"; },
        ["rumour"] = (w) => { var told = Holds(w, "mira", "heard", "adele", -0.4, 1, "Nia says Adele was rude to them"); (told.Heard, told.From, told.Told) = ("nia", "m999", "offended"); return "mira"; },
        ["storm"] = (w) => { Weather(w, "storm"); foreach (var a in w.Agents) HomeNow(w, a.Id); Off(w, "adele"); Near(w, "adele", 12, -4); return "mira"; },
        ["newcomer"] = (w) => { Family.PersonOf(w, "nia")!.Came = w.Clock.Day - 2; foreach (var row in w.Society.Feelings) row.Familiarity = 5; return "mira"; },
        ["mend_theirs"] = (w) => { Learn(w, "mira", "handiness", 45); Like(w, "mira", "adele", 30); Like(w, "mira", "ren", 30); (w.Life!.Works ??= new WorksState()).Broken["birch-stereo"] = w.Clock.Day; Purse(w, "adele", 60); return "mira"; },
        ["pupil"] = (w) => { Learn(w, "mira", "cooking", 62); foreach (var a in w.Agents) if (a.Id != "mira") { Learn(w, a.Id, "cooking", 2); if (a.Id == "nia") Like(w, "mira", a.Id, 30); Purse(w, a.Id, 40); } SocialModel.Nudge(w, "jonah", "mira", ("familiarity", -100)); return "mira"; },
        ["kindness"] = (w) => { Holds(w, "mira", "gift", "adele", 0.7, 3, "Adele brought me a gift"); return "mira"; },
        ["birthday"] = (w) => { Family.On(w); P(w, "nia").AgeYears = 40; var pace = 1 / Lifespan.DaysUntil(w, 40, 41); P(w, "nia").AgeYears = 50 - 1.5 * pace; P(w, "nia").Life!.Years = 49; Purse(w, "mira", 60); Like(w, "mira", "nia", 30); return "mira"; },
        ["lost_touch"] = (w) => { Holds(w, "mira", "drifted", "adele", -0.3, 4, "Drifted apart from Adele"); return "mira"; },
        ["learn"] = (w) => { Learn(w, "nia", "music", 65); Like(w, "mira", "nia", 30); Purse(w, "mira", 60); return "mira"; },
        ["hardly_known"] = (w) => { Like(w, "mira", "adele", 5); foreach (var one in w.Society!.Feelings) (one.Familiarity, one.Friendship) = one.From == "mira" && one.To == "adele" ? (10, 5) : (60, 30); return "mira"; },
        ["introduce"] = (w) => { Like(w, "mira", "adele", 45); Like(w, "mira", "nia", 45); foreach (var one in w.Society!.Feelings) if (one.From is "adele" or "nia" && one.To is "adele" or "nia") one.Familiarity = 2; return "mira"; },
        ["own_company"] = (w) => { var alone = w.Agents.First((a) => w.Agents.Count((b) => b.HouseholdId == a.HouseholdId) == 1); alone.Needs.Social = 20; Like(w, alone.Id, w.Agents.First((a) => a != alone && Grown.Is(a)).Id, 40); return alone.Id; },
        ["good_news"] = (w) => { Holds(w, "nia", "promoted", null, 0.8, 1, "Got a raise at the bakery"); Like(w, "mira", "nia", 30); Purse(w, "mira", 60); return "mira"; },
        ["hard_time"] = (w) => { Like(w, "mira", "nia", 30); Life.AddMoodlet(w, P(w, "nia"), "lost-job", "Lost the job", -12, "sad", 5000); return "mira"; },
        ["old_neighbour"] = (w) => { P(w, "nia").AgeYears = 78; Like(w, "mira", "nia", 30); return "mira"; },
        ["savings"] = (w) => { Purse(w, "mira", 160); Purse(w, "nia", 8); Like(w, "mira", "nia", 40); return "mira"; },
        ["host"] = (w) => { foreach (var id in new[] { "nia", "adele", "ren" }) Like(w, "mira", id, 45); w.Town!.Events.RemoveAll((item) => item.HostId != null); w.Visits.Clear(); return "mira"; },
        ["fine_day"] = (w) => { Weather(w, "clear"); Off(w, "mira"); foreach (var a in w.Agents) Off(w, a.Id); foreach (var a in w.Agents) if (a.Id != "mira") Like(w, "mira", a.Id, a.Id == "nia" ? 45 : -60); w.Clock.Minute = 10 * 60; w.Life!.Minute = Math.Floor(Life.Now(w)); return "mira"; },
        ["good_memory"] = (w) => { Holds(w, "mira", "hosted", "nia", 0.6, 10, "Had a good time at Nia's supper"); return "mira"; },
        ["messy_house"] = (w) => { Life.Relocate(w, P(w, "jonah"), "birch"); w.Life!.Tidy["ash"] = 20; Like(w, "mira", "nia", 45); return "mira"; },
        ["set_heart"] = (w) => { foreach (var goal in LifeGoals.Suggest(w, P(w, "mira"))) if (LifeGoals.Choose(w, P(w, "mira"), goal.Key)) break; Like(w, "mira", "nia", 45); return "mira"; },
        ["records"] = (w) =>
        {
            w.Clock.Minute = 21 * 60;
            w.Life!.Minute = Math.Floor(Life.Now(w));
            HomeNow(w, "mira");
            var player = w.Objects.First((o) => ObjectActions.FixtureOf(o) is "stereo" or "radio" && w.Agents.Any((a) => a.HomeChunkId == o.ChunkId && a.HouseholdId != "ash"));
            var them = w.Agents.First((a) => a.HomeChunkId == player.ChunkId);
            Like(w, "mira", them.Id, 20);
            Near(w, them.Id, player.UseX, player.UseZ);
            them.Action = new Hearth.Core.Sim.Action { Type = "use", ObjectId = player.Id, Verb = "sit", Clip = "listen", Remaining = 90, Stage = "hold", StageTime = 0, Label = "Listen" };
            Channels.EnsureChannels(them);
            return "mira";
        },
        ["old_row"] = (w) => { Holds(w, "mira", "argument", "adele", -0.7, 6, "Adele picked a fight with me"); SocialModel.Nudge(w, "mira", "adele", ("resentment", 40)); return "mira"; },
        ["two_cooks"] = (w) => { Learn(w, "mira", "cooking", 50); Learn(w, "nia", "cooking", 50); return "mira"; },
        ["relative"] = (w) => { Purse(w, "mira", 80); return "mira"; },
        ["illness"] = (w) => { P(w, "mira").Needs.Energy = 18; Like(w, "mira", "nia", 60); Off(w, "nia"); return "mira"; },
        ["keepsake"] = (w) => { w.Life!.Family!.People.Add(new TreePerson { Id = "edie", Name = "Edie Ellison", Frame = "feminine", Died = 4, Aged = 81 }); w.Life.Family.Keepsakes.Add(new Keepsake { From = "edie", Holder = "mira", What = "brass compass", Day = 4 }); return "mira"; },
        ["chores"] = (w) => { w.Life!.Tidy["ash"] = 12; (P(w, "mira").Traits.Neatness, P(w, "jonah").Traits.Neatness) = (0.9, 0.1); return "mira"; },
        ["house_row"] = (w) => { Life.Relocate(w, P(w, "nia"), "ash"); Life.Relocate(w, P(w, "soren"), "ash"); SocialModel.Nudge(w, "nia", "soren", ("resentment", 50)); SocialModel.Nudge(w, "soren", "nia", ("resentment", 50)); Holds(w, "nia", "argument", "soren", -0.6, 1, "Soren read my letters"); return "mira"; },
        ["rent"] = (w) => { Purse(w, "mira", 40, 14); Purse(w, "nia", 90); Like(w, "mira", "nia", 50); (w.Life!.Purse ??= new HomeBook()).Better["ash-fridge"] = 1; foreach (var bed in w.Objects.Where((o) => o.ChunkId == "ash-house" && ObjectActions.FixtureOf(o) == "bed").Take(1)) w.Life.Purse.Better[bed.Id] = 1; return "mira"; },
        ["grief_day"] = (w) =>
        {
            w.Life!.Family!.People.Add(new TreePerson { Id = "edie", Name = "Edie Ellison", Frame = "feminine", Died = 2, Aged = 81 });
            foreach (var id in new[] { "mira", "nia" }) Holds(w, id, "grief", null, -0.9, 9).About = "edie";
            HomeNow(w, "mira");
            w.Clock.Minute = 17.2 * 60;
            w.Life.Minute = Math.Floor(Life.Now(w));
            return "mira";
        },
        ["promise"] = (w) => { Off(w, "nia"); w.Clock.Minute = 10 * 60; w.Life!.Minute = Math.Floor(Life.Now(w)); while (!Town.WorkDay(Careers.JobNow(w, "mira")!.CareerId, w.Clock.Day)) w.Clock.Day++; w.Life.Minute = Math.Floor(Life.Now(w)); w.Life.Promises.Add(new Promise { From = "mira", To = "nia", Due = Life.Now(w) + 700 }); return "mira"; },
        ["poach"] = (w) => { foreach (var skill in Skills.IDS) Learn(w, "mira", skill, 90); return "mira"; },
        ["note"] = (w) => { Romance(w, "mira", "ren", "attracted"); SocialModel.Nudge(w, "ren", "mira", ("attraction", 20)); return "mira"; },
        ["ex"] = (w) => { Romance(w, "nia", "ren", "ex"); Romance(w, "nia", "soren", "partners"); return "nia"; },
        ["jealous"] = (w) => { Romance(w, "nia", "soren", "partners"); Like(w, "nia", "ren", 60); Hearth.Core.Sim.Relationships.ShiftAffinity(w, "nia", "ren", 5); w.Relationships.First((r) => r.A == "nia" && r.B == "ren" || r.A == "ren" && r.B == "nia").Talks = 9; return "nia"; },
        ["borrowed_arms"] = (w) => { Expect.Give(w, "nia", null, 1, "Dot"); P(w, "nia").Needs.Energy = 20; Like(w, "mira", "nia", 40); return "mira"; },
        ["orchard"] = (w) => { w.Clock.Day = 13; w.Life!.Minute = Math.Floor(Life.Now(w)); Child(w, "mira", 9, "Wilf"); return "mira"; },
        ["report"] = (w) => { Child(w, "mira", 11, "Wilf"); return "mira"; },
        ["dare"] = (w) => { w.Clock.Day = 13; w.Life!.Minute = Math.Floor(Life.Now(w)); Child(w, "nia", 11, "Dot"); return Child(w, "mira", 10, "Wilf"); },
        ["den"] = (w) => { w.Clock.Day = 13; w.Life!.Minute = Math.Floor(Life.Now(w)); var dot = Child(w, "nia", 9, "Dot"); var wilf = Child(w, "mira", 10, "Wilf"); Like(w, dot, wilf, 45); return wilf; },
        ["own_place"] = (w) => { var bond = Bond(w, "mira", "jonah"); (bond.Romance, bond.Mover, bond.LeftHome) = ("ex", "mira", P(w, "nia").HouseholdId); return "mira"; },
        ["answers"] = (w) => { w.Clock.Day = 16; w.Clock.Minute = 15.2 * 60; w.Life!.Minute = Math.Floor(Life.Now(w)); Child(w, "nia", 12, "Dot"); return Child(w, "mira", 12, "Wilf"); },
    };

    /// <summary>What a kind needs to be about is written down (<see cref="Situations.Complete"/>), and is so: a save with one of them missing drops the card.</summary>
    [Fact]
    public void EachKnowsWhomItIsAbout()
    {
        foreach (var def in OPEN)
        {
            var w = Set(def.Id, out var id);
            var found = def.Find(new StoryView(w, def, P(w, id), null, null, null))!;
            Assert.True(Situations.Complete(def.Id, found.Other?.Id, found.Third?.Id), $"{def.Id}: {found.Other?.Id} {found.Third?.Id}");
            Assert.True(found.Third == null || def.Id == "ex" || !Situations.Complete(def.Id, found.Other?.Id, null), $"{def.Id} is about two");
        }
        var damaged = Set("old_neighbour", out var me);
        Assert.True(Director.Start(damaged, "old_neighbour", me));
        damaged.Life!.Story!.Open[0].Other = null;
        Assert.Empty(Copy(damaged).Life!.Story!.Open);
    }

    /// <summary>(Those that come only when they are called for have tests of their own: RoundEightTests.)</summary>
    static readonly Situation[] OPEN = Situations.ALL.Where((def) => !def.Called).ToArray();

    public static IEnumerable<object[]> Kinds() => OPEN.Select((def) => new object[] { def.Id });

    [Fact]
    public void EachHasACauseTwoAnswersAndMostAreGoneAndDone()
    {
        Assert.Equal(Situations.ALL.Length, Situations.ALL.Select((def) => def.Id).Distinct().Count());
        Assert.Equal(OPEN.Select((def) => def.Id).OrderBy((id) => id), FACTS.Keys.OrderBy((id) => id));
        foreach (var def in Situations.ALL)
        {
            Assert.True(def.Answers.Length >= 2, def.Id);
            Assert.Equal(def.Answers.Length, def.Answers.Select((answer) => answer.Id).Distinct().Count());
            if (!def.Called) Assert.All(def.Answers, (answer) => Assert.True(answer.Later != null, $"{def.Id}/{answer.Id} comes to nothing"));
            Assert.All(def.Answers, (answer) => Assert.True(answer.Goes == null || def.Doing(answer.Goes) != null && def.Doing(answer.Ends) != null, $"{def.Id}/{answer.Id} has nowhere to go"));
        }
        // Fewer than there were, and played out.
        var played = Situations.ALL.Count((def) => def.Errands.Length > 0);
        output.WriteLine($"{Situations.ALL.Length} situations, {played} of them with something to go and do ({Situations.ALL.Sum((def) => def.Errands.Length)} errands in all)");
        Assert.True(played >= 25, $"{played}");
    }

    internal static World Set(string kind, out string id)
    {
        var w = Lane();
        var whose = id = FACTS[kind](w);
        Director.StateOf(w).NextOwn = 1e9;
        foreach (var agent in w.Agents) agent.Role = agent.Id == whose ? "player" : "resident";
        // (Somebody grown is played: a child's situation is their household's to answer.)
        if (!Grown.Is(P(w, whose))) foreach (var agent in w.Agents) agent.Role = agent.HouseholdId == P(w, whose).HouseholdId && Grown.Is(agent) && w.Agents.First((a) => a.HouseholdId == agent.HouseholdId && Grown.Is(a)) == agent ? "player" : "resident";
        return w;
    }

    static StoryPast PastOf(World w, string id) => w.Life!.Story!.Past.Last((row) => row.Id == id);
    static bool Under(World w, string id) => w.Life!.Story!.Errands.Any((row) => row.Id == id);

    /// <summary>Let the lane go on, everybody fed and rested, until this is so or so many days are gone.</summary>
    internal static void Until(World w, double days, Func<bool> so)
    {
        var end = Life.Now(w) + days * 1440;
        w.Clock.TimeScale = Time.PACE_SCALE[2];
        while (Life.Now(w) < end && !so())
        {
            foreach (var agent in w.Agents) (agent.Needs.Hunger, agent.Needs.Energy) = (Math.Max(agent.Needs.Hunger, 60), Math.Max(agent.Needs.Energy, 55));
            SimLoop.Simulate(w, 0.5);
        }
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void EachComesOfItsFactsAndEveryAnswerIsCarriedOutAndRemembered(string kind)
    {
        // (Without the facts it does not come up; a few of them are about things the classic lane always has.)
        var bare = Lane();
        if (kind is not ("poach" or "relative" or "late_lamp" or "birthday" or "hardly_known" or "introduce" or "host" or "fine_day" or "savings" or "old_neighbour" or "own_company" or "set_heart")) Assert.All(bare.Agents, (a) => Assert.False(Director.Start(Copy(bare), kind, a.Id), $"{kind} came up for {a.Id} with nothing behind it"));

        var first = Copy(Set(kind, out var id));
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
            var past = PastOf(world, ask.Id);
            Assert.Equal((kind, choice.Id), (past.Kind, past.Answer));
            var goes = Situations.Def(kind)!.Answer(choice.Id)!.Goes != null;
            Assert.Equal(goes, Under(world, ask.Id));
            var before = Life.Now(world);
            // They go and do it, and it is saved half way.
            Until(world, 0.02, () => false);
            world = Copy(world);
            Until(world, 8, () => !Under(world, ask.Id));
            past = PastOf(world, ask.Id);
            if (goes) Assert.True(past.Done == true, $"{kind}/{choice.Id} was not done: {past.Line}");
            Reads(past.Line);
            Assert.Contains(world.Life!.Journal!.Days.SelectMany((day) => day.Lines).Concat(world.Life.Journal.Today), (entry) => entry.Kind == "story");
            // Days later.
            Assert.True(world.Life.Story!.Later.Any((one) => one.Id == ask.Id), $"{kind}/{choice.Id}: nothing to come of \"{past.Line}\"");
            while (world.Life.Story.Later.FirstOrDefault((one) => one.Id == ask.Id) is { } row)
            {
                Assert.True(row.Due - Life.Now(world) > 300, $"{kind}/{choice.Id} comes back the same day");
                // (Nobody need sleep a night over it here: the same day if there is some of it left. How it went at school is known after school.)
                var hour = world.Clock.Minute / 60;
                row.Due = Math.Min(row.Due, kind == "answers" ? (Math.Floor(world.Clock.Day) + 1) * 1440 + 16 * 60 : hour is >= 8 and < 19 ? Life.Now(world) + 20 : (Math.Floor(world.Clock.Day) + (hour < 8 ? 0 : 1)) * 1440 + 9 * 60);
                Until(world, 5, () => !world.Life!.Story!.Later.Contains(row));
                Until(world, 8, () => !Under(world, ask.Id));
            }
            var came = PastOf(world, ask.Id).Came;
            Assert.False(string.IsNullOrEmpty(came), $"{kind}/{choice.Id} came to nothing");
            Reads(came!);
            Assert.True(world.Agents.Any((a) => a.Memory.Any((m) => m.Notable && m.Day * 1440 + m.Minute > before)), $"nobody remembers {kind}/{choice.Id}");
            output.WriteLine($"  [{choice.Label} | {choice.Hint}] {line}.\n      {past.Line}.\n      {came}.");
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
        var w = Set("relative", out var id);
        Assert.True(Director.Start(w, "relative", id));
        var heads = w.Agents.Count;
        Assert.True(Director.Answer(w, Director.Waiting(w)!.Id, "come").Ok);
        var row = w.Life!.Story!.Later[0];
        row.Due = Life.Now(w) + 400;
        Until(w, 1, () => w.Agents.Count > heads);
        var cousin = w.Agents[^1];
        Assert.Equal((row.What, "ash"), (cousin.Name, cousin.HouseholdId));
        Assert.True(SocialModel.IsKin(w, cousin.Id, id));
        Assert.Equal("ash", w.Economy.Households.Single((home) => home.MemberIds.Contains(cousin.Id)).Id);
        // They are on the step, somebody goes to let them in, and there is more to come of it.
        Assert.Contains(w.Life.Story.Errands, (one) => one.Key == "gate" && one.Who.Contains(cousin.Id));
        Assert.Contains(w.Life.Story.Later, (one) => one.Answer == "settled");
        Assert.Null(Soak.Difference(SaveFormat.SaveWorld(w, "x"), SaveFormat.SaveWorld(Copy(w), "x")));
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
        var w = Set("relative", out var id);
        Assert.True(Director.Start(w, "relative", id));
        Assert.False(Director.Start(w, "late_lamp", id));
        var card = Director.Waiting(w)!;
        Assert.Equal(1440, card.Until - Life.Now(w), 1.0);
        Until(w, 0.9, () => false);
        Assert.NotNull(Director.Waiting(w));
        Until(w, 0.2, () => false);
        Assert.Null(Director.Waiting(w));
        Assert.Equal("relative", w.Life!.Story!.Past[^1].Kind);
        Assert.False(Director.Answer(w, card.Id, "come").Ok);
    }

    /// <summary>The cards of the last run that were put to the player.</summary>
    internal static readonly HashSet<string> OwnIds = new();
    /// <summary>HEARTH_SOLO=1: the pace for a household of one, of any grown age, on lanes of both kinds.</summary>
    static readonly bool ByThemselves = Environment.GetEnvironmentVariable("HEARTH_SOLO") == "1";

    /// <summary>The days between one card and the next for the played household, over so many days, answered as they come.</summary>
    internal static (List<double> Cards, List<double> Hours, List<StoryPast> Past, int Met, int Missed) Pace(World w, double days, int answer, System.Action<World>? each = null)
    {
        OwnIds.Clear();
        w.Clock.TimeScale = Time.PACE_SCALE[3];
        var from = Life.Now(w);
        var (cards, hours) = (new List<double> { from }, new List<double>());
        var past = new Dictionary<string, StoryPast>();
        var n = 0;
        while (Life.Now(w) < from + days * 1440)
        {
            // (A step is up to nine minutes: whoever lies down in the same one a card came in was awake for it.)
            var at = w.Agents.ToDictionary((a) => a.Id, (a) => a.Action);
            SimLoop.Simulate(w, 1);
            each?.Invoke(w);
            // (Somebody of the household is seen to; the lane sees to itself.)
            if (w.Agents.FirstOrDefault((a) => a.Role == "player") is { } me) (me.Needs.Hunger, me.Needs.Energy) = (Math.Max(me.Needs.Hunger, 45), Math.Max(me.Needs.Energy, 40));
            foreach (var row in w.Life!.Story!.Past) past[row.Id] = row;
            if (w.Life.Story.Open.FirstOrDefault() is not { } ask || Director.Waiting(w) is not { } card || card.Kind == "goal") { if (Director.Waiting(w) is { Kind: "goal" } goal) Director.Answer(w, goal.Id, goal.Choices[n++ % goal.Choices.Count].Id); continue; }
            var whose = P(w, card.Me);
            if (Life.Now(w) - ask.Since < 4 && at.GetValueOrDefault(card.Me) is { } before && before == whose.Action) Assert.False(whose.Action is { Verb: "sleep" } or { Type: "shift" or "ride" }, $"{card.Kind} came to {card.Me} while they were {whose.Action?.Type} {whose.Action?.Verb}");
            cards.Add(ask.Since);
            OwnIds.Add(ask.Id);
            hours.Add(ask.Since % 1440 / 60);
            // (Somebody who is to stay on their own does not ask a cousin in.)
            Director.Answer(w, card.Id, ByThemselves && card.Kind == "relative" ? "no" : card.Choices[(answer + n++) % card.Choices.Count].Id);
        }
        cards.Add(Life.Now(w));
        var own = past.Values.ToList();
        return (cards, hours, own, own.Count((row) => row.Done == true), own.Count((row) => row.Done == false));
    }

    /// <summary>Asked for with HEARTH_PACE=days:seed-seed (it is long): the pace of a played household, and crowded houses left alone for a week, in figures.</summary>
    [Fact]
    public void ThePaceInFigures()
    {
        if (Environment.GetEnvironmentVariable("HEARTH_PACE") is not { Length: > 0 } asked) return;
        var parts = asked.Split(':', '-').Select(int.Parse).ToArray();
        for (var seed = parts[1]; seed <= parts[2]; seed++)
        {
            var random = new Random(seed);
            var ages = Enumerable.Range(0, random.Next(4, 9)).Select((i) => i == 0 ? random.Next(20, 60) : (double)random.Next(0, 75)).ToArray();
            var house = NewGames.Begin(new NewGame(seed % 2 == 0 ? NewGames.CLASSIC : NewGames.FRESH, seed) { Own = WantTests.House(seed, random.Next(0, 80), null, ages) });
            output.WriteLine($"HUNGER {seed} [{string.Join(",", ages)}] {WantTests.Live(house, 7)}");
            // (What would have fitted the household, day by day: a long wait says so, and with it what is missing.)
            var fits = new Dictionary<int, HashSet<string>>();
            var home = "";
            var (cards, hours, past, met, missed) = Pace(NewGames.Begin(new NewGame(seed % 4 == 0 ? NewGames.CLASSIC : NewGames.FRESH, seed) { Own = ByThemselves ? WantTests.House(seed, random.Next(0, 80), null, random.Next(20, 80)) : null }), parts[0], seed, (w) =>
            {
                if (Math.Floor(Life.Now(w)) % 60 != 0) return;
                var today = fits.TryGetValue((int)w.Clock.Day, out var known) ? known : fits[(int)w.Clock.Day] = new();
                var ours = w.Agents.Where((a) => a.Life != null && LifeGoals.Played(w, a)).ToList();
                home = string.Join(",", ours.Select((a) => $"{a.Id} {Aging.YearsOf(a):0}"));
                foreach (var a in ours)
                    foreach (var def in Situations.ALL)
                        if (def.Young != Grown.Is(a) && def.Find(new StoryView(w, def, a, null, null, null)) != null) today.Add(def.Id);
            });
            var gaps = cards.Zip(cards.Skip(1), (a, b) => (b - a) / 1440).ToList();
            output.WriteLine($"PACE {seed}: {hours.Count} cards in {parts[0]} days, {gaps.Average():0.0} apart, longest {gaps.Max():0.0}, {past.Count} on the lane of {past.Select((row) => row.Kind).Distinct().Count()} kinds, done {met}, not done {missed}, before nine {hours.Count((hour) => hour < 9)}");
            var own = past.Where((row) => OwnIds.Contains(row.Id)).OrderBy((row) => row.At).ToList();
            output.WriteLine($"PACE {seed} [{home}]: {string.Join(", ", own.Select((row) => $"{row.Day:0} {row.Kind} {row.Me}"))}");
            foreach (var (a, b) in cards.Zip(cards.Skip(1)).Where((pair) => pair.Second - pair.First > 6.5 * 1440))
                output.WriteLine($"PACE {seed} wait {a / 1440:0.0} to {b / 1440:0.0}: {string.Join("; ", fits.Where((day) => day.Key >= a / 1440 && day.Key < b / 1440).Select((day) => $"{day.Key} {string.Join(" ", day.Value)}"))}");
            output.WriteLine($"PACE {seed} never fitted: {string.Join(" ", Situations.ALL.Select((def) => def.Id).Except(fits.Values.SelectMany((day) => day)))}");
        }
    }

    static double Longest(List<double> cards) => cards.Zip(cards.Skip(1), (a, b) => (b - a) / 1440).Max();

    [Theory]
    [InlineData(NewGames.CLASSIC, 7)]
    [InlineData(NewGames.FRESH, 9)]
    public void SomethingComesUpEveryFewDaysAtAnyHourAndNothingTwiceSoon(string lane, double seed)
    {
        var w = NewGames.Begin(new NewGame(lane, seed));
        var (cards, hours, past, met, missed) = Pace(w, 21, 0);
        output.WriteLine($"{lane} {seed}: {hours.Count} cards, longest wait {Longest(cards):0.0} days, {past.Count} on the lane, errands done {met}, not {missed}; hours {string.Join(" ", hours.Select((h) => $"{h:0.0}"))}; {string.Join(", ", past.Select((row) => $"{row.Day:0} {row.Kind}{(row.Done == false ? "!" : "")}"))}");
        Assert.InRange(hours.Count, 5, 11);
        Assert.True(Longest(cards) <= 7.5, $"{Longest(cards):0.0} days without anything");
        Assert.True(hours.Select((hour) => Math.Floor(hour)).Distinct().Count() >= 4);
        Assert.InRange(past.Count, 9, 23);
        foreach (var kind in past.GroupBy((row) => row.Kind))
        {
            var at = kind.Select((row) => row.At!.Value).OrderBy((one) => one).ToList();
            Assert.All(at.Zip(at.Skip(1)), (pair) => Assert.True(pair.Second - pair.First >= 7 * 1440, $"{kind.Key} twice in {(pair.Second - pair.First) / 1440:0.0} days"));
        }
        Assert.True(met >= missed * 2, $"{met} done, {missed} not");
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

/// <summary>For the figures on speed (<see cref="SpeedFigures"/>, which is also run on lanes from before there were stories): the letter from away has been.</summary>
public static class NobodyMovesIn
{
    public static void On(World world)
    {
        Life.Ensure(world);
        foreach (var agent in world.Agents) Director.StateOf(world).Past.Add(new StoryPast { Id = "none-" + agent.Id, Kind = "relative", Me = agent.Id, Answer = "", Line = "No letter came", Day = Math.Floor(world.Clock.Day) - 25, At = Life.Now(world) - 25 * 1440 });
    }
}

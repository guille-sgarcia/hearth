using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using BuildLife = Hearth.Core.Sim.BuildLife;
using Occupy = Hearth.Core.Building.Occupy;
using Hearth.Core.Sim;
using Xunit;

namespace Hearth.Core.Tests.Sim;

/// <summary>
/// Does anything give away who did it by the way it is put? Over many deeds, every sentence about somebody that a player can read before the lab
/// has spoken or anybody has confessed, without its names, counted for the one who did it and for everybody else. What is only ever said of
/// one side tells them apart, and fails; so does what is said of one far more often than there is reason for.
/// What truly shows a deed (<see cref="EVIDENCE"/>) is left out by name, each for its reason: to find that out is the game.
/// <c>HEARTH_TELLS="seed count"</c>: the same over ordinary lanes, with every panel and line of talk, one line of output for each sentence.
/// </summary>
[Collection("Walk field")]
public class TellsTests : IDisposable
{
    public void Dispose() { BuildLife.ResetPublished(); Occupy.SetWalkField(null); }

    /// <summary>What only the one who did it can leave, and why it may say so.</summary>
    static readonly (string Shape, string Why)[] EVIDENCE =
    {
        (@"^It was <X>\. I looked <X> in the face", "the victim's own word"),
        (@"I know that voice\. It was <X>", "the victim's own word"),
        (@"<X> brought me that cup|<X> had been here just before", "the victim's own word"),
        (@"One of them was <X>'s$", "a voice from the very room"),
        (@"<X> had a sleeve torn and a button gone", "a coat truly torn in it"),
        (@"on <X>'s shelf\. It is not there now", "the thing it was done with"),
        (@"I (sold|saw) <X> (buying )?.*at the stall", "the thing was truly bought there"),
        (@"The stall's book has", "the thing was truly bought there"),
        (@"I saw <X> standing about across from <V>'s house", "truly watching the house, days before"),
        (@"<X> said a thing about that night that nobody could know", "it truly slipped out"),
        (@"^A note, pushed under the door", "written by whoever means to do it"),
        (@"<X> told me what they did", "it was truly told"),
        // (Not about anybody: a thing that lay there. That it is of the deed is plain, and whose it is only the lab can say.)
        (@"^A button, with a thread|^A torn bit of cloth|where it does not belong|thrown into the hedge|^The lamp by it had been put out", "a thing the deed itself left"),
        (@"^A coat with a torn sleeve|^A ring in the dust on the shelf|^A page of times", "lies in their own house, and takes a search there"),
    };

    static bool Shows(string shape) => EVIDENCE.Any((row) => Regex.IsMatch(shape, row.Shape));

    static string Shape(World world, string text, string about, string? victim)
    {
        foreach (var agent in world.Agents.OrderByDescending((agent) => agent.Name.Length)) text = Regex.Replace(text, $@"\b{Life.First(agent)}\b", agent.Id == about ? "<X>" : agent.Id == victim ? "<V>" : "<o>");
        if (victim != null) text = Regex.Replace(text, $@"\b{Family.NameOf(world, victim)}\b", "<V>");
        text = Regex.Replace(text, @"\b(Ash|Birch|Cedar|Maple|Willow|Moss|Orchard) House\b", "<house>");
        return Regex.Replace(text, @"\d+([:.]\d+)?", "#");
    }

    readonly Dictionary<string, (int Doer, int Other)> _said = new(StringComparer.Ordinal);

    /// <summary>What each sort of clue weighs, by what can be read of it, against the one who did it and against others.</summary>
    readonly Dictionary<string, (SortedSet<double> Doer, SortedSet<double> Other)> _weighs = new(StringComparer.Ordinal);

    void Weigh(World world, Case item, Clue clue)
    {
        // (How far off in time it was may count where the sentence has the hour in it, and only there: of a print nobody can read when it was made.)
        var when = !Regex.IsMatch(clue.Text, "[0-9]:[0-9]") ? "" : Math.Abs(clue.At - item.At) switch { <= 12 => ", then", <= 25 => ", about then", _ => ", another time" };
        var heavy = $"{clue.Kind}{when}: {Shape(world, clue.Text, clue.Points, item.Victim)}";
        if (!_weighs.TryGetValue(heavy, out var weighs)) _weighs[heavy] = weighs = (new(), new());
        (clue.Points == item.Doer ? weighs.Doer : weighs.Other).Add(clue.Strength);
    }

    void WeighTheSame(params string[] kinds)
    {
        var both = _weighs.Where((row) => row.Value.Doer.Count > 0 && row.Value.Other.Count > 0).ToList();
        foreach (var kind in kinds) Assert.Contains(both, (row) => row.Key.StartsWith(kind, StringComparison.Ordinal));
        var uneven = both.Where((row) => !row.Value.Doer.SetEquals(row.Value.Other)).Select((row) => $"{row.Key}  (against the one who did it {string.Join(" ", row.Value.Doer)}, against others {string.Join(" ", row.Value.Other)})").ToList();
        Assert.True(uneven.Count == 0, "Weighs more against one side:\n" + string.Join("\n", uneven));
    }

    void Say(string shape, bool doer)
    {
        var had = _said.GetValueOrDefault(shape);
        _said[shape] = doer ? (had.Doer + 1, had.Other) : (had.Doer, had.Other + 1);
    }

    /// <summary>All that is or will be in the file about a case, as it reads before the lab: whom it is about counts only here.</summary>
    void Case(World world, Case item)
    {
        foreach (var clue in Crime.StateOf(world).Clues.Where((clue) => clue.CaseId == item.Id && clue.Maker is { Length: > 0 }))
        {
            // (A mistaken witness speaks of somebody else than they saw; "I took it for" is said of nobody but by mistake, and says so.)
            if (clue.Mistaken == true || clue.Points == null) continue;
            var seen = Crime.View(clue);
            Weigh(world, item, clue);
            if (seen.NeedsLab)
            {
                // (And once the lab has had it: then it has a name to it, and must have it in the same words for everybody.)
                clue.Read = true;
                Say($"read: {Shape(world, Crime.View(clue).Text, clue.Points, item.Victim)}", clue.Points == item.Doer);
                clue.Read = null;
            }
            Say($"{(seen.NeedsLab ? "found" : "told")}: {Shape(world, clue.Text, clue.Points, item.Victim)}{(seen.NeedsLab ? $" | {seen.Strength} {seen.Points} {seen.Shows}" : "")}", clue.Points == item.Doer);
        }
        foreach (var agent in world.Agents)
        {
            if (!Grown.Is(agent) || agent.Id == item.Victim) continue;
            if (Detecting.Ask(world, item.Id, agent.Id, Crime.TOWN, "where", "calm", 0.6).Statement is { } said) Say($"where: {(said.Claims == null ? "cannot say" : said.Claims == agent.HomeChunkId ? "at home" : "somewhere")}", agent.Id == item.Doer);
            foreach (var mood in agent.Life?.Moodlets.Where((mood) => !Secrets.Is(agent, mood)) ?? Enumerable.Empty<Moodlet>()) if (mood.Id.StartsWith("dark:", StringComparison.Ordinal)) Say($"mood: {Shape(world, mood.Label, agent.Id, item.Victim)}", agent.Id == item.Doer);
        }
    }

    /// <summary>A sentence tells when it is said often enough to be learnt, and never of the other side.</summary>
    static IEnumerable<string> Telling(Dictionary<string, (int Doer, int Other)> said, int often = 7) =>
        said.Where((row) => !Shows(row.Key[(row.Key.IndexOf(": ", StringComparison.Ordinal) + 2)..]) && (row.Value.Doer >= often && row.Value.Other == 0 || row.Value.Other >= often * 6 && row.Value.Doer == 0))
            .Select((row) => $"{row.Key}  (the one who did it {row.Value.Doer}, others {row.Value.Other})");

    [Fact]
    public void NoSentenceIsOnlyEverSaidOfTheOneWhoDidIt()
    {
        foreach (var way in new[] { "candlestick", "dark", "stairs" })
            for (var n = 1; n <= 60; n++)
            {
                var (world, plan) = CrimeDeedTests.Eve(way, $"p{n}");
                // (Whoever did it lives with somebody, as others do; has an alibi or has none; and is not the only one who had it in for them.)
                Life.Relocate(world, CrimeSample.P(world, "soren"), CrimeSample.P(world, plan.Who).HouseholdId);
                if (n % 2 == 0) plan.Alibi = null;
                if (n % 3 != 0) CrimeMotiveTests.Feud(world, n % 3 == 1 ? "ren" : "tess", plan.Target, 20);
                var state = Crime.StateOf(world);
                var now = Life.Now(world);
                var place = Trail.PlaceOf(CrimeSample.P(world, plan.Target));
                // An evening as evenings are: neighbours have called, some are out, one comes home later.
                var others = world.Agents.Where((agent) => agent.Id != plan.Who && agent.Id != plan.Target && Grown.Is(agent)).OrderBy((agent) => Life.Hash(world, agent.Id, "evening" + n)).ToList();
                foreach (var one in others.Take(2)) state.Trail.Add(new Stay { Who = one.Id, Place = place, From = now - 200, Until = now - 150 });
                foreach (var one in others.Skip(1).Take(3).Append(CrimeSample.P(world, plan.Who)))
                {
                    state.Trail.RemoveAll((stay) => stay.Who == one.Id && stay.Place == one.HomeChunkId);
                    state.Trail.Add(new Stay { Who = one.Id, Place = one.HomeChunkId, From = now - 300, Until = now - 20 - 9 * others.IndexOf(one) });
                    foreach (var mate in world.Agents.Where((agent) => agent.Id != one.Id && agent.HouseholdId == one.HouseholdId)) state.Trail.Add(new Stay { Who = mate.Id, Place = one.HomeChunkId, From = now - 300, Until = now });
                }
                foreach (var (one, back) in others.Take(4).Append(CrimeSample.P(world, plan.Who)).Select((one, i) => (one, 3 + i * 7)))
                    if (others.Contains(one)) plan.Seen.Add(new Sighting { Of = one.Id, Who = others.Last().Id, Place = "cinder-street", X = 26 + (back % 2 == 0 ? 6 : 30), Z = -8, At = now - back });
                    else foreach (var witness in others.Skip(4).Take(2)) plan.Seen.Add(new Sighting { Who = witness.Id, Place = "cinder-street", X = 26 + (n % 2 == 0 ? 6 : 30), Z = -8, At = now - 4 });
                for (var i = 0; i < 6 && plan.CaseId == null && plan.State != "over"; i++) { world.Clock.Minute += 1; Trail.Minute(world, state, Life.Now(world)); Plots.Minute(world, state, Life.Now(world)); }
                if (Crime.CaseOf(world, plan.CaseId) is not { } item) continue;
                // (One or two were between two places just then.)
                item.Stays.RemoveAll((stay) => (stay.Who == others[5].Id || stay.Who == others[6].Id) && stay.From <= item.At && stay.Until >= item.At);
                // Home again, some sooner and some later, the one who did it among them.
                world.Clock.Minute += 40;
                var late = Life.Now(world);
                foreach (var one in others.Skip(2).Take(3)) { state.Trail.Add(new Stay { Who = one.Id, Place = "ash-house", From = late - 25, Until = late }); }
                state.Trail.Add(new Stay { Who = "adele", Place = "ash-house", From = late - 400, Until = late });
                if (n % 2 == 0) { var who = CrimeSample.P(world, plan.Who); (who.X, who.Z) = (10, 8); item.Stays.Add(new Stay { Who = "adele", Place = "ash-house", From = late - 400, Until = late }); var ear = CrimeSample.P(world, "adele"); (ear.X, ear.Z) = (9, 8); Traces.CameIn(world, plan, item, who, late); }
                world.Clock.Minute += 115;
                Traces.CameToo(world, item, Life.Now(world));
                if (item.State == "hidden") { item.Found = Life.Now(world); Crime.Report(world, item.Id, others[0].Id); }
                world.Clock.Day += 1;
                world.Clock.Minute = 10 * 60;
                for (var day = 0; day < 2; day++)
                {
                    Aftermath.HalfHour(world, state, Life.Now(world));
                    Traces.Manner(world, item, CrimeSample.P(world, plan.Who), 60, Life.Now(world));
                    world.Clock.Day += 1;
                }
                Case(world, item);
            }
        Assert.True(_said.Values.Sum((row) => row.Doer) > 500 && _said.Values.Sum((row) => row.Other) > 1000);
        var telling = Telling(_said).ToList();
        Assert.True(telling.Count == 0, "Said of one side alone:\n" + string.Join("\n", telling));
        // Nor does the same thing weigh more against one than against another: the points on the board would say it.
        WeighTheSame("print", "manner", "quarrel");
        // And the evidence that is left out by name is truly there to be found, or the list is out of date.
        Assert.Contains(_said.Keys, (key) => Shows(key[(key.IndexOf(": ", StringComparison.Ordinal) + 2)..]));
    }

    /// <summary>
    /// The board has the hour of the deed, and a witness gives one as well: how far apart the two are may not say who it was. Ordinary lanes, for the
    /// evening makes these; every sentence with an hour in it, by its shape and by how long before or after it was.
    /// </summary>
    [Fact]
    public void NoHourIsOnlyEverThatOfTheOneWhoDidIt()
    {
        var asked = Environment.GetEnvironmentVariable("HEARTH_HOURS");
        var parts = (asked is { Length: > 0 } ? asked : "960101 7").Split(' ').Select(int.Parse).ToArray();
        var said = new SortedDictionary<string, (List<double> Doer, List<double> Other)>(StringComparer.Ordinal);
        for (var seed = parts[0]; seed < parts[0] + parts[1]; seed++)
        {
            BuildLife.ResetPublished();
            foreach (var real in NaturalCases.Natural(seed, 4))
            {
                var world = SaveFormat.LoadWorld(real.Save);
                world.Clock.TimeScale = Time.PACE_SCALE[3];
                var item = Crime.CaseOf(world, real.CaseId)!;
                while (Life.Now(world) < item.At + 190) SimLoop.Simulate(world, 1);
                foreach (var clue in Crime.StateOf(world).Clues.Where((clue) => clue.CaseId == real.CaseId && clue.Points != null && clue.Mistaken != true)) Weigh(world, item, clue);
                foreach (var clue in Crime.StateOf(world).Clues.Where((clue) => clue.CaseId == real.CaseId && clue.Points != null && clue.Mistaken != true && Regex.IsMatch(clue.Text, "[0-9]:[0-9]")))
                {
                    var shape = Shape(world, clue.Text, clue.Points!, item.Victim);
                    if (Shows(shape)) continue;
                    var kind = shape.StartsWith("I saw", StringComparison.Ordinal) ? "I saw <X>" : shape;
                    if (!said.TryGetValue(kind, out var row)) said[kind] = row = (new(), new());
                    (clue.Points == item.Doer ? row.Doer : row.Other).Add(clue.At - item.At);
                }
            }
        }
        var bad = new List<string>();
        (string Name, double From, double Until)[] spans = { ("over an hour before", -9999, -60), ("half an hour to an hour before", -60, -30), ("up to half an hour before", -30, 0.5), ("up to half an hour after", 0.5, 30), ("half an hour to an hour after", 30, 61), ("later", 61, 9999) };
        foreach (var (kind, (doer, other)) in said)
            foreach (var (name, from, until) in spans)
            {
                var (mine, theirs) = (doer.Count((at) => at > from && at <= until), other.Count((at) => at > from && at <= until));
                if (asked != null) Console.WriteLine($"OUT HOUR\t{mine}\t{theirs}\t{doer.Count}\t{other.Count}\t{name}\t{kind}");
                if (mine >= 7 && theirs == 0) bad.Add($"{kind}, {name}: the one who did it {mine} of {doer.Count}, others {theirs} of {other.Count}");
            }
        Assert.True(said.Values.Sum((row) => row.Doer.Count) > 20 && said.Values.Sum((row) => row.Other.Count) > 20);
        Assert.True(bad.Count == 0, string.Join("\n", bad));
        WeighTheSame("trace", "seen");
    }

    /// <summary>Whoever is sent somewhere by a plan walks like anybody else, and what a dead man's list says is no more than that they have not been seen.</summary>
    [Fact]
    public void TheListOfPeopleKnowsNothing()
    {
        var doing = new Dictionary<string, (int Doer, int Other)>(StringComparer.Ordinal);
        // (Beside everybody else, the very same person on the same lane with nothing in mind: what they do by nature tells nothing.)
        foreach (var planned in new[] { true, false })
        {
        BuildLife.ResetPublished();
        var world = CrimePathTests.Bad(seed: 19);
        var me = world.Agents.First((agent) => agent.Role == "player");
        foreach (var other in world.Agents.Where((agent) => agent != me)) SocialModel.Feelings(world, me.Id, other.Id).Familiarity = SocialModel.Feelings(world, other.Id, me.Id).Familiarity = 60;
        var plan = planned ? CrimePathTests.Begin(world) : new Plan();
        CrimePathTests.Play(world, planned ? 5 : 12, null, (w) =>
        {
            if (planned) { CrimePathTests.Hold(w, 90); plan.Doubt = Math.Min(plan.Doubt, 20); }
            else w.Life!.Crime!.Calm = double.MaxValue;
            foreach (var bond in Hearth.Hud.HudCapture.Capture(w, me.Id)!.Bonds) { var what = Regex.Replace(bond.Activity, "^(Ride to|Walk to|Step off at) the .*", "$1 work"); var had = doing.GetValueOrDefault(what); doing[what] = bond.AgentId == plan.Who ? (had.Doer + 1, had.Other) : (had.Doer, had.Other + 1); }
        });
        }
        Assert.DoesNotContain("Go here", doing.Keys);
        Assert.Contains("Walking", doing.Keys);
        Assert.DoesNotContain(doing, (row) => row.Value.Doer >= 8 && row.Value.Other == 0);
    }

    [Fact]
    public void WhoeverLiesUnfoundHasOnlyNotBeenSeen()
    {
        var world = CrimeSample.Lane();
        Crime.SetDark(world, "everyone");
        var me = world.Agents.First((agent) => agent.Role == "player");
        SocialModel.Feelings(world, me.Id, "hugo").Familiarity = SocialModel.Feelings(world, "hugo", me.Id).Familiarity = 60;
        world.Clock.Minute = 20 * 60 + 40;
        HudBondOf(world, me, "hugo", out var before);
        var item = CrimeSample.Stage(world, "killing", false);
        Aftermath.Killed(world, Crime.StateOf(world), item, CrimeSample.P(world, "hugo"), Life.Now(world));
        world = SaveFormat.LoadWorld(SaveFormat.SaveWorld(world, "x"));
        me = world.Agents.First((agent) => agent.Role == "player");
        Assert.True(HudBondOf(world, me, "hugo", out var after));
        Assert.Equal((before.Word, before.Title, before.Stage, before.FullName), (after.Word, after.Title, after.Stage, after.FullName));
        Assert.Equal("Not seen since 20:30", after.Activity);
        world.Clock.Day += 1;
        world.Clock.Minute = 7 * 60;
        HudBondOf(world, me, "hugo", out after);
        Assert.Equal("Not seen since 20:30 yesterday", after.Activity);
        Aftermath.Alarm(world, Crime.CaseOf(world, item.Id)!, CrimeSample.P(world, "nia"), Life.Now(world));
        Assert.False(HudBondOf(world, me, "hugo", out _));
    }

    /// <summary>And at home: they keep their place in the household, its count and its tree, until they are found.</summary>
    [Fact]
    public void AHousemateLyingUnfoundIsStillOfTheHousehold()
    {
        var world = CrimeSample.Lane();
        Crime.SetDark(world, "everyone");
        var hugo = CrimeSample.P(world, "hugo");
        var me = world.Agents.First((agent) => agent.Id != "hugo" && Grown.Is(agent) && agent.HouseholdId != hugo.HouseholdId);
        foreach (var agent in world.Agents) agent.Role = agent == me ? "player" : "resident";
        Life.Relocate(world, hugo, me.HouseholdId);
        // (First in the list, so that it can be seen that they do not go to the end of it.)
        var home = Households.HouseholdById(world, me.HouseholdId)!;
        home.MemberIds.Remove("hugo");
        home.MemberIds.Insert(0, "hugo");
        world.Clock.Minute = 20 * 60 + 40;
        SocialModel.Feelings(world, me.Id, "hugo").Familiarity = SocialModel.Feelings(world, "hugo", me.Id).Familiarity = 60;
        var close = SocialModel.Feelings(world, me.Id, "hugo").Closeness = 47;
        var before = Seen(world, me);
        var item = CrimeSample.Stage(world, "killing", false);
        Aftermath.Killed(world, Crime.StateOf(world), item, hugo, Life.Now(world));
        world = SaveFormat.LoadWorld(SaveFormat.SaveWorld(world, "x"));
        me = world.Agents.First((agent) => agent.Role == "player");
        var after = Seen(world, me);
        Assert.Equal(before.Members.Select((row) => (row.Id, row.Name)), after.Members.Select((row) => (row.Id, row.Name)));
        Assert.All(before.Members, (row) => Assert.Null(row.Missing));
        Assert.Equal("Not seen since 20:30", after.Members[0].Missing);
        Assert.All(after.Members.Skip(1), (row) => Assert.Null(row.Missing));
        Assert.Equal(before.People["hugo"], after.People["hugo"]);
        Assert.Equal(before.Family!.Beds, after.Family!.Beds);
        Assert.Equal(Cells(before, "hugo"), Cells(after, "hugo"));
        Assert.NotNull(Crime.StateOf(world).Bodies[0].Look);
        Assert.Equal(close, Crime.StateOf(world).Bodies[0].Known.Single((row) => row.Who == me.Id).Mine);
        Aftermath.Alarm(world, Crime.CaseOf(world, item.Id)!, CrimeSample.P(world, "nia"), Life.Now(world));
        after = Seen(world, me);
        Assert.DoesNotContain(after.Members, (row) => row.Id == "hugo");
        Assert.True(after.Family!.Kin["hugo"].Rows.SelectMany((row) => row).Single((cell) => cell.Id == "hugo").Gone);
    }

    /// <summary>The house of somebody who lived alone is theirs on every list until they are found, through a save as well; then it is empty.</summary>
    [Fact]
    public void TheHouseOfSomebodyUnfoundIsStillTheirs()
    {
        var world = CrimeSample.Lane();
        Crime.SetDark(world, "everyone");
        var me = world.Agents.First((agent) => agent.Role == "player");
        var hugo = CrimeSample.P(world, "hugo");
        Assert.Single(Households.HouseholdById(world, hugo.HouseholdId)!.MemberIds);
        List<(string, string, bool)> Homes() => Seen(world, me).Homes.Select((home) => (home.Id, home.Name, home.Played)).ToList();
        List<(string, double, string?)> Offers() => HomeHousing.Homes(world, me.HouseholdId).Select((offer) => (offer.Lot, offer.Price, offer.Reason)).ToList();
        var (homes, offers) = (Homes(), Offers());
        var item = CrimeSample.Stage(world, "killing", false);
        Aftermath.Killed(world, Crime.StateOf(world), item, hugo, Life.Now(world));
        Assert.Equal(homes, Homes());
        Assert.Equal(offers, Offers());
        world = SaveFormat.LoadWorld(SaveFormat.SaveWorld(world, "x"));
        me = world.Agents.First((agent) => agent.Role == "player");
        Assert.Equal(homes, Homes());
        Assert.Equal(offers, Offers());
        Assert.DoesNotContain("orchard-house", Lodging.EmptyHouses(world));
        world.Clock.TimeScale = Time.PACE_SCALE[3];
        for (var n = 0; n < 5; n++) SimLoop.Simulate(world, 1);
        Aftermath.Alarm(world, Crime.CaseOf(world, item.Id)!, CrimeSample.P(world, "nia"), Life.Now(world));
        Assert.DoesNotContain(Homes(), (home) => home.Item1 == hugo.HouseholdId);
        Assert.DoesNotContain(world.Economy!.Households, (home) => home.Id == hugo.HouseholdId);
        Assert.DoesNotContain(world.Economy.Leases, (lease) => lease.OccupantHouseholdId == hugo.HouseholdId);
    }

    /// <summary>A name alone does not take the file away from somebody's cousin; what is enough for an arrest does.</summary>
    [Fact]
    public void TheFileGoesOnOnlyWhenThereIsEnoughAgainstOnesOwn()
    {
        var world = CrimeSample.Lane();
        Crime.SetDark(world, "everyone");
        var (officer, own) = (CrimeSample.P(world, "nia"), CrimeSample.P(world, "ren"));
        Life.Relocate(world, own, officer.HouseholdId);
        PoliceDay.Register(world);
        Careers.TakeOn(world, officer, Careers.Police);
        while (Life.JobStep(world, officer.Id) < 3 && Life.Promote(world, officer, false)) { }
        var item = Crime.Happened(world, "attempt", "orchard-house", 10, -17, 0, "hugo", "maren");
        Crime.Reported(world, item, "hugo");
        Assert.True(Crime.Lead(world, item.Id, officer.Id));
        void Against(string shows, double strength)
        {
            var clue = Crime.Leave(world, new Clue { CaseId = item.Id, Kind = "print", Shows = shows, Strength = strength, Points = own.Id, Maker = own.Id, Source = "test", Text = "x", Place = item.Place });
            (clue.State, clue.FoundBy, clue.FoundAt) = ("found", officer.Id, Life.Now(world));
        }
        Against("chance", 0.5);
        Assert.Null(Detecting.Name(world, item.Id, own.Id, officer.Id));
        Assert.True(Law.Weigh(world, item, own.Id).Total < Law.ARREST);
        Assert.Equal(officer.Id, item.Lead);
        Against("motive", 0.8);
        Assert.True(Law.Weigh(world, item, own.Id).Total >= Law.ARREST);
        Crime.HandOn(world, item);
        Assert.NotEqual(officer.Id, item.Lead);
        Assert.NotNull(Law.MayArrest(world, item.Id, own.Id, officer.Id));
    }

    /// <summary>What a housemate's card says of a walk, walk by walk, for the one with a plan and for the others under the same roof.</summary>
    [Fact]
    public void AHousematesWalksReadTheSameWithAPlan()
    {
        var walks = new SortedDictionary<string, (int Doer, int Other)>(StringComparer.Ordinal);
        for (var seed = 960201; seed < 960204; seed++)
        {
            BuildLife.ResetPublished();
            var world = CrimeSample.NewGame(seed);
            world.Clock.TimeScale = Time.PACE_SCALE[3];
            while (world.Clock.Day < 4) SimLoop.Simulate(world, 1);
            var me = world.Agents.First((agent) => agent.Role == "player");
            var mates = world.Agents.Where((agent) => agent != me && Grown.Is(agent)).Take(4).ToList();
            foreach (var mate in mates) if (mate.HouseholdId != me.HouseholdId) Life.Relocate(world, mate, me.HouseholdId);
            var doer = mates[0];
            var target = world.Agents.First((agent) => agent != me && !mates.Contains(agent) && Grown.Is(agent) && agent.HouseholdId != me.HouseholdId && !Plots.OnlyCarer(world, agent));
            CrimeMotiveTests.Feud(world, doer.Id, target.Id, 20);
            doer.Life!.Traits = new() { "hot-headed", "grudge-holder" };
            Crime.StateOf(world).Grudges.Add(new Grudge { Who = doer.Id, Target = target.Id, Kind = "feud", Text = "x", Heat = 95, Since = 0, Eased = Life.Now(world) });
            if (Plots.Begin(world, doer, target).Plan is not { } plan) continue;
            var last = new Dictionary<string, Hearth.Core.Sim.Action?>();
            var end = Life.Now(world) + 8 * 1440;
            while (Life.Now(world) < end && world.Agents.Contains(me))
            {
                SimLoop.Simulate(world, 0.3);
                if (plan.State != "over") { plan.Doubt = 0; if (Brooding.GrudgeOf(world, doer.Id, target.Id) is { } hot) hot.Heat = 95; }
                foreach (var mate in mates)
                {
                    if (!world.Agents.Contains(mate) || ReferenceEquals(last.GetValueOrDefault(mate.Id), mate.Action)) continue;
                    last[mate.Id] = mate.Action;
                    if (mate.Action is not { Type: "go" }) continue;
                    var what = Hearth.Hud.HudCapture.DoingOf(world, me, mate) is { } doing ? Regex.Replace(doing.Label, @"\b(To|to|at) .*", "$1 ..") : "nothing";
                    var had = walks.GetValueOrDefault(what);
                    walks[what] = mate == doer ? (had.Doer + 1, had.Other) : (had.Doer, had.Other + 1);
                }
            }
        }
        foreach (var (what, (mine, theirs)) in walks) Console.WriteLine($"OUT CARD\t{mine}\t{theirs}\t{what}");
        Assert.False(walks.ContainsKey("nothing"));
        var (one, three) = walks["Walking"];
        Assert.True(one > 5 && three > one, $"“Walking”: the one with the plan {one}, the three others {three}");
    }

    /// <summary>A housemate with a plan is walking, as others are, and stops when they are asked to: not to set out again four minutes later.</summary>
    [Fact]
    public void AHousemateWithAPlanCanBeStopped()
    {
        var world = CrimePathTests.Bad(seed: 19);
        var plan = CrimePathTests.Begin(world);
        var who = CrimeSample.P(world, plan.Who);
        var me = world.Agents.First((agent) => agent.Role == "player" || agent != who && Grown.Is(agent) && agent.Id != plan.Target);
        foreach (var agent in world.Agents) agent.Role = agent == me ? "player" : "resident";
        if (who.HouseholdId != me.HouseholdId) Life.Relocate(world, who, me.HouseholdId);
        Hearth.Hud.HudQueueItem? doing = null;
        CrimePathTests.Play(world, 6, () => doing != null, (w) =>
        {
            CrimePathTests.Hold(w, 90);
            plan.Doubt = Math.Min(plan.Doubt, 20);
            if (doing == null && plan.Errand is { Sent: > 0 } && Actions.Sent(who)) doing = Hearth.Hud.HudCapture.DoingOf(w, me, who);
        });
        Assert.NotNull(doing);
        Assert.Equal("Walking", doing!.Label);
        Assert.StartsWith("Ask ", doing.Hint);
        HouseholdSay.Stop(world, who);
        Assert.False(Actions.Sent(who));
        Assert.Null(plan.Errand);
        for (var n = 0; n < 60; n++) { SimLoop.Simulate(world, 1); Assert.Null(plan.Errand); }
    }

    static Hearth.Hud.HudState Seen(World world, Agent me)
    {
        Hearth.Hud.HudCapture.Invalidate(world);
        return Hearth.Hud.HudCapture.Capture(world, me.Id)!;
    }

    static List<(string, string, string, bool)> Cells(Hearth.Hud.HudState state, string id) => state.Family!.Kin[id].Rows.SelectMany((row) => row).Select((cell) => (cell.Id, cell.Word, cell.Note, cell.Gone)).ToList();

    static bool HudBondOf(World world, Agent me, string id, out Hearth.Hud.HudBond bond)
    {
        Hearth.Hud.HudCapture.Invalidate(world);
        bond = Hearth.Hud.HudCapture.Capture(world, me.Id)!.Bonds.Find((row) => row.AgentId == id)!;
        return bond != null;
    }

    [Fact]
    public void OverOrdinaryLanes()
    {
        if (Environment.GetEnvironmentVariable("HEARTH_TELLS") is not { Length: > 0 } asked) return;
        var parts = asked.Split(' ').Select(int.Parse).ToArray();
        for (var seed = parts[0]; seed < parts[0] + parts[1]; seed++)
        {
            BuildLife.ResetPublished();
            if (NaturalCases.Natural(seed, 1).FirstOrDefault() is not { } real) continue;
            var world = SaveFormat.LoadWorld(real.Save);
            world.Clock.TimeScale = Time.PACE_SCALE[3];
            var end = Life.Now(world) + 2 * 1440;
            while (Life.Now(world) < end) SimLoop.Simulate(world, 1);
            if (Crime.CaseOf(world, real.CaseId) is { } item) Case(world, item);
        }
        foreach (var (shape, (doer, other)) in _said) Console.WriteLine($"OUT TELL\t{doer}\t{other}\t{(Shows(shape[(shape.IndexOf(": ", StringComparison.Ordinal) + 2)..]) ? "evidence" : "")}\t{shape}");
    }
}

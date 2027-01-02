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
                // (Where it lies is as plain as what it is.)
                if (Hearth.Core.Sim.Layout.ChunkById(item.Place)?.Kind == "house") Say($"read: {Shape(world, clue.Text, clue.Points, item.Victim)}, at a house", clue.Points == item.Doer);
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

    const string TOLD = "960401 14", HOURS = "960101 7";

    static readonly Dictionary<int, List<NaturalCases.Real>> Lived = new();

    /// <summary>What happened in a lane in its time. Living through one is the dear part, so each is lived once for all who ask about it.</summary>
    static List<NaturalCases.Real> Lane(int seed) => Lived.TryGetValue(seed, out var had) ? had : Lived[seed] = NaturalCases.Natural(seed, 4).ToList();

    /// <summary>
    /// Everybody is asked, and says something or nothing. Neither may say who it was: whoever did it has eyes and ears too, and tells of what they
    /// truly saw about as often as the others do.
    /// </summary>
    [Fact]
    public void WhoTellsSomethingIsNotClearedByIt()
    {
        var asked = Environment.GetEnvironmentVariable("HEARTH_TOLD");
        var parts = (asked is { Length: > 0 } ? asked : TOLD).Split(' ').Select(int.Parse).ToArray();
        var told = new SortedDictionary<string, (int Doer, int OfDoer, int Other, int OfOther)>(StringComparer.Ordinal);
        for (var seed = parts[0]; seed < parts[0] + parts[1]; seed++)
        {
            BuildLife.ResetPublished();
            foreach (var real in Lane(seed))
                foreach (var late in new[] { false, true })
                {
                    var world = SaveFormat.LoadWorld(real.Save);
                    world.Clock.TimeScale = Time.PACE_SCALE[3];
                    var item = Crime.CaseOf(world, real.CaseId)!;
                    if (late) while (Life.Now(world) < item.At + 200) SimLoop.Simulate(world, 1);
                    foreach (var agent in world.Agents.Where((agent) => Grown.Is(agent) && agent.Id != item.Victim).ToList())
                        foreach (var topic in new[] { "saw", "heard" })
                        {
                            if (Detecting.Ask(world, item.Id, agent.Id, Crime.TOWN, topic, "calm", 0.6).Statement is not { } said) continue;
                            var key = $"{topic}{(late ? ", hours later" : "")}";
                            var had = told.GetValueOrDefault(key);
                            var tells = said.Clues.Count > 0 ? 1 : 0;
                            told[key] = agent.Id == item.Doer ? (had.Doer + tells, had.OfDoer + 1, had.Other, had.OfOther) : (had.Doer, had.OfDoer, had.Other + tells, had.OfOther + 1);
                        }
                }
        }
        var bad = new List<string>();
        foreach (var (key, (doer, of, other, all)) in told)
        {
            if (asked != null) Console.WriteLine($"OUT TOLD\t{doer}\t{of}\t{other}\t{all}\t{key}");
            var (mine, theirs) = ((double)doer / Math.Max(1, of), (double)other / Math.Max(1, all));
            if (Math.Abs(mine - theirs) > 0.22) bad.Add($"{key}: the one who did it {doer} of {of}, others {other} of {all}");
        }
        Assert.True(bad.Count == 0, string.Join("\n", bad));
    }

    /// <summary>
    /// The board has the hour of the deed, and a witness gives one as well: how far apart the two are may not say who it was. Ordinary lanes, for the
    /// evening makes these; every sentence with an hour in it, by its shape and by how long before or after it was.
    /// </summary>
    [Fact]
    public void NoHourIsOnlyEverThatOfTheOneWhoDidIt()
    {
        var asked = Environment.GetEnvironmentVariable("HEARTH_HOURS");
        var parts = (asked is { Length: > 0 } ? asked : HOURS).Split(' ').Select(int.Parse).ToArray();
        var said = new SortedDictionary<string, (List<double> Doer, List<double> Other)>(StringComparer.Ordinal);
        for (var seed = parts[0]; seed < parts[0] + parts[1]; seed++)
        {
            BuildLife.ResetPublished();
            foreach (var real in Lane(seed))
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
            foreach (var bond in Hearth.Hud.HudCapture.Capture(w, me.Id)!.Bonds)
            {
                // Compare the activity, not an individual sighting time. The exact clock and day are checked below.
                var what = Regex.Replace(bond.Activity, "^(Ride to|Walk to|Step off at) the .*", "$1 work");
                what = Regex.Replace(what, "^Last seen at [0-9]{2}:[0-9]{2}( yesterday| on [A-Z][a-z]+|, days ago)?$", "Last seen");
                var had = doing.GetValueOrDefault(what);
                doing[what] = bond.AgentId == plan.Who ? (had.Doer + 1, had.Other) : (had.Doer, had.Other + 1);
            }
        });
        }
        Assert.DoesNotContain("Go here", doing.Keys);
        Assert.Contains("Walking", doing.Keys);
        Assert.DoesNotContain(doing, (row) => row.Value.Doer >= 8 && row.Value.Other == 0);
    }

    /// <summary>
    /// Somebody of the house is killed: not a word changes on any screen, nor when the game is saved and read back before they are found. Six hours after
    /// somebody of the house last saw them they have "not been seen since", as anybody living has who has been out of sight for as long.
    /// </summary>
    [Theory]
    [InlineData(true)] [InlineData(false)]
    public void NothingIsSaidOfWhoeverLiesUnfound(bool mate)
    {
        var world = CrimeSample.NewGame(960301);
        Crime.SetDark(world, "everyone");
        world.Clock.TimeScale = Time.PACE_SCALE[3];
        while (world.Clock.Day < 6 || world.Clock.Minute < 1235) SimLoop.Simulate(world, 1);
        var me = world.Agents.First((agent) => agent.Role == "player");
        // Stage an unseen disappearance. A person standing beside the player would have a real Talk prompt.
        var victim = world.Agents.First((agent) => agent.HouseholdId != me.HouseholdId && Grown.Is(agent) &&
            !Plots.OnlyCarer(world, agent) && double.Hypot(agent.X - me.X, agent.Z - me.Z) > Sight.RANGE);
        if (mate && victim.HouseholdId != me.HouseholdId) Life.Relocate(world, victim, me.HouseholdId);
        foreach (var (a, b) in new[] { (me, victim), (victim, me) }) SocialModel.Feelings(world, a.Id, b.Id).Familiarity = 60;
        // (Nobody is killed in the middle of a talk: whoever means to waits until they are alone.)
        if (SocialModel.GroupOf(world, victim.Id) != null) Actions.LeaveTalk(world, victim);
        Happenings.HostGathering(world, victim.Id, "supper", $"{Life.First(victim)}'s supper", world.Clock.Day + 1, 18 * 60, 20 * 60, null, new List<string> { me.Id });
        Wants.Offer(world, me, "gift", victim.Id, $"Bring {Life.First(victim)} a small gift", true);
        var state = Crime.StateOf(world);
        (state.SeenBy, state.LastSeen[victim.Id]) = (me.HouseholdId, Life.Now(world));
        // (Nobody of them has work tomorrow: what is said in somebody's hours has a test of its own.)
        world.Economy = world.Economy! with { Households = world.Economy.Households.Select((home) => home with { Employments = new() }).ToList() };
        var before = Words(world, me);
        // (A few lines are worked out by the minute and not saved, of anybody: after a load it has to read as the same lane does with nobody killed.)
        World Read(World from) { var back = SaveFormat.LoadWorld(SaveFormat.SaveWorld(from, "x")); foreach (var agent in back.Agents) Moods.Refresh(back, agent); return back; }
        var alive = Read(world);
        var loaded = Words(alive, alive.Agents.First((agent) => agent.Role == "player"));
        BuildLife.PublishHousehold(world);
        var who = victim.Id;
        var item = Crime.Happened(world, "killing", victim.HomeChunkId, victim.X, victim.Z, 0, who, world.Agents.First((agent) => agent != me && agent != victim && Grown.Is(agent)).Id);
        Aftermath.Killed(world, state, item, victim, Life.Now(world));
        Assert.DoesNotContain(world.Agents, (agent) => agent.Id == who);
        Assert.Equal(before, Words(world, me));
        // Reading leaves nothing behind.
        Assert.DoesNotContain(world.Agents, (agent) => agent.Id == who);
        Assert.DoesNotContain(world.Society!.Feelings, (row) => row.From == who || row.To == who);
        Assert.DoesNotContain(world.Life!.Bonds, (row) => row.A == who || row.B == who);
        Assert.DoesNotContain(me.Life!.Wants, (want) => want.Target == who);
        world = Read(world);
        me = world.Agents.First((agent) => agent.Role == "player");
        Assert.Equal(loaded, Words(world, me));
        // Six hours on, and somebody living has been out of sight for as long.
        // (Nobody the house has before its eyes: of them it says what they are doing.)
        var eyes = world.Agents.Where((agent) => agent.HouseholdId == me.HouseholdId).ToList();
        var living = world.Agents.First((agent) => agent != me && Grown.Is(agent) &&
            eyes.All((eye) => eye == agent || Trail.PlaceOf(eye) != Trail.PlaceOf(agent) && double.Hypot(eye.X - agent.X, eye.Z - agent.Z) > Sight.RANGE) && Hearth.Core.Sim.Relationships.RelationshipsFor(world, me.Id).Any((row) => row.Other == agent));
        Crime.StateOf(world).LastSeen[living.Id] = Life.Now(world);
        string Says(string id) => Seen(world, me).Bonds.Find((row) => row.AgentId == id)!.Activity;
        var (was, minute) = (Says(who), world.Clock.Minute);
        Assert.DoesNotContain("Last seen", was);
        (world.Clock.Day, world.Clock.Minute) = (world.Clock.Day + 1, minute + 365 - 1440);
        Assert.Matches("^Last seen at [0-9:]+ yesterday$", Says(who));
        Assert.Equal(Says(who), Says(living.Id));
        if (mate) Assert.Equal(Says(who), Seen(world, me).Members.Single((row) => row.Id == who).Missing);
        world.Clock.Day += 2;
        Assert.Matches("^Last seen at [0-9:]+ on [A-Z][a-z]+$", Says(who));
        // And once they are found, it is all as it is.
        Aftermath.Alarm(world, Crime.CaseOf(world, item.Id)!, CrimeSample.P(world, me.Id), Life.Now(world));
        Assert.DoesNotContain(Seen(world, me).Bonds, (row) => row.AgentId == who);
        Assert.DoesNotContain(Seen(world, me).Members, (row) => row.Id == who);
        Assert.Null(Believed.Unfound(world, who));
    }

    /// <summary>A lane on its eighth day, with everybody's jobs, and somebody of it who can be killed.</summary>
    static (World World, string Who) Eighth(double seed, double minute, Func<World, Agent, bool>? fits = null)
    {
        BuildLife.ResetPublished();
        var world = CrimeSample.NewGame(seed);
        Crime.SetDark(world, "everyone");
        world.Clock.TimeScale = Time.PACE_SCALE[3];
        while (world.Clock.Day < 7 || world.Clock.Minute < minute) SimLoop.Simulate(world, 1);
        var me = Player(world);
        var who = world.Agents.First((agent) => agent != me && Grown.Is(agent) && agent.HouseholdId != me.HouseholdId && !Plots.OnlyCarer(world, agent) && (fits == null || fits(world, agent)));
        foreach (var (a, b) in new[] { (me, who), (who, me) }) SocialModel.Feelings(world, a.Id, b.Id).Familiarity = 60;
        if (SocialModel.GroupOf(world, who.Id) != null) Actions.LeaveTalk(world, who);
        return (world, who.Id);
    }

    static Agent Player(World world) => world.Agents.First((agent) => agent.Role == "player");

    static World Dead(World world, string who)
    {
        var dead = SaveFormat.LoadWorld(SaveFormat.SaveWorld(world, "x"));
        dead.Clock.TimeScale = world.Clock.TimeScale;
        var victim = CrimeSample.P(dead, who);
        var item = Crime.Happened(dead, "killing", victim.HomeChunkId, victim.X, victim.Z, victim.Story ?? 0, who, dead.Agents.First((agent) => agent.Role != "player" && agent != victim && Grown.Is(agent)).Id);
        Aftermath.Killed(dead, Crime.StateOf(dead), item, victim, Life.Now(dead));
        return dead;
    }

    /// <summary>"Look at them": to somebody before their eyes; to anybody else, dead or alive, where the house would look, and it is said why there.</summary>
    [Fact]
    public void SomebodyIsLookedForInTheSamePlaceDeadOrAlive()
    {
        var (world, who) = Eighth(960501, 1100, (w, agent) => Commute.Schedule(w, agent) is { } job && Town.WorkDay(job.Site.CareerId, 8));
        var state = Crime.StateOf(world);
        var me = Player(world);
        foreach (var mate in world.Agents.Where((agent) => agent.HouseholdId == me.HouseholdId)) { Actions.CancelAction(world, mate); (mate.X, mate.Z, mate.Story) = (10, 8, 0); }
        var them = CrimeSample.P(world, who);
        Actions.CancelAction(world, them);
        var home = Households.DoorStep(them.HomeChunkId)!.Value;
        (them.X, them.Z) = (them.X, them.Z);
        var dead = Dead(world, who);
        void Same(Action<World> set, string line)
        {
            set(world); set(dead);
            var (a, b) = (Believed.Seek(world, who), Believed.Seek(dead, who));
            Assert.Equal(a, b);
            Assert.StartsWith(Life.First(them) + line, a!.Line);
        }
        Same((w) => { w.Life!.Crime!.LastSeen.Remove(who); w.Life.Crime.LastSpot.Remove(who); }, " lives here");
        Assert.Equal((home.X, home.Z), (Believed.Seek(dead, who)!.X, Believed.Seek(dead, who)!.Z));
        Same((w) => { w.Life!.Crime!.LastSeen[who] = Life.Now(w) - 400; w.Life.Crime.LastSpot[who] = new SeenSpot { X = 26, Z = -4 }; }, " was last seen here at ");
        Assert.Equal((26.0, -4.0), (Believed.Seek(dead, who)!.X, Believed.Seek(dead, who)!.Z));
        var job = Commute.Schedule(world, them)!;
        Same((w) => (w.Clock.Day, w.Clock.Minute) = (8, job.Start + 60), " is at work here until ");
        Assert.Equal(Believed.Out(world, who), Believed.Out(dead, who));
        Assert.Equal($"At work until {Time.FormatClock(job.End)}", Believed.Out(dead, who));
        // Before their eyes: to them, and after them.
        (them.X, them.Z, them.Story) = (10.5, 8, 0);
        Assert.Equal(new Believed.Spotted(10.5, 8, 0, null), Believed.Seek(world, who));
        Assert.Null(Believed.Out(world, who));
        // With dark stories off, always.
        (them.X, them.Z) = (home.X, home.Z);
        Crime.SetDark(world, "off");
        Assert.Equal(new Believed.Spotted(home.X, home.Z, 0, null), Believed.Seek(world, who));
        Assert.Null(Believed.Out(world, who));
    }

    /// <summary>
    /// "Nobody answers": over the days of ordinary lanes, how often it is said of somebody living alone at each hour, and whether an hour is left in which it
    /// would only be said of the dead. <c>HEARTH_DOORS="seed count"</c> prints them.
    /// </summary>
    [Fact]
    public void NobodyAnswersIsSaidOfTheLivingAtEveryHour()
    {
        var asked = Environment.GetEnvironmentVariable("HEARTH_DOORS");
        var parts = (asked is { Length: > 0 } ? asked : "960511 4").Split(' ').Select(int.Parse).ToArray();
        var hours = new (int No, int All)[24];
        for (var seed = parts[0]; seed < parts[0] + parts[1]; seed++)
        {
            BuildLife.ResetPublished();
            var world = CrimeSample.NewGame(seed);
            Crime.SetDark(world, "everyone");
            world.Clock.TimeScale = Time.PACE_SCALE[3];
            var next = 0.0;
            while (world.Clock.Day < 8)
            {
                SimLoop.Simulate(world, 1);
                if (Life.Now(world) < next) continue;
                next = Life.Now(world) + 30;
                var me = Player(world);
                foreach (var home in world.Households.Where((home) => home.Id != me.HouseholdId && home.MemberIds.Count == 1))
                {
                    var hour = (int)(world.Clock.Minute % 1440 / 60);
                    var said = Believed.NobodyAnswers(world, home.Id);
                    Assert.True(said == null || said == $"Nobody answers at {home.Name} just now. Try again later");
                    hours[hour] = (hours[hour].No + (said != null ? 1 : 0), hours[hour].All + 1);
                }
            }
        }
        if (asked != null) for (var hour = 0; hour < 24; hour++) Console.WriteLine($"OUT DOOR\t{hour}\t{hours[hour].No}\t{hours[hour].All}");
        Assert.All(hours, (row) => Assert.True(row.All > 20 && row.No >= row.All * 0.35 && row.No <= row.All * 0.8, string.Join(" ", hours.Select((one, hour) => $"{hour}h {one.No}/{one.All}"))));
    }

    /// <summary>Somebody of a house with two in it lies unfound: the house is played all the same, as the other one.</summary>
    [Fact]
    public void AHouseWithSomebodyLeftInItIsPlayed()
    {
        var (world, who) = Eighth(960502, 1100);
        var mate = world.Agents.First((agent) => agent.Id != who && agent.Role != "player" && Grown.Is(agent) && agent.HouseholdId != Player(world).HouseholdId);
        Life.Relocate(world, mate, CrimeSample.P(world, who).HouseholdId);
        var dead = Dead(world, who);
        var said = new List<string>();
        Hearth.Hud.HudSimCommands.Apply(dead, new Hearth.Hud.HudCommand.SwitchHome(CrimeSample.P(dead, mate.Id).HouseholdId), said.Add);
        Assert.StartsWith("Playing ", Assert.Single(said));
        Assert.NotEqual(who, Player(dead).Id);
        Assert.Equal(CrimeSample.P(dead, mate.Id).HouseholdId, Player(dead).HouseholdId);
    }

    /// <summary>Their birthday, and the week's rent, fall into the hours nobody knows: no word of either gives it away, nothing stops, and the wage of a shift they never worked is not paid.</summary>
    [Theory]
    [InlineData(960503)] [InlineData(960504)] [InlineData(960505)]
    public void ABirthdayAndTheRentWhileSomebodyLiesUnfound(int seed)
    {
        var (world, who) = Eighth(seed, 1200, (w, agent) => Households.HouseholdById(w, agent.HouseholdId)!.MemberIds.Count == 1);
        var them = CrimeSample.P(world, who);
        // (They would be a year older an hour after midnight; and rent is drawn once a day here.)
        them.AgeYears = Math.Floor(them.AgeYears) + 1 - world.AgeYearsPerDay * 300 / 1440;
        world.Economy = world.Economy! with { RentPeriodSimSeconds = 86400 };
        var name = Life.First(them);
        var dead = Dead(world, who);
        Actions.TakeNotices(dead);
        var marks = dead.Economy!.Households.First((home) => home.Id == them.HouseholdId).Marks;
        // (Nobody comes by.)
        foreach (var other in dead.Agents) if (other.Role != "player") other.Needs.Energy = Math.Min(other.Needs.Energy, 30);
        var end = Life.Now(dead) + 9 * 60;
        while (Life.Now(dead) < end && dead.Life!.Crime!.Bodies.Count > 0)
        {
            SimLoop.Simulate(dead, 1);
            if (dead.Life.Crime.Bodies.Count == 0) break;
            Assert.DoesNotContain(Actions.TakeNotices(dead), (line) => line.Contains(name, StringComparison.Ordinal));
            Assert.DoesNotContain(Words(dead, Player(dead)), (line) => line.Contains(name, StringComparison.Ordinal) && (line.Contains("birthday", StringComparison.OrdinalIgnoreCase) && line.Contains("today", StringComparison.Ordinal) || line.Contains("died", StringComparison.Ordinal) || line.Contains("killed", StringComparison.Ordinal)));
        }
        if (dead.Economy.Households.FirstOrDefault((home) => home.Id == them.HouseholdId) is { } purse) Assert.True(purse.Marks <= marks);
        // Found, mourned, and the house closed; and the lane goes on.
        while (dead.Life!.Crime!.Bodies.Count > 0) SimLoop.Simulate(dead, 1);
        end = Life.Now(dead) + 1440;
        while (Life.Now(dead) < end) SimLoop.Simulate(dead, 1);
        Assert.DoesNotContain(dead.Households, (home) => home.Id == them.HouseholdId);
        Assert.DoesNotContain(dead.Agents.SelectMany((agent) => agent.Memory), (memory) => memory.About == who && memory.Kind is "birthday" or "party");
    }

    /// <summary>"Where were you?": somewhere else than at home, and not sure of it. Of the one who did it at most about twice as often as of somebody who did nothing.</summary>
    [Fact]
    public void AFalsePlaceIsNamedByOthersToo()
    {
        var asked = Environment.GetEnvironmentVariable("HEARTH_WHERE");
        // (By itself: the lanes the two above have lived through already.)
        var seeds = (asked is { Length: > 0 } ? new[] { asked } : new[] { TOLD, HOURS }).Select((row) => row.Split(' ').Select(int.Parse).ToArray()).SelectMany((row) => Enumerable.Range(row[0], row[1]));
        var said = new SortedDictionary<string, (int Doer, int Other)>(StringComparer.Ordinal);
        foreach (var seed in seeds)
        {
            BuildLife.ResetPublished();
            foreach (var real in Lane(seed))
            {
                var world = SaveFormat.LoadWorld(real.Save);
                var item = Crime.CaseOf(world, real.CaseId)!;
                foreach (var agent in world.Agents.Where((agent) => Grown.Is(agent) && agent.Id != item.Victim).ToList())
                    foreach (var way in new[] { "calm", "clever" })
                    {
                        if (Detecting.Ask(world, item.Id, agent.Id, Crime.TOWN, "where", way, 0.6).Statement is not { } told) continue;
                        var key = $"{(way == "calm" ? "first" : "again")}: {(told.Claims == null ? "cannot say" : told.Claims == agent.HomeChunkId ? "home" : "elsewhere")}, {(told.Uneasy ? "unsure" : "sure")}{(told.Text.Contains("before", StringComparison.Ordinal) ? ", taken back" : "")}";
                        var had = said.GetValueOrDefault(key);
                        said[key] = agent.Id == item.Doer ? (had.Doer + 1, had.Other) : (had.Doer, had.Other + 1);
                    }
            }
        }
        if (asked != null) foreach (var (key, (doer, other)) in said) Console.WriteLine($"OUT WHERE\t{doer}\t{other}\t{key}");
        var (mine, theirs) = said.GetValueOrDefault("first: elsewhere, unsure");
        Assert.True(mine > 8 && mine <= theirs * 2.6, $"the one who did it {mine}, others {theirs}");
        // A calm answer does not clear anybody either.
        var calm = said.Where((row) => row.Key.StartsWith("first: home, sure", StringComparison.Ordinal) || row.Key.StartsWith("first: elsewhere, sure", StringComparison.Ordinal)).ToList();
        Assert.True(calm.Sum((row) => row.Value.Doer) * 5 > mine, string.Join("; ", calm));
        // Nor is anything else said there of one side alone: that they cannot say, or what they say when they are asked once more.
        var alone = said.Where((row) => row.Value.Doer >= 7 && row.Value.Other * 3 < row.Value.Doer || row.Key.EndsWith("taken back", StringComparison.Ordinal) && row.Value.Other >= 12 && row.Value.Doer == 0).Select((row) => $"{row.Key}: {row.Value.Doer} to {row.Value.Other}").ToList();
        Assert.True(alone.Count == 0, string.Join("; ", alone));
    }

    static List<string> Words(World world, Agent me)
    {
        var all = Review.Kit.Words(Seen(world, me)).Select((row) => $"{row.Item1}: {row.Item2}").ToList();
        foreach (var id in Believed.In(world, () => world.Agents.Select((agent) => agent.Id).ToList()))
            if (id != me.Id && Hearth.Hud.HudCapture.CardFor(world, me, "person:" + id) is { } card) all.AddRange(Review.Kit.Words(card).Select((row) => $"card {id} {row.Item1}: {row.Item2}"));
        all.AddRange(HomeHousing.Homes(world, me.HouseholdId).Select((offer) => $"home {offer}"));
        all.AddRange(Hearth.Core.Creator.CreatorDraft.MembersOf(world, me.HouseholdId).Select((member) => $"make over {member.First} {member.Family}"));
        all.AddRange(Hearth.Core.Creator.CreatorDraft.NeighboursOf(world, me.HouseholdId).Select((person) => $"knows {person}"));
        if (PoliceDay.View(world) is { } duty) all.AddRange(duty.Choices.Select((choice) => $"duty {choice.Label} {choice.Detail}"));
        return all.Order(StringComparer.Ordinal).ToList();
    }

    [Fact]
    public void OnlyPeoplePresentCanSeeOrBeSeenBetweenSightingRecords()
    {
        var world = CrimeSample.Lane();
        Crime.SetDark(world, "everyone");
        (world.Clock.Day, world.Clock.Minute) = (4, 16 * 60 + 5);
        var me = Player(world);
        var mate = world.Agents.First(a => a != me && Grown.Is(a));
        Life.Relocate(world, mate, me.HouseholdId);
        var guest = world.Agents.First(a => a.HouseholdId != me.HouseholdId && Grown.Is(a));
        foreach (var eye in world.Agents.Where(a => a.HouseholdId == me.HouseholdId))
            (eye.X, eye.Z) = (60, 0);
        (mate.X, mate.Z, guest.X, guest.Z) = (10, 8, 11, 8);
        var state = Crime.StateOf(world);
        state.SeenBy = me.HouseholdId;
        var last = Life.Now(world) - 400;
        foreach (var id in new[] { mate.Id, guest.Id })
        {
            state.LastSeen[id] = last;
            state.LastSpot[id] = new SeenSpot { X = 26, Z = -4 };
        }

        // Only the housemate can see the guest. Reading a card must not write a sighting.
        Assert.Null(Believed.Out(world, guest.Id));
        Assert.Equal(last, state.LastSeen[guest.Id]);
        var dead = Dead(world, mate.Id);
        Assert.Null(Believed.In(dead, () => Believed.Out(dead, guest.Id)));
        Assert.Equal(last, Crime.StateOf(dead).LastSeen[guest.Id]);
        Assert.Equal(26, Crime.StateOf(dead).LastSpot[guest.Id].X);
        // The saved copy never supplies a new sighting or a position to follow.
        Assert.Equal(26, Believed.In(dead, () => Believed.Seek(dead, guest.Id))!.X);
        dead.Clock.Minute += 400;
        Assert.StartsWith("Last seen", Believed.In(dead, () => Believed.Out(dead, guest.Id)));
        Assert.NotNull(Believed.In(dead, () => Believed.Seek(dead, guest.Id))!.Line);

        // Coming home sees the live housemate immediately, never their saved copy.
        foreach (var lane in new[] { world, dead }) (Player(lane).X, Player(lane).Z) = (9, 8);
        string? Missing(World lane) => Seen(lane, Player(lane)).Members.Single(row => row.Id == mate.Id).Missing;
        Assert.Null(Missing(world));
        Assert.StartsWith("Last seen", Missing(dead));
        Assert.Equal((26.0, -4.0), (Believed.Seek(dead, mate.Id)!.X, Believed.Seek(dead, mate.Id)!.Z));
        Assert.Equal(last, state.LastSeen[mate.Id]);
    }

    /// <summary>A walk over an evening: those of the played house see each other, and nobody is written down as unseen who is before their eyes.</summary>
    [Fact]
    public void WhoIsAtHomeIsSeen()
    {
        var world = CrimeSample.NewGame(960302);
        Crime.SetDark(world, "everyone");
        world.Clock.TimeScale = Time.PACE_SCALE[3];
        while (world.Clock.Day < 4) SimLoop.Simulate(world, 1);
        var me = world.Agents.First((agent) => agent.Role == "player");
        var mate = world.Agents.First((agent) => agent != me && Grown.Is(agent));
        if (mate.HouseholdId != me.HouseholdId) Life.Relocate(world, mate, me.HouseholdId);
        var (said, home) = (0, 0);
        for (var n = 0; n < 2 * 1440; n++)
        {
            SimLoop.Simulate(world, 1);
            if (n % 30 != 0) continue;
            var missing = Seen(world, me).Members.Single((row) => row.Id == mate.Id).Missing != null;
            if (missing) said++;
            if (n % 10 == 0 && Trail.PlaceOf(mate) == Trail.PlaceOf(me) && Trail.PlaceOf(me) != "cinder-street") { home++; Assert.False(missing); }
        }
        Assert.True(home > 10, $"{home} times at home together, {said} times not seen");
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

    /// <summary>Motive and opportunity do not prove it against one while what it was done with points at another (found in the trial: 995243, the constable).</summary>
    [Fact]
    public void WhatItWasDoneWithPointsAtAnother()
    {
        var world = CrimeSample.Lane();
        Crime.SetDark(world, "everyone");
        var item = Crime.Happened(world, "attempt", "orchard-house", 10, -17, 0, "hugo", "maren");
        Crime.Reported(world, item, "hugo");
        void Against(string who, string shows, double strength)
        {
            var clue = Crime.Leave(world, new Clue { CaseId = item.Id, Kind = "thing", Shows = shows, Strength = strength, Points = who, Maker = who, Source = "test", Text = "x", Place = item.Place });
            (clue.State, clue.FoundBy, clue.FoundAt) = ("found", Crime.TOWN, Life.Now(world));
        }
        Against("ren", "motive", 0.83);
        Against("ren", "chance", 0.9);
        Detecting.Name(world, item.Id, "ren", Crime.TOWN);
        Assert.True(Law.Weigh(world, item, "ren").Holds);
        Against("maren", "motive", 0.5);
        Against("maren", "means", 0.55);
        Assert.Equal("What it was done with points to somebody else", Law.MayArrest(world, item.Id, "ren", Crime.TOWN));
        Detecting.Name(world, item.Id, "maren", Crime.TOWN);
        Assert.False(Law.Weigh(world, item, "ren").Holds);
        Assert.Contains($"What it was done with points to {Family.NameOf(world, "maren")}", Law.Weigh(world, item, "ren").Lacks);
        Against("ren", "means", 0.3);
        Assert.Null(Law.MayArrest(world, item.Id, "ren", Crime.TOWN));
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

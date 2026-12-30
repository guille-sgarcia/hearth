using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Hearth.Core.Sim;
using Xunit;
using Xunit.Abstractions;

namespace Hearth.Core.Tests.Sim;

/// <summary>
/// A plain player, for measuring: sees to their needs when they get low, goes to their job in its hours,
/// and gives the rest of the day to whatever the open step of their goal asks for. Everything goes through
/// the same calls the HUD's commands make. No foresight, no reading of the sim's internals.
/// </summary>
public sealed class ScriptedPlayer
{
    readonly World world;
    readonly string id;
    public double WorkedHours, GoalActions, Broke, HostRefused;
    double lastAsk = -1e9;
    int turn;
    double looks;
    readonly Dictionary<string, double> sum = new(), thin = new();
    /// <summary>"hu 62 (3%)": the mean of a need, and the share of the time it was below 15.</summary>
    public double Mean(string need) => sum[need] / looks;
    public string NeedLine => string.Join(" ", sum.Select((p) => $"{p.Key[..2]} {p.Value / looks:0} ({thin[p.Key] / looks * 100:0}%)"));

    public ScriptedPlayer(World world, string id)
    {
        this.world = world;
        this.id = id;
    }

    Agent Me => world.Agents.First((a) => a.Id == id);

    bool Use(Func<SimObject, IEnumerable<string>> offers)
    {
        var me = Me;
        foreach (var obj in world.Objects.Where((o) => o.ChunkId == me.HomeChunkId && o.Unreachable != true).OrderBy((o) => Math.Abs(o.UseX - me.X) + Math.Abs(o.UseZ - me.Z)))
        {
            foreach (var offer in offers(obj))
            {
                if (ObjectActions.OffersFor(obj).All((o) => o.Id != offer) && LiveOffers.Find(world, me, obj, offer) == null) continue;
                if (Actions.QueueUse(world, me, obj.Id, offer).Ok) return true;
            }
        }
        return false;
    }

    bool OnFixture(string offer, params string[] fixtures) => Use((o) => fixtures.Contains(ObjectActions.FixtureOf(o)) ? new[] { offer } : Array.Empty<string>());

    static bool Busy(Agent agent) => agent.Action != null || (agent.Queue?.Count ?? 0) > 0 || Channels.LiveTalk(agent) != null;

    /// <summary>Ten sim minutes of play.</summary>
    public void Play()
    {
        var me = Me;
        var needs = Needs.MotiveLevelsOf(me);
        looks += 1;
        void Low(string name, double value)
        {
            sum[name] = sum.GetValueOrDefault(name) + value;
            thin[name] = thin.GetValueOrDefault(name) + (value < 15 ? 1 : 0);
        }
        Low("hunger", me.Needs.Hunger);
        Low("energy", me.Needs.Energy);
        Low("hygiene", needs.Hygiene);
        Low("fun", needs.Fun);
        Low("social", me.Needs.Social);
        // The rent first, then the house, as anyone would.
        var home = world.Households.First((h) => h.Id == me.HouseholdId);
        var purse = world.Economy.Households.First((h) => h.Id == me.HouseholdId).Marks;
        if (purse <= 0) Broke += 1;
        if (home.Tenure != "own" && purse >= HomeHousing.PriceOf(world, home.HomeChunkId) + 15) HomeHousing.SetTenure(world, home.Id, "own");
        if (Spends) Spend(me, needs.Fun, purse);

        var minute = world.Clock.Minute % 1440;
        var night = minute >= 22.5 * 60 || minute < 6.5 * 60;
        var job = world.Economy.Households.SelectMany((h) => h.Employments).FirstOrDefault((j) => j.CharacterId == id);
        var site = job == null ? null : Workplaces.WORK_SITES.FirstOrDefault((s) => s.CareerId == job.CareerId);
        var open = site != null && Town.WorkDay(site.CareerId, world.Clock.Day) && Shift.CareerWindowOpen(minute, site.CareerId);
        if (me.Action?.Type == "shift")
        {
            WorkedHours += 1 / 6.0;
            if (open && me.Needs.Hunger > 8 && me.Needs.Energy > 12) return;
            Actions.StopAction(world, me);
        }
        if (Channels.LiveTalk(me) is { } talk && talk.PartnerId is { } with && world.Agents.FirstOrDefault((a) => a.Id == with) is { } them)
        {
            var topics = Chatter.TopicsFor(world, me, them);
            if (topics.Count > 0) Actions.OfferSocial(world, me, with, Chatter.TOPIC_PREFIX + topics[turn++ % topics.Count].Id);
            return;
        }
        if (Busy(me)) return;
        if (me.Needs.Hunger < 45 && (OnFixture("eat", "table") || OnFixture("dish", "cupboard") || OnFixture("snack", "larder"))) return;
        if (me.Needs.Energy < 18 || (night && me.Needs.Energy < 85)) { if (OnFixture("sleep", "bed")) return; }
        if (needs.Hygiene < 35 && (OnFixture("wash-up", "shower", "tub") || OnFixture("wash", "sink"))) return;
        if (open && me.Needs.Energy > 25)
        {
            Actions.PerformDuty(world, me, new DutyOrder("attend", site!.Id, Attendance: "follow"));
            return;
        }
        if (needs.Fun < 25 && (OnFixture("watch", "television") || OnFixture("listen", "stereo", "radio") || OnFixture("read", "bookcase"))) return;
        if (night) { OnFixture("sleep", "bed"); return; }
        if (Evening?.Invoke(me) == true) return;
        if (Pursue(me, minute)) GoalActions += 1;
    }

    /// <summary>Buys what it can as soon as it can (else it only saves, for the house and after).</summary>
    public bool Spends;
    /// <summary>What else to do with a free hour, before the goal; false: nothing.</summary>
    public Func<Agent, bool>? Evening;
    public List<string> Bought = new();

    void Spend(Agent me, double fun, double purse)
    {
        void Got(string kind, string target, string what)
        {
            if (HomePurse.Buy(world, me, kind, target).Ok) Bought.Add(what);
        }
        if (fun < 40 && purse > 30) Got("treat", "", "treat");
        if (me.Needs.Hunger < 40 && purse > 40) Got("supper", "", "supper");
        if (HomePurse.Offers(world, me).FirstOrDefault() is { } buy && purse >= buy.Marks + 20) Got(buy.Kind, buy.Target, buy.Label);
    }

    bool Pursue(Agent me, double minute)
    {
        var book = me.Life?.Goals;
        var now = Life.Now(world);
        // A supper, where the goal has one to give, is asked for as soon as it can be.
        var hosting = book?.Now is { } key && LifeGoals.StepsOf(world, me, key).Any((s) => !s.Done && s.Label.StartsWith("Host", StringComparison.Ordinal));
        // Company before the goal, once it is missed.
        if (me.Needs.Social < 35 && Company(me, now)) return true;
        if (hosting && LifeGoals.Hosting(world, me) == null && !LifeGoals.HostOne(world, me).Ok) HostRefused += 1;
        if (LifeGoals.Hosting(world, me) is { State: "on" } party && Math.Abs(me.X - party.X) + Math.Abs(me.Z - party.Z) > 6) return Actions.QueueWalk(world, me, party.X, party.Z, 0).Ok;
        switch (book?.NextKind)
        {
            case "cook": return OnFixture("cook-family", "larder", "cupboard", "counter") || OnFixture("cook-meal", "larder", "cupboard", "counter") || OnFixture("cook", "counter");
            case "study": return OnFixture("study", "desk");
            case "write": return OnFixture("write", "desk");
            case "fix_house": return Clean();
            case "talk" or "meet_new" or "make_up" or "date" or "kiss" or "partner":
                if (Talk(me, book.NextTarget!, book.NextKind, now)) return true;
                break;
        }
        if (minute is > 17 * 60 && Life.TidyOf(world, me.HouseholdId) < 50 && Clean()) return true;
        return me.Needs.Social < 60 && Company(me, now);
    }

    bool Company(Agent me, double now)
    {
        var near = world.Agents.Where((a) => a.Id != me.Id && SocialModel.PostureOf(a) is not ("sleep" or "wash" or "work")).OrderBy((a) => Math.Abs(a.X - me.X) + Math.Abs(a.Z - me.Z)).FirstOrDefault();
        return near != null && Talk(me, near.Id, "talk", now);
    }

    bool Clean() => OnFixture("tidy", "bed") || OnFixture("wash", "washer") || OnFixture("shake", "rug");

    bool Talk(Agent me, string otherId, string kind, double now)
    {
        if (now - lastAsk < 40) return false;
        var other = world.Agents.FirstOrDefault((a) => a.Id == otherId);
        if (other == null || SocialModel.PostureOf(other) is "sleep" or "wash" || other.Action?.Type is "shift" or "ride") return false;
        lastAsk = now;
        var menu = SocialOffers.SocialMenuOf(world, me, other).Offers.Select((o) => o.Id).ToList();
        var wish = kind switch
        {
            "make_up" => new[] { "apology", "kind", "chat" },
            "date" => new[] { "fond", "topic:flirt", "walk", "chat" },
            "kiss" => new[] { "kiss", "fond", "chat" },
            "partner" => new[] { "partner", "kiss", "confide", "chat" },
            _ => new[] { "confide", "joke", "kind", "chat" },
        };
        var offer = wish.FirstOrDefault((w) => menu.Contains(w) || Chatter.IsTopic(w)) ?? "chat";
        Actions.OfferSocial(world, me, otherId, offer);
        return true;
    }
}

public class GoalBalanceTests
{
    readonly ITestOutputHelper output;
    public GoalBalanceTests(ITestOutputHelper output) => this.output = output;

    sealed record Run(string Line, double[] Steps, double? Finished, ScriptedPlayer Player, double Purse)
    {
        public List<double> Purses = new();
        public double In, Out;
        public bool Owns;
    }

    static Run PlayOut(double seed, string who, string? goal, double days, bool spends = false)
    {
        var world = Worlds.CreateLane(seed);
        Life.Ensure(world);
        foreach (var agent in world.Agents) agent.Role = "resident";
        var me = world.Agents.First((a) => a.Id == who);
        me.Role = "player";
        me.Action = null;
        Streams.ApplyStream(world);
        var player = new ScriptedPlayer(world, who) { Spends = spends };
        var key = goal;
        // (Someone from another house; a spark where there is none.)
        if (key == "friend") key = "friend:" + world.Agents.Where((a) => a.HouseholdId != me.HouseholdId).OrderBy((a) => SocialModel.Feelings(world, me.Id, a.Id).Friendship).First().Id;
        if (key?.StartsWith("love") == true && world.Agents.FirstOrDefault((a) => a.Id != me.Id && (key == "love" || key == "love:" + a.Id) && LifeStages.RomanceFits(world, me, a) && !Life.Taken(world, me.Id, a.Id) && !Life.Taken(world, a.Id, me.Id)) is { } spark)
        {
            SocialModel.Nudge(world, me.Id, spark.Id, ("attraction", 50));
            SocialModel.Nudge(world, spark.Id, me.Id, ("attraction", 40));
        }
        if (key == "mend" || key == "love") key = LifeGoals.Suggest(world, me).FirstOrDefault((o) => o.Key.StartsWith(goal!, StringComparison.Ordinal))?.Key;
        key ??= LifeGoals.Suggest(world, me)[0].Key;
        if (!LifeGoals.Choose(world, me, key)) return new Run($"{who,-6} {goal,-9} not on offer", Array.Empty<double>(), null, player, 0);
        var start = Life.Now(world);
        var held = me.Life!.Goals!.Held[0];
        var at = new List<double>();
        var purses = new List<double>();
        double had = world.Economy.Households.First((h) => h.Id == me.HouseholdId).Marks, gained = 0, lost = 0;
        for (var t = 0; t < days * 144; t++)
        {
            player.Play();
            // Ten sim minutes.
            SimLoop.Simulate(world, 40.0 / 6);
            var holds = world.Economy.Households.First((h) => h.Id == me.HouseholdId).Marks;
            if (holds > had) gained += holds - had; else lost += had - holds;
            had = holds;
            if ((t + 1) % 144 == 0) purses.Add(holds);
            while (at.Count < held.Done.Count) at.Add((Life.Now(world) - start) / 1440);
        }
        var purse = world.Economy.Households.First((h) => h.Id == me.HouseholdId).Marks;
        var days1 = held.Finished is double f ? (f - start) / 1440 : (double?)null;
        var others = world.Agents.Where((a) => a.Id != who).Select((a) => a.Life!.Goals).Where((b) => b != null).ToList();
        var line = $"{who,-6} {key,-14} steps {string.Join(" ", at.Select((d, i) => $"{held.Done[i] + 1}@{d:0.0}")),-28} {(days1 is double d1 ? $"done day {d1:0.0}" : "open: " + string.Join("; ", LifeGoals.StepsOf(world, me, key).Where((s) => !s.Done).Select((s) => $"{s.Label} {s.Have:0.#}/{s.Need:0.#}")))} | needs {player.NeedLine} | work {player.WorkedHours / days:0.0} h/day, goal acts {player.GoalActions / days:0.0}/day, purse {purse}, broke {player.Broke / 6:0} h | others: {others.Sum((b) => b!.Held.Count((h) => h.Finished != null))} finished, {others.Sum((b) => b!.Held.Sum((h) => h.Done.Count))} steps";
        return new Run(line, at.ToArray(), days1, player, purse) { Purses = purses, In = gained, Out = lost, Owns = world.Households.First((h) => h.Id == me.HouseholdId).Tenure == "own" };
    }

    /// <summary>
    /// The 14-day report: <c>HEARTH_BALANCE=1 dotnet test tests -c Release --filter GoalBalance --logger "console;verbosity=detailed"</c>.
    /// </summary>
    [Fact]
    public void FourteenDaysWithAPlainPlayer()
    {
        if (Environment.GetEnvironmentVariable("HEARTH_BALANCE") != "1") return;
        var only = Environment.GetEnvironmentVariable("HEARTH_BALANCE_GOALS")?.Split(',');
        var people = new[] { ("mira", 1.0), ("adele", 2.0), ("nia", 3.0), ("soren", 4.0) };
        var goals = only ?? new[] { "cook", "home", "friend", "mend", "love", "work", "street", "listen", "write", "mind", "save" };
        foreach (var goal in goals)
            foreach (var (who, seed) in people)
                Say(output, PlayOut(seed, who, goal, double.Parse(Environment.GetEnvironmentVariable("HEARTH_BALANCE_DAYS") ?? "14")).Line);
    }

    static void Say(ITestOutputHelper output, string line)
    {
        output.WriteLine(line);
        // (The runs are long: HEARTH_BALANCE_OUT=FILE has each line as it comes.)
        if (Environment.GetEnvironmentVariable("HEARTH_BALANCE_OUT") is { Length: > 0 } file) System.IO.File.AppendAllText(file, line + "\n");
    }

    /// <summary>Fun in each home over a week with everyone living by themselves (<c>HEARTH_BALANCE=1</c>).</summary>
    [Fact]
    public void AWeekOfFunByHome()
    {
        if (Environment.GetEnvironmentVariable("HEARTH_BALANCE") != "1") return;
        var sum = new Dictionary<string, (double Total, double Low, double Count)>();
        foreach (var seed in new[] { 1.0, 2.0, 3.0 })
        {
            var world = Worlds.CreateLane(seed);
            Life.Ensure(world);
            foreach (var agent in world.Agents) agent.Role = "resident";
            for (var t = 0; t < 7 * 48; t++)
            {
                SimLoop.Simulate(world, 20);
                foreach (var agent in world.Agents)
                {
                    var fun = Needs.MotiveLevelsOf(agent).Fun;
                    var was = sum.GetValueOrDefault(agent.HouseholdId);
                    sum[agent.HouseholdId] = (was.Total + fun, was.Low + (fun < 15 ? 1 : 0), was.Count + 1);
                }
            }
        }
        foreach (var (home, (total, low, count)) in sum) Say(output, $"fun {home,-8} mean {total / count:0} below 15: {low / count * 100:0}%");
    }

    /// <summary>The purse at each midnight for four plain players over a fortnight (<c>HEARTH_BALANCE=1</c>).</summary>
    [Fact]
    public void AFortnightOfPurses()
    {
        if (Environment.GetEnvironmentVariable("HEARTH_BALANCE") != "1") return;
        foreach (var (who, seed) in new[] { ("mira", 1.0), ("adele", 2.0), ("nia", 3.0), ("soren", 4.0) })
        {
            foreach (var spends in new[] { false, true })
            {
            var run = PlayOut(seed, who, "work", 14, spends);
            Say(output, $"purse {who,-6} {(spends ? "spends" : "saves ")} {string.Join(" ", run.Purses.Select((p) => $"{p:0}"))} | in {run.In:0} out {run.Out:0} | owns {run.Owns} | needs {run.Player.NeedLine}{(run.Player.Bought.Count > 0 ? $" | bought {string.Join(", ", run.Player.Bought.GroupBy((b) => b).Select((g) => g.Count() > 1 ? $"{g.Key} x{g.Count()}" : g.Key))}" : "")}");
            }
        }
    }

    /// <summary>Knowing three neighbours in two days hangs on who is about: with or without the Bellows about one lane in five takes longer, so it is asked of most lanes.</summary>
    [Fact]
    public void TheStreetWarmsWithinTwoDaysOnMostLanes()
    {
        var runs = Enumerable.Range(1, 12).Select((seed) => PlayOut(seed, "nia", "street", 2.5)).ToList();
        foreach (var run in runs) output.WriteLine(run.Line);
        Assert.True(runs.Count((run) => run.Steps.Length > 0) >= 6, $"only {runs.Count((run) => run.Steps.Length > 0)} of 12");
        Assert.All(runs, (run) => Assert.InRange(run.Player.Mean("hunger"), 30, 100));
        Assert.All(runs, (run) => Assert.InRange(run.Player.Mean("energy"), 30, 100));
    }

    /// <summary>The plain player reaches a first step within two days, and nobody runs themselves into the ground for it.</summary>
    [Theory]
    [InlineData("mira", 1, "cook")]
    [InlineData("adele", 2, "work")]
    public void AFirstStepComesWithinTwoDays(string who, double seed, string goal)
    {
        var run = PlayOut(seed, who, goal, 2.5);
        output.WriteLine(run.Line);
        Assert.NotEmpty(run.Steps);
        Assert.InRange(run.Player.Mean("hunger"), 30, 100);
        Assert.InRange(run.Player.Mean("energy"), 30, 100);
    }
}

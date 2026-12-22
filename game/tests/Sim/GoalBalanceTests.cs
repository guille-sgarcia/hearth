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
    public readonly Dictionary<string, double> Lowest = new();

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
        void Low(string name, double value) => Lowest[name] = Math.Min(Lowest.TryGetValue(name, out var had) ? had : 100, value);
        Low("hunger", me.Needs.Hunger);
        Low("energy", me.Needs.Energy);
        Low("hygiene", needs.Hygiene);
        Low("fun", needs.Fun);
        Low("social", me.Needs.Social);
        // The rent first, then the house, as anyone would.
        var home = world.Households.First((h) => h.Id == me.HouseholdId);
        var purse = world.Economy.Households.First((h) => h.Id == me.HouseholdId).Marks;
        if (purse <= 0) Broke += 1;
        if (home.Tenure != "own" && purse >= HomeHousing.PurchaseMarks(home.HomeChunkId) + 15) HomeHousing.SetTenure(world, home.Id, "own");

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
        if (Pursue(me, minute)) GoalActions += 1;
    }

    bool Pursue(Agent me, double minute)
    {
        var book = me.Life?.Goals;
        var now = Life.Now(world);
        // A supper, where the goal has one to give, is asked for as soon as it can be.
        var hosting = book?.Now is { } key && LifeGoals.StepsOf(world, me, key).Any((s) => !s.Done && s.Label.StartsWith("Host", StringComparison.Ordinal));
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
        if (me.Needs.Social < 60)
        {
            var near = world.Agents.Where((a) => a.Id != me.Id && SocialModel.PostureOf(a) is not ("sleep" or "wash" or "work")).OrderBy((a) => Math.Abs(a.X - me.X) + Math.Abs(a.Z - me.Z)).FirstOrDefault();
            if (near != null) return Talk(me, near.Id, "talk", now);
        }
        return false;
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

    sealed record Run(string Line, double[] Steps, double? Finished, ScriptedPlayer Player, double Purse);

    static Run PlayOut(double seed, string who, string? goal, double days)
    {
        var world = Worlds.CreateLane(seed);
        Life.Ensure(world);
        foreach (var agent in world.Agents) agent.Role = "resident";
        var me = world.Agents.First((a) => a.Id == who);
        me.Role = "player";
        me.Action = null;
        Streams.ApplyStream(world);
        var player = new ScriptedPlayer(world, who);
        var key = goal;
        if (key == "friend" || key == "mend" || key == "love") key = LifeGoals.Suggest(world, me).FirstOrDefault((o) => o.Key.StartsWith(goal!, StringComparison.Ordinal))?.Key;
        key ??= LifeGoals.Suggest(world, me)[0].Key;
        if (!LifeGoals.Choose(world, me, key)) return new Run($"{who,-6} {goal,-9} not on offer", Array.Empty<double>(), null, player, 0);
        var start = Life.Now(world);
        var held = me.Life!.Goals!.Held[0];
        var at = new List<double>();
        for (var t = 0; t < days * 144; t++)
        {
            player.Play();
            // Ten sim minutes.
            SimLoop.Simulate(world, 40.0 / 6);
            while (at.Count < held.Done.Count) at.Add((Life.Now(world) - start) / 1440);
        }
        var purse = world.Economy.Households.First((h) => h.Id == me.HouseholdId).Marks;
        var days1 = held.Finished is double f ? (f - start) / 1440 : (double?)null;
        var others = world.Agents.Where((a) => a.Id != who).Select((a) => a.Life!.Goals).Where((b) => b != null).ToList();
        var line = $"{who,-6} {key,-14} steps {string.Join(" ", at.Select((d, i) => $"{held.Done[i] + 1}@{d:0.0}")),-28} {(days1 is double d1 ? $"done day {d1:0.0}" : "open: " + string.Join("; ", LifeGoals.StepsOf(world, me, key).Where((s) => !s.Done).Select((s) => $"{s.Label} {s.Have:0.#}/{s.Need:0.#}")))} | lowest {string.Join(" ", player.Lowest.Select((p) => $"{p.Key[..2]}{p.Value:0}"))} | work {player.WorkedHours / days:0.0} h/day, goal acts {player.GoalActions / days:0.0}/day, purse {purse}, broke {player.Broke / 6:0} h | others: {others.Sum((b) => b!.Held.Count((h) => h.Finished != null))} finished, {others.Sum((b) => b!.Held.Sum((h) => h.Done.Count))} steps";
        return new Run(line, at.ToArray(), days1, player, purse);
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
                output.WriteLine(PlayOut(seed, who, goal, double.Parse(Environment.GetEnvironmentVariable("HEARTH_BALANCE_DAYS") ?? "14")).Line);
    }

    /// <summary>The plain player reaches a first step within two days, and nobody runs themselves into the ground for it.</summary>
    [Theory]
    [InlineData("mira", 1, "cook")]
    [InlineData("adele", 2, "work")]
    [InlineData("nia", 3, "street")]
    public void AFirstStepComesWithinTwoDays(string who, double seed, string goal)
    {
        var run = PlayOut(seed, who, goal, 2.5);
        output.WriteLine(run.Line);
        Assert.NotEmpty(run.Steps);
        Assert.InRange(run.Player.Lowest["hunger"], 5, 100);
        Assert.InRange(run.Player.Lowest["energy"], 5, 100);
    }
}

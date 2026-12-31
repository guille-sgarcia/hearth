using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Sim;
using Xunit;
using Xunit.Abstractions;

namespace Hearth.Core.Tests.Sim;

/// <summary>
/// What working and saving comes to over weeks, for a poor person on their own, a home with two earners and a
/// big household, by a plain player who goes to work and sees to their needs. The long report:
/// <c>HEARTH_BALANCE=1 dotnet test tests -c Release --filter WorkBalance --logger "console;verbosity=detailed"</c>
/// (<c>HEARTH_BALANCE_DAYS=28</c>, <c>HEARTH_BALANCE_SEEDS=5</c>, <c>HEARTH_BALANCE_OUT=FILE</c>).
/// </summary>
public class WorkBalanceTests
{
    readonly ITestOutputHelper output;
    public WorkBalanceTests(ITestOutputHelper output) => this.output = output;

    static double Marks(World w, string home) => w.Economy.Households.First((h) => h.Id == home).Marks;

    static void Give(World w, string home, double marks) =>
        w.Economy = w.Economy with { Households = w.Economy.Households.Select((h) => h.Id == home ? h with { Marks = marks, Envelopes = Core.Economy.Money.Allocate(marks, h.BudgetShares) } : h).ToList() };

    static void Young(World w, string id, double years)
    {
        var agent = w.Agents.First((a) => a.Id == id);
        agent.AgeYears = years;
        agent.Life!.Years = years;
        agent.Life.Stage = LifeStages.Of(years);
        w.Economy = w.Economy with { Households = w.Economy.Households.Select((h) => h with { Employments = h.Employments.Where((j) => j.CharacterId != id).ToList() }).ToList() };
    }

    /// <summary>(who is played, their home) after the lane is set up as this kind of home.</summary>
    public static (World World, Agent Me) SetUp(string kind, double seed)
    {
        var world = Worlds.CreateLane(seed);
        Life.Ensure(world);
        foreach (var agent in world.Agents) agent.Role = "resident";
        var me = world.Agents.First((a) => a.Id == (kind == "single" ? "soren" : kind == "big" ? "adele" : "mira"));
        if (kind == "single")
        {
            HomeHousing.SetTenure(world, "cedar", "rent");
            Give(world, "cedar", 0);
        }
        if (kind == "big")
        {
            foreach (var id in new[] { "nia", "maren", "tess" }) Life.Relocate(world, world.Agents.First((a) => a.Id == id), "birch");
            Young(world, "maren", 8);
            Young(world, "tess", 13);
        }
        me.Role = "player";
        me.Action = null;
        Streams.ApplyStream(world);
        return (world, me);
    }

    void Say(string line)
    {
        output.WriteLine(line);
        if (Environment.GetEnvironmentVariable("HEARTH_BALANCE_OUT") is { Length: > 0 } file) System.IO.File.AppendAllText(file, line + "\n");
    }

    static string Job(World w, string id)
    {
        var job = w.Economy.Households.SelectMany((h) => h.Employments).FirstOrDefault((j) => j.CharacterId == id);
        return job == null ? "-" : $"{job.CareerId}{Life.JobStep(w, id)}";
    }

    /// <summary>What a player who uses the work panel does about once an hour: answers, sells, takes repairs on, asks for the next post.</summary>
    static void Manage(World world, Agent me)
    {
        if (WorkMoments.Of(world, me) != null) WorkMoments.Take(world, me, true);
        foreach (var made in Selling.Goods(world, me.HouseholdId)) Selling.Sell(world, me, made.Id);
        foreach (var job in Selling.Asked(world, me)) if (job.TakenBy == null) Selling.Take(world, me, job.Id);
        if (Careers.NextNeeds(world, me) is { Count: > 0 } needs && needs.All((need) => need.Done)) Careers.AskRaise(world, me);
        Careers.SetWay(world, me, me.Needs.Energy > 55 ? "push" : "steady");
    }

    /// <summary>A free hour: mend, pick, make.</summary>
    static bool Strive(World world, Agent me)
    {
        if (me.Needs.Energy < 30 || me.Needs.Hunger < 35) return false;
        foreach (var id in new[] { "mend", "accounts", "herbs", "preserve", "exercise", "paint", "sing" })
        {
            if (id is "exercise" or "sing" && Works.Did(world, $"{(id == "sing" ? "music" : "fitness")}:{me.Id}")) continue;
            foreach (var obj in world.Objects)
            {
                if (obj.ChunkId != me.HomeChunkId && id != "mend" || obj.Unreachable == true || LiveOffers.Find(world, me, obj, id) == null) continue;
                if (Actions.QueueUse(world, me, obj.Id, id).Ok) return true;
            }
        }
        return false;
    }

    [Theory]
    [InlineData("single", true, false)]
    [InlineData("single", false, true)]
    [InlineData("two", false, false)]
    [InlineData("two", true, false)]
    [InlineData("two", true, true)]
    [InlineData("big", true, false)]
    [InlineData("big", false, true)]
    public void WeeksOfWork(string kind, bool spends, bool strives)
    {
        if (Environment.GetEnvironmentVariable("HEARTH_BALANCE") != "1") return;
        double Of(string name, double fallback) => double.TryParse(Environment.GetEnvironmentVariable(name), System.Globalization.CultureInfo.InvariantCulture, out var value) ? value : fallback;
        var days = Of("HEARTH_BALANCE_DAYS", 28);
        var ends = new List<double>();
        for (var seed = 1.0; seed <= Of("HEARTH_BALANCE_SEEDS", 5); seed++)
        {
            var (world, me) = SetUp(kind, seed);
            var player = new ScriptedPlayer(world, me.Id) { Spends = spends };
            if (strives) player.Evening = (agent) => Strive(world, agent);
            double had = Marks(world, me.HouseholdId), gained = 0, lost = 0, least = had, broke = 0;
            Say($"== {kind} {(spends ? "spends" : "saves")}{(strives ? " and strives" : "")} seed {seed:0}: starts with {had:0}");
            for (var t = 1; t <= days * 144; t++)
            {
                if (strives && t % 6 == 0) Manage(world, me);
                player.Play();
                SimLoop.Simulate(world, 40.0 / 6);
                var holds = Marks(world, me.HouseholdId);
                if (holds > had) gained += holds - had; else lost += had - holds;
                had = holds;
                least = Math.Min(least, holds);
                if (holds <= 0) broke += 1;
                if (t % (144 * 7) != 0) continue;
                var home = world.Economy.Households.First((h) => h.Id == me.HouseholdId);
                var skills = string.Join(" ", (me.Skills ?? new()).Where((s) => s.Part == Skills.PART).Select((s) => $"{s.Id[..4]} {s.Tick / 20:0.0}"));
                var jobs = string.Join(" ", world.Agents.Where((a) => a.HouseholdId == me.HouseholdId).Select((a) => $"{a.Id}:{Job(world, a.Id)}"));
                Say($"   week {t / (144 * 7)}: {holds,5:0} marks (in {gained:0}, out {lost:0}, owes {home.Arrears:0}) {(world.Households.First((h) => h.Id == me.HouseholdId).Tenure)} | {jobs} | {skills} | broken {world.Life!.Works?.Broken.Count ?? 0}, made {world.Life.Works?.Made.Count ?? 0}");
                (gained, lost) = (0, 0);
            }
            ends.Add(had);
            Say($"   lowest {least:0}, purse empty {broke / (days * 144) * 100:0}% of the time, needs {player.NeedLine}, bought {player.Bought.Count}, standing {me.Life!.Standing:0.0}, boss {me.Life.Work?.Boss ?? 0:0}, crew {me.Life.Work?.Crew ?? 0:0}, last days {string.Join(" ", (me.Life.Work?.Shifts ?? new()).TakeLast(5).Select((s) => $"{s.Score:0.00}"))}");
        }
        Say($"== {kind} {(spends ? "spends" : "saves")}{(strives ? " and strives" : "")}: {string.Join(" ", ends.Select((e) => $"{e:0}"))}, mean {ends.Average():0}");
    }
}

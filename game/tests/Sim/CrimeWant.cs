using System;
using System.Collections.Generic;
using System.Linq;
using BuildLife = Hearth.Core.Sim.BuildLife;
using Occupy = Hearth.Core.Building.Occupy;
using Hearth.Core.Menu;
using Hearth.Core.Sim;
using Xunit;

namespace Hearth.Core.Tests.Sim;

/// <summary>
/// A player who means to: <c>HEARTH_WANT="seed clumsy|careful"</c>. A new game, nothing staged. They pick rows with one neighbour until the
/// thought is there, do every step off the card, wait for the hour or go now, and choose another way when evening after evening comes to
/// nothing. "careful" also puts things straight afterwards. 35 days to get there, 30 more to be caught.
/// </summary>
[Collection("Walk field")]
public class CrimeWant
{
    [Fact]
    public void APlayerWhoMeansTo()
    {
        if (Environment.GetEnvironmentVariable("HEARTH_WANT") is not { Length: > 0 } asked) return;
        var (seed, careful) = (int.Parse(asked.Split(' ')[0]), asked.Split(' ')[1] == "careful");
        try
        {
            BuildLife.ResetPublished();
            var world = CrimeSample.NewGame(seed, null);
            var me = world.Agents.First((agent) => agent.Role == "player");
            // (Somebody who lives alone, if there is one: a player looks at that.)
            var target = world.Agents.Where((agent) => agent.Id != me.Id && Grown.Is(agent) && agent.HouseholdId != me.HouseholdId && !Plots.OnlyCarer(world, agent))
                .OrderBy((agent) => world.Agents.Count((other) => other.HouseholdId == agent.HouseholdId)).ThenBy((agent) => agent.Id, StringComparer.Ordinal).First();
            world.Clock.TimeScale = Time.PACE_SCALE[3];
            var from = Life.Now(world);
            Plan? plan = null;
            // (After three evenings before a locked door they look for them out of doors instead.)
            var other = false;
            double provoke = from, step = from, begun = -1, ready = -1;
            var (outcome, evenings, plans, notes) = ("never a thought", 0, 0, new List<string>());
            while (Life.Now(world) - from < 35 * 1440 && world.Agents.Contains(me) && world.Agents.Contains(target))
            {
                SimLoop.Simulate(world, 0.5);
                foreach (var said in Actions.TakeNotices(world)) if (said.StartsWith("Not tonight", StringComparison.Ordinal) || said.StartsWith("The plan is off", StringComparison.Ordinal)) { notes.Add(said); if (said[0] == 'N') evenings++; }
                var now = Life.Now(world);
                if (plan == null)
                {
                    if (PlotCards.Thoughts(world, me).Any((row) => row.Target == target.Id) && Plots.Begin(world, me, target).Plan is { } begins) { plan = begins; plans++; if (begun < 0) begun = now; outcome = "planning"; }
                    else if (now >= provoke && world.Clock.Minute is >= 540 and <= 1200 && Plots.Free(world, me) && SocialModel.PostureOf(target) != "sleep")
                    {
                        provoke = now + 240;
                        (me.X, me.Z, me.Story) = (target.X + 0.8, target.Z, target.Story);
                        var menu = SocialOffers.SocialMenuOf(world, me, target);
                        if ((menu.Offers.FirstOrDefault((row) => row.Id == "argue") ?? menu.Offers.FirstOrDefault((row) => row.Id == "insult")) is { } rude) SocialOffers.PerformSocial(world, me, target, rude.Id, ordered: true);
                    }
                    continue;
                }
                if (plan.State == "over")
                {
                    outcome = $"end:{plan.End}";
                    if (plan.End is "killing" or "attempt") break;
                    // (They begin again, if it is still in them.)
                    plan = null;
                    evenings = 0;
                    continue;
                }
                if (plan.Errand != null || now < step || !Plots.Free(world, me)) continue;
                step = now + 45;
                var card = PlotCards.Of(world, me);
                if (card == null) continue;
                PlotChoice? Can(string id, string? way = null) => card.Choices.FirstOrDefault((row) => row.Step == id && row.Not == null && (way == null || row.Way == way));
                if (plan.State == "ready")
                {
                    if (ready < 0) ready = now;
                    outcome = "ready";
                    // Three evenings of nothing: another way. Else, when they know them at home alone or out in the dark, they go.
                    if (evenings >= 3 && Can("rethink") != null) { PlotCards.Do(world, me, "rethink"); evenings = 0; other = true; }
                    else if (world.Clock.Minute is >= 1140 and < 1290 && Can("now") != null) PlotCards.Do(world, me, "now");
                    continue;
                }
                var alone = world.Agents.Count((other) => other.HouseholdId == target.HouseholdId) == 1;
                var pick = Can("habits") ?? Can("way", other || plan.Tries > 0 || !alone ? "dark" : careful ? "cup" : "candlestick") ?? Can("way", "dark") ?? Can("thing") ?? Can("alibi");
                if (pick != null) PlotCards.Do(world, me, pick.Step, pick.Way);
                else if (card.Choices.Any((row) => row.Step == "way" && row.Not?.StartsWith("Go home", StringComparison.Ordinal) == true) && Commute.HomeDoor(me) is var door) Actions.QueueWalk(world, me, door.X, door.Z, 0);
            }
            if (!world.Agents.Contains(target) && plan != null) outcome = $"end:{plan.End ?? "gone"}";
            var deed = outcome is "end:killing" or "end:attempt";
            var (caught, days) = ("-", 0.0);
            if (deed && plan?.CaseId is { } id)
            {
                var item = Crime.CaseOf(world, id)!;
                var then = Life.Now(world);
                var tidy = 0.0;
                while (Life.Now(world) - then < 30 * 1440 && !(item.State == "solved"))
                {
                    SimLoop.Simulate(world, 1);
                    if (!careful || world.Agents.Find((agent) => agent.Id == me.Id) is not { } who || Law.Kept(world, who.Id) || Life.Now(world) < tidy) continue;
                    tidy = Life.Now(world) + 60;
                    if (After.Waiting(world) != null) After.Do(world, who, "pay");
                    if (After.Of(world, who) is { } card)
                        foreach (var what in new[] { "clean", "burn" }) if (card.Choices.Any((row) => row.Id == what && row.Not == null) && Plots.Free(world, who)) { After.Do(world, who, what); break; }
                }
                caught = item.State == "solved" ? item.Hearing?.Who == me.Id ? "caught" : "another" : $"free ({item.State})";
                days = (Life.Now(world) - then) / 1440;
            }
            Console.WriteLine($"OUT want {asked} {outcome.Replace(' ', '-')} plans {plans} begun {(begun < 0 ? -1 : (begun - from) / 1440):0} ready {(ready < 0 ? -1 : (ready - from) / 1440):0} way {plan?.Way ?? "-"} {caught.Replace(' ', '-')} {days:0} | {string.Join(" / ", notes.TakeLast(4))}");
        }
        finally { BuildLife.ResetPublished(); Occupy.SetWalkField(null); }
    }
}

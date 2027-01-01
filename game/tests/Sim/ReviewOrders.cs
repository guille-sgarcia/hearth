using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Creator;
using Hearth.Core.Menu;
using Hearth.Core.Sim;
using Xunit;
using World = Hearth.Core.Sim.World;

namespace Hearth.Core.Tests.Sim;

/// <summary>Review tool: HEARTH_ORDERS=days:from-to. A player who gives orders at home, goes on to others by Tab and answers cards; what becomes of each order nobody called off.</summary>
[Collection("Walk field")]
public class ReviewOrders
{
    sealed class Given { public string Who = "", Thing = "", State = ""; public double At; public bool Tabbed; }

    [Fact]
    public void Run()
    {
        if (Environment.GetEnvironmentVariable("HEARTH_ORDERS") is not { Length: > 0 } asked) return;
        var parts = asked.Split(':', '-').Select(int.Parse).ToArray();
        foreach (var tab in new[] { "none", "home", "lane" })
        {
            var (given, done, lost, cards, wrong) = (0, 0, 0, 0, new List<string>());
            var how = new Dictionary<string, int>();
            for (var seed = parts[1]; seed <= parts[2]; seed++)
            {
                var plan = HouseholdPlan.Fresh(seed).Add(2, 31).Add(3, 27).Add(4, 9).Relate(0, 1, "partners").Relate(0, 3, "parent");
                var w = NewGames.Begin(new NewGame(NewGames.FRESH, seed) { Own = plan }, 0.4);
                var random = new Random(seed * 17);
                w.Clock.TimeScale = Hearth.Core.Sim.Time.PACE_SCALE[3];
                var mine = w.Agents.Where((a) => LifeGoals.Played(w, a)).Select((a) => a.Id).ToList();
                var open = new List<Given>();
                var (next, until) = (Life.Now(w) + 20, Life.Now(w) + parts[0] * 1440);
                while (Life.Now(w) < until)
                {
                    var before = w.Agents.ToDictionary((a) => a.Id, (a) => $"{a.Action?.Type}:{a.Action?.Label ?? a.Action?.Next?.Label} hunger {a.Needs.Hunger:0} {a.Role} told {a.Life?.Told}");
                    SimLoop.Simulate(w, 0.1);
                    foreach (var one in open.ToList())
                    {
                        var who = w.Agents.FirstOrDefault((a) => a.Id == one.Who);
                        if (who == null) { open.Remove(one); continue; }
                        if (Channels.RunningActivities(who).Any((a) => a.ObjectId == one.Thing && a.Type == "use")) { open.Remove(one); done++; continue; }
                        if (who.Queue?.Any((q) => q.ObjectId == one.Thing) == true || Channels.RunningActivities(who).Any((a) => a.Next?.ObjectId == one.Thing)) { if (Life.Now(w) - one.At > 1440) { open.Remove(one); lost++; how["still waiting after a day"] = how.GetValueOrDefault("still waiting after a day") + 1; } continue; }
                        open.Remove(one);
                        lost++;
                        var why = $"{(one.Tabbed ? "after Tab" : "no Tab")}, now {who.Action?.Type} {(who.Action?.Label ?? who.Action?.Next?.Label ?? "nothing")}";
                        how[why] = how.GetValueOrDefault(why) + 1;
                        if (wrong.Count < 14) wrong.Add($"seed {seed} d{w.Clock.Day:0} {w.Clock.Minute / 60:0.0} {one.Who} {one.Thing}: was {before[one.Who]}, is {who.Action?.Type}:{who.Action?.Label ?? who.Action?.Next?.Label} {who.Role}, {Life.Now(w) - one.At:0} min after");
                    }
                    if (Life.Now(w) < next) continue;
                    next = Life.Now(w) + random.Next(8, 70);
                    var me = w.Agents.First((a) => a.Role == "player");
                    if (Director.Waiting(w) is { } card && random.Next(2) == 0) { cards++; Director.Answer(w, card.Id, card.Choices[random.Next(card.Choices.Count)].Id); }
                    if (mine.Contains(me.Id) && random.Next(3) > 0 && SocialModel.PostureOf(me) != "sleep" && me.HomeChunkId is { } home)
                    {
                        var things = w.Objects.Where((o) => o.ChunkId == home && o.Unreachable != true && (me.Queue?.All((q) => q.ObjectId != o.Id) ?? true) && Channels.RunningActivities(me).All((a) => (a.ObjectId ?? a.Next?.ObjectId) != o.Id) && ObjectActions.OffersFor(o).Any((x) => x.Light == null)).ToList();
                        var thing = things[random.Next(things.Count)];
                        if (Actions.QueueUse(w, me, thing.Id, ObjectActions.OffersFor(thing).First((x) => x.Light == null).Id).Ok) { given++; open.Add(new Given { Who = me.Id, Thing = thing.Id, At = Life.Now(w) }); }
                    }
                    if (tab == "none" || random.Next(2) == 0) continue;
                    var people = tab == "home" || !mine.Contains(me.Id) ? mine : w.Agents.Select((a) => a.Id).ToList();
                    var to = w.Agents.FirstOrDefault((a) => a.Id == people[random.Next(people.Count)]);
                    if (to == null || to == me) continue;
                    foreach (var one in open) one.Tabbed = true;
                    Consent.Control(w, to);
                }
            }
            Console.WriteLine($"ORDERS Tab {tab}: {given} given, {done} begun, {lost} lost, {cards} cards answered; {string.Join("; ", how.OrderByDescending((p) => p.Value).Take(12).Select((p) => $"{p.Value} {p.Key}"))}");
            foreach (var line in wrong) Console.WriteLine("ORDER " + line);
        }
    }
}

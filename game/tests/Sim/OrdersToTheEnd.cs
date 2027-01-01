using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Creator;
using Hearth.Core.Menu;
using Hearth.Core.Sim;
using Xunit;
using World = Hearth.Core.Sim.World;

namespace Hearth.Core.Tests.Sim;

/// <summary>
/// Review tool, the same on every version: HEARTH_ORDERS=days:from-to. Each order is followed by the very thing it is carried out at (cooking is told at the counter
/// and done at the stove), to its end: never begun, begun and left before nine tenths of its time, or done. Gone from hand, list and what is kept for after counts
/// as lost only if it is not taken up again within eight hours; that it was gone for a while is counted apart.
/// </summary>
[Collection("Walk field")]
public class OrdersToTheEnd
{
    sealed class Given { public string Who = "", Thing = "", Label = "", Last = ""; public double At, Hold, Had, Gone = -1, Need = 100; public bool Tabbed, Begun, Broke, Night; }
    static readonly System.Reflection.PropertyInfo? Aside = typeof(AgentLife).GetProperty("Aside");

    [Fact]
    public void Run()
    {
        if (Environment.GetEnvironmentVariable("HEARTH_ORDERS") is not { Length: > 0 } asked) return;
        var parts = asked.Split(':', '-').Select(int.Parse).ToArray();
        foreach (var tab in (Environment.GetEnvironmentVariable("HEARTH_TAB") ?? "none,home,lane").Split(','))
        {
            var all = new List<Given>();
            var told = new List<string>();
            for (var seed = parts[1]; seed <= parts[2]; seed++)
            {
                var plan = HouseholdPlan.Fresh(seed).Add(2, 31).Add(3, 27).Add(4, 9).Relate(0, 1, "partners").Relate(0, 3, "parent");
                var w = NewGames.Begin(new NewGame(NewGames.FRESH, seed) { Own = plan }, 0.4);
                var random = new Random(seed * 17);
                w.Clock.TimeScale = Hearth.Core.Sim.Time.PACE_SCALE[3];
                var mine = w.Agents.Where((a) => LifeGoals.Played(w, a)).Select((a) => a.Id).ToList();
                var open = new List<Given>();
                var (next, until) = (Life.Now(w) + 20, Life.Now(w) + parts[0] * 1440);
                while (Life.Now(w) < until + 1440)
                {
                    var was = Life.Now(w);
                    SimLoop.Simulate(w, 0.1);
                    var step = Life.Now(w) - was;
                    foreach (var one in open.ToList())
                    {
                        if (w.Agents.FirstOrDefault((a) => a.Id == one.Who) is not { } who) { open.Remove(one); continue; }
                        var run = Channels.RunningActivities(who);
                        one.Need = Math.Min(one.Need, Math.Min(who.Needs.Hunger / 18, who.Needs.Energy / 6));
                        if (run.FirstOrDefault((a) => a.Type == "use" && a.ObjectId == one.Thing) is { } at) { one.Begun = true; if (at.Stage == "hold" || at.Stage == null) one.Had += step; if (one.Gone >= 0) { one.Broke = true; one.Gone = -1; } if (one.Hold <= 0) one.Hold = at.Remaining ?? 0; continue; }
                        var kept = Aside?.GetValue(who.Life) as List<QueuedUse>;
                        if (who.Queue?.Any((q) => q.ObjectId == one.Thing) == true || kept?.Any((q) => q.ObjectId == one.Thing) == true || run.Any((a) => a.Next?.ObjectId == one.Thing)) { if (one.Gone >= 0) { one.Broke = true; one.Gone = -1; } continue; }
                        if (one.Begun && one.Had >= one.Hold * 0.9) { open.Remove(one); continue; }
                        if (one.Gone < 0) { one.Gone = was; one.Last = $"d{w.Clock.Day:0} {w.Clock.Minute / 60:0.0} {one.Who} {one.Thing} ({one.Label}): {(one.Begun ? $"left after {one.Had:0} of {one.Hold:0} min" : "never begun")}, now {who.Action?.Type} {who.Action?.Label ?? who.Action?.Next?.Label ?? who.Action?.Next?.Type} {who.Role}, hunger {who.Needs.Hunger:0} energy {who.Needs.Energy:0}, {was - one.At:0} min after"; }
                        if (Life.Now(w) - one.Gone > 480) open.Remove(one);
                    }
                    if (Life.Now(w) < next || Life.Now(w) > until) continue;
                    next = Life.Now(w) + random.Next(8, 70);
                    var me = w.Agents.First((a) => a.Role == "player");
                    if (Director.Waiting(w) is { } card && random.Next(2) == 0) Director.Answer(w, card.Id, card.Kind == "own_place" ? "stay" : card.Choices[random.Next(card.Choices.Count)].Id);
                    if (mine.Contains(me.Id) && random.Next(3) > 0 && SocialModel.PostureOf(me) != "sleep" && me.HomeChunkId is { } home)
                    {
                        var things = w.Objects.Where((o) => o.ChunkId == home && o.Unreachable != true && open.All((q) => q.Who != me.Id || q.Thing != o.Id) && Channels.RunningActivities(me).All((a) => (a.ObjectId ?? a.Next?.ObjectId) != o.Id) && ObjectActions.OffersFor(o).Any((x) => x.Light == null)).ToList();
                        var thing = things[random.Next(things.Count)];
                        var offer = ObjectActions.OffersFor(thing).First((x) => x.Light == null);
                        var had = (me.Queue ?? new()).Select((q) => q.ObjectId).Concat(Channels.RunningActivities(me).Select((a) => a.ObjectId ?? a.Next?.ObjectId ?? "")).ToHashSet();
                        if (Actions.QueueUse(w, me, thing.Id, offer.Id).Ok)
                        {
                            var listed = (me.Queue ?? new()).LastOrDefault((q) => !had.Contains(q.ObjectId));
                            var going = Channels.RunningActivities(me).FirstOrDefault((a) => (a.ObjectId ?? a.Next?.ObjectId) is { } id && !had.Contains(id));
                            var at = listed?.ObjectId ?? going?.ObjectId ?? going?.Next?.ObjectId;
                            if (at != null && open.All((q) => q.Who != me.Id || q.Thing != at))
                            {
                                var one = new Given { Who = me.Id, Thing = at, Label = listed?.Label ?? going?.Label ?? going?.Next?.Label ?? offer.Label, Hold = listed?.Hold ?? going?.Next?.Hold ?? going?.Remaining ?? 0, At = Life.Now(w) };
                                open.Add(one);
                                all.Add(one);
                            }
                        }
                    }
                    if (tab == "none" || random.Next(2) == 0) continue;
                    var people = tab == "home" || !mine.Contains(me.Id) ? mine : w.Agents.Select((a) => a.Id).ToList();
                    var to = w.Agents.FirstOrDefault((a) => a.Id == people[random.Next(people.Count)]);
                    if (to == null || to == me) continue;
                    foreach (var one in open) one.Tabbed = true;
                    Consent.Control(w, to);
                }
                foreach (var one in open) if (one.Gone < 0 && !(one.Begun && one.Had >= one.Hold * 0.9)) { one.Gone = 0; one.Last = $"{one.Who} {one.Thing} ({one.Label}): still waiting a day after the last order"; }
                foreach (var one in all.Where((one) => one.Gone >= 0 && one.Last.Length > 0 && !one.Last.StartsWith("seed"))) one.Last = $"seed {seed} " + one.Last;
            }
            var lost = all.Where((one) => one.Gone >= 0 && !(one.Begun && one.Had >= one.Hold * 0.9)).ToList();
            foreach (var (name, rows) in new[] { ("never passed by Tab", all.Where((o) => !o.Tabbed).ToList()), ("passed by Tab", all.Where((o) => o.Tabbed).ToList()) })
                if (rows.Count > 0) Console.WriteLine($"ORDERS tab={tab}, {name}: {rows.Count} given; never begun and gone {rows.Count((o) => lost.Contains(o) && !o.Begun)}; begun and left for good {rows.Count((o) => lost.Contains(o) && o.Begun)}; of these after a need at its worst {rows.Count((o) => lost.Contains(o) && o.Need < 1)}; gone for a while and taken up again {rows.Count((o) => o.Broke)}");
            foreach (var one in lost.OrderBy((o) => o.Begun ? 1 : 0).Take(40)) Console.WriteLine("LOST " + (one.Tabbed ? "tab " : "    ") + one.Last);
        }
    }
}

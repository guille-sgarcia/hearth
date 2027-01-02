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
/// How often the small cases come, and how they end: <c>HEARTH_SMALL="seed days player|staff|town"</c>. "player": the played person is
/// a constable who goes on shift and does the next sensible thing on the board; "staff": the station has its officers and nobody
/// played is one; "town": no station, only the constable. Without it, this does nothing.
/// </summary>
[Collection("Walk field")]
public class SmallMeasure
{
    static void Out(string text) => Console.WriteLine("OUT " + text);

    [Fact]
    public void ALane()
    {
        if (Environment.GetEnvironmentVariable("HEARTH_SMALL") is not { Length: > 0 } asked) return;
        var parts = asked.Split(' ');
        var (seed, days, how) = (double.Parse(parts[0]), double.Parse(parts[1]), parts[2]);
        try
        {
            BuildLife.ResetPublished();
            World world;
            if (how == "town")
            {
                world = Worlds.CreateLane(seed);
                Life.Ensure(world);
                Crime.SetPetty(world, true);
                // (The station never opens.)
            }
            else world = CrimeSample.NewGame(seed, null);
            Life.Ensure(world);
            Crime.SetDark(world, "off");
            var me = world.Agents.First((agent) => agent.Role == "player");
            if (how == "player")
            {
                PoliceDay.Register(world);
                Careers.TakeOn(world, me, Careers.Police);
                Careers.StepUp(world, me);
            }
            world.Clock.TimeScale = Time.PACE_SCALE[3];
            var from = Life.Now(world);
            var end = from + days * 1440;
            var known = new Dictionary<string, Case>();
            var truth = new Dictionary<string, string?>();
            var (shifts, busy, today, had, came, people) = (0, 0, -1.0, false, -1.0, 0.0);
            var looks = 0;
            double feuds = 0, friends = 0, mood = 0;
            var steps = new List<string>();
            var doing = "";
            var chance = new SortedDictionary<string, int>(StringComparer.Ordinal);
            void Tally(string what) => chance[what] = chance.GetValueOrDefault(what) + 1;
            var rowed = new HashSet<string>();
            var half = -1.0;
            while (Life.Now(world) < end)
            {
                // ("held": the station as it is, and none of them happen.)
                if (how == "held") world.Life!.Crime!.SmallAt = double.MaxValue;
                SimLoop.Simulate(world, 0.25);
                feuds += world.Life!.Bonds.Count((bond) => bond.Feud != "");
                friends += world.Life.Bonds.Count((bond) => bond.Stage is "friend" or "good_friend" or "close_friend");
                mood += world.Agents.Average((agent) => agent.Needs.Social + agent.Needs.Purpose + agent.Needs.Energy);
                looks++;
                people += world.Agents.Count;
                var state = world.Life!.Crime!;
                foreach (var item in state.Cases) known[item.Id] = item;
                foreach (var one in world.Agents)
                    if (one.Action is { PoliceOrder: { } order } && known.TryGetValue(order.File, out var on) && doing != $"{one.Id}{order.File}{order.Task}{order.Target}{order.Topic}{one.Action.Label}")
                    {
                        doing = $"{one.Id}{order.File}{order.Task}{order.Target}{order.Topic}{one.Action.Label}";
                        steps.Add($"{on.Id}|+{(Life.Now(world) - (on.Reported ?? 0)) / 60:0.0}h {(one.Role == "player" ? "me" : one.Id)} {order.Task} {order.Target.Split('/')[^1]} {order.Topic}");
                    }
                foreach (var scene in world.Life.Scenes ?? new())
                    if (rowed.Add($"{scene.Kind}{scene.A}{scene.B}{scene.At}") && scene.Kind is "row" or "insult")
                    {
                        var pair = new[] { scene.A, scene.B }.Select((id) => world.Agents.Find((agent) => agent.Id == id)).OfType<Agent>().ToList();
                        Tally($"row {scene.Kind}");
                        if (pair.Count == 2 && pair.All(Grown.Is) && pair[0].HouseholdId != pair[1].HouseholdId) Tally($"row {scene.Kind} apart hot {pair.Any((one) => one.Role != "player" && Disposition.Has(one, "hot-headed"))}");
                    }
                if (Math.Floor(Life.Now(world) / 30) != half)
                {
                    half = Math.Floor(Life.Now(world) / 30);
                    foreach (var one in world.Agents.Where((agent) => Grown.Is(agent) && agent.Role != "player"))
                    {
                        foreach (var memory in one.Memory.Where((memory) => memory.Heard == null && memory.About != null && memory.Kind is "argument" or "insult" or "offended" && Life.Now(world) - (memory.Day * 1440 + memory.Minute) < 30))
                            if (rowed.Add("words" + memory.Id)) Tally($"words {memory.Kind} apart {world.Agents.Find((other) => other.Id == memory.About)?.HouseholdId != one.HouseholdId}");
                        var place = Trail.PlaceOf(one);
                        var purse = Life.PurseOf(world, one);
                        var away = place != one.HomeChunkId && Layout.ChunkById(place)?.Kind == "house";
                        var alone = !world.Agents.Exists((other) => other.Id != one.Id && Sight.Sees(other, one, 9));
                        if (purse < 30) Tally("poor30"); if (purse < 45) Tally("poor45"); if (purse < 60) Tally("poor60");
                        if (away) { Tally("in another house"); if (alone) Tally("in another house alone"); if (alone && purse < 60) Tally("in another house alone poor60"); if (purse < 60) Tally("in another house poor60"); }
                        if (world.Clock.Minute is >= 1335 or < 240 && SocialModel.PostureOf(one) != "sleep")
                        {
                            Tally("up late");
                            if (place == one.HomeChunkId && Channels.RunningActivities(one).Find((action) => action.Type == "use") is { } use) Tally($"up late at home {use.Clip}");
                            if (world.Agents.Any((other) => other.HouseholdId != one.HouseholdId && Trail.PlaceOf(other) == place && place == one.HomeChunkId)) Tally("up late with guests");
                        }
                        foreach (var other in world.Agents.Where((agent) => Grown.Is(agent) && agent.HouseholdId != one.HouseholdId))
                        {
                            var sore = SocialModel.Feelings(world, one.Id, other.Id).Resentment + (Life.FeudOf(world, one.Id, other.Id) != "" ? 25 : 0);
                            if (sore < 30) continue;
                            Tally("sore30");
                            if (sore >= 45) Tally("sore45");
                            if (Households.DoorStep(other.HomeChunkId) is { } door && Math.Abs(door.X - one.X) + Math.Abs(door.Z - one.Z) < 16 && !away) Tally($"sore30 by the door alone {alone}");
                        }
                    }
                }
                if (how != "player" || world.Agents.Find((agent) => agent.Id == me.Id) is not { Role: "player" } now) continue;
                me = now;
                var minute = world.Clock.Minute;
                if (minute is >= 480 and < 500 && came != world.Clock.Day && Commute.Today(world, me) != null)
                {
                    came = world.Clock.Day;
                    Actions.CancelAction(world, me);
                    (me.X, me.Z, me.Story) = (Station.Site.UseX, Station.Site.UseZ, 0);
                    Actions.AttendWork(world, me, Station.Id, "follow");
                }
                if (me.Action is not { Type: "shift", WorkplaceId: Station.Id } shift) continue;
                if (today != world.Clock.Day) { today = world.Clock.Day; shifts++; had = false; }
                if (!had && (shift.PoliceOrder != null || Crime.Files(world).Any((file) => PoliceBoard.For(world, me, file).Any((row) => !row.Choice.NoteOnly)))) { had = true; busy++; }
                if (shift.PoliceOrder == null && shift.Waypoints == null) foreach (var file in Crime.Files(world)) if (SmallWork.Decide(world, me, file)) break;
            }
            foreach (var item in known.Values.Where((item) => item.Kind != "lost")) Out($"course {how} {seed} {item.Kind} told {Time.FormatClock((item.Reported ?? 0) % 1440)}: {string.Join("  ", steps.Where((row) => row.StartsWith(item.Id + "|", StringComparison.Ordinal)).Select((row) => row[(item.Id.Length + 1)..]))}");
            foreach (var item in known.Values)
            {
                var guilty = item.Suspects.Find((row) => row.State == "guilty")?.Who;
                var end2 = item.Kind == "lost" ? item.Settled ?? "-" : guilty == null ? "-" : guilty == item.Doer ? "right" : "WRONG";
                if (item.State is "closed" or "open")
                {
                    var file = Crime.File(world, item.Id);
                    Out($"unsolved {how} {seed} {item.Kind} said {string.Join(",", item.Statements.Select((said) => said.Who + ":" + said.Topic))} looked {item.Looked.Count} | {string.Join("; ", file?.Suspects.Select((row) => $"{row.Who}{(row.Who == item.Doer ? "*" : "")} {row.Weight.Total} {row.State} may {Settling.May(world, item.Id, row.Who, "word", Crime.TOWN)}") ?? Array.Empty<string>())} | left {string.Join(",", world.Life!.Crime!.Clues.Where((clue) => clue.CaseId == item.Id).Select((clue) => $"{clue.Kind}/{clue.Source}:{clue.State}:{clue.Holder}{(clue.Lab == true && clue.Read != true ? ":lab" : "")}"))} | next {(file == null ? "" : string.Join(",", SmallWork.Leads(world, file, me.Id).Take(3).Select((lead) => lead.Task + " " + lead.Target)))}");
                }
                Out($"small {how} {seed} case {item.Kind} {item.State} {end2} {item.Settled ?? "-"} hours {(item.Closed is double over && item.Reported is double told ? (over - told) / 60 : -1):0} by {(item.Lead == Crime.TOWN ? "town" : item.Lead == null ? "none" : item.Lead == me.Id ? "me" : "officer")} at {Time.FormatClock(item.At % 1440).Replace(" ", "")} day {Math.Floor(item.At / 1440)} | {Crime.Title(world, item)}");
            }
            Out($"chance {how} {string.Join("; ", chance.Select((row) => $"{row.Key}={row.Value}"))}");
            Out($"small {how} {seed} LANE days {days} people {people / looks:0.0} cases {known.Count} feuds {feuds / looks:0.00} friends {friends / looks:0.0} mood {mood / looks / 3:0.0} shifts {shifts} busy {busy} purses {string.Join(" ", world.Economy.Households.Select((home) => $"{home.Marks:0}"))} rank {Careers.JobOf(world, me.Id)?.StepIndex}");
        }
        finally { BuildLife.ResetPublished(); Occupy.SetWalkField(null); }
    }
}

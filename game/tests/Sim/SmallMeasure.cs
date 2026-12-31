using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Building;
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
            else world = NewGames.Begin(seed, null);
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
            while (Life.Now(world) < end)
            {
                SimLoop.Simulate(world, 0.25);
                looks++;
                people += world.Agents.Count;
                var state = world.Life!.Crime!;
                foreach (var item in state.Cases) known[item.Id] = item;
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
                if (!had && (shift.PoliceOrder != null || Crime.Files(world).Any((file) => SmallWork.Choices(world, me, file).Any((row) => !row.Choice.NoteOnly)))) { had = true; busy++; }
                if (shift.PoliceOrder == null && shift.Waypoints == null) foreach (var file in Crime.Files(world)) if (SmallWork.Decide(world, me, file)) break;
            }
            foreach (var item in known.Values)
            {
                var guilty = item.Suspects.Find((row) => row.State == "guilty")?.Who;
                var end2 = item.Kind == "lost" ? item.Settled ?? "-" : guilty == null ? "-" : guilty == item.Doer ? "right" : "WRONG";
                Out($"small {how} {seed} case {item.Kind} {item.State} {end2} {item.Settled ?? "-"} hours {(item.Closed is double over && item.Reported is double told ? (over - told) / 60 : -1):0} by {(item.Lead == Crime.TOWN ? "town" : item.Lead == null ? "none" : item.Lead == me.Id ? "me" : "officer")} at {Time.FormatClock(item.At % 1440).Replace(" ", "")} day {Math.Floor(item.At / 1440)} | {Crime.Title(world, item)}");
            }
            Out($"small {how} {seed} LANE days {days} people {people / looks:0.0} cases {known.Count} shifts {shifts} busy {busy} purses {string.Join(" ", world.Economy.Households.Select((home) => $"{home.Marks:0}"))} rank {Careers.JobOf(world, me.Id)?.StepIndex}");
        }
        finally { BuildLife.ResetPublished(); Occupy.SetWalkField(null); }
    }
}

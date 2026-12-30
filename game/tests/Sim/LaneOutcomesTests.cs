using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Sim;
using Xunit;
using Xunit.Abstractions;

namespace Hearth.Core.Tests.Sim;

[Collection("Walk field")]
public class LaneOutcomesTests(ITestOutputHelper output)
{
    // No orders. Count each feud once and each actual ceremony once, not invitations.
    [Fact]
    public void MeasureFourWeeks()
    {
        if (Environment.GetEnvironmentVariable("HEARTH_OUTCOMES") is not { Length: > 0 } asked) return;
        foreach (var seed in asked.Split(',').Select(int.Parse))
        {
            var w = Worlds.CreateLane(seed);
            Life.Ensure(w);
            w.Clock.TimeScale = 9;
            var me = w.Agents.Single(a => a.Role == "player");
            var beds = new HashSet<double>();
            var weekend = new HashSet<string>();
            var feuds = new HashSet<string>();
            int engagements = 0, weddings = 0, prompt = 0, dates = 0, promptDates = 0, refused = 0, missed = 0;
            int meals = 0, mostMeals = 0;
            double day = 0;
            Hearth.Core.Sim.Action? lastCook = null;
            var ceremonies = new List<string>();
            var seen = new HashSet<ReactionRecord>();
            var start = Life.Now(w);
            for (var minute = 0; minute < 28 * 1440; minute++)
            {
                SimLoop.Simulate(w, 1 / w.Clock.TimeScale);
                var clock = w.Clock.Minute;
                if (day != w.Clock.Day) (day, meals) = (w.Clock.Day, 0);
                if (me.Action is { Type: "use", Clip: "cook" } cook && lastCook != cook)
                {
                    lastCook = cook;
                    mostMeals = Math.Max(mostMeals, ++meals);
                }
                if (clock >= 120 && clock < 121 && me.Action is { Verb: "sleep", ObjectId: { } id } &&
                    w.Objects.Any(o => o.Id == id && o.Kind == "bed")) beds.Add(w.Clock.Day);
                if (Calendar.WeekdayIndex(w.Clock.Day) >= 5 && me.Action is { } act)
                {
                    if (act.Type == "use" && act.Verb is not ("sleep" or "eat") && act.Clip is not ("wash" or "bathe" or "rinse" or "dry" or "toilet"))
                        weekend.Add(act.Label ?? act.Clip ?? act.Verb!);
                    if (act.Next?.Label == "Walk to the Green") weekend.Add("walk");
                    if (act.Type == "talk") weekend.Add("talk");
                    if (act.Type == "linger" && act.EventId != null) weekend.Add(Happenings.EventById(w, act.EventId)?.Kind ?? "event");
                    if (w.Visits.Any(v => v.GuestId == me.Id)) weekend.Add("visit");
                }
                foreach (var bond in w.Life!.Bonds)
                    if (bond.Feud != "") feuds.Add($"{bond.A}/{bond.B}");
                foreach (var r in w.Life.RecentReactions ?? Enumerable.Empty<ReactionRecord>())
                {
                    if (r.At < start || !seen.Add(r)) continue;
                    if (r.Kind == "propose") engagements++;
                    if (r.Kind == "married")
                    {
                        ceremonies.Add($"{r.ActorId}/{r.TargetId}@{Time.FormatClock(r.At % 1440)}");
                        weddings++;
                        if (r.At % 1440 < 1081) prompt++;
                    }
                    if (r.Kind == "date_kept") { dates++; if (r.At % 1440 < 1081) promptDates++; }
                    if (r.Kind == "missed_meeting") missed++;
                    if (r.ActorId is "adele" or "nia" && r.TargetId is "adele" or "nia")
                    {
                        if (r.Kind == "refuse") refused++;
                    }
                }
            }
            output.WriteLine($"TRIAL {seed} engaged={engagements} weddings={prompt}/{weddings} {string.Join(',', ceremonies)} dates={promptDates}/{dates} missed={missed} refusals={refused} feuds={string.Join(',', feuds)} bed={beds.Count} cooks={mostMeals} weekend={weekend.Count} {string.Join(',',weekend)}");
        }
    }
}

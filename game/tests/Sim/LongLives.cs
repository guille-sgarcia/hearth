using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using Hearth.Core.Building;
using Hearth.Core.Menu;
using Hearth.Core.Sim;
using Xunit;
using World = Hearth.Core.Sim.World;

namespace Hearth.Core.Tests.Sim;

/// <summary>Review tool, the same file on both sides: HEARTH_LIVES=days:from-to:kind (classic, fresh), into the folder HEARTH_OUT. One line of figures every twenty days.</summary>
[Collection("Timing")]
public class LongLives
{
    static double Now(World w) => w.Clock.Day * 1440 + w.Clock.Minute;
    static readonly System.Reflection.MethodInfo? Cards = typeof(LongLives).Assembly.GetType("Hearth.Core.Tests.Sim.ReviewCards")?.GetMethod("Answer");
    static readonly System.Reflection.MethodInfo? Fresh = typeof(LongLives).Assembly.GetType("Hearth.Core.Tests.Sim.ReviewCards")?.GetMethod("Fresh");

    static void Lists(JsonNode? node, string path, Dictionary<string, int> most)
    {
        if (node is JsonArray list)
        {
            most[path] = Math.Max(most.GetValueOrDefault(path), list.Count);
            foreach (var one in list) Lists(one, path + "[]", most);
        }
        else if (node is JsonObject o)
        {
            if (o.Count > 40) most[path + "{}"] = Math.Max(most.GetValueOrDefault(path + "{}"), o.Count);
            foreach (var (key, value) in o) Lists(value, o.Count > 40 || key.Contains('|') || key.Contains(':') ? path + ".*" : path + "." + key, most);
        }
    }

    [Fact]
    public void Run()
    {
        if (Environment.GetEnvironmentVariable("HEARTH_LIVES") is not { Length: > 0 } asked) return;
        var parts = asked.Split(':');
        var (days, span, kind) = (int.Parse(parts[0]), parts[1].Split('-').Select(int.Parse).ToArray(), parts[2]);
        var folder = Environment.GetEnvironmentVariable("HEARTH_OUT")!;
        for (var seed = span[0]; seed <= span[^1]; seed++)
        {
            using var file = new StreamWriter(Path.Combine(folder, $"{kind}-{seed}.txt")) { AutoFlush = true };
            var began = Stopwatch.StartNew();
            var w = kind == "fresh" ? (World)Fresh!.Invoke(null, new object[] { (double)seed })! : NewGames.Begin(seed, null, null, 0.5);
            file.WriteLine($"BEGIN {began.Elapsed.TotalMilliseconds:0} ms, {w.Agents.Count} people");
            w.Clock.TimeScale = Hearth.Core.Sim.Time.PACE_SCALE[3];
            var random = new Random(seed);
            var ticks = new List<double>();
            var gone = new Dictionary<string, double>();   // go: since when within a metre
            var idle = new Dictionary<string, double>();
            var at = new Dictionary<string, (double X, double Z, double S)>();
            var alone = new Dictionary<string, double>();
            var said = new HashSet<string>();
            var low = new Dictionary<string, double>();
            void Say(string what, string who, string text) { if (said.Add(what + who)) file.WriteLine($"FAULT {what} {who} day {w.Clock.Day:0} {w.Clock.Minute / 60:0.0}: {text}"); }
            var road = new Dictionary<string, double>(); var came = new HashSet<string>(); var state = new Dictionary<string, string>(); var (shifts, lates, absent, notices) = (0, 0, 0, 0); var lateSum = new List<double>();
            var mineNow = w.Agents.Where((a) => LifeGoals.Played(w, a)).Select((a) => a.Id).ToHashSet();
            var hour = Math.Floor(Now(w) / 60);
            double babyHours = 0, babyAlone = 0; var told = new HashSet<string>(); var logged = new HashSet<LifeEvent>(); var moved = 0; var taken = 0; var praise = 0; var hired = new Dictionary<string, double>(); var brief = 0; var kids = 0.0; var infants = new Dictionary<string, (double All, double Alone)>();
            for (var day = 0; day < days; day++)
            {
                var until = Now(w) + 1440;
                while (Now(w) < until)
                {
                    var was = Now(w);
                    var t0 = Stopwatch.GetTimestamp();
                    SimLoop.Simulate(w, Hearth.Core.Sim.Time.SUBSTEP);
                    ticks.Add((Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency);
                    var step = Now(w) - was;
                    if (step <= 0) continue;
                    if (Math.Floor(Now(w) / 10) == Math.Floor(was / 10)) continue;
                    Cards?.Invoke(null, new object[] { w, random });
                    foreach (var note in Actions.TakeNotices(w)) { notices++; if (note.Contains("staying with") || note.Contains("moved") || note.Contains("has left")) file.WriteLine($"NOTICE day {w.Clock.Day:0} {note}"); }
                    foreach (var a in w.Agents)
                    {
                        if (Environment.GetEnvironmentVariable("HEARTH_TRACE") is { Length: > 0 } trace && trace.Split(':') is [var whom, var onDay] && a.Id == whom && (w.Clock.Day == int.Parse(onDay) && w.Clock.Minute > 1080 || w.Clock.Day == int.Parse(onDay) + 1 && w.Clock.Minute < 540)) file.WriteLine($"TRACE {w.Clock.Minute / 60:0.00} {a.X:0.0},{a.Z:0.0} {a.Action?.Type} {a.Action?.Label ?? a.Action?.Next?.Label ?? a.Action?.Next?.Type} way {a.Action?.Waypoints?.Count} stuck {a.Action?.Stuck:0.0} replans {a.Action?.Replans} hunger {a.Needs.Hunger:0} energy {a.Needs.Energy:0} sleep left {(a.Channels?.Posture ?? a.Action)?.Remaining:0} till rested {(a.Channels?.Posture ?? a.Action)?.UntilRested} at {(a.Channels?.Posture ?? a.Action)?.ObjectId} job {Commute.Schedule(w, a)?.Site.Id} wake today {Rhythm.WakeMinute(w, a, w.Clock.Day) / 60:0.0} tomorrow {Rhythm.WakeMinute(w, a, w.Clock.Day + 1) / 60:0.0} near {string.Join(",", w.Agents.Where((b) => b != a && Math.Abs(b.X - a.X) + Math.Abs(b.Z - a.Z) < 3).Select((b) => $"{b.Id} {b.Action?.Type} {b.X:0.0},{b.Z:0.0}"))}");
                        // Standing in the road, and who comes late to work and what they were at when it opened.
                        if (a.Z > -9.5 && a.Z < -3.18 && a.X > -42 && a.X < 120 && (a.Story ?? 0) == 0 && a.Action?.Type is not "ride" && Hearth.Core.Sim.Layout.InsideClosedHouse(a.X, a.Z) == null)
                        {
                            var since = road.TryGetValue(a.Id, out var r0) ? r0 : road[a.Id] = was;
                            if (Now(w) - since > 30 && said.Add($"road{a.Id}{w.Clock.Day}")) file.WriteLine($"ROAD {a.Id} {(mineNow.Contains(a.Id) ? "played" : "")} day {w.Clock.Day:0} {w.Clock.Minute / 60:0.0}: half an hour in the road at {a.X:0.0},{a.Z:0.0}, {a.Action?.Type} {a.Action?.Label ?? a.Action?.Next?.Label ?? a.Action?.Next?.Type}");
                            if (Now(w) - since > 180) Say("in the road for hours", a.Id, $"at {a.X:0.0},{a.Z:0.0}, {a.Action?.Type} {a.Action?.Label ?? a.Action?.Next?.Label}");
                        }
                        else road.Remove(a.Id);
                        if (w.Clock.Day >= 2 && Commute.Schedule(w, a) is { } job && Town.WorkDay(job.Site.CareerId, w.Clock.Day) && a.Life?.OffDay != w.Clock.Day)
                        {
                            var key = $"{a.Id}|{w.Clock.Day}";
                            if (w.Clock.Minute > job.Start - 150 && w.Clock.Minute < job.End && Commute.AtWorkplace(a, job.Site) && came.Add(key))
                            {
                                shifts++;
                                var by = w.Clock.Minute - job.Start;
                                if (by > 1) { lates++; lateSum.Add(by); file.WriteLine($"LATE {a.Id} {a.Role} {(mineNow.Contains(a.Id) ? "played house" : "")} day {w.Clock.Day:0} by {by:0} min at the {job.Site.Id}; at opening: {state.GetValueOrDefault(key)}"); }
                            }
                            if (w.Clock.Minute >= job.Start && was % 1440 < job.Start + 10 && !state.ContainsKey(key) && !came.Contains(key)) state[key] = $"{a.Action?.Type} {a.Action?.Label ?? a.Action?.Next?.Label ?? a.Action?.Next?.Type} at {a.X:0},{a.Z:0} hunger {a.Needs.Hunger:0} energy {a.Needs.Energy:0}";
                            if (w.Clock.Minute >= job.End && !came.Contains(key) && said.Add("absent" + key)) { absent++; file.WriteLine($"ABSENT {a.Id} {a.Role} {(mineNow.Contains(a.Id) ? "played house" : "")} day {w.Clock.Day:0} from the {job.Site.Id}; at opening: {state.GetValueOrDefault(key)}"); }
                        }
                        var here = (a.X, a.Z, a.Story ?? 0);
                        var old = at.GetValueOrDefault(a.Id);
                        if (Math.Abs(old.X - a.X) + Math.Abs(old.Z - a.Z) > 1 || old.S != here.Item3 || a.Action?.Type != "go") { at[a.Id] = here; gone[a.Id] = was; }
                        if (Now(w) - gone.GetValueOrDefault(a.Id, was) > 120) Say("stuck", a.Id, $"walking on the spot at {a.X:0.0},{a.Z:0.0}, {a.Action?.Next?.Label ?? a.Action?.Next?.Type}");
                        if (a.Action != null || (a.Queue?.Count ?? 0) > 0 || w.Society.Groups.Any((g) => g.MemberIds.Contains(a.Id))) idle[a.Id] = was;
                        if (Now(w) - idle.GetValueOrDefault(a.Id, was) > 480) Say("idle", a.Id, $"nothing for eight hours, {a.Role}, at {a.X:0.0},{a.Z:0.0}");
                        if (a.Needs.Hunger <= 0.01) low[a.Id] = low.GetValueOrDefault(a.Id) + 10;
                    }
                    if (Math.Floor(Now(w) / 60) == hour) continue;
                    hour = Math.Floor(Now(w) / 60);
                    foreach (var home in w.Households)
                    {
                        var grown = w.Agents.Any((a) => a.HouseholdId == home.Id && Grown.Is(a));
                        var little = w.Agents.Any((a) => a.HouseholdId == home.Id && !Grown.Is(a)) || w.Life?.Family?.Infants.Any((i) => i.HouseholdId == home.Id && i.StaysWith == null) == true;
                        if (!grown && little) { if (Now(w) - (alone.TryGetValue(home.Id, out var since) ? since : alone[home.Id] = Now(w)) > 120) Say("child alone", home.Id, string.Join(",", w.Agents.Where((a) => a.HouseholdId == home.Id).Select((a) => $"{a.Id} {a.AgeYears:0}"))); }
                        else alone.Remove(home.Id);
                    }
                    foreach (var i in w.Life?.Family?.Infants ?? new())
                    {
                        if (i.StaysWith != null) continue;
                        babyHours++;
                        if (w.Agents.Where((a) => a.HouseholdId == i.HouseholdId && Grown.Is(a)).All((a) => !Commute.AtHome(a))) babyAlone++;
                    }
                    foreach (var row in w.Life?.Log ?? new()) if (logged.Add(row))
                    {
                        if (row.Text.Contains(" loved what ") && w.Clock.Day <= 5) praise++;
                        if (row.Text.Contains("is staying with")) taken++;
                        if (row.Text.Contains("moved into") && w.Clock.Day > 1) moved++;
                        if (row.Text.Contains("has started at the")) hired[row.About.FirstOrDefault() ?? ""] = Now(w);
                        if (row.Text.Contains("has retired from") && hired.TryGetValue(row.About.FirstOrDefault() ?? "", out var h0) && Now(w) - h0 < 5 * 1440) brief++;
                    }
                    foreach (var i in w.Life?.Family?.Infants ?? new()) if (w.Households.All((h) => h.Id != i.HouseholdId)) Say("infant without a house", i.Id, i.HouseholdId);
                    foreach (var h in w.Economy.Households) if (!double.IsFinite(h.Marks) || h.Marks < 0 || h.Marks > 3000 || h.Marks != Math.Floor(h.Marks)) Say("marks", h.Id, $"{h.Marks}");
                }
                if (day % 20 != 19 && day != days - 1) continue;
                var text = SaveFormat.SaveWorld(w, "x");
                var most = new Dictionary<string, int>();
                Lists(JsonNode.Parse(text), "", most);
                var f = w.Life!.Family!;
                var feelings = w.Society.Feelings;
                var marks = w.Economy.Households.Select((h) => h.Marks).OrderBy((m) => m).ToList();
                file.WriteLine($"DAY {day + 1}: people {w.Agents.Count} grown {w.Agents.Count(Grown.Is)} infants {f.Infants.Count} homes {w.Households.Count(h => h.MemberIds.Count > 0)} died {f.People.Count((p) => p.Died != null)} counts {string.Join(",", f.Counts.Select((p) => $"{p.Key}={p.Value}"))} marks {marks[0]:0}/{marks[marks.Count / 2]:0}/{marks[^1]:0} sum {marks.Sum():0} arrears {w.Economy.Households.Sum((h) => h.Arrears):0} couples {w.Life.Bonds.Count((b) => b.Romance is "partners" or "living")} feuds {w.Life.Bonds.Count((b) => !string.IsNullOrEmpty(b.Feud))} friendship {feelings.Average((r) => r.Friendship):0.0} resentment {feelings.Average((r) => r.Resentment):0.0} employed {w.Economy.Households.Sum((h) => h.Employments.Count)} missedkids {f.Infants.Sum((i) => i.Missed):0.0} save {text.Length / 1024} KB");
                file.WriteLine($"WORK shifts come to {shifts}, later than a minute {lates} (mean {(lateSum.Count > 0 ? lateSum.Average() : 0):0}, most {(lateSum.Count > 0 ? lateSum.Max() : 0):0}), absent {absent}; notices {notices}");
                file.WriteLine($"CARE babies' hours {babyHours}, with nobody grown at home {babyAlone}; taken in {taken}; moved {moved}; praise for the houses in five days {praise}; hired and retired within five days {brief}");
                file.WriteLine("LISTS " + string.Join(" ", most.Where((p) => p.Value >= 25).OrderByDescending((p) => p.Value).Take(24).Select((p) => $"{p.Key}={p.Value}")));
                Cards?.DeclaringType!.GetMethod("Figures")!.Invoke(null, new object[] { w, file });
            }
            file.WriteLine("EMPTY " + string.Join(" ", low.Select((p) => $"{p.Key}={p.Value:0}")));
            var skip = ticks.Skip(2000).OrderBy((t) => t).ToList();
            file.WriteLine($"TICKS {skip.Count} median {skip[skip.Count / 2]:0.0000} mean {skip.Average():0.0000} p99 {skip[(int)(skip.Count * 0.99)]:0.000} p99.9 {skip[(int)(skip.Count * 0.999)]:0.000} max {skip[^1]:0.0} over16 {skip.Count((t) => t > 16)} over30 {skip.Count((t) => t > 30)}; whole {began.Elapsed.TotalSeconds:0} s");
            BuildLife.ResetPublished();
            Occupy.SetWalkField(null);
        }
    }
}

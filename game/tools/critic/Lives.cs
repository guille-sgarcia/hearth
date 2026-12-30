using System.Text.Json;
using Hearth.Core.Sim;
using Hearth.Core.Building;
using Layout = Hearth.Core.Sim.Layout;
using Act = Hearth.Core.Sim.Action;
namespace Critic;
// lives <out> <seed-person-home-pace-days> ...
static class Lives
{
    sealed class Day { public string who, role, site; public double day, open, close; public double? left, atSite, start, end; public double hunger, wait, wake; public int trips, homeward; public List<string> log = new(); public List<string> told = new(); }
    public static void Run(string[] args)
    {
        Directory.CreateDirectory(args[0]);
        foreach (var key in args.Skip(1))
        {
            var k = key.Split('-');
            var pace = k.Length > 3 ? int.Parse(k[3]) : 3;
            var days = k.Length > 4 ? int.Parse(k[4]) : 14;
            var (w, p) = Kit.Start(int.Parse(k[0]), k[1], k[2]);
            w.Clock.TimeScale = Time.PACE_SCALE[pace];
            var per = .05 * Time.PACE_SCALE[pace];
            var zero = new SortedDictionary<string, double>();      // who need -> minutes at nought
            var low = new SortedDictionary<string, double>();
            var meals = new Dictionary<string, int>(); var trough = new Dictionary<string, (double low, double last)>();
            var talks = new List<object>(); var seen = new HashSet<string>();
            var visits = new HashSet<Visit>(); var visitRows = new List<object>();
            var paid = new HashSet<Hearth.Core.Economy.WageEntry>();
            var records = new List<Day>(); var open = new Dictionary<string, Day>(); var last = new Dictionary<string, string>();
            var street = new List<int[]>(); var passed = new SortedDictionary<string, int[]>(); // pair/day -> met, spoke
            double babyAlone = 0, youngAlone = 0; int babies = 0; var babyLow = 100.0;
            var walk = new Dictionary<string, double[]>(); var at = new Dictionary<string, (double, double)>();
            var dates = w.Life?.Bonds.Sum(b => b.KeptDates ?? 0) ?? 0;
            var gone = -1d; var idleHome = 0.0;
            var steps = (int)(days * 1440 / per); var every = Math.Max(1, (int)Math.Round(4.5 / per));
            var from = Life.Now(w);
            for (int i = 0; i < steps; i++)
            {
                SimLoop.Simulate(w, .05);
                var day = w.Clock.Day; var minute = w.Clock.Minute;
                if (day != gone)
                {
                    gone = day; open.Clear();
                    foreach (var a in w.Agents)
                    {
                        if (Careers.JobNow(w, a.Id) is not { } job || Duties.DutyWindow(job.WorkplaceId, false) is not { } duty || !Town.WorkDay(job.CareerId, day) || !Grown.Is(a)) continue;
                        if (minute > duty.Open - 200) continue;
                        var r = new Day { who = a.Id, role = a.Role, site = job.WorkplaceId, day = day, open = duty.Open, close = duty.Close, wake = Rhythm.WakeMinute(w, a, day) };
                        records.Add(r); open[a.Id] = r; last[a.Id] = "";
                    }
                }
                foreach (var e in w.Economy.Ledger) if (e is Hearth.Core.Economy.WageEntry wage && wage.CharacterId == p.Id) paid.Add(wage);
                foreach (var a in w.Agents)
                {
                    foreach (var n in NeedValues.Ids)
                    {
                        var v = a.Needs[n]; var id = a.Id + " " + n;
                        if (v <= .01) zero[id] = zero.GetValueOrDefault(id) + per;
                        if (!low.TryGetValue(id, out var was) || v < was) low[id] = v;
                    }
                    var side = Needs.MotiveLevelsOf(a);
                    foreach (var (n, v) in new[] { ("hygiene", side.Hygiene), ("fun", side.Fun), ("comfort", side.Comfort) })
                    {
                        var id = a.Id + " " + n;
                        if (v <= .01) zero[id] = zero.GetValueOrDefault(id) + per;
                        if (!low.TryGetValue(id, out var was) || v < was) low[id] = v;
                    }
                    var h = a.Needs.Hunger; (double low, double last) t = trough.TryGetValue(a.Id, out var had) ? had : (h, h);
                    if (h < t.last) t.low = h;
                    if (t.last - t.low < 5 && h - t.low >= 5) meals[a.Id] = meals.GetValueOrDefault(a.Id) + 1;
                    t.last = h; trough[a.Id] = t;
                    var act = a.Channels?.Posture ?? a.Action;
                    var spot = at.GetValueOrDefault(a.Id, (a.X, a.Z)); var moved = Kit.Hyp(a.X - spot.Item1, a.Z - spot.Item2); at[a.Id] = (a.X, a.Z);
                    if (!walk.TryGetValue(a.Id, out var wk)) walk[a.Id] = wk = new double[3];
                    if (moved > .0001) wk[act?.Type == "ride" ? 1 : 0] += per;
                    if (a == p && Channels.RunningActivities(a).Count == 0 && Channels.LiveTalk(a) == null) idleHome += per;
                    if (!open.TryGetValue(a.Id, out var r)) continue;
                    if (minute < r.open - 180 || minute > r.close + 5) continue;
                    if (a.Life?.OffDay == day) { records.Remove(r); open.Remove(a.Id); continue; }
                    r.role = a.Role;
                    var trip = Commute.WorkTrip(act) || act?.Next?.Type == "shift";
                    var here = act?.Type == "shift" || act?.Type == "linger" && act.WorkplaceId != null;
                    var say = Kit.Say(act);
                    if (say != last[a.Id])
                    {
                        if (r.log.Count < 60 && r.start == null) r.log.Add($"{Kit.T(minute)} {say}");
                        if ((trip) && !(last[a.Id].Contains(">board") || last[a.Id].StartsWith("ride") || last[a.Id].Contains(">arrive"))) r.trips++;
                        last[a.Id] = say;
                    }
                    if (trip && r.left == null) r.left = minute;
                    if ((here || Workplaces.WorkSiteById(r.site) is { } s && Commute.AtWorkplace(a, s)) && r.atSite == null) r.atSite = minute;
                    if (act?.Type == "linger" && act.WorkplaceId != null) r.wait += per;
                    if (act?.Type == "shift" && r.start == null) { r.start = minute; r.hunger = a.Needs.Hunger; }
                    if (act?.Type == "shift") r.end = minute;
                }
                foreach (var a in w.Agents)
                    if (open.TryGetValue(a.Id, out var r) && a.Role == "player" && r.told.Count < 6 && a.Memory.Count > 0 && a.Memory[^1] is { } mem && mem.Day == day && minute > r.open && (mem.Text.Contains("ate for") || mem.Text.Contains("issed the") || mem.Text.Contains("oo late")) && !r.told.Contains(mem.Text)) r.told.Add(mem.Text);
                foreach (var g in w.Society.Groups)
                {
                    if (!seen.Add(g.Id)) continue;
                    var outside = !Weathers.IsSheltered(g.Center.X, g.Center.Z);
                    var organised = w.Town.Events.Any(e => e.State == "on" && Math.Pow(e.X - g.Center.X, 2) + Math.Pow(e.Z - g.Center.Z, 2) <= e.Radius * e.Radius);
                    talks.Add(new object[] { day, Math.Round(minute, 1), outside ? 1 : 0, organised ? 1 : 0, string.Join("+", g.MemberIds), Math.Round(g.Center.X, 1), Math.Round(g.Center.Z, 1) });
                    foreach (var x in g.MemberIds) foreach (var y in g.MemberIds) if (string.CompareOrdinal(x, y) < 0 && passed.TryGetValue($"{x} {y} {day}", out var met)) met[1] = 1;
                }
                foreach (var v in w.Visits) if (visits.Add(v)) visitRows.Add(new object[] { day, Math.Round(minute, 1), v.GuestId, v.HostHouseholdId });
                if (i % every == 0)
                {
                    int walking = 0, still = 0, riding = 0, near = 0;
                    var outs = new List<Agent>();
                    foreach (var a in w.Agents)
                    {
                        if ((a.Story ?? 0) != 0 || Weathers.IsSheltered(a.X, a.Z)) continue;
                        var act = a.Channels?.Posture ?? a.Action;
                        if (act?.Type == "ride") { riding++; continue; }
                        outs.Add(a);
                        if (act?.Type == "go") walking++; else still++;
                        if (a != p && Kit.Hyp(a.X - p.X, a.Z - p.Z) < 16) near++;
                    }
                    street.Add(new[] { (int)day, (int)minute, walking, still, riding, near, Weathers.IsSheltered(p.X, p.Z) ? 0 : 1 });
                    if (minute is >= 240 and < 660)
                        for (int x = 0; x < outs.Count; x++) for (int y = x + 1; y < outs.Count; y++)
                        {
                            if (Kit.Hyp(outs[x].X - outs[y].X, outs[x].Z - outs[y].Z) > 4) continue;
                            var pair = string.CompareOrdinal(outs[x].Id, outs[y].Id) < 0 ? $"{outs[x].Id} {outs[y].Id} {day}" : $"{outs[y].Id} {outs[x].Id} {day}";
                            if (!passed.ContainsKey(pair)) passed[pair] = new[] { 1, 0 };
                        }
                    var kids = w.Life?.Family?.Infants;
                    if (kids != null) foreach (var b in kids)
                    {
                        babies = Math.Max(babies, kids.Count); babyLow = Math.Min(babyLow, b.Fed);
                        if (b.StaysWith == null && b.Held == null && !w.Agents.Any(a => a.HouseholdId == b.HouseholdId && Grown.Is(a) && Commute.AtHome(a)) && !w.Agents.Any(a => a.HouseholdId != b.HouseholdId && Grown.Is(a) && Layout.InsideClosedHouse(a.X, a.Z)?.Id == w.Households.FirstOrDefault(q => q.Id == b.HouseholdId)?.HomeChunkId)) babyAlone += 4.5;
                    }
                    foreach (var a in w.Agents) if (!Grown.Is(a) && Commute.AtHome(a) && !w.Agents.Any(o => o.HouseholdId == a.HouseholdId && Grown.Is(o) && Commute.AtHome(o))) youngAlone += 4.5;
                }
            }
            var result = new
            {
                key, zero, low, meals, days, talks, visits = visitRows, pay = paid.Sum(e => e.Marks), dates = (w.Life?.Bonds.Sum(b => b.KeptDates ?? 0) ?? 0) - dates,
                nets = Headway.UsesOf(w).Select(u => u.ToString()).ToList(), street, passed = passed.Count, spoke = passed.Values.Count(v => v[1] == 1), babies, babyAlone, babyLow, youngAlone, walk, idle = idleHome,
                people = w.Agents.Select(a => new { a.Id, a.Role, years = Aging.YearsOf(a) }),
                work = records.Select(r => new { r.who, r.role, r.site, r.day, r.open, r.close, r.left, r.atSite, r.start, r.end, r.hunger, r.wait, r.wake, r.trips, r.told, log = r.start == null || r.start > r.open + 15 || r.trips > 1 || r.wait > 60 ? r.log : null }),
            };
            File.WriteAllText(Path.Combine(args[0], key + ".json"), JsonSerializer.Serialize(result));
            Console.WriteLine($"{key} zero {zero.Count} pay {result.pay} late {records.Count(r => r.start == null || r.start > r.open + 15)}/{records.Count} net {result.nets.Count}");
        }
    }
}

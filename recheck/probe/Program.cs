using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using Hearth.Core.Building;
using Hearth.Core.Sim;
using Act = Hearth.Core.Sim.Action;
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture; CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
Console.SetOut(new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false), 1 << 16) { AutoFlush = false });
var o = Console.Out;
int I(int k, int d) => args.Length > k ? int.Parse(args[k]) : d;
string S(int k, string d) => args.Length > k ? args[k] : d;
var depart = typeof(Actions).GetMethod("Depart", BindingFlags.NonPublic | BindingFlags.Static)!;
World Make(int seed, string kind) => kind == "furnished" ? Worlds.CreateFurnishedLane(seed) : Worlds.CreateLane(seed);
void Eye(World w, string watch) { if (watch == "eye" && w.Agents.FirstOrDefault(a => a.Role == "player") is { } me) w.Watch = new Watch { X = me.X, Z = me.Z }; }
string Hash(World w) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(SaveFormat.SaveWorld(w, "x"))))[..12];
string? Diff(string a0, string b0) { var (a, b) = (Canon.Of(a0), Canon.Of(b0)); if (a == b) return null; int i = 0; while (i < a.Length && i < b.Length && a[i] == b[i]) i++; int f = Math.Max(0, i - 160); return $"at {i}: ...{a[f..Math.Min(a.Length, i + 60)]} <> ...{b[Math.Max(0, i - 20)..Math.Min(b.Length, i + 60)]}"; }
try {
switch (args[0])
{
    // days SEED DAYS PACE lane|furnished eye|all
    case "days":
    {
        int seed = I(1, 1), days = I(2, 14), pace = I(3, 3); string kind = S(4, "lane"), watch = S(5, "all");
        var w = Make(seed, kind); w.Clock.TimeScale = Time.PACE_SCALE[pace]; var skies = new SortedDictionary<string, (int Rides, int Cars)>(); var inCar = new HashSet<string>();
        // WINTER: the same days three seasons later.
        if (Environment.GetEnvironmentVariable("WINTER") == "1") { var later = 3 * (int)Seasons.SeasonDaysOf(w); w.Clock.Day += later; days += later; }
        var look = new Watcher(w, $"{seed}/p{pace}/{kind}/{watch}", o); double motion = Time.SUBSTEP * w.Clock.TimeScale / 1.5;
        var dates = new Dictionary<string, (TownEvent E, List<string> Who, Dictionary<string, double> Came, HashSet<string> Rode)>();
        while (w.Clock.Day <= days)
        {
            Eye(w, watch); if (w.Clock.TimeScale <= 0) w.Clock.TimeScale = Time.PACE_SCALE[pace];
            SimLoop.Simulate(w, Time.SUBSTEP); look.Look(motion);
            foreach (var a in w.Agents) if (!G.Rides(a)) inCar.Remove(a.Id); else if (inCar.Add(a.Id)) { var sky = Weathers.WeatherOf(w).Kind; var (n, c) = skies.GetValueOrDefault(sky); skies[sky] = (n + 1, Math.Max(c, inCar.Count)); }
            // Appointments: two people who agreed to meet at a happening.
            foreach (var pair in w.Life?.Bonds ?? new()) if (pair.MeetingId is { } id && !dates.ContainsKey(id) && w.Town!.Events.FirstOrDefault(e => e.Id == id) is { } ev) dates[id] = (ev, new() { pair.A, pair.B }, new(), new());
            foreach (var d in dates.Values) if (Math.Abs(G.Now(w) - d.E.StartsAt) < 200) foreach (var id in d.Who) if (w.Agents.FirstOrDefault(a => a.Id == id) is { } a)
            { if (G.Rides(a)) d.Rode.Add(id); if (!d.Came.ContainsKey(id) && Math.Sqrt(Math.Pow(a.X - d.E.X, 2) + Math.Pow(a.Z - d.E.Z, 2)) < d.E.Radius + 1) d.Came[id] = G.Now(w) - d.E.StartsAt; }
        }
        foreach (var d in dates.Values) if (d.E.EndsAt < G.Now(w)) foreach (var id in d.Who) o.WriteLine($"DATE\t{look.Steps:0}\t{seed}\t{d.E.Kind}\t{id}\t{(d.Came.TryGetValue(id, out var c) ? c.ToString("0.0") : "never")}\t{d.Rode.Contains(id)}\t{d.E.State}");
        look.Sum(); o.WriteLine($"SKY\t{seed}\t{string.Join(", ", skies.Select(s => $"{s.Key} {s.Value.Rides}"))}"); break;
    }
    // talk SEED DAYS PACE KIND : how much people talk, and what comes of it, counted as AWeekOfConversationsHasContent does
    case "talk":
    {
        int seed = I(1, 42), days = I(2, 14), pace = I(3, 0); var w = Make(seed, S(4, "lane")); if (pace > 0) w.Clock.TimeScale = Time.PACE_SCALE[pace];
        var step = pace > 0 ? Time.SUBSTEP : 1 / Time.DEFAULT_TIMESCALE; var start = w.Clock.Day; var seen = new HashSet<string>(); var talks = new HashSet<string>(); double inTalk = 0, onRoad = 0;
        var outcomes = new SortedDictionary<string, int>(); var topics = new SortedDictionary<string, int>(); var awkwardByWeek = new int[days / 7 + 1];
        for (var t = G.Now(w); w.Clock.Day < start + days;)
        {
            if (w.Clock.TimeScale <= 0) w.Clock.TimeScale = pace > 0 ? Time.PACE_SCALE[pace] : Time.DEFAULT_TIMESCALE;
            SimLoop.Simulate(w, step); var dt = G.Now(w) - t; t = G.Now(w);
            foreach (var g in w.Society.Groups)
            {
                inTalk += dt * g.MemberIds.Count; if (g.Center.Z > -9.4 && g.Center.Z < -3.3) onRoad += dt * g.MemberIds.Count; talks.Add(g.Id);
                if (g.Chat is not { } chat || chat.Topic.Length == 0 || !seen.Add(g.Id + "|" + chat.Beats)) continue;
                topics[chat.Topic] = topics.GetValueOrDefault(chat.Topic) + 1;
                foreach (var r in chat.Reactions) { outcomes[r.Kind] = outcomes.GetValueOrDefault(r.Kind) + 1; if (r.Kind == "awkward") awkwardByWeek[Math.Min(days / 7, (int)((w.Clock.Day - start) / 7))]++; }
            }
        }
        o.WriteLine($"TALK\t{seed}\ttalks {talks.Count}\tbeats {seen.Count}\tminutes {inTalk:0}\troad {onRoad:0}\t{string.Join("\t", outcomes.Select(k => $"{k.Key} {k.Value}"))}\tweeks {string.Join(",", awkwardByWeek.Take(days / 7))}"); break;
    }
    // storm SEED PACE N : again and again N people at once are sent by car, to work or home, from wherever they are
    case "storm":
    {
        int seed = I(1, 1), pace = I(2, 3), rounds = I(3, 20); var rnd = new Random(seed * 7 + pace);
        var w = Make(seed, "lane"); w.Clock.TimeScale = Time.PACE_SCALE[pace]; w.Clock.Minute = 11 * 60;
        for (int i = 0; i < 400; i++) SimLoop.Simulate(w, Time.SUBSTEP);
        var look = new Watcher(w, $"{seed}/p{pace}/storm", o, false); double motion = Time.SUBSTEP * w.Clock.TimeScale / 1.5; int sent = 0, there = 0;
        for (int n = 0; n < rounds; n++)
        {
            var all = w.Agents.Where(a => (a.Story ?? 0) == 0 && a.Life?.Stage is not "baby").OrderBy(_ => rnd.Next()).Take(rnd.Next(6, 18)).ToList();
            bool one = rnd.Next(3) == 0; var place = Workplaces.WORK_SITES[rnd.Next(Workplaces.WORK_SITES.Count)].Id;
            foreach (var a in all)
            {
                Actions.CancelAction(w, a);
                // from one door, from work, or from along the pavement
                var at = rnd.Next(3) switch { 0 => (Workplaces.WORK_SITES[rnd.Next(8)] is var s ? (s.UseX, s.UseZ) : default), 1 => (rnd.NextDouble() * 150 - 35, -2.0), _ => (rnd.NextDouble() * 60 - 30, -10.3) };
                if (Actions.ClearSpot(w, a, at.Item1, at.Item2, 0) is { } spot) (a.X, a.Z, a.Story) = (spot.X, spot.Z, 0);
                var aim = !one && rnd.Next(2) == 0 ? CommuteAim.Home() : CommuteAim.Work(one ? place : Workplaces.WORK_SITES[rnd.Next(Workplaces.WORK_SITES.Count)].Id);
                a.ThinkAt = G.Now(w) + 1e6; depart.Invoke(null, new object[] { w, a, aim, "ride" }); sent++;
            }
            foreach (var a in w.Agents) a.ThinkAt = G.Now(w) + 400;
            look = Fresh(look);
            double t = 0; bool Busy(Agent a) => G.Post(a) is { } p && (p.Type == "ride" || p.Type == "go" && p.Next?.Type is "board" or "arrive");
            for (; t < 240 && all.Any(Busy); t += motion) { SimLoop.Simulate(w, Time.SUBSTEP); look.Look(motion); }
            there += all.Count(a => !Busy(a)); o.WriteLine($"ROUND\t{seed}\tp{pace}\t{n}\t{all.Count} people{(one ? " to " + place : "")}\t{t:0.0} s\t{string.Join("; ", all.Where(Busy).Select(G.Say))}");
        }
        look.Sum(); o.WriteLine($"SENT {sent} done {there}"); break;
        Watcher Fresh(Watcher old) { old.Sum(); return new Watcher(w, $"{seed}/p{pace}/storm", o, false); }
    }
    // speed SEED DAYS : the plain lane at normal pace, one step at a time
    case "speed":
    {
        int days = I(2, 3); var w = Make(I(1, 7), "furnished"); for (int i = 0; i < 4000; i++) SimLoop.Simulate(w, Time.SUBSTEP);
        var took = new List<double>(120000); var riding = new List<double>(); var end = w.Clock.Day + days; int three = 0;
        while (w.Clock.Day < end)
        {
            int n = 0; foreach (var a in w.Agents) if (G.Rides(a)) n++;
            var t = Stopwatch.GetTimestamp(); SimLoop.Simulate(w, Time.SUBSTEP); var us = Stopwatch.GetElapsedTime(t).TotalMicroseconds; took.Add(us); if (n >= 2) { riding.Add(us); three++; }
        }
        double P(List<double> l, double q) { l.Sort(); return l.Count == 0 ? 0 : l[(int)((l.Count - 1) * q)]; }
        o.WriteLine($"SPEED\tmedian {P(took, .5):0.0}\tp99 {P(took, .99):0.0}\tlongest {took.Max():0}\tmean {took.Average():0.0}\tn {took.Count}\t| 2+ cars: median {P(riding, .5):0.0}\tp99 {P(riding, .99):0.0}\tlongest {P(riding, 1):0}\tn {riding.Count}"); break;
    }
    // hash SEED DAYS PACE : determinism
    case "hash":
    {
        var w = Make(I(1, 1), S(4, "furnished")); w.Clock.TimeScale = Time.PACE_SCALE[I(3, 3)]; double next = 360;
        while (w.Clock.Day <= I(2, 5)) { SimLoop.Simulate(w, Time.SUBSTEP); if (G.Now(w) - 1440 >= next) { next += 360; o.WriteLine($"{G.At(w)} rng {w.Rng} {Hash(w)}"); } }
        break;
    }
    // saves SEED DAYS PACE : at every stage of a ride the world is saved and opened, and both go on for a while and must stay the same
    case "saves":
    {
        int seed = I(1, 1), days = I(2, 2), pace = I(3, 3); var w = Make(seed, "furnished"); w.Clock.TimeScale = Time.PACE_SCALE[pace]; int tried = 0, bad = 0; var rnd = new Random(seed);
        var stages = new Dictionary<string, int>();
        // One process, two worlds: the published walls are shared, so each is published again when it is its turn (as the maker's own test does).
        while (w.Clock.Day <= days && tried < I(4, 24))
        {
            var before = w.Agents.ToDictionary(a => a.Id, a => (G.Rides(a), G.Post(a)?.Next?.Type));
            SimLoop.Simulate(w, Time.SUBSTEP);
            string? stage = null;
            foreach (var a in w.Agents)
            {
                var (rode, next) = before.GetValueOrDefault(a.Id); var r = G.Rides(a);
                if (!r && G.Post(a)?.Next?.Type == "board" && rnd.Next(150) == 0) stage = "walk to the kerb"; else if (r && !rode) stage = "just in"; else if (r && rnd.Next(500) == 0) stage = "riding"; else if (!r && rode) stage = "just out";
            }
            if (stage == null || stages.GetValueOrDefault(stage) >= I(4, 24) / 4 + 1) continue;
            stages[stage] = stages.GetValueOrDefault(stage) + 1; tried++;
            var text = SaveFormat.SaveWorld(w, "x"); var one = SaveFormat.LoadWorld(text);
            if (Diff(text, SaveFormat.SaveWorld(one, "x")) is { } d0) { bad++; o.WriteLine($"BAD\t{seed}\t{stage}\t{G.At(w)}\topening changes it: {d0}"); }
            for (int i = 1; i <= 500; i++)
            {
                SimLoop.Simulate(w, Time.SUBSTEP); SimLoop.Simulate(one, Time.SUBSTEP);
                if (i % 100 == 0 && Diff(SaveFormat.SaveWorld(w, "x"), SaveFormat.SaveWorld(one, "x")) is { } d) { bad++; o.WriteLine($"BAD\t{seed}\t{stage}\tsaved, {i} steps on at {G.At(w)}: {d}"); break; }
            }
        }
        o.WriteLine($"SAVES\t{seed}\tp{pace}\ttried {tried}\tbad {bad}\t{string.Join(", ", stages.Select(s => s.Key + " " + s.Value))}"); break;
    }
    // midsave SEED PACE OUT : the first moment of day 1 or 2 with the most cars, saved (for the other side to open)
    case "midsave":
    {
        var w = Make(I(1, 1), "furnished"); w.Clock.TimeScale = Time.PACE_SCALE[I(2, 3)]; int most = 0, k = 0; string dir = S(3, "."); double lastSave = -99;
        while (w.Clock.Day <= 2 && k < 12) { SimLoop.Simulate(w, Time.SUBSTEP); int n = w.Agents.Count(G.Rides); if (n > 0 && G.Now(w) - lastSave > 17) { most = n; lastSave = G.Now(w); File.WriteAllText(Path.Combine(dir, $"ride-{args[1]}-{k++}.json"), SaveFormat.SaveWorld(w, "x")); o.WriteLine($"{G.At(w)} {n} cars " + string.Join("; ", w.Agents.Where(G.Rides).Select(G.Say))); } }
        break;
    }
    // open FILES... : opened in this version; every rider must get out, and nothing may break
    case "open":
    {
        foreach (var f in args.Skip(1))
        {
            World w; try { w = SaveFormat.LoadWorld(File.ReadAllText(f)); } catch (Exception e) { o.WriteLine($"OPEN\t{Path.GetFileName(f)}\tREFUSED {e.Message}"); continue; }
            var riders = w.Agents.Where(G.Rides).ToList(); var boxes = riders.Select(a => G.Box(a)).ToList();
            int off = boxes.Count(G.Off), meet = 0; for (int i = 0; i < boxes.Count; i++) for (int k = i + 1; k < boxes.Count; k++) if (G.Meet(boxes[i], boxes[k])) meet++;
            var from = riders.ToDictionary(a => a.Id, a => G.Say(a)); var end = new Dictionary<string, string>(); var look = new Watcher(w, Path.GetFileName(f), o); double t0 = G.Now(w); double motion = Time.SUBSTEP * w.Clock.TimeScale / 1.5;
            while (G.Now(w) < t0 + 180) { SimLoop.Simulate(w, Time.SUBSTEP); look.Look(motion); foreach (var a in riders) if (!G.Rides(a)) end.TryAdd(a.Id, $"{G.Now(w) - t0:0} min {G.Say(a)}"); }
            o.WriteLine($"OPEN\t{Path.GetFileName(f)}\t{riders.Count} riders, off road {off}, in each other {meet}\t{string.Join(" | ", riders.Select(a => from[a.Id] + " => " + end.GetValueOrDefault(a.Id, "STILL RIDING")))}"); look.Sum();
        }
        break;
    }
    case "trace": Trace.Run(I(1, 1), I(2, 3), S(3, "furnished"), S(4, "all"), I(5, 1), double.Parse(S(6, "8")), double.Parse(S(7, "9")), o); break;
    case "day": Canon.Day(I(1, 1), I(2, 2), I(3, 3), I(4, 0) == 1, o); break;
    case "odd": Odd.Run(I(1, 1), I(2, 3), I(3, 200), o); break;
    case "cases": Odd.Cases(o); break;
#if ROAD
    case "size": Size.Run(o); break;
#endif
}
} finally { o.Flush(); }

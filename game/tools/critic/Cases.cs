using Hearth.Core.Sim;
using Hearth.Core.Building;
using Layout = Hearth.Core.Sim.Layout;
using Act = Hearth.Core.Sim.Action;
namespace Critic;
// cases dump <dir> <key...>        save the player's journey at each stage
// cases play <dir> <tag>           load each save, give each order, play to the end of the next day
// cases off | crowd | family | paces
static class Cases
{
    static readonly string[] STAGES = { "home", "board", "ride", "step", "wait", "shift" };
    static World Load(string text) { BuildLife.ResetPublished(); Occupy.SetWalkField(null); var w = SaveFormat.LoadWorld(text); BuildLife.PublishHousehold(w); return w; }
    static string Save(World w) => SaveFormat.SaveWorld(w, "x");
    static Act Body(Agent a) => a.Channels?.Posture ?? a.Action;
    static string Stage(World w, Agent p, double open)
    {
        var a = Body(p); if (a == null) return null;
        if (a.Type == "ride" && a.Aim?.Place == "work") return "ride";
        if (a.Type == "go" && a.Next?.Type == "board" && a.Next.Aim?.Place == "work") return "board";
        if (a.Type == "go" && a.Next?.Type == "arrive" && a.Next.Aim?.Place == "work") return "step";
        if (a.Type == "go" && a.Next?.Type == "shift") return "step";
        if (a.Type == "linger" && a.WorkplaceId != null) return "wait";
        if (a.Type == "shift" && w.Clock.Minute > open + 60) return "shift";
        return null;
    }
    static (double Open, double Close, string Site)? Work(World w, Agent p) => Careers.JobNow(w, p.Id) is { } j && Duties.DutyWindow(j.WorkplaceId, false) is { } d && Town.WorkDay(j.CareerId, w.Clock.Day) ? (d.Open, d.Close, j.WorkplaceId) : null;
    public static void Run(string[] a)
    {
        switch (a[0])
        {
            case "dump": Dump(a[1], a.Skip(2)); break;
            case "play": Play(a[1], a[2]); break;
            case "off": Off(int.Parse(a[1])); break;
            case "crowd": Crowd(int.Parse(a[1])); break;
            case "family": Familial(int.Parse(a[1])); break;
        }
    }
    static void Dump(string dir, IEnumerable<string> keys)
    {
        Directory.CreateDirectory(dir);
        foreach (var key in keys)
        {
            var k = key.Split('-'); var (w, p) = Kit.Start(int.Parse(k[0]), k[1], k[2]); var got = new HashSet<string>();
            for (int i = 0; i < 6 * 3200 && got.Count < 6; i++)
            {
                SimLoop.Simulate(w, .05); if (w.Clock.Day < 2 || Work(w, p) is not { } job) continue;
                var s = Stage(w, p, job.Open); if (s == null && w.Clock.Minute > job.Open - 130 && w.Clock.Minute < job.Open - 100 && Commute.AtHome(p)) s = "home";
                if (s != null && got.Add(s)) File.WriteAllText(Path.Combine(dir, $"{key}-{s}.json"), Save(w));
            }
            Console.WriteLine($"DUMP {key} {string.Join(" ", got)}");
        }
    }
    static readonly string[] ORDERS = { "none", "reload", "walk", "nap", "eat", "stop", "attend", "watch", "alone", "talk", "off", "low", "dayoff", "job", "move", "wedding", "midday", "funeral", "pace1", "away", "queue5" };
    static string Give(World w, Agent p, string order)
    {
        var job = Work(w, p);
        switch (order)
        {
            case "none": case "reload": return "";
            case "walk": return Actions.QueueWalk(w, p, p.X + 6, p.Z > 0 ? 1.2 : -8.5).ToString();
            case "nap": return w.Objects.FirstOrDefault(o => o.ChunkId == p.HomeChunkId && ObjectActions.FixtureOf(o) == "bed" && ObjectActions.OffersFor(o).Any(q => q.Id == "nap") && !ObjectActions.ReservedBy(w, o.Id, p.Id)) is { } bed ? Actions.QueueUse(w, p, bed.Id, "nap").ToString() : "no bed free";
            case "eat": { foreach (var o in w.Objects.Where(o => o.ChunkId == p.HomeChunkId && ObjectActions.FixtureOf(o) is "larder" or "cupboard")) foreach (var q in ObjectActions.OffersFor(o).Where(q => q.Verb == "eat")) if (Actions.QueueUse(w, p, o.Id, q.Id).Ok) return q.Id; return "no food"; }
            case "stop": Actions.StopAction(w, p); return "";
            case "attend": case "watch": case "alone": if (job == null) return "no job"; Actions.PerformDuty(w, p, new DutyOrder("attend", job.Value.Site, Attendance: order == "attend" ? "follow" : order)); return "";
            case "talk": { var them = w.Agents.Where(a => a != p).OrderBy(a => Kit.Hyp(a.X - p.X, a.Z - p.Z)).First(); var o = SocialOffers.SocialMenuOf(w, p, them).Offers.FirstOrDefault(); return o == null ? "no offer" : $"{them.Id} {o.Id} " + Actions.OfferSocial(w, p, them.Id, o.Id); }
            case "off": case "low": Autonomy.Set(w, p, order); return "";
            case "dayoff": return Careers.AskDayOff(w, p).ToString();
            case "job": { var was = job?.Site; var other = new[] { "bakery", "harbor-clerk", "print-shop" }.First(c => Careers.JobNow(w, p.Id)?.CareerId != c); Careers.TakeOn(w, p, other); return $"{was} to {Careers.JobNow(w, p.Id)?.WorkplaceId}"; }
            case "move":
            {
                Kit.Give(w, p.HouseholdId, 400); var lot = p.HomeChunkId == "hazel-house" ? Kit.LOT : "hazel-house"; if (!HomePlots.Buy(w, p.HouseholdId, lot).Ok) return "no plot";
                var s = new BuildingSession("l", BuildLife.OpenHome(w, lot).Value); if (!Hearth.Core.Building.Play.ApplyEdit(s, StarterHome.Build(s.Model), BuildLife.PursePort(w)).Ok) return "no cottage";
                w.Building = s.Model; w.BuildRevision++; BuildLife.PublishHousehold(w); return HomeHousing.MoveHome(w, p.HouseholdId, lot).ToString();
            }
            case "wedding": case "midday":
            {
                var them = w.Agents.Where(a => a != p && Grown.Is(a)).Select(a => a.Id).Take(5).ToList(); var at = order == "wedding" ? 1080 : 660;
                var e = Happenings.HostGathering(w, them[0], "wedding", "A wedding", w.Clock.Day, at, at + 180, "cinder-green", them.Append(p.Id)); return e == null ? "no event" : e.Id;
            }
            case "funeral": { var who = w.Agents.First(a => a != p && a.HouseholdId != p.HouseholdId && Grown.Is(a)); Passing.Die(w, who); return who.Id; }
            case "pace1": w.Clock.TimeScale = Time.PACE_SCALE[1]; return "";
            case "away": { var mine = p.HouseholdId; var other = w.Households.First(h => h.Id != mine && h.MemberIds.Count > 0).Id; HomeHousing.SwitchHousehold(w, other); for (int i = 0; i < 60; i++) SimLoop.Simulate(w, .05); w.Agents.Single(a => a.Role == "player").Role = "resident"; p.Role = "player"; Actions.CancelAction(w, p); p.Queue = null; return other; }
            case "queue5": { var n = 0; foreach (var o in w.Objects.Where(o => o.ChunkId == p.HomeChunkId)) { if (n >= 5) break; var q = ObjectActions.OffersFor(o).FirstOrDefault(); if (q != null && Actions.QueueUse(w, p, o.Id, q.Id).Ok) n++; } return n + " listed"; }
        }
        return "?";
    }
    static void Play(string dir, string tag)
    {
        foreach (var file in Directory.GetFiles(dir, "*.json").OrderBy(f => f, StringComparer.Ordinal))
        {
            var name = Path.GetFileNameWithoutExtension(file); var id = name.Split('-')[1]; var text = File.ReadAllText(file);
            if (tag == "new")
            {
                // The loaded copy against itself loaded a second time, and against the text.
                var one = Load(text); var two = Load(text); var first = Kit.Diff(text, Save(one)); string part = null; int i = 0;
                for (; i < 1600 && part == null; i++) { SimLoop.Simulate(one, .05); SimLoop.Simulate(two, .05); if (i == 40) { two = Load(Save(two)); Occupy.SetWalkField(null); BuildLife.ResetPublished(); BuildLife.PublishHousehold(one); } if (i % 100 == 99) { BuildLife.ResetPublished(); BuildLife.PublishHousehold(one); part = Kit.Diff(Save(one), Save(two)); } }
                Console.WriteLine($"SAVE {name} load changes [{first ?? "nothing"}] twelve hours later [{part ?? "same"}]{(part != null ? " step " + i : "")}");
            }
            foreach (var order in ORDERS)
            {
                World w; Agent p; string said;
                try { w = Load(text); p = w.Agents.Single(a => a.Id == id); said = Give(w, p, order); } catch (Exception e) { Console.WriteLine($"CASE {tag} {name} {order} CRASH {e.GetType().Name} {e.Message} {e.StackTrace?.Split('\n')[0]}"); continue; }
                var day0 = w.Clock.Day; var from = w.Clock.Minute; var log = new List<string>(); var last = ""; var seen = p.Memory.Count > 0 ? p.Memory[^1] : null; var told = new List<string>();
                var old = p.Memory.ToHashSet(); var rows = new List<string>(); var zero = 0.0; var low = 100.0; var paid = new HashSet<Hearth.Core.Economy.WageEntry>(w.Economy.Ledger.OfType<Hearth.Core.Economy.WageEntry>()); var had = paid.Count;
                double wait = 0, shift = 0, longest = 0, idle = 0; double? start = null; int trips = 0, swaps = 0; var kind = ""; var crash = "";
                var others = w.Agents.Where(a => a != p).ToDictionary(a => a.Id, a => (double?)null); var due = new Dictionary<string, double>(); var otherLate = new List<string>();
                void Close()
                {
                    var j = Work(w, p); rows.Add($"start {(start == null ? "never" : Kit.T(start.Value))} worked {shift:F0} waited {wait:F0} trips {trips}");
                    start = null; shift = wait = 0; trips = 0;
                }
                var day = day0; var per = .05 * w.Clock.TimeScale;
                try
                {
                    while (w.Clock.Day < day0 + 2)
                    {
                        SimLoop.Simulate(w, .05); if (w.Clock.Day != day) { day = w.Clock.Day; Close(); if (w.Clock.Day >= day0 + 2) break; }
                        var a = Body(p); var say = Kit.Say(a); foreach (var e in w.Economy.Ledger) if (e is Hearth.Core.Economy.WageEntry q && q.CharacterId == id) paid.Add(q);
                        if (say != last) { if (log.Count < 16) log.Add($"{Kit.T(w.Clock.Minute)} {say}"); last = say; if (Commute.WorkTrip(a) && !kind.StartsWith("trip")) trips++; }
                        kind = Commute.WorkTrip(a) ? "trip" : a?.Type ?? "";
                        if (a?.Type == "linger" && a.WorkplaceId != null) wait += per; if (a?.Type == "shift") { shift += per; start ??= w.Clock.Minute; }
                        if (a == null) { idle += per; longest = Math.Max(longest, idle); } else idle = 0;
                        low = Math.Min(low, p.Needs.Hunger); if (p.Needs.Hunger <= .01 || p.Needs.Energy <= .01) zero += per;
                        foreach (var m in p.Memory) if (old.Add(m) && (m.Text.Contains("ate for") || m.Text.Contains("oo late") || m.Text.Contains("issed the") || m.Text.Contains("Left the trip")) && told.Count < 4) told.Add($"{Kit.T(m.Minute)} {m.Text}");
                    }
                }
                catch (Exception e) { crash = $" CRASH {e.GetType().Name} {e.Message} {e.StackTrace?.Split('\n')[0]}"; }
                var j2 = Work(w, p);
                Console.WriteLine($"CASE {tag} {name} {order} at {Kit.T(from)} [{said}] | {string.Join(" / ", rows)} | wages {paid.Count - had} low {low:F0} zero {zero:F0} idle {longest:F0} | told [{string.Join("; ", told)}] | {string.Join(", ", log)}{crash}");
            }
        }
    }
    static void Off(int seed)
    {
#if NEW
        foreach (var id in new[] { "mira", "jonah", "adele", "ren", "nia", "soren", "maren", "tess", "hugo" }) foreach (var home in new[] { "lane", "cottage" }) foreach (var pace in new[] { 1, 2, 3 }) foreach (var level in new[] { "off", "low" })
        {
            var (w, p) = Kit.Start(seed, id, home); Autonomy.Set(w, p, level); w.Clock.TimeScale = Time.PACE_SCALE[pace]; string line = null, first = null; double shown = 0, left = 0; double? at = null, begun = null; var mem = p.Memory.Count; var why = "";
            while (w.Clock.Day < 3)
            {
                if (w.Clock.Day == 2 && Work(w, p) is { } j)
                {
                    var r = Commute.WorkReminder(w, p); if (r != null && first == null) { first = r; shown = w.Clock.Minute; line = r; }
                    if (r != null) line = r;
                    // Obey it: go at the very minute shown.
                    if (left == 0 && r != null && w.Clock.Minute >= int.Parse(r[^5..^3]) * 60 + int.Parse(r[^2..])) { left = w.Clock.Minute; Actions.PerformDuty(w, p, new DutyOrder("attend", j.Site, Attendance: "follow")); }
                    if (left > 0 && at == null && Commute.AtWorkplace(p, Workplaces.WorkSiteById(j.Site))) at = w.Clock.Minute;
                    if (p.Action?.Type == "shift" && begun == null) begun = w.Clock.Minute;
                    if (w.Clock.Minute > j.Close) break;
                }
                SimLoop.Simulate(w, .05);
                if (w.Clock.Day == 1) { p.Needs.Hunger = 90; p.Needs.Energy = 90; }
            }
            foreach (var m in p.Memory) if (m.Text.Contains("ate for")) why = m.Text;
            var open = Work(w, p)?.Open ?? 0;
            Console.WriteLine($"OFF {id} {home} pace {pace} {level}: first shown {Kit.T(shown)} [{first}] last [{line}] left {Kit.T(left)} at work {(at == null ? "never" : Kit.T(at.Value))} shift {(begun == null ? "never" : Kit.T(begun.Value))} late by {(at ?? 9999) - open:F0} told [{why}]");
        }
#endif
    }
    static void Crowd(int seed)
    {
        foreach (var extra in new[] { 0, 1, 2, 3, 4 }) foreach (var home in new[] { "hut", "lane" })
        {
            var (w, p) = Kit.Start(seed, "mira", home); foreach (var id in new[] { "nia", "tess", "hugo", "maren" }.Take(extra)) Life.Relocate(w, w.Agents.First(a => a.Id == id), p.HouseholdId);
            var mem = w.Agents.Where(a => a.HouseholdId == p.HouseholdId).ToList(); var zero = mem.ToDictionary(a => a.Id, _ => 0.0); var low = mem.ToDictionary(a => a.Id, _ => 100.0); var waits = 0.0; int late = 0, due = 0; var start = new HashSet<string>(); var asked = new HashSet<string>(); var turns = 0; var was = "";
            while (w.Clock.Day < 9)
            {
                SimLoop.Simulate(w, .05);
                foreach (var a in mem)
                {
                    if (a.Needs.Hunger <= .01) zero[a.Id] += .45; low[a.Id] = Math.Min(low[a.Id], a.Needs.Hunger); var b = Body(a);
                    if (a == p) { if (b?.Next?.Label == "Home for a meal") { if (was != "meal") turns++; was = "meal"; } else was = ""; if (b == null && Commute.AtHome(a) && a.Needs.Hunger < 26) waits += .45; }
                    if (w.Clock.Day < 2 || Work(w, a) is not { } j || a.Life?.OffDay == w.Clock.Day) continue;
                    var k = a.Id + w.Clock.Day; if (w.Clock.Minute > j.Open + 15 && asked.Add(k)) { due++; if (!start.Contains(k)) late++; }
                    if (b?.Type == "shift" && w.Clock.Minute <= j.Open + 15) start.Add(k);
                }
            }
            Console.WriteLine($"CROWD seed {seed} {home} people {mem.Count} fridges {w.Objects.Count(o => o.ChunkId == p.HomeChunkId && ObjectActions.FixtureOf(o) is "larder" or "cupboard" && o.Unreachable != true)} beds {w.Objects.Count(o => o.ChunkId == p.HomeChunkId && ObjectActions.FixtureOf(o) == "bed")}: at 0 {string.Join(" ", zero.Select(q => $"{q.Key}:{q.Value:F0}"))} lowest {string.Join(" ", low.Select(q => $"{q.Key}:{q.Value:F0}"))} late {late}/{due} kitchen waits: walks home {turns}, idle hungry at home {waits:F0} min");
        }
    }
    static void Familial(int seed)
    {
        foreach (var kind in new[] { "baby", "child", "elder" }) foreach (var played in new[] { true, false }) foreach (var house in new[] { "ash", "maple" })
        {
            var (w, p) = Kit.Start(seed, played ? (house == "ash" ? "mira" : "nia") : "tess", "lane"); var home = w.Households.Single(h => h.Id == house); Infant baby = null; Agent who = null;
            Family.Ensure(w); w.Life.Family ??= new FamilyState();
            if (kind == "baby") { baby = new Infant { Id = "bab", Name = "Bab", HouseholdId = house }; w.Life.Family.Infants.Add(baby); Furnish.Cot(w, house); }
            else { who = w.Agents.Single(a => a.Id == "ren"); who.AgeYears = kind == "child" ? 9 : 82; Life.Relocate(w, who, house); }
            double alone = 0, morning = 0, longest = 0, run = 0, low = 100, zero = 0, cry = 0; int off = 0, due = 0, late = 0; var grown = w.Agents.Where(a => a.HouseholdId == house && a != who && Grown.Is(a)).ToList(); var asked = new HashSet<string>(); var on = new HashSet<string>();
            while (w.Clock.Day < 9)
            {
                SimLoop.Simulate(w, .05); if (w.Clock.Day < 2) continue;
                var inside = baby != null ? baby.StaysWith != null || baby.Held != null : !Commute.AtHome(who);
                var watch = w.Agents.Any(a => a != who && Grown.Is(a) && Layout.InsideClosedHouse(a.X, a.Z)?.Id == home.HomeChunkId);
                if (!inside && !watch) { alone += .45; run += .45; longest = Math.Max(longest, run); if (w.Clock.Minute is > 360 and < 660) morning += .45; } else run = 0;
                var food = baby?.Fed ?? who.Needs.Hunger; low = Math.Min(low, food); if (food <= .01) zero += .45; if (baby?.Crying != null) cry += .45;
                foreach (var a in grown) { if (Work(w, a) is not { } j) continue; var k = a.Id + w.Clock.Day; if (a.Action?.Type == "shift" && w.Clock.Minute <= j.Open + 15) on.Add(k); if (w.Clock.Minute > j.Open + 15 && asked.Add(k)) { if (a.Life?.OffDay == w.Clock.Day) off++; else { due++; if (!on.Contains(k)) late++; } } }
            }
            Console.WriteLine($"FAMILY seed {seed} {kind} in {house} ({(played ? "played" : "residents")}, {grown.Count} grown): alone {alone / 7:F0} min/day, 6-11h {morning / 7:F0}, longest {longest:F0}; food low {low:F0} at 0 {zero:F0} min; crying {cry / 7:F0} min/day; days off {off}, late {late}/{due}; stage {who?.Life?.Stage}");
        }
    }
}

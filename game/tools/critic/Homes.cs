using System.Diagnostics;
using System.Text.Json.Nodes;
using Hearth.Core.Sim;
using Hearth.Core.Building;
using Hearth.Core.Js;
using V = Hearth.Core.Building.Validate;
using Layout = Hearth.Core.Sim.Layout;
using Act = Hearth.Core.Sim.Action;
namespace Critic;
static class Homes
{
    const string LOT = Kit.LOT;
    static World Fresh(int seed, double cash = 0)
    {
        BuildLife.ResetPublished(); Occupy.SetWalkField(null);
        var w = Worlds.CreateLane(seed); Life.Ensure(w); BuildLife.PublishHousehold(w);
        if (cash > 0) { Kit.Give(w, "ash", cash); foreach (var a in w.Agents.Where(a => a.HouseholdId == "ash")) a.Money = Kit.Marks(w, "ash"); }
        return w;
    }
    static World Load(string text) { BuildLife.ResetPublished(); Occupy.SetWalkField(null); var w = SaveFormat.LoadWorld(text); BuildLife.PublishHousehold(w); return w; }
    static string Save(World w) => SaveFormat.SaveWorld(w, "x");
    static bool City(HouseholdModel m, Vec2 q) => BuildLife.OnSharedLane(BuildLife.ToCity(m, q));
    static void Commit(World w, BuildingSession s) { w.Building = s.Model; w.BuildRevision++; BuildLife.PublishHousehold(w); }
    static void Empty(World w, string lot, string to) { var h = w.Households.First(x => x.HomeChunkId == lot); foreach (var id in h.MemberIds.ToList()) Life.Relocate(w, w.Agents.First(a => a.Id == id), to); }
    static FurniturePiece Piece(string shelf, string id, double x, double z, double turn = 0)
    { var e = Catalog.ShelfEntry(shelf); return new FurniturePiece { Id = id, Kind = e.Kind, Catalog = e.Catalog, Footprint = e.Footprint, Position = new(x, z), Rotation = turn, Paid = e.Price }; }
    static void Cottage(World w, string h, string lot)
    {
        if (!HomePlots.Owned(w, lot, h) && !HomePlots.Buy(w, h, lot).Ok) throw new Exception("buy " + lot);
        var s = new BuildingSession("l", BuildLife.OpenHome(w, lot).Value);
        var r = Play.ApplyEdit(s, StarterHome.Build(s.Model), BuildLife.PursePort(w)); if (!r.Ok) throw new Exception("cottage " + r.Issues[0].Message);
        Commit(w, s);
    }
    public static void Run(string[] a)
    {
        switch (a[0])
        {
            case "paths": Paths(); break;
            case "ring": Ring(); break;
            case "strip": Strip(); break;
            case "clinic": Clinic(); break;
            case "moves": Moves(); break;
            case "movelive": Moves(true); break;
            case "shifts": Shifts(int.Parse(a[1]), int.Parse(a[2])); break;
            case "old": Old(); break;
            case "copy": Copy(); break;
            case "random": for (int s = int.Parse(a[1]); s <= int.Parse(a[2]); s++) RandomRun(s); break;
        }
    }
    static double Len(List<PathPoint> p, double x, double z) { double m = 0; foreach (var q in p) { m += Kit.Hyp(q.X - x, q.Z - z); x = q.X; z = q.Z; } return m; }
    static void Paths()
    {
        foreach (var setup in new[] { "plain", "cottages", "furnished" })
        {
            var w = Fresh(7, 900);
            if (setup != "plain") { Cottage(w, "ash", LOT); Cottage(w, "ash", "hazel-house"); }
            if (setup == "furnished")
                foreach (var lot in new[] { LOT, "hazel-house" })
                {
                    var s = new BuildingSession("l", BuildLife.OpenHome(w, lot).Value); var m = s.Model;
                    for (int i = 0; i < 8; i++) if (Furnish.FindSpace(m, Piece(i % 2 == 0 ? "nightstand" : "side-table", "x" + i, 0, 0)) is { } q) m = q;
                    // Fence the yard on three sides, a gap at the street.
                    var site = HomePlots.Find(lot); var n = 0;
                    foreach (var (p, q) in new[] { (new Vec2(site.MinX + .3, -23.7), new Vec2(site.MaxX - .3, -23.7)), (new Vec2(site.MinX + .3, -23.7), new Vec2(site.MinX + .3, -12.4)), (new Vec2(site.MaxX - .3, -23.7), new Vec2(site.MaxX - .3, -12.4)) })
                    { var f = Revise.TryAddFence(m, new YardFence { Id = "f" + n++, A = p, B = q, Kind = "wood", Paid = 5 }, v => City(m, v)); if (f.Ok) m = f.Value; else Console.WriteLine("fence " + f.Issues[0].Message); }
                    s.Replace(m); Commit(w, s);
                }
            var ends = Workplaces.WORK_SITES.Select(s => ("work:" + s.Id, s.UseX, s.UseZ)).ToList();
            foreach (var h in Lodging.HOUSES.Concat(HomePlots.Sites.Select(s => s.Id))) if (Households.DoorStep(h) is { } d) ends.Add(("step:" + h, d.X, d.Z));
            ends.Add(("picnic", Happenings.PICNIC.X, Happenings.PICNIC.Z)); ends.Add(("market", Happenings.MARKET.X, Happenings.MARKET.Z));
            var starts = ends.Concat(w.Objects.Where(o => (o.Story ?? 0) == 0 && o.Unreachable != true).Select(o => ("obj:" + o.Id, o.UseX, o.UseZ))).ToList();
            var sw = Stopwatch.StartNew(); int none = 0, total = 0; var worst = 0.0;
            foreach (var a in starts) foreach (var b in ends) foreach (var back in new[] { false, true })
            {
                if (a.Item1 == b.Item1) continue; var (p, q) = back ? (b, a) : (a, b);
                var t = Stopwatch.GetTimestamp(); var path = Grid.FindPath(p.Item2, p.Item3, q.Item2, q.Item3, 0, null, true); worst = Math.Max(worst, Stopwatch.GetElapsedTime(t).TotalMilliseconds);
                total++; if (path == null) none++;
                Console.WriteLine($"P {setup} {p.Item1} {q.Item1} {(path == null ? "NONE" : Len(path, p.Item2, p.Item3).ToString("F1"))}");
            }
            Console.WriteLine($"SUMMARY {setup} routes {total} none {none} mean {sw.Elapsed.TotalMilliseconds / total:F2} ms worst {worst:F1} ms");
        }
    }
    static Dictionary<string, bool> Usable(World w, string lot)
    {
        var step = Households.DoorStep(lot).Value; var r = new Dictionary<string, bool>();
        foreach (var kind in new[] { "bed", "food", "toilet" })
            r[kind] = w.Objects.Any(o => o.ChunkId == lot && o.Unreachable != true && (kind == "food" ? ObjectActions.FixtureOf(o) is "larder" or "cupboard" : ObjectActions.FixtureOf(o) == kind) &&
                ((o.Story ?? 0) != 0 || Grid.FindPath(step.X, step.Z, o.UseX, o.UseZ, 0, null, true) != null));
        return r;
    }
    static string Reachable(World w, string lot) => string.Join(",", Usable(w, lot).Select(p => p.Key + (p.Value ? "+" : "-")));
    static bool FromHarbour(World w, string lot)
    { var s = Workplaces.WorkSiteById("harbor"); var bed = w.Objects.FirstOrDefault(o => o.ChunkId == lot && ObjectActions.FixtureOf(o) == "bed" && (o.Story ?? 0) == 0); return bed == null || Grid.FindPath(s.UseX, s.UseZ, bed.UseX, bed.UseZ, 0, null, true) != null; }
    static bool AnyBed(World w, string lot)
    { var s = Workplaces.WorkSiteById("harbor"); return w.Objects.Any(o => o.ChunkId == lot && o.Unreachable != true && ObjectActions.FixtureOf(o) == "bed" && ((o.Story ?? 0) != 0 || Grid.FindPath(s.UseX, s.UseZ, o.UseX, o.UseZ, 0, null, true) != null)); }
    // Does the game itself manage it? Order it from the harbour in a copy, then leave them a day and a half to themselves.
    static string Try(World from, string lot, string kind)
    {
        var text = Save(from); var said = new List<string>(); var w = Load(text); var p = w.Agents.First(a => a.HouseholdId == "ash"); var s = Workplaces.WorkSiteById("harbor");
        foreach (var o in w.Objects.Where(o => o.ChunkId == lot && (kind == "food" ? ObjectActions.FixtureOf(o) is "larder" or "cupboard" : ObjectActions.FixtureOf(o) == kind)).ToList())
        {
            Actions.CancelAction(w, p); (p.X, p.Z, p.Story) = (s.UseX, s.UseZ, 0); var offer = ObjectActions.OffersFor(o).FirstOrDefault(q => q.Light == null);
            said.Add($"{o.Id}{(o.Unreachable == true ? "(marked)" : "")} order: {(offer == null ? "no offer" : Actions.QueueUse(w, p, o.Id, offer.Id).ToString())}");
        }
        w = Load(text); w.Clock.TimeScale = Time.PACE_SCALE[3]; var mem = w.Agents.Where(a => a.HouseholdId == "ash").ToList(); var used = new HashSet<string>(); double low = 100, clean = 100, end = Life.Now(w) + 2160;
        while (Life.Now(w) < end) { SimLoop.Simulate(w, .05); foreach (var a in mem) { low = Math.Min(low, a.Needs.Hunger); clean = Math.Min(clean, Needs.MotiveLevelsOf(a).Hygiene); if (a.Action is { Type: "use" } u && w.Objects.FirstOrDefault(o => o.Id == u.ObjectId) is { } o2 && o2.ChunkId == lot) used.Add(ObjectActions.FixtureOf(o2)); } }
        BuildLife.ResetPublished(); BuildLife.PublishHousehold(from);
        return $"{string.Join("; ", said)}; left alone 36 h used {string.Join("+", used)} lowest hunger {low:F0} hygiene {clean:F0}";
    }
    static void Clinic()
    {
        foreach (var id in new[] { "mira", "jonah" }) foreach (var seed in new[] { 731, 732, 733 })
        {
            var (w, p) = Kit.Start(seed, id, "lane"); Careers.TakeOn(w, p, "clinic"); var fails = 0; var toilet = 0; var clean = 100.0; var tried = 0; var was = "";
            while (w.Clock.Day < 9)
            {
                SimLoop.Simulate(w, .05); clean = Math.Min(clean, Needs.MotiveLevelsOf(p).Hygiene); var say = Kit.Say(p.Action); if (say != was && p.Action?.Type == "use" && p.Action.Verb == "wash") toilet++; was = say;
                if (w.Clock.Minute is > 1030 and < 1031 && w.Clock.Day > 1) { tried++; var c = Load(Save(w)); var q = c.Agents.Single(a => a.Id == id); var s = Workplaces.WorkSiteById("clinic"); Actions.CancelAction(c, q); (q.X, q.Z) = (s.UseX, s.UseZ); var o = c.Objects.First(o => o.Id == "ash-toilet"); if (!Actions.QueueUse(c, q, o.Id, ObjectActions.OffersFor(o).First().Id).Ok) fails++; BuildLife.ResetPublished(); BuildLife.PublishHousehold(w); }
            }
            Console.WriteLine($"CLINIC {id} seed {seed}: order to use the toilet at home refused {fails}/{tried}; on their own washed {toilet} times, lowest hygiene {clean:F0}");
        }
    }
    static void Ring()
    {
        foreach (var what in new[] { "wood", "picket", "hedge", "rail" }) foreach (var where in new[] { "edge", "porch" })
        {
            var w = Fresh(7, 900); Cottage(w, "ash", LOT); var moved = HomeHousing.MoveHome(w, "ash", LOT);
            var s = new BuildingSession("l", BuildLife.OpenHome(w).Value); var m = s.Model; var entry = Model.CloneModel(m);
            var site = HomePlots.Find(LOT); var door = HomePlots.Entrance(m);
            var (x0, x1, z0, z1) = where == "edge" ? (site.MinX + .3, site.MaxX - .3, site.MinZ + .3, site.MaxZ - .3) : (door.Outside.X - 1.6, door.Outside.X + 1.6, double.NaN, door.Outside.Z + 1.2);
            if (where == "porch") z0 = m.Walls.Where(q => (q.Story ?? 0) == 0).Max(q => Math.Max(q.A.Z, q.B.Z)) + .15;
            var sides = new List<(Vec2, Vec2)> { (new(x0, z1), new(x1, z1)), (new(x0, z0), new(x0, z1)), (new(x1, z0), new(x1, z1)) }; if (where == "edge") sides.Add((new(x0, z0), new(x1, z0)));
            var refused = ""; var n = 0;
            foreach (var (a, b) in sides)
            {
                var id = "ring" + n++;
                var r = what == "hedge" ? Revise.TryAddHedge(m, new YardHedge { Id = id, A = a, B = b, Paid = 4 }, v => City(m, v)) : what == "rail" ? Revise.TryAddRail(m, new YardRail { Id = id, A = a, B = b, Paid = 4 }, v => City(m, v)) : Revise.TryAddFence(m, new YardFence { Id = id, A = a, B = b, Kind = what, Paid = 5 }, v => City(m, v));
                if (r.Ok) m = r.Value; else refused += r.Issues[0].Message + ";";
            }
            Play.ApplyEdit(s, Model.Ok(m), BuildLife.PursePort(w)); Commit(w, s);
            var exit = HomePlots.ExitRefusal(w, s.Model, entry);
            var solid = sides.Count(q => Grid.BodyBlocked((q.Item1.X + q.Item2.X) / 2, (q.Item1.Z + q.Item2.Z) / 2, .1)); var route = Grid.FindPath(51.15, 6.35, door.Inside.X, door.Inside.Z, 0, null, true);
            var line = $"solid sides {solid}/{sides.Count} route {(route == null ? "none" : string.Join(" ", route.TakeLast(12).Select(q => $"{q.X:F1},{q.Z:F1}")))} RING {what} {where}: move {moved.Ok} pieces refused [{refused}] exit refusal [{exit}] reach {Reachable(w, LOT)} harbour->bed {FromHarbour(w, LOT)}";
            w.Clock.TimeScale = Time.PACE_SCALE[3]; double low = 100; int worked = 0; var end = w.Clock.Day + 3; var mem = w.Agents.Where(a => a.HouseholdId == "ash").ToList(); var days = new HashSet<string>();
            var zero = 0.0;
            while (w.Clock.Day < end) { SimLoop.Simulate(w, .05); foreach (var a in mem) { low = Math.Min(low, a.Needs.Hunger); if (a.Needs.Hunger <= .01) zero += .45; if (a.Action?.Type == "shift") days.Add(a.Id + w.Clock.Day); } }
            Console.WriteLine($"{line} | 3 days: lowest hunger {low:F0}, minutes at 0 {zero:F0}, shifts {days.Count}, now {string.Join(" ", mem.Select(a => $"{a.Id}@{a.X:F0},{a.Z:F0} {Kit.Say(a.Action)}"))}");
        }
    }
    static void Strip()
    {
        // Every house of the lane and the cottage: take away all of each kind, ask to leave build mode.
        foreach (var h in Fresh(7).Households.Select(x => x.Id).Append("cottage").ToList()) foreach (var kind in new[] { "bed", "food", "toilet", "door", "block" })
        {
            var w = Fresh(7, 900); var lot = LOT;
            if (h == "cottage") { Cottage(w, "ash", LOT); if (!HomeHousing.MoveHome(w, "ash", LOT).Ok) throw new Exception("move"); }
            else { if (!HomeHousing.SwitchHousehold(w, h).Ok) continue; Kit.Give(w, h, 500); lot = w.Households.Single(x => x.Id == h).HomeChunkId; }
            var before = Usable(w, lot);
            var m = BuildLife.OpenHome(w).Value; var entry = Model.CloneModel(m); var s = new BuildingSession("l", m); int took = 0, kept = 0;
            if (kind == "door") { foreach (var o in m.Openings.Where(o => o.Kind == "door").ToList()) { var r = V.TryRemoveOpening(m, o.Id); if (r.Ok) { m = r.Value; took++; } else kept++; } }
            else if (kind == "block")
            {
                // A bookshelf in front of each bed's use side.
                foreach (var o in w.Objects.Where(o => o.ChunkId == lot && ObjectActions.FixtureOf(o) is "bed" or "larder" or "cupboard" && (o.Story ?? 0) == 0).ToList())
                    foreach (var (dx, dz) in new (double, double)[] { (0, 0), (.6, 0), (-.6, 0), (0, .6), (0, -.6) }) { var r = V.TryAddFurniture(m, Piece("side-table", "blk" + took, o.UseX + dx, o.UseZ + dz)); if (r.Ok) { m = r.Value; took++; } }
            }
            else foreach (var p in m.Furniture.Where(p => kind == "food" ? BuildLife.FixtureOfPiece(p) is "larder" or "cupboard" : BuildLife.FixtureOfPiece(p) == kind).ToList()) { var r = V.TryRemoveFurniture(m, p.Id); if (r.Ok) { m = r.Value; took++; } else kept++; }
            var done = Play.ApplyEdit(s, Model.Ok(m), BuildLife.PursePort(w)); if (done.Ok) Commit(w, s);
            var exit = HomePlots.ExitRefusal(w, s.Model, entry); var after = Usable(w, lot);
            var lost = before.Where(p => p.Value && !after[p.Key]).Select(p => p.Key).ToList();
            Console.WriteLine($"STRIP {h} {kind}: removed {took} kept {kept} exit [{exit}] lost {string.Join("+", lost)}{(lost.Count > 0 && exit == null ? "  <<< LEFT WITHOUT" : "")}{(lost.Count > 0 && exit == null ? LiveOn(w, lot) : "")}");
        }
    }
    static string LiveOn(World w, string lot)
    {
        w.Clock.TimeScale = Time.PACE_SCALE[3]; var mem = w.Agents.Where(a => a.HomeChunkId == lot).ToList(); var used = new SortedDictionary<string, int>(); var low = 100.0; var tired = 100.0; double zero = 0; var end = w.Clock.Day + 4; var was = new Dictionary<string, string>();
        while (w.Clock.Day < end) { SimLoop.Simulate(w, .05); foreach (var a in mem) { low = Math.Min(low, a.Needs.Hunger); tired = Math.Min(tired, a.Needs.Energy); if (a.Needs.Hunger <= .01) zero += .45; var o = a.Action?.Type == "use" ? w.Objects.FirstOrDefault(q => q.Id == a.Action.ObjectId) : null; var k = o == null ? "" : (o.ChunkId == lot ? "" : "away:") + ObjectActions.FixtureOf(o); if (k != was.GetValueOrDefault(a.Id) && k is "bed" or "larder" or "cupboard" or "away:bed" or "away:larder" or "away:cupboard" or "toilet" or "away:toilet") used[k] = used.GetValueOrDefault(k) + 1; was[a.Id] = k; } }
        return $" 4 days on: uses {string.Join(" ", used.Select(p => p.Key + "=" + p.Value))} lowest hunger {low:F0} energy {tired:F0} at 0 {zero:F0} min; marked unreachable {string.Join(",", w.Objects.Where(o => o.ChunkId == lot && o.Unreachable == true).Select(o => o.Id))}";
    }
    static List<string> Bag(World w, string lot) => (w.Buildings.TryGetValue(lot, out var m) ? m.Furniture : new()).Where(p => p.Paid > 0).Select(p => $"{p.Kind}/{p.Catalog}/{p.Paid}").OrderBy(x => x, StringComparer.Ordinal).ToList();
    static void Moves(bool live = false)
    {
        foreach (var count in live ? new[] { 0, 24, 80 } : new[] { 0, 1, 24, 80 }) foreach (var target in new[] { "maple-house", "small", LOT }) foreach (var sell in new[] { false, true }) foreach (var load in live ? new[] { false } : new[] { false, true })
        {
            var w = Fresh(11, 3000); Empty(w, "maple-house", "birch");
            if (target == "small")
            {
                HomePlots.Buy(w, "ash", "hazel-house"); var hs = new BuildingSession("l", BuildLife.OpenHome(w, "hazel-house").Value); var m = hs.Model;
                m = Kit.Must(V.TryAddRoom(m, "main", new(55.5, -20), new(60, -16))); m = Kit.Must(V.TryAddOpening(m, new Opening { Id = "front", WallId = "main-north", Along = 1.6, Kind = "door", Width = 1.2, Height = 2.05, Paid = 8 }));
                foreach (var p in new[] { Piece("bed", "bed", 56.7, -19.2), Piece("fridge", "fridge", 58.4, -19.5), Piece("toilet", "toilet", 59.4, -19.4) }) m = Kit.Must(V.TryAddFurniture(m, p));
                foreach (var q in m.Walls) q.Paid = Cost.WallPrice(q);
                Play.ApplyEdit(hs, Model.Ok(m), BuildLife.PursePort(w)); Commit(w, hs);
            }
            if (target == LOT) Cottage(w, "ash", LOT);
            // Goods in Ash House, on both floors as FindSpace allows.
            var s = new BuildingSession("l", BuildLife.OpenHome(w).Value); var model = s.Model; var put = 0; var shelf = new[] { "side-table", "nightstand", "floor-lamp", "seat", "bookshelf", "floor-plant", "framed-print", "dresser" };
            for (int i = 0; i < count * 3 && put < count; i++) if (Furnish.FindSpace(model, Piece(count == 80 ? shelf[i % 3] : shelf[i % 8], "mine" + i, 0, 0)) is { } q) { model = q; put++; }
            Play.ApplyEdit(s, Model.Ok(model), BuildLife.PursePort(w)); Commit(w, s);
            for (int i = 0; i < 500; i++) SimLoop.Simulate(w, .05);
            if (load) w = Load(Save(w));
            var lot = target == "small" ? "hazel-house" : target; var bag = Bag(w, "ash-house"); var there = Bag(w, lot); var cash = Kit.Marks(w, "ash");
            var offer = HomeHousing.Homes(w, "ash", false, sell).Single(o => o.Lot == lot); var ownedTen = w.Households.Single(h => h.Id == "ash").Tenure;
            var sw = Stopwatch.StartNew(); var r = HomeHousing.MoveHome(w, "ash", lot, false, sell); var ms = sw.ElapsedMilliseconds;
            var left = Bag(w, "ash-house"); var now = Bag(w, lot); var cash2 = Kit.Marks(w, "ash");
            var expect = there.Concat(bag).ToList(); var missing = new List<string>(expect); foreach (var x in now) missing.Remove(x); var extra = new List<string>(now); foreach (var x in expect) extra.Remove(x);
            var lost = missing.Sum(x => double.Parse(x.Split('/')[^1]));
            var paid = cash - cash2; var want = offer.Due - (sell ? 0 : lost);
            var twice = w.Objects.GroupBy(o => o.Id).Count(g => g.Count() > 1);
            var again = Kit.Diff(Save(w), Save(Load(Save(w))));
            Console.WriteLine($"MOVE {put}/{count} pieces to {target} sell {sell} loaded {load}: {(r.Ok ? r.Detail : "REFUSED " + r.Reason)} | {ms} ms, paid {paid} expected {want}{(r.Ok && paid != want ? " <<< MONEY" : "")}; not carried {missing.Count} worth {lost}; left behind {left.Count}; extra {extra.Count}{(extra.Count > 0 || r.Ok && left.Count > 0 ? " <<< PIECES" : "")}; ids twice {twice}; reach {Reachable(w, w.Households.Single(h => h.Id == "ash").HomeChunkId)}; reload {again ?? "same"}{(live ? " |" + LiveOn(w, w.Households.Single(h => h.Id == "ash").HomeChunkId) : "")}");
        }
    }
    // Moving at an hour of a work day, against the same life left alone.
    static void Shifts(int from, int to)
    {
        for (int seed = from; seed <= to; seed++) foreach (var target in new[] { "maple-house", LOT }) foreach (var hour in new[] { 0.0, 6, 7.25, 7.75, 8.25, 8.75, 9.5, 12, 15.5, 17.2, 20 })
        {
            string text;
            {
                var w0 = Fresh(seed, 600); Empty(w0, "maple-house", "birch"); if (target == LOT) Cottage(w0, "ash", LOT);
                w0.Clock.TimeScale = Time.PACE_SCALE[3]; while (w0.Clock.Day < 3 || w0.Clock.Minute < hour * 60) SimLoop.Simulate(w0, .05);
                text = Save(w0);
            }
            var rows = new List<string>();
            foreach (var move in new[] { false, true })
            {
                var w = Load(text); var mem = w.Agents.Where(a => a.HouseholdId == "ash").ToList(); var was = string.Join(" ", mem.Select(a => a.Id + ":" + Kit.Say(a.Action)));
                if (move) { var r = HomeHousing.MoveHome(w, "ash", target); if (!r.Ok) { rows.Add("refused " + r.Reason); continue; } }
                var log = new SortedDictionary<string, string>(StringComparer.Ordinal); var day0 = w.Clock.Day; double low = 100;
                while (w.Clock.Day < day0 + 3)
                {
                    SimLoop.Simulate(w, .05);
                    foreach (var a in mem)
                    {
                        low = Math.Min(low, a.Needs.Hunger);
                        if (Careers.JobNow(w, a.Id) is not { } job || Duties.DutyWindow(job.WorkplaceId, false) is not { } d || !Town.WorkDay(job.CareerId, w.Clock.Day)) continue;
                        var k = $"{a.Id}{w.Clock.Day - day0}"; if (w.Clock.Minute < d.Open || w.Clock.Minute > d.Close) continue;
                        log.TryAdd(k, "none"); if (a.Action?.Type == "shift" && log[k] == "none") log[k] = w.Clock.Minute <= d.Open + 15 ? "ok" : "late" + Kit.T(w.Clock.Minute);
                    }
                }
                rows.Add($"{string.Join(" ", log.Select(p => p.Key + "=" + p.Value))} low {low:F0}{(move ? " | " + was : "")}");
            }
            Console.WriteLine($"SHIFT seed {seed} {target} at {hour}: stay {rows[0]} || move {rows[1]}");
        }
    }
    static string ToV2(World w, string lot)
    {
        var n = JsonNode.Parse(Save(w)).AsObject(); n["schemaVersion"] = 2; var q = n["world"].AsObject(); q["schemaVersion"] = 2;
        var b = q["buildings"][lot].DeepClone(); q.Remove("buildings"); q.Remove("buildingLot"); q.Remove("plotOwners"); q["building"] = b; return n.ToJsonString(JsJson.Options);
    }
    static void Old()
    {
        foreach (var edited in new[] { "ash", "birch", "cedar" }) foreach (var play in new[] { "ash", "birch", "maple" }) foreach (var vacant in new[] { false, true })
        {
            var w = Fresh(7); HomeHousing.SwitchHousehold(w, edited); Kit.Give(w, edited, 200); var lot = w.Households.Single(h => h.Id == edited).HomeChunkId;
            var s = new BuildingSession("l", BuildLife.OpenHome(w).Value); var m = s.Model; var cash0 = Kit.Marks(w, edited);
            for (int i = 0; i < 4; i++) if (Furnish.FindSpace(m, Piece(i % 2 == 0 ? "armchair" : "side-table", "o" + i, 0, 0)) is { } q) m = q;
            Play.ApplyEdit(s, Model.Ok(m), BuildLife.PursePort(w)); Commit(w, s); var spent = cash0 - Kit.Marks(w, edited);
            if (vacant && edited != play) Empty(w, lot, play);
            HomeHousing.SwitchHousehold(w, play);
            var had = w.Economy.Households.ToDictionary(h => h.Id, h => h.Marks);
            string text; try { text = ToV2(w, lot); } catch (Exception e) { Console.WriteLine($"OLD {edited} {play} {e.Message}"); continue; }
            var l = Load(text); var got = l.Economy.Households.Where(h => h.Marks != had.GetValueOrDefault(h.Id)).Select(h => $"{h.Id}{h.Marks - had.GetValueOrDefault(h.Id):+0;-0}");
            var l2 = Load(Save(l)); var pieces = l.Buildings.TryGetValue(lot, out var shell) ? shell.Furniture.Count(p => p.Id.StartsWith("o")) : -1;
            Console.WriteLine($"OLD {edited} spent {spent}, played {play}, vacant {vacant}: change [{string.Join(" ", got)}] pieces {pieces} still refundable {(shell == null ? 0 : Cost.ChargedTotal(shell))}; second load change [{string.Join(" ", l2.Economy.Households.Zip(l.Economy.Households).Where(p => p.First.Marks != p.Second.Marks).Select(p => p.First.Id))}]");
        }
    }
    static void Copy()
    {
        int same = 0, off = 0, skipped = 0; double least = 99;
        foreach (var e in Catalog.KIT_SHELF.Concat(Catalog.CITY_SHELF).Concat(Catalog.FURNISH_SHELF))
        {
            var m = Fresh(7) is { } w ? Sample.CreateHousehold("ash", LOT) : null; m = Kit.Must(V.TryAddRoom(m, "r", new(36.4, -22), new(41, -14)));
            foreach (var q in m.Walls) q.Paid = Cost.WallPrice(q);
            var bare = Revise.TryCopyRoom(m, Rooms.DeriveRooms(m).Single().Id); if (!bare.Ok) { Console.WriteLine("COPY bare " + bare.Issues[0].Message); return; }
            var plain = Cost.ChargedTotal(bare.Value) - Cost.ChargedTotal(m);
            foreach (var paid in new[] { e.Price, 0 })
            {
                var piece = Piece(e.Id, "p", 38.7, -18) with { Paid = paid }; var r = V.TryAddFurniture(m, piece); if (!r.Ok) { skipped++; if (paid > 0) Console.WriteLine($"COPY {e.Id} not placed {r.Issues[0].Message}"); continue; }
                var c = Revise.TryCopyRoom(r.Value, Rooms.DeriveRooms(r.Value).Single().Id); if (!c.Ok) { skipped++; Console.WriteLine($"COPY {e.Id} {c.Issues[0].Message}"); continue; }
                var cost = Cost.ChargedTotal(c.Value) - Cost.ChargedTotal(r.Value) - plain; least = Math.Min(least, cost);
                if (cost == e.Price && c.Value.Furniture.Count == 2) same++; else { off++; Console.WriteLine($"COPY {e.Id} shelf {e.Price} original paid {paid} copy {cost} pieces {c.Value.Furniture.Count}"); }
            }
        }
        Console.WriteLine($"COPY same price {same}, other {off}, skipped {skipped}, cheapest copy {least}");
    }
    static double Worth(World w, string h)
    {
        var home = w.Households.Single(x => x.Id == h); var p = Kit.Marks(w, h);
        foreach (var lot in w.PlotOwners.Where(o => o.Value == h).Select(o => o.Key).Append(home.HomeChunkId).Distinct())
        {
            w.Buildings.TryGetValue(lot, out var m); if (m != null) p += Cost.ChargedTotal(m);
            if (home.HomeChunkId == lot ? home.Tenure == "own" : true) p += HomeHousing.SaleOf(w, lot) - (m == null ? 0 : Math.Floor(.75 * Cost.Investment(m)));
        }
        return p;
    }
    static void Edits(World a, World b, string h, string log)
    {
        BuildLife.ResetPublished(); BuildLife.PublishHousehold(b); var lot = b.Households.Single(x => x.Id == h).HomeChunkId; Console.WriteLine($"LAST STEP {log}; home before {a.Households.Single(x => x.Id == h).HomeChunkId} now {lot}");
        var m = b.Buildings.GetValueOrDefault(lot); var o = a.Buildings.GetValueOrDefault(lot);
        string P(FurniturePiece p) => $"{p.Id}/{p.Catalog ?? p.Kind}@{p.Position.X:F1},{p.Position.Z:F1}r{p.Rotation:F1}s{p.Story ?? 0}"; string W(WallSegment q) => $"{q.Id}[{q.A.X:F1},{q.A.Z:F1} {q.B.X:F1},{q.B.Z:F1}]s{q.Story ?? 0}";
        var was = (o?.Furniture ?? new()).Select(P).ToHashSet(); var ww = (o?.Walls ?? new()).Select(W).ToHashSet();
        Console.WriteLine("  new pieces " + string.Join(" ", m.Furniture.Select(P).Where(x => !was.Contains(x)))); Console.WriteLine("  gone pieces " + string.Join(" ", was.Except(m.Furniture.Select(P))));
        Console.WriteLine("  new walls " + string.Join(" ", m.Walls.Select(W).Where(x => !ww.Contains(x)))); Console.WriteLine("  gone walls " + string.Join(" ", ww.Except(m.Walls.Select(W)))); Console.WriteLine("  doors " + string.Join(" ", m.Openings.Where(q => q.Kind == "door").Select(q => q.Id + " on " + q.WallId + " " + q.Along.ToString("F1"))) + " | before " + string.Join(" ", (o?.Openings ?? new()).Where(q => q.Kind == "door").Select(q => q.Id + " on " + q.WallId)));
    }
    // Two days, one line each time somebody starts something else, and what stands in the house.
    static void Diag(World w, string h, int seed)
    {
        var lot = w.Households.Single(x => x.Id == h).HomeChunkId; var mem = w.Agents.Where(a => a.HouseholdId == h).ToList(); var start = Save(w);
        Console.WriteLine($"DIAG seed {seed} in {lot} reach {Reachable(w, lot)} harbour->bed {FromHarbour(w, lot)} purse {Kit.Marks(w, h)}");
        foreach (var o in w.Objects.Where(o => o.ChunkId == lot && ObjectActions.FixtureOf(o) is "bed" or "larder" or "cupboard" or "toilet" or "counter" or "stove")) Console.WriteLine($"  {o.Id} {ObjectActions.FixtureOf(o)} story {o.Story} at {o.X:F1},{o.Z:F1} use {o.UseX:F1},{o.UseZ:F1} blocked {Grid.BodyBlocked(o.UseX, o.UseZ, .1)} unreachable {o.Unreachable} servings {o.Servings}");
        foreach (var a in mem) Console.WriteLine($"  {a.Id} {a.Role} at {a.X:F1},{a.Z:F1} story {a.Story} hunger {a.Needs.Hunger:F0} energy {a.Needs.Energy:F0} doing {Kit.Say(a.Action)}");
        var was = new Dictionary<string, string>(); var until = Life.Now(w) + 2880; int lines = 0;
        while (Life.Now(w) < until) { SimLoop.Simulate(w, .05); foreach (var a in mem) { var say = Kit.Say(a.Action); if (say == was.GetValueOrDefault(a.Id)) continue; was[a.Id] = say; if (lines++ < 220) Console.WriteLine($"  d{w.Clock.Day} {Kit.T(w.Clock.Minute)} {a.Id} {a.X:F1},{a.Z:F1}/{a.Story ?? 0} h{a.Needs.Hunger:F0} e{a.Needs.Energy:F0}: {say}"); } }
        foreach (var a in mem) { var step = Households.DoorStep(lot).Value; Console.WriteLine($"  END {a.Id} at {a.X:F1},{a.Z:F1} story {a.Story ?? 0} hunger {a.Needs.Hunger:F0} way out to the front door {(Grid.FindPath(a.X, a.Z, step.X, step.Z, a.Story ?? 0, null, true) != null)} body blocked {Grid.BodyBlocked(a.X, a.Z)} feet {Kit.Say(a.Action)}"); }
        foreach (var kind in new[] { "bed", "food" }) Console.WriteLine($"  TRY {kind}: {Try(Load(start), lot, kind)}");
    }
    static void RandomRun(int seed)
    {
        var r = new Random(seed * 7907); var w = Fresh(seed, r.Next(0, 4) * 150 + 40); Empty(w, "maple-house", "birch"); w.Clock.TimeScale = Time.PACE_SCALE[3];
        const string h = "ash"; var log = new List<string>(); int faults = 0, steps = 0, edits = 0, refusedEdits = 0; var asked = new SortedDictionary<string, int[]>();
        var basis = Lodging.HOUSES.ToDictionary(x => x, x => Usable(w, x)); var starved = 0.0; var low = 100.0; var stuckHome = 0;
        void Fault(string t) { if (faults++ < 8) Console.WriteLine($"FAULT seed {seed} step {steps}: {t} :: {string.Join(" > ", log.TakeLast(6))}"); }
        void Note(string k, bool ok) { if (!asked.TryGetValue(k, out var c)) asked[k] = c = new int[2]; c[ok ? 0 : 1]++; log.Add(k + (ok ? "" : "(no)")); }
        void Hold(string op, double before)
        {
            var purse = w.Economy.Households.Single(x => x.Id == h);
            if (purse.Marks < 0 || purse.Marks != Math.Floor(purse.Marks)) Fault($"{op}: purse {purse.Marks}");
            if (Hearth.Core.Economy.Money.EnvelopeSum(purse.Envelopes) != purse.Marks) Fault($"{op}: envelopes {Hearth.Core.Economy.Money.EnvelopeSum(purse.Envelopes)} of {purse.Marks}");
            if (w.Agents.Any(a => a.HouseholdId == h && a.Money != purse.Marks)) Fault($"{op}: shown money differs");
            var gain = Worth(w, h) - before; if (gain > 2) Fault($"{op}: worth rose by {gain}");
            if (w.Objects.GroupBy(o => o.Id).FirstOrDefault(g => g.Count() > 1) is { } twice) Fault($"{op}: object twice {twice.Key}");
            foreach (var (lot, m) in w.Buildings) if (m.Furniture.GroupBy(p => p.Id).Any(g => g.Count() > 1)) Fault($"{op}: piece twice in {lot}");
        }
        void Lived(string op)
        {
            var lot = w.Households.Single(x => x.Id == h).HomeChunkId; var now = Usable(w, lot);
            var need = HomePlots.Find(lot) != null ? new Dictionary<string, bool> { ["bed"] = true, ["food"] = true, ["toilet"] = true } : basis[lot];
            foreach (var (k, had) in need) if (had && !now[k]) Fault($"{op}: no reachable {k} in {lot} [{Try(w, lot, k)}]");
            if (now["bed"] && !AnyBed(w, lot)) Fault($"{op}: no way from the harbour to any bed in {lot} [{Try(w, lot, "bed")}]");
        }
        var stop = int.Parse(Environment.GetEnvironmentVariable("STOP") ?? "60"); var prev = "";
        for (steps = 1; steps <= stop; steps++)
        {
            if (steps == stop) { log.Clear(); prev = Save(w); }
            var before = Worth(w, h); var lots = new[] { LOT, "hazel-house" }; var pick = lots[r.Next(2)]; var home = w.Households.Single(x => x.Id == h).HomeChunkId;
            switch (r.Next(12))
            {
                case 0: Note("buy", HomePlots.Buy(w, h, pick).Ok); Hold("buy", before); break;
                case 1: { var bag = Bag(w, pick); var o = HomePlots.Offers(w, h).FirstOrDefault(x => x.Lot == pick); var c = Kit.Marks(w, h); var x2 = HomePlots.Sell(w, h, pick); Note("sellplot", x2.Ok); if (x2.Ok && Kit.Marks(w, h) - c != o.SellFor) Fault($"plot sold for {Kit.Marks(w, h) - c}, offered {o.SellFor}"); Hold("sellplot", before); break; }
                case 2: { var own = w.Households.Single(x => x.Id == h).Tenure == "own"; Note(own ? "rent" : "own", HomeHousing.SetTenure(w, h, own ? "rent" : "own").Ok); Hold("tenure", before); break; }
                case 3: case 4: case 5:
                {
                    var all = new[] { "ash-house", "maple-house", LOT, "hazel-house" }; var to = all[r.Next(4)]; var buy = r.Next(2) == 0; var sell = r.Next(4) == 0; var offer = HomeHousing.Homes(w, h, buy, sell).FirstOrDefault(o => o.Lot == to);
                    var bag = Bag(w, home).Concat(Bag(w, to)).ToList(); var cash = Kit.Marks(w, h); var was = Save(w);
                    var res = HomeHousing.MoveHome(w, h, to, buy, sell); Note($"move:{to}{(buy ? "+buy" : "")}{(sell ? "+sell" : "")}", res.Ok);
                    if (!res.Ok) { if (Kit.Diff(was, Save(w)) is { } d && !d.Contains("buildRevision")) Fault($"refused move changed {d} ({res.Reason})"); }
                    else
                    {
                        if (offer == null || offer.Reason != null) Fault("moved without an offer");
                        var now = Bag(w, to); var gone = bag.ToList(); foreach (var x in now) if (!gone.Remove(x)) Fault($"extra piece {x}");
                        var refund = sell ? 0 : gone.Sum(x => double.Parse(x.Split('/')[^1])); var paid = cash - Kit.Marks(w, h);
                        if (!sell && Bag(w, home).Count > 0) Fault("pieces left in the old house");
                        if (paid != offer.Due - refund) Fault($"move cost {paid}, offered {offer.Due}, refund {refund}");
                        Hold("move", before); Lived("move");
                    }
                    break;
                }
                case 6: { var text = Save(w); w = Load(text); Note("load", true); if (Kit.Diff(text, Save(w)) is { } d) Fault("load changed " + d); Hold("load", before); break; }
                case 7: { var m = r.Next(20, 400); for (int i = 0; i < m / .45; i++) { SimLoop.Simulate(w, .05); foreach (var a in w.Agents) if (a.HouseholdId == h) { low = Math.Min(low, a.Needs.Hunger); if (a.Needs.Hunger <= .01) starved += .45; } } log.Add($"wait{m}"); break; }
                default:
                {
                    var lot = r.Next(3) == 0 && HomePlots.Owned(w, pick, h) ? pick : home; var open = BuildLife.OpenHome(w, lot); if (!open.Ok) { Fault("cannot open own home " + open.Issues[0].Message); break; }
                    var s = new BuildingSession("l", open.Value); var entry = Model.CloneModel(s.Model); var cash0 = Kit.Marks(w, h); var purse = BuildLife.PursePort(w); var id = seed * 1000 + steps * 20;
                    var site = Layout.StructureById(lot) ?? HomePlots.Find(lot); string exit = null; var tries = r.Next(2, 14);
                    double X() => site.MinX + r.NextDouble() * (site.MaxX - site.MinX); double Z() => site.MinZ + r.NextDouble() * (site.MaxZ - site.MinZ);
                    var shelf = Catalog.KIT_SHELF.Concat(Catalog.CITY_SHELF).Concat(Catalog.FURNISH_SHELF).ToList();
                    for (int e = 0; e < tries + 12; e++)
                    {
                        if (e >= tries) { exit = HomePlots.ExitRefusal(w, s.Model, entry); if (exit == null) break; }
                        var m = s.Model; var charged = Cost.ChargedTotal(m); var cash = Kit.Marks(w, h); BuildingResult<HouseholdModel> res; string k; var n = $"e{id + e}"; bool ok;
                        switch (e >= tries ? 11 : r.Next(13))
                        {
                            case 0: case 1: case 2: { k = "add"; var p = Piece(shelf[r.Next(shelf.Count)].Id, n, X(), Z(), r.Next(4) * Math.PI / 2); var sp = r.Next(2) == 0 ? Furnish.FindSpace(m, p) : null; res = sp != null ? Model.Ok(sp) : V.TryAddFurniture(m, p); break; }
                            case 3: k = "take"; res = m.Furniture.Count == 0 ? null : V.TryRemoveFurniture(m, m.Furniture[r.Next(m.Furniture.Count)].Id); break;
                            case 4: k = "shift"; res = m.Furniture.Count == 0 ? null : Revise.TryMoveFurniture(m, m.Furniture[r.Next(m.Furniture.Count)].Id, new(X(), Z())); break;
                            case 5: { k = "room"; var a = Edit.Snap(new Vec2(X(), Z())); var b = new Vec2(a.X + r.Next(2, 7), a.Z + r.Next(2, 7)); res = V.TryAddRoom(m, n, a, b); if (res.Ok) { foreach (var q in res.Value.Walls.Where(q => q.Id.StartsWith(n + "-"))) q.Paid = Cost.WallPrice(q); res = Model.Ok(Stories.CoverClosedRooms(res.Value)); } break; }
                            case 6: k = "wall"; res = m.Walls.Count == 0 ? null : V.TryRemoveWall(m, m.Walls[r.Next(m.Walls.Count)].Id); break;
                            case 7: { k = "copy"; var rooms = Rooms.DeriveRooms(m); res = rooms.Count == 0 ? null : Revise.TryCopyRoom(m, rooms[r.Next(rooms.Count)].Id); break; }
                            case 8: { k = "fence"; var a = new Vec2(X(), Z()); var b = r.Next(2) == 0 ? new Vec2(a.X, Z()) : new Vec2(X(), a.Z); res = r.Next(2) == 0 ? Revise.TryAddFence(m, new YardFence { Id = n, A = a, B = b, Kind = "wood", Paid = 5 }, v => City(m, v)) : Revise.TryAddHedge(m, new YardHedge { Id = n, A = a, B = b, Paid = 4 }, v => City(m, v)); break; }
                            case 9: k = "starter"; res = HomePlots.Find(lot) != null ? StarterHome.Build(m) : null; break;
                            case 10: k = "door"; res = m.Walls.Count == 0 ? null : V.TryAddOpening(m, new Opening { Id = n, WallId = m.Walls[r.Next(m.Walls.Count)].Id, Along = .5 + r.NextDouble() * 3, Kind = "door", Width = 1.2, Height = 2.05, Paid = 8 }); break;
                            case 11: k = "undo"; ok = Play.UndoEdit(s, purse); goto after;
                            default: k = "redo"; ok = Play.RedoEdit(s, purse); goto after;
                        }
                        if (res == null) continue;
                        if (res.Ok && BuildLife.OutsideLot(res.Value, m)) { refusedEdits++; continue; }
                        ok = Play.ApplyEdit(s, res, purse).Ok;
                        after:
                        if (ok) edits++; else refusedEdits++;
                        var dm = cash - Kit.Marks(w, h); var dc = Cost.ChargedTotal(s.Model) - charged; if (dm != dc) Fault($"{k} moved the purse {-dm} for a change of {dc}");
                        if (Kit.Marks(w, h) < 0) Fault($"{k} purse below nought");
                        if (ok) Commit(w, s);
                        log.Add(k + (ok ? "" : "(no)"));
                    }
                    exit = HomePlots.ExitRefusal(w, s.Model, entry);
                    if (exit != null || r.Next(8) == 0)
                    {
                        // Cancel: the house and the purse as they were.
                        var back = Cost.ChargedTotal(s.Model) - Cost.ChargedTotal(entry); if (back > 0) purse.Refund(back); else if (back < 0 && !purse.Charge(-back)) Fault("cancel cannot be paid");
                        s.Replace(entry); Commit(w, s); Note("cancel", true); if (Kit.Marks(w, h) != cash0) Fault($"cancel left {Kit.Marks(w, h)} of {cash0}");
                    }
                    else Note("done", true);
                    Hold("build", before); if (lot == home) Lived("build"); break;
                }
            }
        }
        if (Environment.GetEnvironmentVariable("DIAG") != null) { if (stop < 60) Edits(Load(prev), w, h, string.Join(" > ", log)); Diag(w, h, seed); return; }
        // Then live there for two days.
        var minutes = 0.0; var least = 100.0; var ate = 0; var slept = new HashSet<string>(); var until = Life.Now(w) + 2880; var mem = w.Agents.Where(a => a.HouseholdId == h).ToList();
        while (Life.Now(w) < until) { SimLoop.Simulate(w, .05); foreach (var a in mem) { least = Math.Min(least, a.Needs.Hunger); if (a.Needs.Hunger <= .01 || a.Needs.Energy <= .01) minutes += .45; if (a.Action is { Type: "use", Verb: "sleep" }) slept.Add(a.Id); } }
        if (minutes > 0 || slept.Count < mem.Count) Fault($"two days after: {minutes:F0} min at nought, lowest hunger {least:F0}, slept in a bed {slept.Count}/{mem.Count} in {w.Households.Single(x => x.Id == h).HomeChunkId}");
        Console.WriteLine($"RANDOM seed {seed} steps 60 edits {edits} refused {refusedEdits} faults {faults} marks {Kit.Marks(w, h)} {string.Join(" ", asked.Select(p => $"{p.Key}={p.Value[0]}/{p.Value[0] + p.Value[1]}"))} hungry before {starved:F0}");
    }
}

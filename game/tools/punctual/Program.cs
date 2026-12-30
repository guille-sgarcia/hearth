using Hearth.Core.Sim;
using Hearth.Core.Building;
using V = Hearth.Core.Building.Validate;
using System.Globalization;
using Act = Hearth.Core.Sim.Action;

// dotnet run -c Release -- data 1-mira-lane 1-mira-hut 1-mira-cottage 3-mira-week
// "week" reproduces the five-day Headway sweep with its original household and no warm-up.
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
Directory.CreateDirectory(args[0]);
const string lot = "alder-house";
foreach (var key in args.Skip(1))
{
    var parts = key.Split('-');
    var id = parts[1];
    var seed = int.Parse(parts[0]);
    var kind = parts[2];

    BuildLife.ResetPublished();
    Occupy.SetWalkField(null);
    var w = Worlds.CreateLane(seed);
    if (kind != "week")
    {
        var p = w.Agents.Single(a => a.Id == id);
        var h = p.HouseholdId!;
        HomeHousing.SwitchHousehold(w, h);
        if (p.Role != "player")
        {
            w.Agents.Single(a => a.Role == "player").Role = "resident";
            p.Role = "player";
            Actions.CancelAction(w, p);
            p.Queue = null;
        }
        BuildLife.PublishHousehold(w);
        for (int k = 0; k < 40; k++) SimLoop.Simulate(w, .05);
        if (kind != "lane")
        {
            var money = w.Economy.Households.Single(e => e.Id == h).Marks;
            if (money < 40) BuildLife.RefundPurse(w, 40 - money);
            if (!HomePlots.Buy(w, h, lot).Ok) throw new Exception("buy");
            var m = BuildLife.OpenHome(w, lot).Value;
            if (kind == "hut")
            {
                m = V.TryAddRoom(m, "main", new(38, -22), new(46, -14)).Value;
                m = V.TryAddOpening(m, new Opening { Id = "front", WallId = "main-north", Along = 3.4, Kind = "door", Width = 1.2, Height = 2.05 }).Value;
                foreach (var (item, dx) in new[] { ("bed", -2.1), ("fridge", .7), ("toilet", 2.7) })
                {
                    var e = Catalog.ShelfEntry(item)!;
                    m = V.TryAddFurniture(m, new FurniturePiece { Id = item, Kind = e.Kind!, Catalog = e.Catalog, Footprint = e.Footprint!, Position = new(42 + dx, -20.5) }).Value;
                }
            }
            else
            {
                var session = new BuildingSession("lane", m);
                if (!Play.ApplyEdit(session, StarterHome.Build(m), BuildLife.PursePort(w)).Ok) throw new Exception("cottage");
                m = session.Model;
            }
            w.Building = m;
            w.BuildRevision++;
            BuildLife.PublishHousehold(w);
            var move = HomeHousing.MoveHome(w, h, lot);
            if (!move.Ok) throw new Exception(move.Reason);
        }
    }
    w.Clock.TimeScale = Time.PACE_SCALE[3];
    using var output = new StreamWriter(Path.Combine(args[0], key + ".tsv"));
    output.WriteLine("who\trole\tstart\tend\taction\tnext\ttarget\tclip\tlabel\tx\tz\tex\tez\tmeters\tmoving\tleft\tnearer\tsaving\tafter\tverb");
    using var hours = new StreamWriter(Path.Combine(args[0], key + ".hours"));
    hours.WriteLine("who\trole\tday\tjob\topen\tclose\twake");
    using var stalls = new StreamWriter(Path.Combine(args[0], key + ".stalls"));
    var tracks = w.Agents.Select(a => new Track(a, output)).ToList();
    var player = w.Agents.Single(a => a.Role == "player");
    var worked = new HashSet<double>();
    var groups = new HashSet<string>();
    // The ledger archives its oldest entries after seven days.
    var paid = new HashSet<Hearth.Core.Economy.WageEntry>();
    var visits = new HashSet<Visit>();
    int outdoors = 0, morning = 0, meals = 0, packed = 0;
    double lastHunger = player.Needs.Hunger, trough = lastHunger;
    var dates = w.Life?.Bonds.Sum(b => b.KeptDates ?? 0) ?? 0;
    double hunger = 100, energy = 100, hygiene = 100;
    var day = -1d;
    var days = kind == "week" ? 5 : 14;
    for (int i = 0; i < days * 1440 / .45; i++)
    {
        SimLoop.Simulate(w, .05);
        var now = Life.Now(w);
        if (player.Channels?.Posture?.Type == "shift" || player.Action?.Type == "shift") worked.Add(w.Clock.Day);
        if (player.Needs.Hunger < 5 && player.Needs.Hunger < hunger)
            stalls.WriteLine($"hungry {now:F2} {player.Needs.Hunger:F2} {player.Action?.Type} {player.Action?.Next?.ObjectId}");
        // Count a sustained rise rather than the "snack" posture, which
        // only takes the dish out of the cupboard. Include packed lunches.
        var level = player.Needs.Hunger;
        if (level < lastHunger) trough = level;
        if (lastHunger - trough < 5 && level - trough >= 5) meals++;
        if (level - lastHunger >= 30 && player.Action?.Type == "shift") packed++;
        lastHunger = level;
        hunger = Math.Min(hunger, level);
        energy = Math.Min(energy, player.Needs.Energy);
        hygiene = Math.Min(hygiene, Needs.MotiveLevelsOf(player).Hygiene);
        if (day != w.Clock.Day)
        {
            day = w.Clock.Day;
            paid.UnionWith(w.Economy.Ledger.OfType<Hearth.Core.Economy.WageEntry>().Where(e => e.CharacterId == player.Id));
            foreach (var a in w.Agents)
            {
                if (tracks.All(t => t.Person != a)) tracks.Add(new Track(a, output));
                if (Careers.JobNow(w, a.Id) is not { } job || Duties.DutyWindow(job.WorkplaceId, false) is not { } duty ||
                   !Town.WorkDay(job.CareerId, day) || a.Life?.OffDay == day) continue;
                hours.WriteLine($"{a.Id}\t{a.Role}\t{day}\t{job.WorkplaceId}\t{duty.Open}\t{duty.Close}\t{Rhythm.WakeMinute(w, a, day)}");
            }
        }
        foreach (var group in w.Society.Groups)
        {
            if (!groups.Add(group.Id) || Weathers.IsSheltered(group.Center.X, group.Center.Z)) continue;
            // Exclude conversations at organised events from the street count.
            if (w.Town!.Events.Any(e => e.State == "on" &&
                Math.Pow(e.X - group.Center.X, 2) + Math.Pow(e.Z - group.Center.Z, 2) <= e.Radius * e.Radius)) continue;
            outdoors++;
            if (w.Clock.Minute is >= 240 and < 660) morning++;
        }
        foreach (var visit in w.Visits) visits.Add(visit);
        foreach (var track in tracks) track.Sample(w, now, stalls);
    }
    foreach (var track in tracks) track.End(Life.Now(w), "end");
    foreach (var use in Headway.UsesOf(w)) stalls.WriteLine(use);
    paid.UnionWith(w.Economy.Ledger.OfType<Hearth.Core.Economy.WageEntry>().Where(e => e.CharacterId == player.Id));
    var wages = paid.Sum(e => e.Marks);
    var kept = w.Life!.Bonds.Sum(b => b.KeptDates ?? 0) - dates;
    var summary = $"{key} {hunger:R} {energy:R} {hygiene:R} {worked.Count} {Headway.UsesOf(w).Count} {wages} {groups.Count} {visits.Count} {kept} {outdoors} {morning} {meals / 14.0} {packed / 14.0}";
    File.WriteAllText(Path.Combine(args[0], key + ".check"), summary + Environment.NewLine);
    Console.WriteLine(summary);
}

// Sample existing actions only. Running the planner again would consume random choices.
sealed class Track(Agent person, StreamWriter output)
{
    public Agent Person => person;
    Act? current;
    double start, originX, originZ, x = person.X, z = person.Z, meters, moving, goalX, goalZ, saving, lastSample;
    string? nearer;
    static double Distance(double x, double z) => Math.Sqrt(x * x + z * z);
    static Act? Activity(Agent a) => a.Channels?.Posture ?? a.Action;
    static string Describe(Agent a)
    {
        var p = Activity(a);
        var path = p?.Waypoints is { Count: > 0 } way ? $"-> {way[0].X:F3},{way[0].Z:F3} end {way[^1].X:F2},{way[^1].Z:F2} n{way.Count}" : "";
        return $"{a.Id}({a.X:F3},{a.Z:F3}) {p?.Type} {p?.Next?.Label ?? p?.Next?.ObjectId ?? p?.Next?.PartnerId ?? p?.Next?.Type} {path} {p?.Stuck} {p?.Replans}";
    }
    public void Sample(World w, double now, StreamWriter stalls)
    {
        var act = Activity(person);
        var moved = Distance(person.X - x, person.Z - z);
        bool changed = start == 0 || act != current;
        // Attribute the final step to the walk that just ended.
        bool finalStep = current?.Type is "go" or "ride";
        if (finalStep) Add(moved);
        if (changed)
        {
            End(now, act?.Type ?? "idle");
            start = now; current = act;
            meters = moving = saving = 0;
            nearer = null;
            originX = x; originZ = z;
            if (act?.Waypoints is { Count: > 0 } way)
            {
                goalX = way[^1].X; goalZ = way[^1].Z;
                if (act.Next is { ObjectId: not null } next) FindNearer(w, next);
            }
            else { goalX = x; goalZ = z; }
        }
        if (!finalStep) Add(moved);
        x = person.X; z = person.Z;
        if (person.Life?.Walk is { } watch && (watch.Pressed >= 5 || watch.Lost >= 5) && now - lastSample >= 1)
        {
            lastSample = now;
            stalls.WriteLine($"{w.Clock.Day} {w.Clock.Minute:F2} {watch.Lost:F1}/{watch.Pressed:F1} {Describe(person)} | {string.Join(" | ", w.Agents.Where(a => a != person && Distance(a.X - x, a.Z - z) < 2).Select(Describe))}");
        }
    }
    void Add(double moved)
    {
        meters += moved;
        if (moved > .0001) moving += .45;
        x = person.X; z = person.Z;
    }
    // Straight-line screen only. These are candidates, not claims that the shorter path is open.
    void FindNearer(World w, Followup next)
    {
        var chosen = w.Objects.FirstOrDefault(o => o.Id == next.ObjectId);
        if (chosen == null) return;
        var fixture = ObjectActions.FixtureOf(chosen);
        var distance = Distance(chosen.UseX - x, chosen.UseZ - z);
        foreach (var other in w.Objects)
        {
            var improvement = distance - Distance(other.UseX - x, other.UseZ - z);
            if (improvement <= saving || other.Unreachable == true || other.Servings <= 0 ||
               ObjectActions.FixtureOf(other) != fixture || !Households.MayEnter(w, person, other) ||
               Headway.Avoids(w, person, other.Id) ||
               !ObjectActions.OffersFor(other).Any(o => o.Verb == next.Verb && o.Clip == next.Clip) ||
               ObjectActions.ReservedBy(w, other.Id, person.Id)) continue;
            saving = improvement;
            nearer = other.Id;
        }
    }
    public void End(double now, string after)
    {
        if (start == 0) return;
        var p = current;
        var n = p?.Next;
        var aim = n?.Aim ?? p?.Aim;
        var target = n?.ObjectId ?? n?.PartnerId ?? n?.HostHouseholdId ?? n?.WorkplaceId ?? aim?.WorkplaceId ?? aim?.Place ?? p?.ObjectId ?? p?.PartnerId ?? p?.WorkplaceId ?? p?.EventId;
        output.WriteLine($"{person.Id}\t{person.Role}\t{start:F2}\t{now:F2}\t{p?.Type ?? "idle"}\t{n?.Type}\t{target}\t{n?.Clip ?? p?.Clip}\t{n?.Label ?? p?.Label}\t{originX:F2}\t{originZ:F2}\t{x:F2}\t{z:F2}\t{meters:F2}\t{moving:F2}\t{Distance(x - goalX, z - goalZ):F2}\t{nearer}\t{saving:F2}\t{after}\t{n?.Verb ?? p?.Verb}");
    }
}

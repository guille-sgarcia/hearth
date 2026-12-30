using Hearth.Core.Sim;
using Hearth.Core.Building;
using Layout = Hearth.Core.Sim.Layout;
using Act = Hearth.Core.Sim.Action;
namespace Critic;
// cabs <seed from> <seed to>
static class Cabs
{
    static World Lane(int seed)
    {
        BuildLife.ResetPublished(); Occupy.SetWalkField(null);
        var w = Worlds.CreateLane(seed); Life.Ensure(w);
        foreach (var a in w.Agents) { Actions.CancelAction(w, a); a.Queue = null; }
        return w;
    }
    static void Put(Agent a, double x, double z, Act act)
    {
        (a.X, a.Z, a.Story) = (x, z, 0);
        Channels.Place(Channels.EnsureChannels(a), act, true); Channels.Mirror(a);
    }
    static bool Going(Agent a) => a.Action?.Type is "ride" || a.Action?.Type == "go" && a.Action.Next?.Type is "arrive" or "board";
    public static void Run(string[] args)
    {
        // Is anything solid in the strip the cabs now use?
        var w0 = Lane(1);
        int solid = 0; var where = new List<string>();
        for (var x = -44.0; x <= 138; x += .1) for (var z = -5.6; z <= -2.8; z += .1) if (Grid.BodyBlocked(x, z)) { solid++; if (where.Count < 12) where.Add($"{x:F1},{z:F1}"); }
        Console.WriteLine($"STRIP blocked points {solid} {string.Join(" ", where)}");
        var stops = Layout.STRUCTURES.Concat(HomePlots.Sites).Where(s => s.Kind == "house" && s.DoorX != null).Select(s => s.DoorX.Value).Concat(Workplaces.WORK_SITES.Select(s => s.DoorX)).Distinct().ToArray();
        var tally = new SortedDictionary<string, int[]>();
        for (int seed = int.Parse(args[0]); seed <= int.Parse(args[1]); seed++)
        {
            var r = new Random(seed);
            for (int n = 1; n <= 9; n++) foreach (var kind in new[] { "same", "both", "mixed", "arrive" }) foreach (var dt in new[] { .05, .15, .3 })
            {
                var w = Lane(seed); w.Clock.Minute = 300; w.Clock.TimeScale = Time.PACE_SCALE[3];
                var all = w.Agents.OrderBy(_ => r.Next()).ToArray(); var riders = all.Take(n).ToArray();
                foreach (var a in all.Skip(n)) (a.X, a.Z) = (20 + 1.5 * Array.IndexOf(all, a), 24);
                var stop = stops[r.Next(stops.Length)]; var site = Workplaces.WORK_SITES[r.Next(Workplaces.WORK_SITES.Count)];
                var setup = new List<string>();
                for (int i = 0; i < n; i++)
                {
                    var a = riders[i]; double x; CommuteAim aim;
                    if (kind == "same") { x = stop + (i - (n - 1) / 2.0) * 1.16; aim = CommuteAim.Work(site.Id); }
                    else if (kind == "both") { aim = CommuteAim.Work(site.Id); x = site.DoorX + (i % 2 == 0 ? -1 : 1) * (6 + i / 2 * 1.2 + r.NextDouble() * 3); }
                    else if (kind == "arrive") { aim = r.Next(2) == 0 ? CommuteAim.Work(site.Id) : CommuteAim.Home(); x = Math.Clamp((aim.Place == "home" ? Commute.HomeDoor(a).X : site.DoorX) + (r.Next(2) == 0 ? -1 : 1) * (4 + 1.25 * i), -40, 118); }
                    else { aim = r.Next(2) == 0 ? CommuteAim.Work(Workplaces.WORK_SITES[r.Next(Workplaces.WORK_SITES.Count)].Id) : CommuteAim.Home(); x = -38 + r.NextDouble() * 150; }
                    x = Math.Clamp(x, -40, 130);
                    for (int t = 0; t < 40 && riders.Take(i).Any(o => Math.Abs(o.X - x) < 1.1); t++) x += 1.2;
                    Put(a, x, StreetMap.LANE_Z, new Act { Type = "go", Waypoints = new(), Next = new() { Type = "board", Aim = aim } });
                    setup.Add($"{a.Id}@{x:F2}->{aim.Place}{aim.WorkplaceId}");
                }
                var solo = riders.ToDictionary(a => a, a => (dynamic)null);
                var done = new double[n]; var overlap = 0; var wall = 0; var outOfLane = 0; var meters = new double[n]; var ended = new string[n]; var straight = new double[n];
                var overlapWho = ""; var wallWho = "";
                for (int i = 0; i < n; i++) straight[i] = Math.Abs(riders[i].X - (riders[i].Action.Next.Aim.Place == "home" ? Commute.HomeDoor(riders[i]).X : Workplaces.WorkSiteById(riders[i].Action.Next.Aim.WorkplaceId).DoorX));
                int step = 0; var cap = (int)(400 / dt);
                for (; step < cap && riders.Any(Going); step++) for (int i = 0; i < n; i++)
                {
                    var a = riders[i]; if (!Going(a)) { continue; }
                    var (x, z) = (a.X, a.Z); var was = Bodies.BlockedByBody(w, a, x, z);
                    var wasWall = Grid.BodyBlocked(x, z, .1);
                    Actions.ProgressAction(w, a, dt, dt * Time.DEFAULT_TIMESCALE);
                    meters[i] += Kit.Hyp(a.X - x, a.Z - z); done[i] += dt;
                    if (!was && Bodies.BlockedByBody(w, a, a.X, a.Z)) { overlap++; if (overlapWho == "") overlapWho = $"{a.Id} {a.X:F2},{a.Z:F2} {Kit.Say(a.Action)}"; }
                    if (!wasWall && Grid.BodyBlocked(a.X, a.Z, .1)) { wall++; if (wallWho == "") wallWho = $"{a.Id} {a.X:F2},{a.Z:F2} {Kit.Say(a.Action)}"; }
                    if (a.Action?.Type == "ride" && Math.Abs(a.Z - StreetMap.LANE_Z) > 1.36) outOfLane++;
                    if (!Going(a)) ended[i] = Kit.Say(a.Action) + $" at {a.X:F1},{a.Z:F1}";
                }
                var bad = 0; var slow = 0; var notThere = 0; var slowMost = 0.0;
                for (int i = 0; i < n; i++)
                {
                    if (Going(riders[i])) { bad++; continue; }
                    var fair = straight[i] / 5.4 + 25; if (done[i] > fair + 20) slow++; slowMost = Math.Max(slowMost, done[i] - fair);
                    var aim = setup[i].Split("->")[1];
                    var there = aim == "home" ? Commute.AtHome(riders[i]) : Commute.AtWorkplace(riders[i], Workplaces.WorkSiteById(aim[4..]));
                    if (!there) notThere++;
                }
                var key = $"{kind} n={n} dt={dt}"; if (!tally.TryGetValue(key, out var c)) tally[key] = c = new int[8];
                c[0]++; if (bad > 0) c[1]++; if (notThere > 0) c[2]++; if (overlap > 0) c[3]++; if (wall > 0) c[4]++; if (slow > 0) c[5]++; if (outOfLane > 0) c[6]++;
                if (bad + notThere + overlap + wall > 0 && c[7]++ < 2)
                    Console.WriteLine($"BAD {key} seed {seed} unfinished {bad} notthere {notThere} overlap {overlap} [{overlapWho}] wall {wall} [{wallWho}] :: {string.Join(" ", setup)} :: {string.Join(" | ", ended)}");
            }
        }
        foreach (var (k, c) in tally) Console.WriteLine($"SUM {k} runs {c[0]} unfinished {c[1]} notthere {c[2]} overlap {c[3]} wall {c[4]} slow {c[5]} outoflane {c[6]}");
    }
}

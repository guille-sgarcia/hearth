using System.Reflection;
using Hearth.Core.Building;
using Hearth.Core.Sim;
using Act = Hearth.Core.Sim.Action;
static class Odd
{
    static readonly MethodInfo depart = typeof(Actions).GetMethod("Depart", BindingFlags.NonPublic | BindingFlags.Static)!;
    // As PlaySession.Control does it (Tab).
    static void Tab(World w, Agent next)
    {
        foreach (var a in w.Agents) if (a.Role == "player") { a.Role = "resident"; if (a.Action?.Type == "go" && a.Action.Next?.Type == "idle") a.Action = null; }
        if (next.Action?.Type == "go") Actions.CancelAction(w, next);
        next.Role = "player"; w.Control ??= new Control(); w.Control.WishX = w.Control.WishZ = 0;
    }
    public static void Run(int seed, int pace, int wanted, TextWriter o)
    {
        var rnd = new Random(seed * 31 + pace); var w = Worlds.CreateFurnishedLane(seed); w.Clock.TimeScale = Time.PACE_SCALE[pace];
        double motion = Time.SUBSTEP * w.Clock.TimeScale / 1.5; var look = new Watcher(w, $"{seed}/p{pace}/odd", o, false); int done = 0, calm = 0; var count = new SortedDictionary<string, int>();
        var follow = new List<(string Op, string Id, string Was, double X, double T, int Left)>();
        while (done < wanted && w.Clock.Day < 40)
        {
            if (w.Clock.TimeScale <= 0) w.Clock.TimeScale = Time.PACE_SCALE[pace];
            SimLoop.Simulate(w, Time.SUBSTEP); look.Look(motion);
            for (int i = follow.Count - 1; i >= 0; i--)
            {
                var f = follow[i]; if (f.Left > 0) { follow[i] = f with { Left = f.Left - 1 }; continue; }
                follow.RemoveAt(i); var a = w.Agents.FirstOrDefault(a => a.Id == f.Id); o.WriteLine($"AFTER\t{seed}\t{f.Op}\t{f.Was}\t=> {(a == null ? "gone" : G.Say(a))}");
            }
            if (--calm > 0) continue;
            var riders = w.Agents.Where(G.Rides).ToList(); if (riders.Count == 0 || rnd.Next(60 / pace) != 0) continue;
            var r = riders[rnd.Next(riders.Count)]; var others = w.Agents.Where(a => a != r).ToList(); var other = others[rnd.Next(others.Count)]; string op, res = ""; var was = G.Say(r); int before = look.Faults;
            switch (rnd.Next(11))
            {
                case 0: op = "stop"; Actions.StopAction(w, r); break;
                case 1: op = "tab, walk order"; Tab(w, r); res = Actions.QueueWalk(w, r, rnd.NextDouble() * 100 - 20, rnd.Next(2) == 0 ? -1.5 : 12, 0).Reason ?? ""; break;
                case 2: case 3:
                {
                    op = "tab, use order"; Tab(w, r); var things = w.Objects.Where(b => b.ChunkId == r.HomeChunkId).ToList(); if (things.Count == 0) goto case 0; var b = things[rnd.Next(things.Count)]; var offer = ObjectActions.OffersFor(b).FirstOrDefault(); if (offer == null) goto case 0;
                    res = b.Id + " " + (Actions.QueueUse(w, r, b.Id, offer.Id).Reason ?? "ok"); break;
                }
                case 4: op = "social to somebody"; Tab(w, r); res = Actions.OfferSocial(w, r, other.Id, "chat"); break;
                case 5: op = "social to the rider"; res = Actions.OfferSocial(w, other, r.Id, "chat"); break;
                case 6: op = "tab only"; Tab(w, r); break;
                case 7: if (w.Agents.Count < 9) goto case 0; op = "death"; Passing.Die(w, r); break;
                case 8: { op = "move house"; var homes = HomeHousing.Homes(w, r.HouseholdId!).Where(h => h.Reason == null).ToList(); if (homes.Count == 0) goto case 0; var h = homes[rnd.Next(homes.Count)]; res = h.Lot + " " + (HomeHousing.MoveHome(w, r.HouseholdId!, h.Lot).Reason ?? "ok"); break; }
                case 9: op = "save and open"; w = SaveFormat.LoadWorld(SaveFormat.SaveWorld(w, "x")); look.Sum(); look = new Watcher(w, $"{seed}/p{pace}/odd", o, false); r = w.Agents.First(a => a.Id == r.Id); break;
                default: op = "switch household"; HomeHousing.SwitchHousehold(w, r.HouseholdId!); break;
            }
            done++; count[op] = count.GetValueOrDefault(op) + 1; calm = rnd.Next(5, 120);
            var now = w.Agents.Contains(r) ? G.Say(r) : "gone"; o.WriteLine($"OP\t{seed}\t{G.At(w)}\t{op}\t{res}\t{was} => {now}"); follow.Add((op, r.Id, was, r.X, G.Now(w), 40));
        }
        look.Sum(); o.WriteLine($"ODD\t{seed}\tp{pace}\t{done} orders\t{string.Join(", ", count.Select(c => c.Key + " " + c.Value))}");
    }
    static World Quiet(int seed = 7)
    {
        BuildLife.ResetPublished(); Occupy.SetWalkField(null); var w = Worlds.CreateFurnishedLane(seed); w.Clock.Minute = 11 * 60; BuildLife.PublishHousehold(w);
        double x = 20; foreach (var a in w.Agents) { Actions.CancelAction(w, a); (a.X, a.Z, a.Story) = (x, 16, 0); x += 1.2; a.ThinkAt = 1e9; if (a.Life != null) a.Life.Autonomy = "off"; }
        return w;
    }
    static void Drive(World w, Agent a, double seconds, double dt = .05) { for (double t = 0; t < seconds; t += dt) Actions.ProgressAction(w, a, dt, dt * 1.5); }
    static Agent Ride(World w, double x = -5, string to = "press", double seconds = 5)
    {
        var a = w.Agents.First(a => a.Role == "player"); (a.X, a.Z, a.Story) = (x, -2.7, 0); depart.Invoke(null, new object[] { w, a, CommuteAim.Work(to), "ride" }); Drive(w, a, seconds + 1); return a;
    }
    /// <summary>One known state after the other, each told in a line.</summary>
    public static void Cases(TextWriter o)
    {
        void Tell(string name, Func<string> run) { string s; try { s = run(); } catch (Exception e) { s = "THREW " + (e.InnerException ?? e).ToString().Split('\n')[0] + " " + (e.InnerException ?? e).StackTrace?.Split('\n')[0]; } o.WriteLine($"CASE\t{name}\t{s}"); }
        Tell("plain ride", () => { var w = Quiet(); var a = Ride(w); return G.Say(a); });
        Tell("order for a thing somebody else has", () =>
        {
            var w = Quiet(); var a = Ride(w); var b = w.Objects.First(b => b.ChunkId == a.HomeChunkId && b.Kind == "bed"); var other = w.Agents.First(p => p != a); var s = G.Say(a); var offer = ObjectActions.OffersFor(b).First();
            var said = Actions.QueueUse(w, a, b.Id, offer.Id).Reason ?? "taken on"; var mid = G.Say(a); b.OccupantId = other.Id; Drive(w, a, 1); var one = G.Say(a); Drive(w, a, 4); return $"{s} -> order: {said} {mid} -> 1 s: {one} -> 5 s: {G.Say(a)}";
        });
        Tell("a list, then stop", () => { var w = Quiet(); var a = Ride(w); var s = G.Say(a); var said = Actions.QueueWalk(w, a, a.X, -1.5, 0).Reason ?? "ok"; var mid = G.Say(a); Drive(w, a, .1); var one = G.Say(a); Drive(w, a, 5); return $"{s} -> {said} {mid} -> {one} -> {G.Say(a)} queue {a.Queue?.Count} paused {a.Channels?.Paused.Count}"; });
        Tell("walk order to a place nobody can stand", () => { var w = Quiet(); var a = Ride(w); var s = G.Say(a); var said = Actions.QueueWalk(w, a, 300, 300, 0).Reason ?? "ok"; Drive(w, a, 1); return $"{s} -> {said} -> {G.Say(a)}"; });
        foreach (var len in new[] { 2.0, 4, 6, 8, 10, 12, 14, 16, 20 }) Tell($"short trip {len} m", () => { var w = Quiet(); var a = w.Agents.First(a => a.Role == "player"); (a.X, a.Z, a.Story) = (53.2 - len, -2.7, 0); depart.Invoke(null, new object[] { w, a, CommuteAim.Work("harbor"), "ride" }); var s = G.Say(a); double t = 0; bool rode = false; for (; t < 120 && a.Action != null && a.Action.Type != "linger"; t += .05) { Actions.ProgressAction(w, a, .05, .075); rode |= G.Rides(a); } return $"{s} -> {(rode ? "by car" : "on foot")}, {t:0.0} s, {G.Say(a)}"; });
        foreach (var site in Workplaces.WORK_SITES) foreach (var from in new[] { -29.0, -12.5, 30 }) Tell($"from {from} to {site.Id}", () => { var w = Quiet(); var a = w.Agents.First(a => a.Role == "player"); (a.X, a.Z, a.Story) = (from, -2.7, 0); depart.Invoke(null, new object[] { w, a, CommuteAim.Work(site.Id), "ride" }); double t = 0, ride = 0; for (; t < 200 && a.Action != null && a.Action.Type is not ("linger" or "shift"); t += .05) { Actions.ProgressAction(w, a, .05, .075); if (G.Rides(a)) ride += .05; } return $"ride {ride:0.0} s, all {t:0.0} s, {(Commute.AtWorkplace(a, site) ? "there" : "NOT THERE")} {G.Say(a)}"; });
        // Every house: walk out to the kerb, ride to work and home again.
        foreach (var who in Quiet().Agents.Select(a => a.Id).ToList()) Tell($"{who}: from home to work and home again", () =>
        {
            var w = Quiet(); var a = w.Agents.First(a => a.Id == who); var door = Commute.HomeDoor(a); (a.X, a.Z, a.Story) = (door.X, door.Z, 0); double T(CommuteAim aim, Func<bool> there) { depart.Invoke(null, new object[] { w, a, aim, "ride" }); double t = 0; for (; t < 300 && !there(); t += .05) { Actions.ProgressAction(w, a, .05, .075); if (a.Action == null && !there()) return -t; } return t; }
            var site = Workplaces.WORK_SITES[6]; var out1 = T(CommuteAim.Work(site.Id), () => Commute.AtWorkplace(a, site)); var s = G.Say(a); Actions.CancelAction(w, a); var home = T(CommuteAim.Home(), () => Commute.AtHome(a)); return $"{a.HomeChunkId} out {out1:0.0} s ({s}), home {home:0.0} s ({G.Say(a)})";
        });
    }
}

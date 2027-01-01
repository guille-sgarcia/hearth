using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Building;
using Hearth.Core.Sim;
using Xunit;
using Xunit.Abstractions;
using static Hearth.Core.Tests.Sim.RideStopTests;
using Act = Hearth.Core.Sim.Action;

namespace Hearth.Core.Tests.Sim;

/// <summary>What the review of the first cars that kept to the road found (f488efa9), each fault with a test of its own.</summary>
[Collection("Walk field")]
public class CarMannersTests : IDisposable
{
    readonly ITestOutputHelper _log;
    public CarMannersTests(ITestOutputHelper log) { _log = log; BuildLife.ResetPublished(); }

    public void Dispose()
    {
        BuildLife.ResetPublished();
        Occupy.SetWalkField(null);
    }

    static void Put(Agent a, Act act)
    {
        Channels.Place(Channels.EnsureChannels(a), act, true);
        Channels.Mirror(a);
    }

    static double Apart(Agent a, double x, double z) => Math.Sqrt((a.X - x) * (a.X - x) + (a.Z - z) * (a.Z - z));

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void AChatOnTheWayNeverThrowsARiderIntoAnotherCar(int pace)
    {
        // Everybody sent out at once; every few seconds somebody who rides is told to talk to somebody.
        int chats = 0, left = 0, again = 0;
        for (var seed = 1; seed <= 4; seed++)
        {
            BuildLife.ResetPublished();
            var w = Worlds.CreateLane(seed);
            w.Clock.Minute = 7 * 60;
            w.Clock.TimeScale = Time.PACE_SCALE[pace];
            SimLoop.Simulate(w, Time.SUBSTEP);
            foreach (var a in w.Agents)
                if (Commute.Schedule(w, a) is { } job) Actions.Travel(w, a, CommuteAim.Work(job.Site.Id));
            var out_ = new HashSet<Agent>();
            var turn = seed;
            var reach = pace == 1 ? 1.2 : 2.6;
            for (var t = 0; t < 60 / Time.SUBSTEP / pace; t++)
            {
                if (t % 60 == 59 && w.Agents.Where(Rides).ToList() is { Count: > 0 } riding)
                {
                    var who = riding[turn++ % riding.Count];
                    var with = w.Agents.Where(a => a != who && !Rides(a)).OrderBy(a => Apart(a, who.X, who.Z)).FirstOrDefault();
                    if (with != null) { Actions.OfferSocial(w, who, with.Id, "chat"); chats++; }
                    if (!Rides(who)) { left++; out_.Add(who); }
                }
                var was = w.Agents.Select(a => (a.X, a.Z, Ride: Rides(a))).ToArray();
                SimLoop.Simulate(w, Time.SUBSTEP);
                for (var i = 0; i < was.Length; i++)
                {
                    var a = w.Agents[i];
                    if (!was[i].Ride && Rides(a) && out_.Remove(a)) again++;
                    // (Getting in and out is a step over the kerb. Nobody gets further than that but by driving.)
                    var most = was[i].Ride && Rides(a) ? reach : 4.2;
                    Assert.True(Apart(a, was[i].X, was[i].Z) < most, $"seed {seed}, {t * Time.SUBSTEP:0.0} s: {a.Id} from {was[i].X:0.0}, {was[i].Z:0.0} to {a.X:0.0}, {a.Z:0.0}, {a.Action?.Type}");
                    if (Rides(a)) OnTheRoad(Car(a), a.Id);
                }
                var riders = w.Agents.Where(Rides).ToList();
                for (var i = 0; i < riders.Count; i++)
                    for (var k = 0; k < i; k++)
                        Assert.False(Road.TooNear(Car(riders[i]), Car(riders[k]), 0, 0), $"seed {seed}, {t * Time.SUBSTEP:0.0} s: {riders[i].Id} in {riders[k].Id} at {riders[i].X:0.0}, {riders[i].Z:0.0}, {riders[i].Yaw:0.00}, {riders[i].Action?.Type} {riders[i].Action?.Stage} {riders[i].Action?.Along:0.00}; the other at {riders[k].X:0.00}, {riders[k].Z:0.00}, {riders[k].Yaw:0.00}, {riders[k].Action?.Type} {riders[k].Action?.Stage} {riders[k].Action?.Along:0.00}");
            }
        }
        _log.WriteLine($"pace {pace}: {chats} chats asked for, {left} left their car for one, {again} rode again");
        Assert.True(left >= 4, $"only {left} left a car");
    }

    [Fact]
    public void WhoeverLeftTheirCarForAChatHasItFirstAndThenTakesAnother()
    {
        var w = Lane();
        var (rider, friend) = (w.Agents.Single(a => a.Role == "player"), w.Agents.First(a => a.Role != "player"));
        Hail(w, rider, 0, true, CommuteAim.Work("harbor"));
        for (var t = 0.0; t < 3; t += .05) Actions.ProgressAction(w, rider, .05, .075);
        Assert.True(Rides(rider));
        (friend.X, friend.Z) = (rider.X + 6, Road.WaitZ(true) + .3);
        Put(friend, new Act { Type = "linger", Remaining = 500, Label = "Here" });
        Actions.OfferSocial(w, rider, friend.Id, "chat");
        Assert.False(Rides(rider));
        double talked = 0, most = 0;
        var rode = false;
        for (var t = 0.0; t < 120 && !(rode && !Rides(rider)); t += .05)
        {
            var (x, z, ride) = (rider.X, rider.Z, Rides(rider));
            Actions.ProgressAction(w, rider, .05, .075);
            foreach (var g in SocialModel.TickConversations(w, .075)) Actions.FinishSocial(w, g);
            if (Channels.LiveTalk(rider) != null) { talked += .05; Assert.False(Rides(rider), "a car under somebody who talks"); }
            if (ride && Rides(rider)) most = Math.Max(most, Apart(rider, x, z));
            else Assert.True(Apart(rider, x, z) < 2, $"{Apart(rider, x, z):0.0} m in a step");
            rode |= Rides(rider);
        }
        Assert.True(talked > 2, $"talked {talked:0.0} s");
        Assert.True(rode, "never went on");
        Assert.True(most < .4, $"{most:0.00} m in a step");
    }

    [Fact]
    public void APlayerWhoRidesKeepsTheTownsPaceAndHoldsNobodyUp()
    {
        // Anywhere but to work they were driven in real time, whatever the pace, with everybody else behind them.
        double Took(int pace)
        {
            BuildLife.ResetPublished();
            var w = Worlds.CreateLane(7);
            Life.Ensure(w);
            w.Clock.Minute = 11 * 60;
            w.Clock.TimeScale = Time.PACE_SCALE[pace];
            var me = w.Agents.Single(a => a.Role == "player");
            Autonomy.Set(w, me, "off");
            Actions.CancelAction(w, me);
            Hail(w, me, 112, true, CommuteAim.Home());
            SimLoop.Simulate(w, Time.SUBSTEP);
            Assert.True(Rides(me));
            var from = w.Clock.Minute;
            while (Rides(me) && w.Clock.Minute < from + 300) SimLoop.Simulate(w, Time.SUBSTEP);
            return w.Clock.Minute - from;
        }
        var (slow, fast) = (Took(1), Took(3));
        _log.WriteLine($"{slow:0.0} min at the first pace, {fast:0.0} at the third");
        Assert.True(fast < slow * 1.4 + 3, $"{fast:0} minutes at the third pace, {slow:0} at the first");
    }

    [Theory]
    [InlineData(.05)]
    [InlineData(.3)]
    public void NobodyOnFootGoesThroughACarThatDrives(double dt)
    {
        // Across the road and along it, at every moment of a car going by, and at either end of a ride where it turns.
        var ways = new (double X, double Z, double ToX, double ToZ)[]
        {
            (32, -2.4, 32, -10.2), (32, -10.2, 32, -2.4), (40, -4.2, 20, -4.2), (20, -4.2, 40, -4.2), (26, -2.6, 38, -5.6), (38, -2.6, 26, -5.6),
            (10, -2.4, 10, -10.2), (12, -10.2, 12, -2.4), (6, -4.2, 16, -4.2), (16, -5.6, 6, -4.2), (38, -5.4, 26, -2.6), (13, -6.3, 8, -2.6),
        };
        double deepest = 0;
        var at = "";
        var touched = 0;
        foreach (var north in new[] { true, false })
        foreach (var way in ways)
        for (var lead = 0.0; lead < 9; lead += .45)
        {
            var w = Lane();
            var (rider, walker) = (w.Agents[0], w.Agents[1]);
            (walker.X, walker.Z) = (way.X, way.Z);
            Hail(w, rider, 10, north, CommuteAim.Work("harbor"));
            var inside = false;
            for (var t = 0.0; t < 20; t += dt)
            {
                Actions.ProgressAction(w, rider, dt, dt * 1.5);
                if (t >= lead && t < lead + dt) Put(walker, new Act { Type = "go", Waypoints = new() { new(way.ToX, way.ToZ, 0) }, Next = Followup.Idle(), Stuck = 0 });
                if (t >= lead) Actions.ProgressAction(w, walker, dt, dt * 1.5);
                if (!Rides(rider)) continue;
                var car = Car(rider);
                double dx = walker.X - car.X, dz = walker.Z - car.Z;
                var deep = Math.Min(Road.HALF_LENGTH - Math.Abs(dx * car.Hx + dz * car.Hz), Road.HALF_WIDTH - Math.Abs(dx * car.Hz - dz * car.Hx));
                if (deep > deepest) (deepest, at) = (deep, $"{way} north {north} lead {lead:0.0} t {t:0.0}: walker {walker.X:0.00}, {walker.Z:0.00}, car {car.X:0.00}, {car.Z:0.00}, {rider.Action!.Speed:0.0} m/s");
                inside |= deep > .02;
            }
            if (inside) touched++;
        }
        _log.WriteLine($"step {dt}: {touched} of {2 * ways.Length * 20} touched, deepest {deepest:0.00} m; {at}");
        Assert.True(deepest < .05, $"{touched} times, {deepest:0.00} m deep; {at}");
    }

    [Fact]
    public void OfTwoThatTurnRoundOppositeEachOtherOneGoesFirst()
    {
        double worst = 0;
        var at = "";
        // Both away from the kerb, each over to the other's side.
        for (var off = -8.0; off <= 8; off += .5)
            foreach (var lag in new[] { 0, .05, .5 })
                Run($"away, {off:0.0} apart, {lag:0.00} s later", 90, true, double.NaN, 90 + off, false, double.NaN, lag);
        // Both come to turn round at their doors.
        for (var off = -14.0; off <= 14; off += 1)
            for (var lag = 0.0; lag <= 2; lag += .5)
                Run($"home, {off:0.0} apart, {lag:0.0} s later", 20, true, 60, 100 + off, false, 60 + off, lag);
        _log.WriteLine($"longest stand {worst:0.0} s: {at}");
        Assert.True(worst < 8, $"stood {worst:0.0} s: {at}");

        void Run(string what, double x0, bool n0, double to0, double x1, bool n1, double to1, double lag)
        {
            var w = Lane();
            var two = new[] { w.Agents[0], w.Agents[1] };
            // (Away: they get in as people do, and may have to go a few steps along the kerb for it.)
            if (double.IsNaN(to0))
            {
                Hail(w, two[0], x0, n0, CommuteAim.Work("harbor"));
                Hail(w, two[1], x1, n1, CommuteAim.Work("kiln-market"));
            }
            else
            {
                Ride(two[0], x0, n0, to0);
                Ride(two[1], x1, n1, to1);
            }
            bool On(Agent a) => Rides(a) || a.Action?.Next?.Type == "board";
            var stood = new double[2];
            var moved = new bool[2];
            for (var t = 0.0; t < 90 && two.Any(On); t += .05)
            {
                for (var i = 0; i < 2; i++)
                {
                    if (i == 1 && t < lag || two[i].Action == null) continue;
                    var (x, z) = (two[i].X, two[i].Z);
                    Actions.ProgressAction(w, two[i], .05, .075);
                    if (!Rides(two[i])) continue;
                    OnTheRoad(Car(two[i]), what);
                    stood[i] = Apart(two[i], x, z) < 1e-4 ? stood[i] + .05 : 0;
                    if (stood[i] > worst) (worst, at) = (stood[i], $"{what}: {two[i].X:0.0}, {two[i].Z:0.0} along {two[i].Action!.Along:0.0}, the other {two[1 - i].X:0.0}, {two[1 - i].Z:0.0} {two[1 - i].Action?.Type}/{two[1 - i].Action?.Next?.Type}");
                }
                if (Rides(two[0]) && Rides(two[1])) Assert.False(Road.TooNear(Car(two[0]), Car(two[1]), .1, .05), $"{what}: in each other at {t:0.0} s");
            }
            Assert.False(two.Any(Rides), $"{what}: still on the way");
        }
    }

    /// <summary>Standing at the kerb in a car that is about to go to another kerb (the far side from where its lane is, if to is behind it).</summary>
    internal static void Ride(Agent a, double x, bool north, double to)
    {
        var toNorth = north;
        // (To the kerb that makes them turn round, at one end or the other.)
        if (north == to > x) toNorth = !north;
        var route = new Road.Route(x, north, to, toNorth);
        Assert.True(route.Fits);
        Put(a, new Act
        {
            Type = "ride", Waypoints = new() { new(x, Road.StandZ(north)), new(to, Road.StandZ(toNorth)) },
            Aim = CommuteAim.Work("harbor"), Stuck = 0, Along = 0, Speed = 0,
        });
        var pose = route.At(0);
        (a.X, a.Z, a.Yaw, a.Story) = (pose.X, pose.Z, pose.Yaw, 0);
    }

    [Fact]
    public void NoCarIsMadeOnTopOfAnotherAtAFullKerb()
    {
        for (var standing = 3; standing <= 7; standing++)
        {
            var w = Lane();
            for (var i = 0; i < standing; i++) Ride(w.Agents[i], 50 + (i - (standing - 1) / 2.0) * 3.45, true, 100);
            var last = w.Agents[standing];
            Hail(w, last, 50, true, CommuteAim.Work("orchard-rows"));
            for (var t = 0.0; t < 60 && !Rides(last); t += .05) Actions.ProgressAction(w, last, .05, .075);
            Assert.True(Rides(last), $"{standing} cars: no car for the next");
            for (var i = 0; i < standing; i++) Assert.False(Road.TooNear(Car(last), Car(w.Agents[i]), .1, .05), $"{standing} cars: on top of one at {last.X:0.0}");
        }
    }

    static double Deep(CarPose car, Agent who)
    {
        double dx = who.X - car.X, dz = who.Z - car.Z;
        return Math.Min(Road.HALF_LENGTH - Math.Abs(dx * car.Hx + dz * car.Hz), Road.HALF_WIDTH - Math.Abs(dx * car.Hz - dz * car.Hx));
    }

    /// <summary>The outline of a car as it is modelled: for every few centimetres along it how far out it reaches, without its mirrors and with them.</summary>
    static List<(double Out, double Along, bool Mirror)> Drawn(string stem, out double axle)
    {
        var folder = AppContext.BaseDirectory;
        while (folder != null && !System.IO.File.Exists(System.IO.Path.Combine(folder, "src/building/assets", stem + ".glb"))) folder = System.IO.Path.GetDirectoryName(folder);
        Assert.NotNull(folder);
        var bytes = System.IO.File.ReadAllBytes(System.IO.Path.Combine(folder!, "src/building/assets", stem + ".glb"));
        var head = BitConverter.ToInt32(bytes, 12);
        using var doc = System.Text.Json.JsonDocument.Parse(bytes.AsMemory(20, head));
        var root = doc.RootElement;
        var widest = new Dictionary<(int, bool), (double Out, double Along)>();
        axle = 0;
        foreach (var node in root.GetProperty("nodes").EnumerateArray())
        {
            if (!node.TryGetProperty("mesh", out var mesh)) continue;
            var at = node.TryGetProperty("translation", out var t) ? t.EnumerateArray().Select(v => v.GetDouble()).ToArray() : new double[3];
            if (node.GetProperty("name").GetString() == "FrontL") axle = at[2];
            foreach (var part in root.GetProperty("meshes")[mesh.GetInt32()].GetProperty("primitives").EnumerateArray())
            {
                var points = root.GetProperty("accessors")[part.GetProperty("attributes").GetProperty("POSITION").GetInt32()];
                var view = root.GetProperty("bufferViews")[points.GetProperty("bufferView").GetInt32()];
                int Of(System.Text.Json.JsonElement e, string name) => e.TryGetProperty(name, out var v) ? v.GetInt32() : 0;
                var start = 28 + head + Of(view, "byteOffset") + Of(points, "byteOffset");
                for (var i = 0; i < points.GetProperty("count").GetInt32(); i++)
                {
                    double On(int axis) => at[axis] + BitConverter.ToSingle(bytes, start + 12 * i + 4 * axis);
                    var (x, y, z) = (Math.Abs(On(0)), On(1), On(2));
                    // (Nothing but the mirrors is that far out that high up.)
                    var key = ((int)Math.Round(z / .04), y > .9);
                    if (!widest.TryGetValue(key, out var was) || x > was.Out) widest[key] = (x, z);
                }
            }
        }
        return widest.Select(p => (p.Value.Out, p.Value.Along, p.Key.Item2)).ToList();
    }

    [Theory]
    [InlineData("town-cab")]
    [InlineData("town-patrol")]
    public void TheCarThatIsDrawnKeepsOffTheKerbsAndOffTheCarsItGoesBy(string stem)
    {
        var car = Drawn(stem, out var axle);
        Assert.Equal(Road.AXLE, axle, 2);
        double wide = car.Max(p => p.Out), body = car.Where(p => !p.Mirror).Max(p => p.Out), far = car.Max(p => Math.Abs(p.Along));
        // One that drives goes by one that stands, and by one that comes the other way, mirror by mirror.
        Assert.True(wide > body, "the mirrors were not found");
        Assert.True(Math.Abs(Road.StandZ(true) - Road.DriveZ(true)) > 2 * wide + .05, $"{wide:0.000} m to a mirror");
        Assert.True(Math.Abs(Road.DriveZ(true) - Road.DriveZ(false)) > 2 * wide + .05, $"{wide:0.000} m to a mirror");
        var over = -9.0;
        var at = "";
        foreach (var (from, n0, to, n1) in new[] { (10.0, true, 60.0, true), (60.0, false, 10.0, false), (60.0, true, 10.0, true), (10.0, false, 60.0, false), (10.0, true, 60.0, false), (60.0, false, 10.0, true) })
        {
            var route = new Road.Route(from, n0, to, n1);
            Assert.True(route.Fits);
            for (var s = 0.0; s < route.Length + .05; s += .05)
            {
                var pose = route.At(s);
                foreach (var (out_, along, _) in car)
                    foreach (var side in new[] { -1, 1 })
                    {
                        var z = pose.Z + along * pose.Hz - side * out_ * pose.Hx;
                        var past = Math.Max(z - Road.NORTH_KERB, Road.SOUTH_KERB - z);
                        if (past > over) (over, at) = (past, $"{from:0} to {to:0} at {s:0.0}");
                    }
            }
        }
        _log.WriteLine($"{stem}: {wide:0.000} to a mirror, {body:0.000} without, {far:0.000} to a bumper; nearest to a kerb {-over:0.000} ({at})");
        Assert.True(over < 0, $"{over:0.000} m over a kerb, {at}");
    }

    static void Away(Agent a, double x, bool north, double to, bool toNorth)
    {
        var route = new Road.Route(x, north, to, toNorth);
        Assert.True(route.Fits);
        Put(a, new Act
        {
            Type = "ride", Waypoints = new() { new(x, Road.StandZ(north)), new(to, Road.StandZ(toNorth)) },
            Aim = CommuteAim.Work("harbor"), Stuck = 0, Along = 0, Speed = 0,
        });
        var pose = route.At(0);
        (a.X, a.Z, a.Yaw, a.Story) = (pose.X, pose.Z, pose.Yaw, 0);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void TwoWhoChatAtTheKerbHoldNoCarUp(bool from, bool to)
    {
        // Seed 219: a car waited 19.8 s beside two people who had gone to the kerb for it.
        double Took(double? x, bool north)
        {
            var w = Lane();
            var (rider, a, b) = (w.Agents[0], w.Agents[1], w.Agents[2]);
            Away(rider, from ? 20 : 70, from, from ? 70 : 20, to);
            if (x is { } there)
            {
                (a.X, a.Z, b.X, b.Z) = (there - .45, Road.WaitZ(north), there + .45, Road.WaitZ(north));
                Put(a, new Act { Type = "talk", PartnerId = b.Id, Remaining = 600 });
                Put(b, new Act { Type = "talk", PartnerId = a.Id, Remaining = 600 });
            }
            var t = 0.0;
            for (; t < 60 && Rides(rider) && rider.Action!.Stage != "out"; t += .05) Actions.ProgressAction(w, rider, .05, .075);
            return t;
        }
        var free = Took(null, true);
        foreach (var (end, north) in new[] { (from ? 20.0 : 70.0, from), (from ? 70.0 : 20.0, to) })
            for (var off = -12.0; off <= 12; off += .5)
                Assert.True(Took(end + off, north) < free + .11, $"{off:0.0} m from {end:0}, {(north ? "north" : "south")}: {Took(end + off, north):0.0} s, {free:0.0} with nobody there");
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(.9, .2)]
    [InlineData(-1.5, 0)]
    [InlineData(0, .7)]
    public void NoCarIsMadeOnTopOfSomebody(double dx, double dz)
    {
        foreach (var north in new[] { true, false })
        {
            var w = Lane();
            var (rider, body) = (w.Agents[0], w.Agents[1]);
            (body.X, body.Z, body.Story) = (50 + dx, Road.StandZ(north) + (north ? dz : -dz), 0);
            Hail(w, rider, 50, north, CommuteAim.Work("harbor"));
            for (var t = 0.0; t < 30 && !Rides(rider); t += .05) Actions.ProgressAction(w, rider, .05, .075);
            Assert.True(Rides(rider), "no car");
            Assert.True(Road.Distance(Car(rider), body.X, body.Z) >= Actions.BODY_GAP, $"{Road.Distance(Car(rider), body.X, body.Z):0.00} m from them, at {rider.X:0.0}");
            Assert.True(Math.Abs(rider.X - 50) < 6, $"a car only at {rider.X:0.0}");
        }
    }

    [Fact]
    public void AnOldRideJoinsTheRoadWhereNobodyStands()
    {
        var w = Lane();
        var (rider, body) = (w.Agents[0], w.Agents[1]);
        (rider.X, rider.Z, rider.Story) = (32, -4.2, 0);
        Put(rider, new Act { Type = "ride", Waypoints = new() { new(Workplaces.WorkSiteById("harbor")!.DoorX, -4.2) }, Aim = CommuteAim.Work("harbor") });
        (body.X, body.Z, body.Story) = (32, Road.DriveZ(true), 0);
        w = SaveFormat.LoadWorld(SaveFormat.SaveWorld(w, "2027-01-01T00:00:00Z"));
        (rider, body) = (w.Agents[0], w.Agents[1]);
        Assert.True(Rides(rider));
        Assert.True(Road.Distance(Car(rider), body.X, body.Z) >= Actions.BODY_GAP, $"on top of them at {rider.X:0.0}, {rider.Z:0.0}");
    }

    public static readonly Dictionary<string, Action<Act>> Wrong = new()
    {
        ["as it was"] = _ => { },
        ["backwards"] = r => r.Speed = -1,
        ["too fast"] = r => r.Speed = 50,
        ["before its start"] = r => r.Along = -2,
        ["past its end"] = r => r.Along = 500,
        ["three ends"] = r => r.Waypoints = new(r.Waypoints!) { new(60, -4) },
        ["one end"] = r => r.Waypoints = new() { r.Waypoints![0] },
        ["an end off the road"] = r => r.Waypoints = new() { r.Waypoints![0], new(300, r.Waypoints[1].Z) },
        ["ends too near"] = r => { r.Waypoints = new() { r.Waypoints![0], new(r.Waypoints[0].X + 2, r.Waypoints[1].Z) }; r.Along = .1; },
        ["a stage before it began"] = r => (r.Stage, r.StageTime) = ("in", -1),
        ["a stage that never ends"] = r => (r.Stage, r.StageTime) = ("in", 99),
    };
    public static IEnumerable<object[]> Wrongs => Wrong.Keys.Select(k => new object[] { k });

    [Theory]
    [MemberData(nameof(Wrongs))]
    public void ASavedRideWithWrongNumbersIsLetGoOf(string what)
    {
        var w = Lane();
        var rider = w.Agents[0];
        Hail(w, rider, 10, true, CommuteAim.Work("harbor"));
        for (var t = 0.0; t < 5; t += .05) Actions.ProgressAction(w, rider, .05, .075);
        Assert.True(Rides(rider) && rider.Action!.Along > 1 && rider.Action.Stage == null);
        // (The same one in both places, as the game has it.)
        Assert.Same(rider.Action, rider.Channels!.Posture);
        Wrong[what](rider.Action!);
        var (along, speed) = (rider.Action!.Along, rider.Action.Speed);
        var back = SaveFormat.LoadWorld(SaveFormat.SaveWorld(w, "2027-01-01T00:00:00Z")).Agents[0];
        if (what != "as it was") { Assert.False(Rides(back), $"rides on, {what}"); Assert.Null(back.Channels?.Posture); return; }
        Assert.True(Rides(back));
        Assert.Equal((along, speed), (back.Action!.Along, back.Action.Speed));
    }

    [Theory]
    [InlineData(301)]
    [InlineData(303)]
    [InlineData(305)]
    public void WhoeverRidesInWinterIsThereWhenWorkBegins(int seed)
    {
        // Seed 303, day 23: Soren came 9.3 minutes after opening.
        var w = Worlds.CreateLane(seed);
        w.Clock.TimeScale = Time.PACE_SCALE[3];
        w.Clock.Day += 3 * (int)Seasons.SeasonDaysOf(w);
        var (first, trail) = (w.Clock.Day, new Dictionary<string, List<string>>());
        var late = new List<string>();
        var (came, rode) = (new HashSet<string>(), new HashSet<string>());
        while (w.Clock.Day < first + 7)
        {
            SimLoop.Simulate(w, Time.SUBSTEP);
            foreach (var a in w.Agents)
            {
                if (a.Role == "player" || Commute.Schedule(w, a) is not { } job || !Town.WorkDay(job.Site.CareerId, w.Clock.Day)) continue;
                if (w.Clock.Minute < job.Start - 200 || w.Clock.Minute > job.Start + 90) continue;
                var key = $"{a.Id} day {w.Clock.Day}";
                if (came.Contains(key)) continue;
                if (!trail.TryGetValue(key, out var way)) trail[key] = way = new();
                var act = a.Action;
                var now = $"{act?.Type}/{act?.Next?.Type}/{act?.Next?.By}/{act?.Label ?? act?.Next?.Label ?? act?.Clip ?? act?.Stage}{(Channels.LiveTalk(a) != null ? " talks" : "")}{(Rides(a) && act!.Speed < .05 ? " stands" : "")}";
                if (way.Count == 0 || !way[^1].EndsWith(" " + now, StringComparison.Ordinal)) way.Add($"{w.Clock.Minute - job.Start:0.0} ({a.X:0.0}, {a.Z:0.0}, {a.Story ?? 0}) {now}");
                if (Rides(a)) rode.Add(key);
                if (!Commute.AtWorkplace(a, job.Site)) continue;
                came.Add(key);
                if (rode.Contains(key) && w.Clock.Minute - job.Start > .3) late.Add($"{key} by {w.Clock.Minute - job.Start:0.0}, {Weathers.WeatherOf(w).Kind}:\n    {string.Join("\n    ", way.TakeLast(40))}");
            }
        }
        _log.WriteLine($"{came.Count} came, {rode.Count} of them by car; late: {string.Join("\n", late)}");
        Assert.True(rode.Count > 10, $"only {rode.Count} rode");
        Assert.True(late.Count == 0, string.Join("\n", late));
    }

    [Theory]
    [InlineData(.05)]
    [InlineData(.3)]
    public void TheCarStandsWhileTheyGetInAndOut(double dt)
    {
        var w = Lane();
        var rider = w.Agents[0];
        Hail(w, rider, 10, true, CommuteAim.Work("harbor"));
        var stands = new Dictionary<string, double> { ["in"] = 0, ["out"] = 0 };
        var order = new List<string>();
        for (var t = 0.0; t < 60; t += dt)
        {
            var (x, z, was) = (rider.X, rider.Z, Rides(rider) ? rider.Action!.Stage ?? "drives" : "on foot");
            Actions.ProgressAction(w, rider, dt, dt * 1.5);
            var now = Rides(rider) ? rider.Action!.Stage ?? "drives" : "on foot";
            if (order.Count == 0 || order[^1] != now) order.Add(now);
            if (now == was && stands.ContainsKey(now)) { stands[now] += dt; Assert.Equal(0, Apart(rider, x, z), 9); }
            if (order.Count > 3 && now == "on foot") break;
        }
        Assert.Equal(new[] { "in", "drives", "out", "on foot" }, order.SkipWhile(s => s == "on foot"));
        Assert.Equal(Actions.GET_IN, stands["in"], dt + .01);
        Assert.Equal(Actions.GET_OUT, stands["out"], dt + .01);
    }

    [Theory]
    [InlineData("in")]
    [InlineData("out")]
    public void GettingInOrOutGoesOnFromASave(string stage)
    {
        var w = Lane();
        var rider = w.Agents[0];
        Hail(w, rider, 10, true, CommuteAim.Work("harbor"));
        for (var t = 0.0; t < 60 && !(Rides(rider) && rider.Action!.Stage == stage && rider.Action.StageTime > .5); t += .05) Actions.ProgressAction(w, rider, .05, .075);
        var (x, z, time) = (rider.X, rider.Z, rider.Action!.StageTime);
        var back = SaveFormat.LoadWorld(SaveFormat.SaveWorld(w, "2027-01-01T00:00:00Z"));
        rider = back.Agents[0];
        Assert.True(Rides(rider));
        Assert.Equal((stage, time), (rider.Action!.Stage, rider.Action.StageTime));
        Assert.True(Apart(rider, x, z) < 1e-9);
        var site = Workplaces.WorkSiteById("harbor")!;
        for (var t = 0.0; t < 60 && !Commute.AtWorkplace(rider, site); t += .05) Actions.ProgressAction(back, rider, .05, .075);
        Assert.True(Commute.AtWorkplace(rider, site), $"at {rider.X:0.0}, {rider.Z:0.0}");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ACarWhosePlaceIsTakenPullsInFurtherAlong(bool from)
    {
        var w = Lane();
        var (rider, other) = (w.Agents[0], w.Agents[1]);
        var site = Workplaces.WorkSiteById("harbor")!;
        Hail(w, rider, from ? 10 : 100, from, CommuteAim.Work("harbor"));
        for (var t = 0.0; t < 3 && !Rides(rider); t += .05) Actions.ProgressAction(w, rider, .05, .075);
        Assert.True(Rides(rider));
        // Somebody's car stands where this one is to stop, and stays there.
        var stop = rider.Action!.Waypoints![1];
        Ride(other, stop.X, Road.North(stop.Z), Road.North(stop.Z) ? 110 : -30);
        double stood = 0, longest = 0;
        for (var t = 0.0; t < 90 && Rides(rider); t += .05)
        {
            var (x, z) = (rider.X, rider.Z);
            Actions.ProgressAction(w, rider, .05, .075);
            if (!Rides(rider)) break;
            stood = Apart(rider, x, z) < 1e-4 ? stood + .05 : 0;
            longest = Math.Max(longest, stood);
            Assert.False(Road.TooNear(Car(rider), Car(other), .1, .05), $"into the one that stands, at {rider.X:0.0}");
        }
        _log.WriteLine($"meant to stop at {stop.X:0.0}, stood {longest:0.0} s, out at {rider.X:0.0}, {rider.Z:0.0}");
        Assert.False(Rides(rider));
        Assert.True(longest < 6, $"stood {longest:0.0} s behind it");
        Assert.True(Math.Abs(rider.X - stop.X) > 2 * Road.HALF_LENGTH, $"out at {rider.X:0.0}, where the other stands");
        for (var t = 0.0; t < 60 && !Commute.AtWorkplace(rider, site); t += .05) Actions.ProgressAction(w, rider, .05, .075);
        Assert.True(Commute.AtWorkplace(rider, site), $"at {rider.X:0.0}, {rider.Z:0.0}");
    }

    [Theory]
    [InlineData(26, -4.0, 38, -4.0)]
    [InlineData(38, -4.4, 26, -4.0)]
    [InlineData(32, -2.4, 32, -7.0)]
    [InlineData(31.4, -6.4, 32.3, -2.4)]
    public void AWayOnFootGoesRoundACarThatStands(double x, double z, double toX, double toZ)
    {
        var w = Lane();
        var (walker, other) = (w.Agents[0], w.Agents[1]);
        Ride(other, 32, true, 100);
        (walker.X, walker.Z, walker.Story) = (x, z, 0);
        _log.WriteLine($"{Actions.QueueWalk(w, walker, toX, toZ)}");
        // It is planned round it, not found out by walking into it.
        Assert.Equal("go", walker.Action?.Type);
        var (fx, fz, near) = (walker.X, walker.Z, 99.0);
        foreach (var p in walker.Action!.Waypoints!)
        {
            for (var k = 0; k <= 40; k++) near = Math.Min(near, Road.Distance(Car(other), fx + (p.X - fx) * k / 40, fz + (p.Z - fz) * k / 40));
            (fx, fz) = (p.X, p.Z);
        }
        double deepest = -9, took = 0;
        for (; took < 40 && Apart(walker, toX, toZ) > .5; took += .05)
        {
            Actions.ProgressAction(w, walker, .05, .075);
            deepest = Math.Max(deepest, Deep(Car(other), walker));
        }
        _log.WriteLine($"planned {near:0.00} m from it, {took:0.0} s, deepest {deepest:0.00}");
        Assert.True(near > .15, $"the way goes {near:0.00} m from the car");
        Assert.True(deepest < .02, $"{deepest:0.00} m into it");
        Assert.True(Apart(walker, toX, toZ) <= .5, $"only got to {walker.X:0.0}, {walker.Z:0.0}");
    }

    [Theory]
    [InlineData(2)]
    [InlineData(5)]
    public void WhoeverGetsOutWalksOffRoundTheOthersCars(int count)
    {
        // All to one door, one behind the other, with two cars standing by it already.
        var w = Lane();
        var site = Workplaces.WorkSiteById("harbor")!;
        var riders = w.Agents.Take(count).ToArray();
        for (var i = 0; i < count; i++) Hail(w, riders[i], 24 - i * 4.5, true, CommuteAim.Work("harbor"));
        var stands = w.Agents.Skip(count).Take(2).ToArray();
        Ride(stands[0], site.DoorX + 3.6, true, 110);
        Ride(stands[1], site.DoorX - 3.6, true, 110);
        var all = riders.Concat(stands).ToArray();
        var got = new HashSet<Agent>();
        for (var t = 0.0; t < 150 && got.Count < count; t += .05)
        {
            foreach (var a in riders) if (a.Action != null) Actions.ProgressAction(w, a, .05, .075);
            foreach (var a in riders) if (Commute.AtWorkplace(a, site)) got.Add(a);
            foreach (var a in riders.Where(a => !Rides(a)))
                foreach (var car in all.Where(Rides)) Assert.True(Deep(Car(car), a) < .05, $"{t:0.0} s: {a.Id} is {Deep(Car(car), a):0.00} m in {car.Id}'s car at {a.X:0.0}, {a.Z:0.0}");
        }
        Assert.True(got.Count == count, $"{got.Count} of {count} came; not {string.Join(", ", riders.Where(a => !got.Contains(a)).Select(a => $"{a.Id} at {a.X:0.0}, {a.Z:0.0} {a.Action?.Type}/{a.Action?.Next?.Type}"))}");
    }

    [Theory]
    [InlineData(.05)]
    [InlineData(.3)]
    public void WhoeverOnlyStandsInTheRoadIsAskedAside(double dt)
    {
        foreach (var north in new[] { true, false })
        {
            var w = Lane();
            var (rider, body) = (w.Agents[0], w.Agents.Last(a => a.Role != "player"));
            Hail(w, rider, north ? 10 : 100, north, CommuteAim.Work("harbor"));
            (body.X, body.Z, body.Story) = (north ? 32 : 80, Road.DriveZ(north), 0);
            Actions.CancelAction(w, body);
            double stood = 0, t = 0;
            var on = false;
            for (; t < 60 && !(on && !Rides(rider)); t += dt)
            {
                Actions.ProgressAction(w, rider, dt, dt * 1.5);
                Actions.ProgressAction(w, body, dt, dt * 1.5);
                on |= Rides(rider);
                if (Rides(rider) && rider.Action!.Along > 1 && rider.Action.Speed < .1) stood += dt;
                if (Rides(rider)) Assert.True(Deep(Car(rider), body) < .02, $"through them at {body.X:0.0}, {body.Z:0.0}");
            }
            Assert.True(on && !Rides(rider), "never came there");
            Assert.True(stood < 4, $"the car stood {stood:0.0} s");
            Assert.True(body.Z > Road.NORTH_KERB || body.Z < Road.SOUTH_KERB, $"still in the road at {body.Z:0.0}");
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PeopleWhoChatInTheLaneStepToTheKerbForACar(bool played)
    {
        foreach (var z in new[] { -4.2, Road.DriveZ(true), Road.DriveZ(true) - .5 })
        {
            var w = Lane();
            var me = w.Agents.Single(a => a.Role == "player");
            var others = w.Agents.Where(a => a != me).ToArray();
            var (rider, a, b) = (others[0], played ? me : others[1], others[2]);
            Hail(w, rider, 10, true, CommuteAim.Work("harbor"));
            (a.X, a.Z, b.X, b.Z) = (32, z, 32.9, z);
            Put(a, new Act { Type = "talk", PartnerId = b.Id, Remaining = 60 });
            Put(b, new Act { Type = "talk", PartnerId = a.Id, Remaining = 60 });
            double stood = 0, took = 0;
            var on = false;
            for (; took < 60 && !(on && !Rides(rider)); took += .05)
            {
                foreach (var who in new[] { rider, a, b }) Actions.ProgressAction(w, who, .05, .02);
                on |= Rides(rider);
                if (on && Rides(rider) && rider.X > 11 && rider.Action!.Speed < .1) stood += .05;
                if (rider.X > 29 && rider.X < 36 && Rides(rider))
                    foreach (var who in new[] { a, b }) Assert.True(Road.Distance(Car(rider), who.X, who.Z) > .05, $"through {who.Id} at {who.X:0.0}, {who.Z:0.0}");
            }
            Assert.True(stood < 4, $"played {played}, z {z:0.0}: the car stood {stood:0.0} s");
            Assert.True(Channels.LiveTalk(a) != null && Channels.LiveTalk(b) != null, "the chat broke off");
            Assert.True(Apart(a, b.X, b.Z) < 2.2, $"{Apart(a, b.X, b.Z):0.0} m apart");
            // (At -4.2 a car on its driving line goes by them with room to spare.)
            if (z < -5) Assert.All(new[] { a, b }, who => Assert.True(who.Z > Road.NORTH_KERB || who.Z < Road.SOUTH_KERB, $"still in the road at {who.Z:0.0}"));
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    [InlineData(5)]
    public void AStretchOnFootFromTheLastStopFitsInBeforeWork(int seed)
    {
        var w = Worlds.CreateLane(seed);
        w.Clock.TimeScale = Time.PACE_SCALE[3];
        var jobs = w.Agents.Where(a => a.Role != "player" && Commute.Schedule(w, a) != null).ToDictionary(a => a, a => Commute.Schedule(w, a)!);
        var came = new Dictionary<string, double>();
        var rode = new Dictionary<Agent, double>();
        while (w.Clock.Day < 6)
        {
            SimLoop.Simulate(w, Time.SUBSTEP);
            // (Whoever walks all the way may meet somebody and stop for a word.)
            foreach (var a in w.Agents) if (Rides(a) && a.Action!.Aim!.Place == "work") rode[a] = w.Clock.Day;
            foreach (var (a, job) in jobs)
                if (rode.GetValueOrDefault(a) == w.Clock.Day && w.Clock.Day > 1 && Town.WorkDay(job.Site.CareerId, w.Clock.Day) && w.Clock.Minute > job.Start - 150 && w.Clock.Minute < job.End && Commute.AtWorkplace(a, job.Site))
                    came.TryAdd($"{a.Id} day {w.Clock.Day}", w.Clock.Minute - job.Start);
        }
        var late = came.Where(p => p.Value > .3).Select(p => $"{p.Key} {p.Value:0.0}").ToList();
        _log.WriteLine($"seed {seed}: {came.Count} came, {late.Count} after opening: {string.Join(", ", late)}");
        Assert.True(late.Count == 0, string.Join(", ", late));
    }

    [Theory]
    [InlineData(.5)]
    [InlineData(-.5)]
    [InlineData(4)]
    [InlineData(-5)]
    public void AnOldRideThatIsAllButThereGetsOutThere(double off)
    {
        var w = Lane();
        var rider = w.Agents[0];
        var site = Workplaces.WorkSiteById("harbor")!;
        (rider.X, rider.Z, rider.Story) = (site.DoorX + off, -4.2, 0);
        Put(rider, new Act { Type = "ride", Waypoints = new() { new(site.DoorX, -4.2) }, Aim = CommuteAim.Work("harbor") });
        w = SaveFormat.LoadWorld(SaveFormat.SaveWorld(w, "2027-01-01T00:00:00Z"));
        rider = w.Agents[0];
        double far = 0, took = 0;
        for (; took < 30 && !Commute.AtWorkplace(rider, site); took += .05)
        {
            Actions.ProgressAction(w, rider, .05, .075);
            far = Math.Max(far, Math.Abs(rider.X - site.DoorX));
        }
        Assert.True(Commute.AtWorkplace(rider, site), $"at {rider.X:0.0}, {rider.Z:0.0}");
        Assert.True(far < Math.Abs(off) + 2.5, $"went {far:0.0} m from the door");
    }

    [Theory]
    [InlineData("along", "\"NaN\"")]
    [InlineData("along", "1e999")]
    [InlineData("along", "-40")]
    [InlineData("along", "100000")]
    [InlineData("speed", "1e999")]
    [InlineData("speed", "-3")]
    [InlineData("speed", "500")]
    public void ADamagedRideNeverPutsAnybodyNowhere(string field, string value)
    {
        var w = Lane();
        var rider = w.Agents[0];
        Hail(w, rider, 10, true, CommuteAim.Work("harbor"));
        for (var t = 0.0; t < 4; t += .05) Actions.ProgressAction(w, rider, .05, .075);
        Assert.True(Rides(rider));
        var text = SaveFormat.SaveWorld(w, "2027-01-01T00:00:00Z");
        var hurt = System.Text.RegularExpressions.Regex.Replace(text, $"\"{field}\":\\s*[-0-9.eE]+", $"\"{field}\":{value}");
        Assert.NotEqual(text, hurt);
        World back;
        // (A file that is no number where one belongs may be refused. What is opened has everybody somewhere.)
        try { back = SaveFormat.LoadWorld(hurt); }
        catch (Exception e) when (e is System.Text.Json.JsonException or FormatException or System.IO.InvalidDataException or InvalidOperationException) { _log.WriteLine($"refused: {e.Message}"); return; }
        rider = back.Agents[0];
        for (var t = 0.0; t < 20; t += .05)
        {
            Actions.ProgressAction(back, rider, .05, .075);
            Assert.True(double.IsFinite(rider.X) && double.IsFinite(rider.Z) && Math.Abs(rider.X - 40) < 90, $"at {rider.X}, {rider.Z}");
            if (Rides(rider)) OnTheRoad(Car(rider), $"{field} {value}");
        }
    }
}

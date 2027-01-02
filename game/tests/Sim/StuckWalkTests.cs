using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Building;
using Hearth.Core.Js;
using Hearth.Core.Sim;
using Xunit;
using SimAction = Hearth.Core.Sim.Action;

namespace Hearth.Core.Tests.Sim;

/// <summary>Routes a body can walk, and people who stay where they are: what the 28-day soak found people stuck on.</summary>
[Collection("Walk field")]
public class StuckWalkTests : IDisposable
{
    public StuckWalkTests() => BuildLife.ResetPublished();

    public void Dispose()
    {
        BuildLife.ResetPublished();
        Occupy.SetWalkField(null);
    }

    static World Living(string house, params FurniturePiece[] pieces)
    {
        var world = Worlds.CreateLane(11);
        var model = Builtins.Adopt(BuildLife.AdoptStructure(world.Building, house, BuildLife.AshBathOn(world)), world);
        foreach (var piece in pieces) model = model with { Furniture = model.Furniture.Append(piece).ToList() };
        world.Building = model;
        world.BuildRevision += 1;
        BuildLife.PublishHousehold(world);
        return world;
    }

    /// <summary>Where a walked line first meets something, or null.</summary>
    static string? Through(double x, double z, IEnumerable<PathPoint> path)
    {
        foreach (var point in path)
        {
            var far = JsMath.Hypot(point.X - x, point.Z - z);
            for (var at = 0.03; at < far; at += 0.03)
            {
                var (px, pz) = (x + (point.X - x) * at / far, z + (point.Z - z) * at / far);
                if (Grid.BodyBlocked(px, pz, 0.02)) return $"{px:0.00},{pz:0.00}";
            }
            (x, z) = (point.X, point.Z);
        }
        return null;
    }

    /// <summary>
    /// A wall 0.22 m thick on a cell edge touches neither cell's centre: a route from the bedroom went out through it, and
    /// whoever was sent pressed against the wall until they gave up, then chose the same thing again, for hours.
    /// </summary>
    [Theory]
    [InlineData("ash-house")]
    [InlineData("birch-house")]
    [InlineData("maple-house")]
    [InlineData("willow-house")]
    public void NoRouteGoesThroughTheWallsOfALivedInHouse(string id)
    {
        Living(id);
        var house = Hearth.Core.Sim.Layout.STRUCTURES.First((item) => item.Id == id);
        var walked = 0;
        for (var x = house.MinX + 0.5; x < house.MaxX; x += 0.5)
        {
            for (var z = house.MinZ + 0.5; z < house.MaxZ; z += 0.5)
            {
                if (Grid.BodyBlocked(x, z, 0.3)) continue;
                foreach (var (gx, gz) in new[] { (house.MinX - 1.5, z), (house.MaxX + 1.5, z), (house.DoorX!.Value, 0.5) })
                {
                    if (Grid.BodyBlocked(gx, gz) || Grid.FindPath(x, z, gx, gz, 0, null, lived: true) is not { } path) continue;
                    walked++;
                    Assert.True(Through(x, z, path) is null, $"{x:0.00},{z:0.00} to {gx:0.00},{gz:0.00} goes through {Through(x, z, path)}");
                }
            }
        }
        Assert.True(walked > 60, $"only {walked} routes");
    }

    /// <summary>Pressed against a wall or a piece by one, the nearest free cell can be the one outside; the route has to start on their side.</summary>
    [Theory]
    [InlineData("ash-house")]
    [InlineData("birch-house")]
    [InlineData("maple-house")]
    public void SomeonePressedAgainstAWallIsSentOffOnTheirOwnSideOfIt(string id)
    {
        Living(id);
        var house = Hearth.Core.Sim.Layout.STRUCTURES.First((item) => item.Id == id);
        var pressed = 0;
        for (var x = house.MinX + 0.15; x < house.MaxX; x += 0.2)
        {
            for (var z = house.MinZ + 0.15; z < house.MaxZ; z += 0.2)
            {
                var (ix, iz) = Grid.CellOf(x, z);
                if (!Grid.CellBlocked(ix, iz) || Grid.BodyBlocked(x, z, 0.1)) continue;
                if (Grid.FindPath(x, z, house.DoorX!.Value, 0.5, 0, null, lived: true) is not { } path) continue;
                pressed++;
                Assert.True(Through(x, z, path.Take(1)) is null, $"{x:0.00},{z:0.00} starts through {Through(x, z, path.Take(1))}");
            }
        }
        Assert.True(pressed >= 5, $"only {pressed} spots");
    }

    /// <summary>A table put down a hand's breadth from the sink: from beside them the way to the sink is round the table, not on between them.</summary>
    [Fact]
    public void ARouteDoesNotSqueezeThroughAGapNoBodyFits()
    {
        Living("maple-house", new FurniturePiece { Id = "close", Kind = "table", Position = new Vec2(5.5, -17), Rotation = Math.PI * 1.5, Footprint = new Footprint(1.2, 0.8), Story = 0 },
            new FurniturePiece { Id = "behind", Kind = "prop", Catalog = "sink", Position = new Vec2(4.75, -15.25), Rotation = Math.PI, Footprint = new Footprint(1.3, 0.58), Story = 0 });
        Assert.True(Grid.BodyBlocked(4.96, -17.2, Grid.PINCH_RADIUS));
        var path = Grid.FindPath(4.75, -16.6, 5.02, -17.9, 0, null, lived: true);
        Assert.NotNull(path);
        Assert.True(path!.Any((point) => point.X > 5.8), string.Join(" ", path!.Select((point) => $"{point.X:0.00},{point.Z:0.00}")));
    }

    /// <summary>Ash House with two sinks and a table put down round the kitchen rug: a cell between them has room at one end only.</summary>
    static World Crowded() => Living("ash-house",
        new FurniturePiece { Id = "a", Kind = "prop", Catalog = "sink", Position = new Vec2(9.25, 5.75), Rotation = Math.PI, Footprint = new Footprint(1.3, 0.58), Story = 0 },
        new FurniturePiece { Id = "b", Kind = "prop", Catalog = "sink", Position = new Vec2(11, 3.5), Rotation = 0, Footprint = new Footprint(1.3, 0.58), Story = 0 },
        new FurniturePiece { Id = "c", Kind = "table", Position = new Vec2(10.75, 6), Rotation = 0, Footprint = new Footprint(1.2, 0.8), Story = 0 });

    /// <summary>Whether a body squeezing past gets from one spot to another in steps of 5 cm, keeping to the cells of the route (or to the house when there is none).</summary>
    static bool BodyGets(double x0, double z0, double x1, double z1, IEnumerable<PathPoint>? route)
    {
        var cells = route?.Select((point) => Grid.CellOf(point.X, point.Z)).Append(Grid.CellOf(x0, z0)).ToHashSet();
        var house = Hearth.Core.Sim.Layout.STRUCTURES.First((item) => item.Id == "ash-house");
        bool Fits(int i, int j)
        {
            var (x, z) = (x0 + i * 0.05, z0 + j * 0.05);
            if (x < house.MinX - 1 || x > house.MaxX + 1 || z < house.MinZ - 1 || z > house.MaxZ + 1) return false;
            // (An edge belongs to both its cells.)
            if (cells != null && !new[] { -0.01, 0.01 }.Any((dx) => new[] { -0.01, 0.01 }.Any((dz) => cells.Contains(Grid.CellOf(x + dx, z + dz))))) return false;
            return !Grid.BodyBlocked(x, z, Grid.PINCH_RADIUS);
        }
        var seen = new HashSet<(int, int)> { (0, 0) };
        var next = new Queue<(int, int)>(seen);
        while (next.Count > 0)
        {
            var (i, j) = next.Dequeue();
            if (JsMath.Hypot(x0 + i * 0.05 - x1, z0 + j * 0.05 - z1) < 0.05) return true;
            for (var di = -1; di <= 1; di++)
                for (var dj = -1; dj <= 1; dj++)
                    if (!seen.Contains((i + di, j + dj)) && Fits(i + di, j + dj)) { seen.Add((i + di, j + dj)); next.Enqueue((i + di, j + dj)); }
        }
        return false;
    }

    /// <summary>
    /// A cell counted as a way through when a body fits somewhere in it, though what fitted was one end and the other was
    /// shut: people walked up to a placed sink and stood. Every route has to be one a body gets along, inside its own cells.
    /// </summary>
    [Fact]
    public void ABodyGetsAlongEveryRouteTheGridGives()
    {
        Crowded();
        var spots = new List<(double X, double Z)>();
        for (var x = 5.25; x < 12; x += 0.5)
            for (var z = 3.25; z < 11; z += 0.5)
                if (!Grid.BodyBlocked(x, z)) spots.Add((x, z));
        var (routes, wrong, missed) = (0, new List<string>(), new List<string>());
        foreach (var from in spots)
        {
            foreach (var to in spots.Where((_, i) => i % 5 == 0))
            {
                if (from == to) continue;
                if (Grid.FindPath(from.X, from.Z, to.X, to.Z, 0, null, lived: true) is not { } route)
                {
                    if (BodyGets(from.X, from.Z, to.X, to.Z, null)) missed.Add($"{from} to {to}");
                    continue;
                }
                routes++;
                if (!BodyGets(from.X, from.Z, to.X, to.Z, route)) wrong.Add($"{from} to {to}: " + string.Join(" ", route.Select((point) => $"{point.X:0.00},{point.Z:0.00}")));
            }
        }
        Assert.True(routes > 200, $"only {routes} routes");
        Assert.True(wrong.Count == 0, $"{wrong.Count} of {routes}: {string.Join("; ", wrong.Take(4))}");
        Assert.True(missed.Count == 0, $"{missed.Count} ways not found: {string.Join("; ", missed.Take(4))}");
    }

    /// <summary>The walk itself: from beside the sink to the far side of the table, they arrive.</summary>
    [Fact]
    public void SomeoneGetsPastTheSinkThatLeavesNoRoom()
    {
        var world = Crowded();
        var mira = world.Agents.First((a) => a.Id == "mira");
        foreach (var other in world.Agents.Where((a) => a != mira)) (other.X, other.Z) = (60, 0);
        mira.Role = "resident";
        var left = new List<string>();
        foreach (var (x, z, gx, gz) in new[] { (7.75, 4.25, 10.25, 5.1), (7.75, 5.25, 10.25, 5.1), (10.25, 5.1, 7.75, 4.25), (7.75, 6.25, 11.6, 5.1) })
        {
            Actions.CancelAction(world, mira);
            (mira.X, mira.Z, mira.Story, mira.Queue) = (x, z, 0, new List<QueuedUse>());
            if (!Actions.QueueWalk(world, mira, gx, gz).Ok) { left.Add($"{x},{z} to {gx},{gz}: no way"); continue; }
            for (var i = 0; i < 200 && mira.Action?.Type == "go"; i++) Actions.ProgressAction(world, mira, 0.3, 0.45);
            if (JsMath.Hypot(mira.X - gx, mira.Z - gz) > 0.6) left.Add($"{x},{z} to {gx},{gz}: {mira.X:0.00},{mira.Z:0.00} {mira.Action?.Type}");
        }
        Assert.True(left.Count == 0, string.Join("; ", left));
    }

    /// <summary>
    /// Out of sight at night everyone not in bed chose afresh on the hour. Half way home to eat, Jonah turned back to the
    /// friend he had come from, and at the next hour again, and never ate.
    /// </summary>
    [Fact]
    public void SomeoneHungryWalkingHomeAtNightIsNotTurnedRoundOnTheHour()
    {
        var world = Worlds.CreateLane(11);
        BuildLife.PublishHousehold(world);
        SimLoop.Simulate(world, 0.05);
        world.Clock.Minute = 3 * 60 - 3;
        world.Watch = new Watch { X = -200, Z = -200 };
        var hungry = world.Agents.First((a) => a.Role == "resident" && LifeStages.StageOf(a) != "child");
        Actions.CancelAction(world, hungry);
        (hungry.X, hungry.Z, hungry.Story, hungry.Needs.Hunger, hungry.Needs.Energy) = (0, 0.72, 0, 25, 60);
        var table = world.Objects.First((o) => o.ChunkId == hungry.HomeChunkId && ObjectActions.OffersFor(o).Any((offer) => offer.Verb == "eat"));
        var asked = Actions.QueueUse(world, hungry, table.Id, ObjectActions.OffersFor(table).First((offer) => offer.Verb == "eat").Id);
        Assert.True(asked.Ok, asked.Reason);
        var walk = hungry.Action;
        Assert.Equal("go", walk?.Type);
        world.Clock.TimeScale = 1;
        for (var i = 0; i < 400 && world.Clock.Minute < 3 * 60 + 1; i++) SimLoop.Simulate(world, 0.05);
        Assert.True(world.Clock.Minute >= 3 * 60);
        Assert.Same(walk, hungry.Action);
    }

    /// <summary>
    /// Between the head of Ash's bed and the wall there is room to squeeze, off the middle of the grid's cell; with a desk
    /// at the foot it is the only way out. They were aimed at the middle, where no one can stand, all night.
    /// </summary>
    [Fact]
    public void SomeoneCanGetOutRoundTheHeadOfTheBed()
    {
        var world = Living("ash-house", new FurniturePiece { Id = "foot", Kind = "desk", Position = new Vec2(13.25, 6), Rotation = Math.PI, Footprint = new Footprint(1.2, 0.6), Story = 0 });
        var nia = world.Agents.First((a) => a.Id == "nia");
        foreach (var other in world.Agents.Where((a) => a != nia)) (other.X, other.Z) = (60, 0);
        nia.Role = "resident";
        // Someone stands at the foot, so the head is the only way round.
        var mira = world.Agents.First((a) => a.Id == "mira");
        (mira.X, mira.Z, mira.Story) = (13.45, 6.74, 0);
        var left = new List<string>();
        foreach (var x in new[] { 13.5, 13.75, 14, 14.27 })
        {
            foreach (var z in new[] { 3.42, 3.45, 3.6, 3.75 })
            {
                if (Grid.BodyBlocked(x, z, 0.25)) continue;
                Actions.CancelAction(world, nia);
                (nia.X, nia.Z, nia.Story, nia.Queue) = (x, z, 0, new List<QueuedUse>());
                Assert.True(Actions.QueueUse(world, nia, "maple-bed", "sleep").Ok);
                for (var i = 0; i < 100 && nia.Action?.Type == "go"; i++) Actions.ProgressAction(world, nia, 0.3, 0.45);
                if (nia.Z > 2) left.Add($"{x},{z} got to {nia.X:0.00},{nia.Z:0.00}");
            }
        }
        Assert.True(left.Count == 0, string.Join("; ", left));
    }

    /// <summary>
    /// The web build's flower beds and planter pot are not in the lane's model, and stopped people on open grass. The bin,
    /// which is, still does; and so do all of them in the parity world.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NothingUnseenStandsOnAshHousesFrontLawn(bool adopted)
    {
        if (adopted) Living("ash-house");
        else BuildLife.PublishHousehold(Worlds.CreateLane(11));
        foreach (var x in new[] { 6.55, 7.8, 12.15, 14.75 }) Assert.False(Grid.BodyBlocked(x, 2.5, 0.25), $"{x} is blocked");
        foreach (var x in new[] { 6.55, 7.8, 14.75 }) Assert.Empty(Hearth.Core.Sim.Layout.FootprintsIn(x - 0.1, 2.5, x + 0.1, 2.7, null));
        Assert.True(Grid.BodyBlocked(12.55, 1.78, 0.1));
        BuildLife.PublishHousehold(Worlds.CreateWorld(11));
        Assert.True(Grid.BodyBlocked(7.8, 2.6, 0.1));
    }

    /// <summary>
    /// A walk to a happening is weighed again every three minutes. It used to begin afresh each time, by way of their own door:
    /// someone still near it went to and fro before the house until the market was over.
    /// </summary>
    [Fact]
    public void SomeoneOnTheirWayToAHappeningKeepsWalking()
    {
        var world = Worlds.CreateLane(11);
        SimLoop.Simulate(world, 0.05);
        var hugo = world.Agents.First((a) => a.Id == "hugo");
        foreach (var other in world.Agents.Where((a) => a != hugo)) (other.X, other.Z) = (60, 0);
        Actions.CancelAction(world, hugo);
        (hugo.X, hugo.Z, hugo.Story) = (25.94, -9.36, 0);
        world.Town!.Events.Add(new TownEvent { Id = "market", Kind = "market", Title = "Winter market", Place = "Cinder Green", Venue = "cinder-green", X = 25.2, Z = 9, Radius = 3.6, Day = world.Clock.Day, Start = 0, End = 1439, State = "on", Covered = true });
        for (var weighed = 0; weighed < 40 && hugo.Action?.Type != "linger"; weighed++)
        {
            Actions.BeginEvent(world, hugo, new Intent { Type = "event", EventId = "market" });
            for (var i = 0; i < 7; i++) Actions.ProgressAction(world, hugo, 0.3, 0.45);
        }
        Assert.True(hugo.Action?.Type == "linger", $"got to {hugo.X:0.00},{hugo.Z:0.00}");
    }

    [Fact]
    public void MusicUnderThePavilionUsesTheIndoorStandingSpots()
    {
        var world = Worlds.CreateLane(5);
        BuildLife.PublishHousehold(world);
        var music = Happenings.PublicFor(3, 7).Single(e => e.Kind == "music");
        music.Id = "music";
        var hugo = world.Agents.Single(a => a.Id == "hugo");
        var nia = world.Agents.Single(a => a.Id == "nia");
        // The shared fallback used when all sixteen candidates were rejected.
        (nia.X, nia.Z) = (music.X + .9, music.Z);
        var spot = Happenings.SpotFor(world, music, hugo);
        Assert.NotNull(Hearth.Core.Sim.Layout.InsidePavilion(spot.X, spot.Z));
        Assert.True(JsMath.Hypot(spot.X - nia.X, spot.Z - nia.Z) >= .75);
    }

    [Fact]
    public void AClaimAtThePavilionDoesNotTurnAWalkerBackAtOrchardCurb()
    {
        var world = Worlds.CreateLane(5);
        BuildLife.PublishHousehold(world);
        var music = Happenings.PublicFor(3, 7).Single(e => e.Kind == "music");
        music.Id = "music";
        music.State = "on";
        world.Town!.Events.Add(music);
        var hugo = world.Agents.Single(a => a.Id == "hugo");
        foreach (var other in world.Agents.Where(a => a != hugo)) (other.X, other.Z) = (60, 0);
        Actions.CancelAction(world, hugo);
        (hugo.X, hugo.Z, hugo.Story) = (26.06, -8.62, 0);
        var preferred = Happenings.SpotFor(world, music, hugo);
        var nia = world.Agents.Single(a => a.Id == "nia");
        nia.Queue = new() { new() { To = new() { X = preferred.X, Z = preferred.Z } } };
        var intent = new Intent { Type = "event", EventId = music.Id };
        Actions.BeginEvent(world, hugo, intent);
        var walk = hugo.Action!;
        var aim = walk.Waypoints!.Last();
        Assert.True(JsMath.Hypot(aim.X - preferred.X, aim.Z - preferred.Z) > .3);
        for (var i = 0; i < 7; i++) Actions.ProgressAction(world, hugo, .3, .45);
        Actions.BeginEvent(world, hugo, intent);
        Assert.Same(walk, hugo.Action);
        for (var weighed = 0; weighed < 12 && hugo.Action?.Type == "go"; weighed++)
        {
            for (var i = 0; i < 7 && hugo.Action?.Type == "go"; i++) Actions.ProgressAction(world, hugo, .3, .45);
            Actions.BeginEvent(world, hugo, intent);
        }
        Assert.Equal("linger", hugo.Action?.Type);
        Assert.Contains(hugo.Id, music.Came);
    }

    /// <summary>
    /// Pushed off their line by someone passing and up against the corner of a thing, a walker slid along it a hand's breadth
    /// in twenty minutes. Any gain at all counted as getting nearer, so no way round was looked for.
    /// </summary>
    [Fact]
    public void CreepingAlongAThingIsNotGettingNearer()
    {
        var world = Worlds.CreateLane(5);
        BuildLife.PublishHousehold(world);
        SimLoop.Simulate(world, 0.05);
        var maren = world.Agents.First((a) => a.Id == "maren");
        foreach (var other in world.Agents.Where((a) => a != maren)) (other.X, other.Z) = (60, 0);
        Actions.CancelAction(world, maren);
        (maren.X, maren.Z, maren.Story) = (5.53, 1.21, 0);
        Channels.Place(Channels.EnsureChannels(maren), new SimAction { Type = "go", Waypoints = new List<Waypoint> { new(24.1, 0.8, 0) }, Next = Followup.Idle(), Stuck = 0 });
        Channels.Mirror(maren);
        for (var i = 0; i < 20; i++) Actions.ProgressAction(world, maren, 0.3, 0.45);
        Assert.True(maren.X > 8, $"got to {maren.X:0.00},{maren.Z:0.00}");
    }

    [Fact]
    public void AShallowApproachPassesSomeoneStandingOnTheWayToAshStereo()
    {
        var world = Worlds.CreateLane(5);
        BuildLife.PublishHousehold(world);
        SimLoop.Simulate(world, 0.05);
        var mira = world.Agents.Single(a => a.Id == "mira");
        var jonah = world.Agents.Single(a => a.Id == "jonah");
        Actions.CancelAction(world, mira);
        Actions.CancelAction(world, jonah);
        (jonah.X, jonah.Z, jonah.Story) = (10.77, 9.18, 0);
        (mira.X, mira.Z, mira.Story, mira.Yaw) = (11.75, 9.25, 0, -1.71);
        Channels.Place(Channels.EnsureChannels(jonah), new SimAction { Type = "linger", Remaining = 30 });
        Channels.Mirror(jonah);
        Channels.Place(Channels.EnsureChannels(mira), new SimAction
        {
            Type = "go", Waypoints = new List<Waypoint> { new(7.8, 8.7, 0) }, Next = Followup.Idle(), Stuck = 0
        });
        Channels.Mirror(mira);
        for (var i = 0; i < 30 && mira.Action?.Type == "go"; i++)
        {
            Actions.ProgressAction(world, mira, 0.3, 0.45);
            Assert.False(Bodies.BodiesOverlap(mira, jonah, mira.X, mira.Z));
        }
        Assert.True(mira.X < 8, $"got to {mira.X:0.00},{mira.Z:0.00}");
    }

    /// <summary>Two stopped to talk on either side of somebody walking by. The way on was looked for from the middle of a cell, and led out between them each time.</summary>
    [Fact]
    public void SomebodyCaughtBetweenTwoWhoTalkStepsBackOutAndGoesRound()
    {
        var world = Worlds.CreateLane(5);
        BuildLife.PublishHousehold(world);
        SimLoop.Simulate(world, 0.05);
        Agent Who(string id) => world.Agents.Single(a => a.Id == id);
        var (adele, mira, jonah) = (Who("adele"), Who("mira"), Who("jonah"));
        foreach (var other in world.Agents.Where(a => a != adele)) (other.X, other.Z) = (60, 0);
        foreach (var (one, x) in new[] { (mira, 35.54), (jonah, 34.59) })
        {
            Actions.CancelAction(world, one);
            (one.X, one.Z, one.Story) = (x, 11.68, 0);
            Channels.Place(Channels.EnsureChannels(one), new SimAction { Type = "linger", Remaining = 300 });
            Channels.Mirror(one);
        }
        Actions.CancelAction(world, adele);
        (adele.X, adele.Z, adele.Story) = (35.12, 11.52, 0);
        Channels.Place(Channels.EnsureChannels(adele), new SimAction { Type = "go", Waypoints = new List<Waypoint> { new(36.1, 13.7, 0) }, Next = Followup.Idle(), Stuck = 0 });
        Channels.Mirror(adele);
        // Clear the pair within Headway's patience, then finish the detour.
        for (var i = 0; i < 33 && adele.Action?.Type == "go"; i++) Actions.ProgressAction(world, adele, 0.05, 0.45);
        Assert.True(JsMath.Hypot(adele.X - 35.12, adele.Z - 11.52) >= 1);
        for (var i = 0; i < 33 && adele.Action?.Type == "go"; i++) Actions.ProgressAction(world, adele, 0.05, 0.45);
        Assert.True(JsMath.Hypot(adele.X - 36.1, adele.Z - 13.7) < 0.2, $"got to {adele.X:0.00},{adele.Z:0.00}");
    }

    static void Asleep(World world, Agent agent, string bed)
    {
        var piece = world.Objects.First((o) => o.Id == bed);
        (agent.X, agent.Z, agent.Story, agent.Needs.Energy) = (piece.UseX, piece.UseZ, piece.Story ?? 0, 95.9);
        piece.OccupantId = agent.Id;
        Channels.Place(Channels.EnsureChannels(agent), new SimAction { Type = "use", ObjectId = bed, Verb = "sleep", Clip = "sleep", Remaining = 1, Stage = "hold", StageTime = 0, Label = "Sleep" });
        Channels.Mirror(agent);
    }

    static void Wake(World world, Agent agent)
    {
        for (var i = 0; i < 400 && Channels.ActivitiesOf(agent).Any((a) => a.Verb == "sleep"); i++) Actions.ProgressAction(world, agent, 0.1, 0.1);
        Assert.DoesNotContain(Channels.ActivitiesOf(agent), (a) => a.Verb == "sleep");
    }

    /// <summary>
    /// A sit on the green left for something else was taken up again on waking, from any bed: the person was put on the
    /// bench across the lane, and one who slept upstairs was upstairs there too, with no stair to come down by.
    /// </summary>
    [Fact]
    public void WakingDoesNotPutSomeoneBackOnABenchTheyLeft()
    {
        var world = Worlds.CreateLane(11);
        BuildLife.PublishHousehold(world);
        var me = world.Agents.First((a) => a.Role == "player");
        Actions.CancelAction(world, me);
        world.Objects.First((o) => o.Id == "green-bench").OccupantId = me.Id;
        Channels.Place(Channels.EnsureChannels(me), new SimAction { Type = "use", ObjectId = "green-bench", Verb = "sit", Clip = "sit", Remaining = 30, Stage = "hold", StageTime = 0, Label = "Sit" });
        Channels.Mirror(me);
        Asleep(world, me, "ash-bed");
        me.Story = 1;
        world.Objects.First((o) => o.Id == "ash-bed").Story = 1;
        var (x, z) = (me.X, me.Z);
        Wake(world, me);
        Assert.True(JsMath.Hypot(me.X - x, me.Z - z) < 1, $"woke at {me.X:0.00},{me.Z:0.00}");
        Assert.Null(me.Action);
        Assert.NotEqual(me.Id, world.Objects.First((o) => o.Id == "green-bench").OccupantId);
    }

    /// <summary>A walk to work cut short half way down the lane is not an arrival.</summary>
    [Fact]
    public void NoShiftBeginsInTheStreet()
    {
        var world = Worlds.CreateLane(11);
        BuildLife.PublishHousehold(world);
        var me = world.Agents.First((a) => a.Role == "player");
        Actions.CancelAction(world, me);
        (me.X, me.Z, me.Story) = (8.78, 0.86, 0);
        Channels.Place(Channels.EnsureChannels(me), new SimAction { Type = "go", Waypoints = new List<Waypoint>(), Next = new Followup { Type = "shift", WorkplaceId = "orchard-rows" }, Stuck = 0 });
        Channels.Mirror(me);
        Actions.ProgressAction(world, me, 0.05, 0.1);
        Assert.DoesNotContain(Channels.ActivitiesOf(me), (a) => a.Type is "shift" or "go");
    }

    /// <summary>A shift left for bed was gone on with in the bedroom: paid work nobody was at, and a body no one could get past.</summary>
    [Fact]
    public void WakingDoesNotGoOnWithAShiftInTheBedroom()
    {
        var world = Worlds.CreateLane(11);
        BuildLife.PublishHousehold(world);
        var me = world.Agents.First((a) => a.Role == "player");
        Actions.CancelAction(world, me);
        Shift.BeginShift(me, "ferry", world);
        Assert.Contains(Channels.ActivitiesOf(me), (a) => a.Type == "shift");
        Asleep(world, me, "ash-bed");
        Wake(world, me);
        Assert.DoesNotContain(Channels.ActivitiesOf(me), (a) => a.Type == "shift");
    }
}

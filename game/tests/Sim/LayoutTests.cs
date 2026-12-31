using System;
using System.Linq;
using Hearth.Core.Building;
using Hearth.Core.Sim;
using Xunit;
using SimLayout = Hearth.Core.Sim.Layout;

namespace Hearth.Core.Tests.Sim;

/// <summary>test/layout.test.ts. (It asks for the lane as it is with nobody's changes, so it runs when no other test's world has published its own.)</summary>
[Collection("Walk field")]
public class LayoutTests
{
    // (Every world publishes its walls and furniture for the whole process: these ask about the plain lane, whichever test ran before.)
    public LayoutTests() => Occupy.SetWalkField(null);

    [Fact]
    public void StandsTheLampPostsOnTheVergeOffTheCarriageway()
    {
        foreach (var lamp in SimLayout.LAMPS)
        {
            Assert.False(BuildLife.OnSharedLane(new Vec2(lamp.X, lamp.Z)));
            Assert.True(lamp.Z > 1.3);
            Assert.True(lamp.Z < 2.1);
            Assert.True(SimLayout.PointBlocked(lamp.X, lamp.Z));
        }
    }

    [Fact]
    public void KeepsEverySpawnAndUsePointOnOpenGround()
    {
        var world = Worlds.CreateWorld(3);
        foreach (var agent in world.Agents) Assert.False(SimLayout.PointBlocked(agent.X, agent.Z), agent.Id);
        foreach (var prop in SimLayout.PROP_TEMPLATES) Assert.False(SimLayout.PointBlocked(prop.UseX, prop.UseZ), prop.Id);
    }

    [Fact]
    public void LeavesDoorwaysOpenAndWallsShut()
    {
        var door = Grid.CellOf(10, 3);
        Assert.False(Grid.CellBlocked(door.Ix, door.Iz));
        var wall = Grid.CellOf(6, 3);
        Assert.True(Grid.CellBlocked(wall.Ix, wall.Iz));
    }

    [Fact]
    public void StopsABodyOnThePlasterAndStillWalksTheAshDoorways()
    {
        Assert.True(Grid.BodyBlocked(12, 3.05, Grid.BODY_RADIUS));
        Assert.False(Grid.BodyBlocked(10, 3.05, Grid.BODY_RADIUS));
        Assert.False(Grid.BodyBlocked(10, 8.15, Grid.BODY_RADIUS));
        Assert.False(Grid.BodyBlocked(9.05, 5.85, Grid.BODY_RADIUS));
        Assert.True(Grid.BodyBlocked(6, 8.15, Grid.BODY_RADIUS));

        var world = Worlds.CreateWorld(1);
        var mira = world.Agents.First((agent) => agent.Id == "mira");
        mira.Action = null;
        mira.X = 15.2;
        mira.Z = 6;
        for (var i = 0; i < 80; i += 1) Actions.MoveAgent(world, mira, 0, -1, 0.05);
        Assert.True(mira.Z > 3.45);
        Assert.True(Grid.BodyBlocked(mira.X, mira.Z - 0.02, Grid.BODY_RADIUS));

        mira.X = 10;
        mira.Z = 5;
        for (var i = 0; i < 80; i += 1) Actions.MoveAgent(world, mira, 0, -1, 0.05);
        Assert.True(mira.Z < 2.2);

        mira.X = 7;
        mira.Z = 5.85;
        for (var i = 0; i < 40; i += 1) Actions.MoveAgent(world, mira, 1, 0, 0.05);
        Assert.True(mira.X > 10);

        mira.X = 10;
        mira.Z = 6.4;
        for (var i = 0; i < 50; i += 1) Actions.MoveAgent(world, mira, 0, 1, 0.3);
        Assert.True(mira.Z > 9);
        Assert.True(mira.Z < 12.7);
    }

    [Fact]
    public void KeepsTheAshFenceAtLeast06MOffTheSidingWithTheGateOnTheWalk()
    {
        var ash = SimLayout.STRUCTURES.First((structure) => structure.Id == "ash-house");
        var siding = SimLayout.WALLS.Where((wall) => wall.StructureId == "ash-house" && wall.Exterior && wall.Surface == "plaster" && wall.Facing == "s").ToList();
        var fences = SimLayout.WALLS.Where((wall) => wall.StructureId == "ash-house" && wall.Surface == "hedge").ToList();
        Assert.NotEmpty(siding);
        Assert.True(fences.Count > 1);
        var wallFace = siding.Min((wall) => wall.Z - wall.Sz / 2);
        foreach (var fence in fences) Assert.True(wallFace - (fence.Z + fence.Sz / 2) >= 0.6);
        var doorX = ash.DoorX ?? 10;
        Assert.DoesNotContain(fences, (fence) => Math.Abs(doorX - fence.X) <= fence.Sx / 2);
        Assert.False(SimLayout.PointBlocked(doorX, wallFace - 0.3));
    }

    [Fact]
    public void WalksFromTheAshInteriorToTheCafeWithoutALotChange()
    {
        var path = Grid.FindPath(10.4, 10.35, 25.6, 11.15);
        Assert.NotNull(path);
        Assert.True(path!.Count > 4);
        Assert.Contains(path, (point) => point.Z < 2.2);
        foreach (var point in path)
        {
            var cell = Grid.CellOf(point.X, point.Z);
            Assert.False(Grid.CellBlocked(cell.Ix, cell.Iz), $"{point.X},{point.Z}");
        }
        Assert.Equal("ash-house", SimLayout.InsideClosedHouse(10.4, 10.35)?.Id);
        Assert.Null(SimLayout.InsideClosedHouse(25.6, 11.15));
    }

    [Fact]
    public void KeepsEveryFootprintInsideTheRoomAndOffTheWalls()
    {
        var bookcase = SimLayout.PROP_TEMPLATES.First((prop) => prop.Id == "ash-bookcase");
        foreach (var prop in SimLayout.PROP_TEMPLATES)
        {
            if (prop.Block == null) continue;
            foreach (var wall in SimLayout.WALLS)
            {
                if (wall.StructureId != prop.ChunkId || wall.Surface == "hedge") continue;
                var overlapX = (prop.Block.Sx + wall.Sx) / 2 - Math.Abs(prop.X - wall.X);
                var overlapZ = (prop.Block.Sz + wall.Sz) / 2 - Math.Abs(prop.Z - wall.Z);
                Assert.False(overlapX > 0.001 && overlapZ > 0.001, prop.Id);
            }
        }
        Assert.True(bookcase.X < 16);
        Assert.True(bookcase.Z > 3.2);
    }

    [Fact]
    public void StreamsChunksOfOneCityInsteadOfSwappingLots()
    {
        var atAsh = Streams.NextActiveChunks(Array.Empty<string>(), 10, 8, 9, 2);
        var atCedar = Streams.NextActiveChunks(Array.Empty<string>(), -29, 8, 9, 2);
        Assert.Contains("ash-house", atAsh);
        Assert.Contains("cinder-street", atAsh);
        Assert.DoesNotContain("cedar-house", atAsh);
        Assert.Contains("cedar-house", atCedar);
        Assert.DoesNotContain("ash-house", atCedar);
        Assert.True(SimLayout.CHUNKS.Count >= 5);
        Assert.Equal(atAsh, Streams.NextActiveChunks(atAsh, 10, 8 + 0.2, 9, 4));
    }

    [Fact]
    public void SetsTrunksAndStemsOnTheGroundOutsideRoomsAndOffTheAsphalt()
    {
        bool OnAsphalt(double x, double z) => x >= SimLayout.ASPHALT.MinX && x <= SimLayout.ASPHALT.MaxX && z >= SimLayout.ASPHALT.MinZ && z <= SimLayout.ASPHALT.MaxZ;
        bool OnWalk(double z) => (z >= SimLayout.NORTH_WALK.MinZ && z <= SimLayout.NORTH_WALK.MaxZ) || (z >= SimLayout.SOUTH_WALK.MinZ && z <= SimLayout.SOUTH_WALK.MaxZ);
        bool OnVerge(double z) => (z >= SimLayout.NORTH_VERGE.MinZ && z <= SimLayout.NORTH_VERGE.MaxZ) || (z >= SimLayout.SOUTH_VERGE.MinZ && z <= SimLayout.SOUTH_VERGE.MaxZ);

        foreach (var tree in SimLayout.TREES)
        {
            Assert.Null(SimLayout.InsideClosedHouse(tree.X, tree.Z));
            Assert.False(OnAsphalt(tree.X, tree.Z));
            Assert.False(OnWalk(tree.Z));
            if (tree.Z < 2.5)
            {
                Assert.True(OnVerge(tree.Z));
                foreach (var edge in new[] { tree.Z - 0.28, tree.Z + 0.28 })
                {
                    Assert.False(OnAsphalt(tree.X, edge));
                    Assert.False(OnWalk(edge));
                }
            }
            Assert.True(SimLayout.PointBlocked(tree.X, tree.Z), $"trunk {tree.X}");
        }
        foreach (var shrub in SimLayout.SHRUBS)
        {
            Assert.Null(SimLayout.InsideClosedHouse(shrub.X, shrub.Z));
            Assert.False(OnAsphalt(shrub.X, shrub.Z));
            Assert.False(OnWalk(shrub.Z));
            Assert.True(SimLayout.PointBlocked(shrub.X, shrub.Z));
        }
        foreach (var hedge in SimLayout.WALLS.Where((wall) => wall.Surface == "hedge"))
        {
            Assert.Null(SimLayout.InsideClosedHouse(hedge.X, hedge.Z));
            Assert.False(OnAsphalt(hedge.X, hedge.Z));
            Assert.False(OnWalk(hedge.Z));
            Assert.False(OnWalk(hedge.Z - hedge.Sz / 2));
            Assert.False(OnWalk(hedge.Z + hedge.Sz / 2));
            Assert.True(SimLayout.PointBlocked(hedge.X, hedge.Z));
        }
    }

    [Fact]
    public void KeepsAWalkerOutOfAshHouseBedsSofasTablesChairsAndCounters()
    {
        var inside = new (double X, double Z, string Name)[]
        {
            (13.55, 4.55, "bed"), (7.1, 11.35, "sofa"), (14.55, 7.15, "desk"),
            (10.35, 10.25, "table"), (10.35, 11.05, "chair"), (6.83, 7.725, "counter"),
        };
        foreach (var (x, z, name) in inside)
        {
            Assert.True(SimLayout.PointBlocked(x, z), name);
            Assert.True(Grid.BodyBlocked(x, z, 0.2), name);
        }
        Assert.False(SimLayout.PointBlocked(13.55, 6.35));
        Assert.False(SimLayout.PointBlocked(7.1, 10.05));
        Assert.False(SimLayout.PointBlocked(13.15, 7.15));

        var world = Worlds.CreateWorld(1);
        var walker = world.Agents.First((agent) => agent.Role == "player");
        walker.Action = null;
        walker.Story = 0;

        walker.X = 6.6;
        walker.Z = 9.5;
        Actions.MoveAgent(world, walker, 0, 1, 4);
        Assert.True(walker.Z > 9.5);
        Assert.True(walker.Z < 10.91);
        Assert.False(SimLayout.PointBlocked(walker.X, walker.Z));

        walker.X = 10.35;
        walker.Z = 9.2;
        Actions.MoveAgent(world, walker, 0, 1, 4);
        Assert.True(walker.Z > 9.2);
        Assert.True(walker.Z < 9.9);
        Assert.False(SimLayout.PointBlocked(walker.X, walker.Z));

        walker.X = 11.5;
        walker.Z = 11.05;
        Actions.MoveAgent(world, walker, -1, 0, 4);
        Assert.True(walker.X < 11.5);
        Assert.True(walker.X > 10.58);
        Assert.False(SimLayout.PointBlocked(walker.X, walker.Z));

        walker.X = 6.83;
        walker.Z = 6.6;
        Actions.MoveAgent(world, walker, 0, 1, 4);
        Assert.True(walker.Z > 6.6);
        Assert.True(walker.Z < 7.43);
        Assert.False(SimLayout.PointBlocked(walker.X, walker.Z));
    }
}

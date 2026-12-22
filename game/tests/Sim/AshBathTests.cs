using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using Hearth.Core.Building;
using Hearth.Core.Sim;
using Xunit;

namespace Hearth.Core.Tests.Sim;

/// <summary>
/// Ash House's bathroom: a new game has it walled in with a door, everything in the house can still be walked to,
/// build mode takes the wall and door in as pieces of the shell, and older saves (edited or not) keep their open room.
/// </summary>
[Collection("Walk field")]
public class AshBathTests
{
    static void Done()
    {
        BuildLife.ResetPublished();
        Occupy.SetWalkField(null);
    }

    static World Lane()
    {
        BuildLife.ResetPublished();
        var world = Worlds.CreateLane(7);
        Life.Ensure(world);
        BuildLife.PublishHousehold(world);
        return world;
    }

    static World WithoutTheFlag(World world)
    {
        var save = JsonNode.Parse(SaveFormat.SaveWorld(world))!;
        Assert.True(save["world"]!["town"]!.AsObject().Remove("ashBath"));
        BuildLife.ResetPublished();
        var old = SaveFormat.LoadWorld(save.ToJsonString());
        BuildLife.PublishHousehold(old);
        return old;
    }

    /// <summary>The save without the time it was written.</summary>
    static string WorldOf(string save) => JsonNode.Parse(save)!["world"]!.ToJsonString();

    static BuildingSession Adopt(World world)
    {
        var session = new BuildingSession("cinder-lane", world.Building);
        session.Replace(BuildLife.AdoptStructure(session.Model, "ash-house", BuildLife.AshBathOn(world)));
        BuildPlayTests.Commit(world, session);
        return session;
    }

    /// <summary>Every piece of the ground floor used from the front door, by name when it cannot be.</summary>
    static List<string> Shut(World world)
    {
        var shut = new List<string>();
        foreach (var obj in world.Objects.Where((o) => o.ChunkId == "ash-house" && (o.Story ?? 0) == 0))
        {
            var path = Grid.FindPath(10, 1.5, obj.UseX, obj.UseZ);
            if (path == null || path.Count == 0) { shut.Add(obj.Id); continue; }
            var end = path[^1];
            if (Math.Abs(end.X - obj.UseX) + Math.Abs(end.Z - obj.UseZ) > 0.6) shut.Add($"{obj.Id} ends at {end.X},{end.Z}");
            // And back out again.
            if (Grid.FindPath(obj.UseX, obj.UseZ, 10, 1.5) == null) shut.Add(obj.Id + " (out)");
        }
        return shut;
    }

    static bool ThroughTheDoor(IEnumerable<PathPoint> path) =>
        path.Any((p) => Math.Abs(p.X - AshBath.X) < 0.3 && p.Z > AshBath.DOOR_FROM && p.Z < AshBath.DOOR_TO);

    [Fact]
    public void ANewGamesBathroomIsClosedButForItsDoorAndEveryPieceIsReached()
    {
        try
        {
            var world = Lane();
            Assert.True(BuildLife.AshBathOn(world));
            for (var z = 8.3; z < 12.9; z += 0.1)
            {
                // (The jambs are round-ended in the walk field, so the way through is a little narrower than the door.)
                if (z < AshBath.DOOR_FROM || z > AshBath.DOOR_TO) Assert.True(Grid.BodyBlocked(AshBath.X, z, 0.05));
                else if (Math.Abs(z - (AshBath.DOOR_FROM + AshBath.DOOR_TO) / 2) < 0.25) Assert.False(Grid.BodyBlocked(AshBath.X, z, 0.05));
            }
            Assert.Empty(Shut(world));
            var tub = world.Objects.Single((o) => o.Id == "ash-tub");
            Assert.False(Grid.BodyBlocked(tub.UseX, tub.UseZ));
            foreach (var id in new[] { "ash-tub", "ash-sink", "ash-shower", "ash-toilet" })
            {
                var piece = world.Objects.Single((o) => o.Id == id);
                Assert.True(piece.UseX > AshBath.X + 0.3, id);
                Assert.True(ThroughTheDoor(Grid.FindPath(9, 11, piece.UseX, piece.UseZ)!), id);
            }
        }
        finally { Done(); }
    }

    [Fact]
    public void ItScoresAsABathroomAndNothingOnTheLaneTakesItForARenovation()
    {
        try
        {
            var world = Lane();
            var bath = HomeRooms.RoomAt(world, 14, 10.5, 0)!;
            Assert.Equal("bathroom", bath.Kind);
            Assert.Equal("living room", HomeRooms.RoomAt(world, 9.6, 11.2, 0)!.Kind);
            var baked = HomeRooms.BakedScore(world, "ash-house");
            Adopt(world);
            Assert.Equal("bathroom", HomeRooms.RoomAt(world, 14, 10.5, 0)!.Kind);
            Assert.True(HomeRooms.HouseScore(world, "ash-house") - baked < HomeRooms.NOTICE_GAIN);
        }
        finally { Done(); }
    }

    [Fact]
    public void ResidentsWashInTheTubAndTheShower()
    {
        try
        {
            var world = Lane();
            var mira = world.Agents.First((a) => a.Id == "mira");
            foreach (var id in new[] { "ash-tub", "ash-shower", "ash-toilet", "ash-bed" })
            {
                (mira.X, mira.Z, mira.Story, mira.Action, mira.Channels, mira.Queue) = (8.5, 11.3, null, null, null, new List<QueuedUse>());
                var piece = world.Objects.Single((o) => o.Id == id);
                piece.OccupantId = null;
                var offer = ObjectActions.OffersFor(piece).First();
                Actions.QueueUse(world, mira, id, offer.Id);
                var used = false;
                for (var i = 0; i < 4000 && !used; i++)
                {
                    SimLoop.Simulate(world, Time.SUBSTEP);
                    used = Channels.ActivitiesOf(mira).Any((a) => a.Type == "use" && a.ObjectId == id);
                }
                Assert.True(used, id);
            }
        }
        finally { Done(); }
    }

    [Fact]
    public void BuildModeTakesTheWallAndDoorInAndLeavesNoStub()
    {
        try
        {
            var world = Lane();
            var session = Adopt(world);
            var model = session.Model;
            Assert.Single(model.Walls, (w) => Math.Abs(w.A.X - AshBath.X) < 0.01 && Math.Abs(w.B.X - AshBath.X) < 0.01);
            var door = Assert.Single(model.Openings, (o) => o.Id == AshBath.DOOR_ID);
            Assert.Equal(AshBath.WALL_ID, door.WallId);
            Assert.Empty(Shut(world));
            // Everything the house came with is there too, the tub used from inside.
            foreach (var def in Builtins.Of("ash-house").Where((d) => !d.Spare)) Assert.Contains(model.Furniture, (p) => p.Builtin == def.Id);
            Assert.Equal(AshBath.TUB_USE.Z, world.Objects.Single((o) => o.Id == "ash-tub").UseZ, 6);
            // It is an ordinary wall: it can be taken down, and stays down through a save.
            Assert.True(session.RemoveWall(AshBath.WALL_ID).Ok);
            BuildPlayTests.Commit(world, session);
            Assert.False(Grid.BodyBlocked(AshBath.X, 11.8, 0.05));
            var loaded = SaveFormat.LoadWorld(SaveFormat.SaveWorld(world));
            BuildLife.PublishHousehold(loaded);
            Assert.False(Grid.BodyBlocked(AshBath.X, 11.8, 0.05));
        }
        finally { Done(); }
    }

    [Fact]
    public void ASaveKeepsTheBathroomAndAnOlderSaveKeepsItsOpenRoom()
    {
        try
        {
            var world = Lane();
            var text = SaveFormat.SaveWorld(world);
            BuildLife.ResetPublished();
            var loaded = SaveFormat.LoadWorld(text);
            BuildLife.PublishHousehold(loaded);
            Assert.True(BuildLife.AshBathOn(loaded));
            Assert.True(Grid.BodyBlocked(AshBath.X, 9, 0.05));
            Assert.Equal(AshBath.TUB_USE.Z, loaded.Objects.Single((o) => o.Id == "ash-tub").UseZ, 6);
            Assert.Equal(JsonNode.Parse(text)!["world"]!["town"]!.ToJsonString(), JsonNode.Parse(SaveFormat.SaveWorld(loaded))!["world"]!["town"]!.ToJsonString());

            var old = WithoutTheFlag(world);
            Assert.False(BuildLife.AshBathOn(old));
            Assert.False(Grid.BodyBlocked(AshBath.X, 9, 0.05));
            var tub = old.Objects.Single((o) => o.Id == "ash-tub");
            Assert.Equal((12.85, 8.86), (tub.UseX, tub.UseZ));
            Assert.DoesNotContain("ashBath", SaveFormat.SaveWorld(old));
            Assert.DoesNotContain("ashBath", SaveFormat.SaveWorld(Worlds.CreateWorld(7)));
        }
        finally { Done(); }
    }

    [Fact]
    public void AnOlderSaveWhosePlayerEditedAshHouseLoadsAsItWas()
    {
        try
        {
            var old = WithoutTheFlag(Lane());
            var session = Adopt(old);
            Assert.DoesNotContain(session.Model.Walls, (w) => w.Id == AshBath.WALL_ID);
            Assert.True(session.RemoveFurniture(Builtins.PieceId("ash-tub")).Ok);
            Assert.True(session.AddWall(new WallSegment { Id = "mine", A = new Vec2(4, 10.9), B = new Vec2(5.6, 10.9), Thickness = 0.12, Height = 2.7, Story = 0 }).Ok);
            BuildPlayTests.Commit(old, session);
            var walls = session.Model.Walls.Select((w) => (w.Id, w.A, w.B)).ToList();
            var text = SaveFormat.SaveWorld(old);
            BuildLife.ResetPublished();
            var loaded = SaveFormat.LoadWorld(text);
            BuildLife.PublishHousehold(loaded);
            Assert.Equal(walls, loaded.Building.Walls.Select((w) => (w.Id, w.A, w.B)).ToList());
            Assert.DoesNotContain(loaded.Objects, (o) => o.Id == "ash-tub");
            Assert.False(Grid.BodyBlocked(AshBath.X, 9, 0.05));
            Assert.Equal(WorldOf(text), WorldOf(SaveFormat.SaveWorld(loaded)));
        }
        finally { Done(); }
    }
}

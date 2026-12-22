using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Building;
using Hearth.Core.Sim;
using Xunit;
using Layout = Hearth.Core.Sim.Layout;

namespace Hearth.Core.Tests.Sim;

/// <summary>
/// Someone who moves in while the game is running finds a bed, food and somewhere to wash: in a house as the lane has it,
/// in one the player has edited (where nothing built or cleared is touched), and through a save.
/// </summary>
[Collection("Walk field")]
public class NewcomerTests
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

    static Agent P(World w, string id) => w.Agents.First((a) => a.Id == id);
    static List<SimObject> Beds(World w, string house) => w.Objects.Where((o) => o.ChunkId == house && o.Kind == "bed").ToList();

    static BuildingSession Adopt(World world, string house)
    {
        var session = new BuildingSession("cinder-lane", world.Building);
        session.Replace(Builtins.Adopt(BuildLife.AdoptStructure(session.Model, house, BuildLife.AshBathOn(world)), world));
        BuildPlayTests.Commit(world, session);
        return session;
    }

    static void Overlaps(World world, string house, List<string> bad)
    {
        var here = world.Objects.Where((o) => o.ChunkId == house && (o.Story ?? 0) == 0 && o.Block != null && o.Fixture != "rug").ToList();
        foreach (var a in here)
            foreach (var b in here)
            {
                if (string.CompareOrdinal(a.Id, b.Id) >= 0 || (!Furnish.IsSpare(a.Id) && !Furnish.IsSpare(b.Id))) continue;
                if (Math.Abs(a.X - b.X) < (a.Block!.Sx + b.Block!.Sx) / 2 && Math.Abs(a.Z - b.Z) < (a.Block.Sz + b.Block.Sz) / 2) bad.Add($"{a.Id} in {b.Id}");
            }
        foreach (var obj in here)
            foreach (var bed in here.Where((o) => Furnish.IsSpare(o.Id) && o.Id != obj.Id))
                if (Math.Abs(obj.UseX - bed.X) < bed.Block!.Sx / 2 + 0.2 && Math.Abs(obj.UseZ - bed.Z) < bed.Block.Sz / 2 + 0.2) bad.Add($"{bed.Id} stands where {obj.Id} is used from");
    }

    [Fact]
    public void EveryPlaceSetAsideForABedIsClearAndReached()
    {
        try
        {
            var world = Lane();
            foreach (var home in world.Households.ToList())
            {
                // Fill the house: one arrival after another, until its places are taken.
                var places = Furnish.SPARES.Count((p) => p.ChunkId == home.HomeChunkId);
                for (var i = 0; i < places; i++)
                {
                    home.MemberIds.AddRange(Enumerable.Range(0, Math.Max(1, Beds(world, home.HomeChunkId).Count - home.MemberIds.Count + 1)).Select((k) => $"guest-{i}-{k}"));
                    Furnish.Settle(world, home.Id);
                }
                Assert.Equal(places, world.Objects.Count((o) => o.ChunkId == home.HomeChunkId && Furnish.IsSpare(o.Id)));
            }
            var bad = new List<string>();
            foreach (var structure in Layout.STRUCTURES.Where((s) => s.Kind == "house"))
            {
                Overlaps(world, structure.Id, bad);
                foreach (var obj in world.Objects.Where((o) => o.ChunkId == structure.Id && Furnish.IsSpare(o.Id)))
                {
                    var (hx, hz) = (obj.Block!.Sx / 2, obj.Block.Sz / 2);
                    if (obj.X - hx < structure.MinX + 0.11 || obj.X + hx > structure.MaxX - 0.11 || obj.Z - hz < structure.MinZ + 0.11 || obj.Z + hz > structure.MaxZ - 0.11) bad.Add(obj.Id + " in the outer wall");
                    foreach (var wall in Layout.WALLS.Where((w) => w.StructureId == structure.Id))
                        if (Math.Abs(wall.X - obj.X) < wall.Sx / 2 + hx && Math.Abs(wall.Z - obj.Z) < wall.Sz / 2 + hz) bad.Add($"{obj.Id} in a wall at {wall.X},{wall.Z}");
                    var north = Steps.DoorFacesNorth(structure);
                    if (Grid.BodyBlocked(obj.UseX, obj.UseZ)) bad.Add(obj.Id + " cannot be stood at");
                    if (Grid.FindPath(structure.DoorX!.Value, north ? structure.MaxZ + 1.5 : structure.MinZ - 1.5, obj.UseX, obj.UseZ) == null) bad.Add(obj.Id + " not reached");
                }
            }
            Assert.True(bad.Count == 0, string.Join("; ", bad));
        }
        finally { Done(); }
    }

    [Fact]
    public void WhoeverMovesInHasABedSleepsInItAndItSurvivesASave()
    {
        try
        {
            var world = Lane();
            // Maple House: one resident, one bed.
            Assert.Single(Beds(world, "maple-house"));
            var maren = P(world, "maren");
            Life.Relocate(world, maren, "maple");
            Assert.Equal(2, Beds(world, "maple-house").Count);
            var bed = world.Objects.Single((o) => o.Id == "maple-spare-bed-1");
            Assert.True(Furnish.IsSpare(bed.Id));
            // Both can be in bed at once.
            world.Objects.Single((o) => o.Id == "maple-bed").OccupantId = "nia";
            (maren.X, maren.Z, maren.Action, maren.Channels, maren.Queue) = (10, -14, null, null, new List<QueuedUse>());
            Assert.True(Actions.QueueUse(world, maren, bed.Id, "sleep").Ok);
            var slept = false;
            for (var i = 0; i < 4000 && !slept; i++)
            {
                SimLoop.Simulate(world, Time.SUBSTEP);
                slept = Channels.ActivitiesOf(maren).Any((a) => a.Type == "use" && a.ObjectId == bed.Id);
            }
            Assert.True(slept);
            var loaded = SaveFormat.LoadWorld(SaveFormat.SaveWorld(world));
            Assert.Equal(bed.X, loaded.Objects.Single((o) => o.Id == bed.Id).X);
            // Moving away and back brings no second one.
            Life.Relocate(world, maren, "orchard");
            Life.Relocate(world, maren, "maple");
            Assert.Equal(2, Beds(world, "maple-house").Count);
        }
        finally { Done(); }
    }

    [Fact]
    public void SomeoneMadeInTheCreatorGetsABedToo()
    {
        try
        {
            var world = Lane();
            var before = Beds(world, "willow-house").Count;
            var members = Hearth.Core.Creator.CreatorDraft.MembersOf(world, "willow");
            var like = Hearth.Core.Creator.CreatorDraft.MembersOf(world, "maple")[0];
            members.Add(new Hearth.Core.Creator.Member { First = "Ines", Family = "Vale", Look = like.Look, Wearing = like.Wearing });
            Assert.Single(Hearth.Core.Creator.CreatorDraft.CommitMembers(world, "willow", members));
            Assert.Equal(before + 1, Beds(world, "willow-house").Count);
        }
        finally { Done(); }
    }

    [Fact]
    public void InAnEditedHouseTheBedStandsClearOfWhatThePlayerBuiltAndClearedPiecesStayCleared()
    {
        try
        {
            var world = Lane();
            var session = Adopt(world, "maple-house");
            // The player clears the cupboard and the sink, and builds across the back of the house.
            Assert.True(session.RemoveFurniture(Builtins.PieceId("maple-cupboard")).Ok);
            Assert.True(session.RemoveFurniture(Builtins.PieceId("maple-sink")).Ok);
            Assert.True(session.AddFurniture(new FurniturePiece { Id = "mine", Kind = "table", Position = new Vec2(10, -22), Rotation = 0, Footprint = new Footprint(1.4, 0.8), Story = 0 }).Ok);
            BuildPlayTests.Commit(world, session);
            var before = world.Building!.Furniture.Select((p) => (p.Id, p.Position, p.Rotation)).ToList();
            Life.Relocate(world, P(world, "maren"), "maple");
            var model = world.Building!;
            foreach (var piece in before) Assert.Contains(model.Furniture, (p) => (p.Id, p.Position, p.Rotation) == piece);
            Assert.True(Builtins.Cleared(model, "maple-cupboard"));
            Assert.True(Builtins.Cleared(model, "maple-sink"));
            Assert.Equal(3, model.Furniture.Count - before.Count);
            foreach (var kind in new[] { "bed", "cupboard", "sink" })
            {
                var obj = world.Objects.Single((o) => o.Id == $"raised-newcomer-{kind}-1");
                Assert.Null(obj.Unreachable);
                Assert.NotNull(Grid.FindPath(10, -10.5, obj.UseX, obj.UseZ));
            }
            // An ordinary piece: it can be cleared, saved and loaded, and nobody new means nothing new.
            var loaded = SaveFormat.LoadWorld(SaveFormat.SaveWorld(world));
            Assert.Contains(loaded.Building!.Furniture, (p) => p.Id == "newcomer-bed-1");
            Furnish.Settle(world, "maple");
            Assert.Equal(before.Count + 3, world.Building!.Furniture.Count);
        }
        finally { Done(); }
    }

    [Fact]
    public void BuildModeTakesANewcomersBedInAndNotTheEmptyPlaces()
    {
        try
        {
            var world = Lane();
            Life.Relocate(world, P(world, "maren"), "maple");
            var session = Adopt(world, "maple-house");
            var spares = session.Model.Furniture.Where((p) => p.Builtin != null && Furnish.IsSpare(p.Builtin)).ToList();
            var bed = Assert.Single(spares);
            Assert.Equal("maple-spare-bed-1", bed.Builtin);
            var moved = Revise.TryMoveFurniture(session.Model, bed.Id, new Vec2(bed.Position.X + 0.3, bed.Position.Z));
            Assert.True(moved.Ok);
            session.Replace(moved.Value!);
            BuildPlayTests.Commit(world, session);
            Assert.Equal(bed.Position.X + 0.3, world.Objects.Single((o) => o.Id == bed.Builtin).X, 6);
        }
        finally { Done(); }
    }

    [Fact]
    public void AnAbandonedHouseSomeoneComesToIsFurnishedAndTheParityWorldIsLeftAlone()
    {
        try
        {
            var world = Lane();
            world.Objects.RemoveAll((o) => o.Id is "cedar-bed" or "cedar-sink");
            Life.Relocate(world, P(world, "maren"), "cedar");
            Assert.Contains(world.Objects, (o) => o.Id == "cedar-bed");
            Assert.Contains(world.Objects, (o) => o.Id == "cedar-sink");
            Assert.Equal(2, Beds(world, "cedar-house").Count);

            var parity = Worlds.CreateWorld(7);
            Life.Ensure(parity);
            var count = parity.Objects.Count;
            Life.Relocate(parity, P(parity, "maren"), "maple");
            Assert.Equal(count, parity.Objects.Count);
        }
        finally { Done(); }
    }

    [Fact]
    public void OnlyTheHouseholdCanBeCalledOff()
    {
        try
        {
            var world = Lane();
            var mira = P(world, "mira");
            var jonah = P(world, "jonah");
            var nia = P(world, "nia");
            foreach (var who in new[] { jonah, nia, mira })
            {
                (who.Action, who.Channels, who.Queue) = (null, null, new List<QueuedUse>());
                Assert.Null(HouseholdSay.Stoppable(mira, who));
                Actions.QueueWalk(world, who, who.X + 1, who.Z, 0);
            }
            Assert.NotNull(HouseholdSay.Stoppable(mira, jonah));
            Assert.Null(HouseholdSay.Stoppable(mira, nia));
            Assert.Null(HouseholdSay.Stoppable(mira, mira));
            Assert.True(HouseholdSay.Shares(mira, mira));
        }
        finally { Done(); }
    }
}

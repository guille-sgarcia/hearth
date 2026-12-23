using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Building;
using Hearth.Core.Sim;
using Xunit;
using Layout = Hearth.Core.Sim.Layout;
using Model = Hearth.Core.Building.Model;

namespace Hearth.Core.Tests.Sim;

/// <summary>What a new game's houses are given to enjoy (<see cref="Furnish.COMFORTS"/>).</summary>
[Collection("Walk field")]
public class ComfortTests
{
    static World Lane()
    {
        BuildLife.ResetPublished();
        var world = Worlds.CreateLane(7);
        Life.Ensure(world);
        BuildLife.PublishHousehold(world);
        return world;
    }

    static readonly string[] FUN = { "television", "bookcase", "stereo", "radio" };

    [Fact]
    public void EveryHomeHasSomethingToEnjoyAndADeskWhereTheWorkAsksForOne()
    {
        var world = Lane();
        foreach (var home in world.Households)
            Assert.Contains(world.Objects, (o) => o.ChunkId == home.HomeChunkId && FUN.Contains(ObjectActions.FixtureOf(o)));
        foreach (var house in new[] { "birch-house", "willow-house", "moss-house", "orchard-house" })
        {
            var desk = world.Objects.Single((o) => o.ChunkId == house && ObjectActions.FixtureOf(o) == "desk");
            var who = world.Agents.First((a) => a.HomeChunkId == house);
            var offers = LiveOffers.For(world, who, desk).Select((o) => o.Id).ToList();
            Assert.Contains("write", offers);
            Assert.Contains("study", offers);
        }
    }

    [Fact]
    public void EachStandsClearAndIsReached()
    {
        var world = Lane();
        // With every newcomer's bed in as well.
        foreach (var spare in Furnish.SPARES)
            world.Objects.Add(new SimObject { Id = spare.Id, Kind = "bed", Fixture = "bed", ChunkId = spare.ChunkId, X = spare.X, Z = spare.Z, UseX = spare.UseX, UseZ = spare.UseZ, Block = new Block(spare.Sx, spare.Sz) });
        var bad = new List<string>();
        foreach (var piece in Furnish.COMFORTS)
        {
            var house = Layout.StructureById(piece.ChunkId)!;
            var (hx, hz) = (piece.Sx / 2, piece.Sz / 2);
            foreach (var other in world.Objects.Where((o) => o.ChunkId == piece.ChunkId && o.Id != piece.Id && o.Block != null))
            {
                if (Math.Abs(other.X - piece.X) < hx + other.Block!.Sx / 2 && Math.Abs(other.Z - piece.Z) < hz + other.Block.Sz / 2) bad.Add($"{piece.Id} in {other.Id}");
                if (Math.Abs(other.UseX - piece.X) < hx + 0.1 && Math.Abs(other.UseZ - piece.Z) < hz + 0.1) bad.Add($"{piece.Id} stands where {other.Id} is used from");
                if (Math.Abs(piece.UseX - other.X) < other.Block.Sx / 2 + 0.1 && Math.Abs(piece.UseZ - other.Z) < other.Block.Sz / 2 + 0.1) bad.Add($"{piece.Id} is used from inside {other.Id}");
            }
            foreach (var wall in Layout.WALLS.Where((w) => w.StructureId == piece.ChunkId))
                if (Math.Abs(wall.X - piece.X) < wall.Sx / 2 + hx - 0.005 && Math.Abs(wall.Z - piece.Z) < wall.Sz / 2 + hz - 0.005) bad.Add($"{piece.Id} in a wall at {wall.X},{wall.Z}");
            var north = Steps.DoorFacesNorth(house);
            if (Grid.BodyBlocked(piece.UseX, piece.UseZ)) bad.Add($"{piece.Id} cannot be stood at");
            else if (Grid.FindPath(house.DoorX!.Value, north ? house.MaxZ + 1.5 : house.MinZ - 1.5, piece.UseX, piece.UseZ) == null) bad.Add($"{piece.Id} not reached");
        }
        Assert.True(bad.Count == 0, string.Join("; ", bad));
    }

    [Fact]
    public void ATelevisionIsWatchedFromTheChairBeforeIt()
    {
        var world = Lane();
        foreach (var house in new[] { "maple", "moss" })
        {
            var screen = world.Objects.Single((o) => o.Id == $"{house}-television");
            Assert.Equal($"{house}-armchair", ObjectActions.SeatBeside(world, screen, "nobody")?.Id);
        }
    }

    [Fact]
    public void OnlyANewGameHasThem()
    {
        Assert.DoesNotContain(Worlds.CreateWorld(7).Objects, (o) => Furnish.COMFORTS.Any((p) => p.Id == o.Id));
        // A save from before them: they are not slipped in, by a load, a newcomer or build mode.
        BuildLife.ResetPublished();
        var world = Lane();
        world.Objects = world.Objects.Where((o) => Furnish.COMFORTS.All((p) => p.Id != o.Id)).ToList();
        static BuildingSession Built(World w) => new("cinder-lane", w.Building);
        var old = SaveFormat.LoadWorld(SaveFormat.SaveWorld(world));
        Furnish.Settle(old, "maple");
        var shell = Builtins.Adopt(BuildLife.AdoptStructure(Built(old).Model, "maple-house"), old);
        Assert.DoesNotContain(old.Objects, (o) => Furnish.COMFORTS.Any((p) => p.Id == o.Id));
        Assert.DoesNotContain(shell.Furniture, (p) => p.Builtin != null && Furnish.IsExtra(p.Builtin));
    }

    [Fact]
    public void ASaveKeepsThemAndWhatThePlayerClearsStaysGone()
    {
        try
        {
            var world = SaveFormat.LoadWorld(SaveFormat.SaveWorld(Lane()));
            foreach (var piece in Furnish.COMFORTS) Assert.Equal(piece.Fixture, ObjectActions.FixtureOf(world.Objects.Single((o) => o.Id == piece.Id)));
            BuildLife.ResetPublished();
            var session = new BuildingSession("cinder-lane", world.Building);
            session.Replace(Builtins.Adopt(BuildLife.AdoptStructure(session.Model, "maple-house"), world));
            var model = Model.CloneModel(session.Model);
            Assert.Contains(model.Furniture, (p) => p.Builtin == "maple-television" && p.Catalog == "television");
            model.Furniture.RemoveAll((p) => p.Builtin == "maple-television");
            world.Building = model;
            world.BuildRevision += 1;
            BuildLife.PublishHousehold(world);
            Assert.DoesNotContain(world.Objects, (o) => o.Id == "maple-television");
            var again = SaveFormat.LoadWorld(SaveFormat.SaveWorld(world));
            BuildLife.ResetPublished();
            BuildLife.PublishHousehold(again);
            Furnish.Settle(again, "maple");
            Assert.DoesNotContain(again.Objects, (o) => o.Id == "maple-television");
            Assert.Contains(again.Objects, (o) => o.Id == "maple-armchair");
        }
        finally { BuildLife.ResetPublished(); }
    }
}

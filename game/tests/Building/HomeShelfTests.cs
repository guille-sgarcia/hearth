using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using Hearth.Core.Building;
using Hearth.Core.Sim;
using Xunit;
using Catalog = Hearth.Core.Building.Catalog;

namespace Hearth.Core.Tests.Sim;

/// <summary>The home set: every card has a model of its size, three grades that differ and are worth their price, and something to do with it.</summary>
[Collection("Walk field")]
public class HomeShelfTests
{
    static string Props([System.Runtime.CompilerServices.CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "../../../public/models/props"));

    sealed record Model(double[] Min, double[] Max, int Triangles, List<string> Materials);

    /// <summary>The size, triangles and materials a GLB declares.</summary>
    static Model Read(string file)
    {
        var bytes = File.ReadAllBytes(file);
        using var doc = JsonDocument.Parse(Encoding.UTF8.GetString(bytes, 20, BitConverter.ToInt32(bytes, 12)));
        var root = doc.RootElement;
        var accessors = root.GetProperty("accessors");
        var min = new[] { 99.0, 99, 99 };
        var max = new[] { -99.0, -99, -99 };
        var triangles = 0;
        var materials = new List<string>();
        // (A part that moves is a node of its own, measured from its pivot: a bar, a belt.)
        var pivots = new Dictionary<int, double[]>();
        foreach (var node in root.GetProperty("nodes").EnumerateArray())
            if (node.TryGetProperty("mesh", out var held) && node.TryGetProperty("translation", out var off)) pivots[held.GetInt32()] = off.EnumerateArray().Select((v) => v.GetDouble()).ToArray();
        foreach (var (part, pivot) in root.GetProperty("meshes").EnumerateArray().SelectMany((m, i) => m.GetProperty("primitives").EnumerateArray().Select((p) => (p, pivots.GetValueOrDefault(i) ?? new double[3]))))
        {
            var at = accessors[part.GetProperty("attributes").GetProperty("POSITION").GetInt32()];
            for (var i = 0; i < 3; i++)
            {
                min[i] = Math.Min(min[i], at.GetProperty("min")[i].GetDouble() + pivot[i]);
                max[i] = Math.Max(max[i], at.GetProperty("max")[i].GetDouble() + pivot[i]);
            }
            triangles += accessors[part.GetProperty("indices").GetInt32()].GetProperty("count").GetInt32() / 3;
            materials.Add(root.GetProperty("materials")[part.GetProperty("material").GetInt32()].GetProperty("name").GetString()!);
        }
        return new Model(min, max, triangles, materials);
    }

    static Model Of(ShelfEntry entry) => Read(Path.Combine(Props(), entry.Catalog + ".glb"));

    static IEnumerable<ShelfEntry> All => HomeShelf.GRADED.Concat(HomeShelf.DECOR);

    [Fact]
    public void EveryCardHasAModelThatFillsItsFootprint()
    {
        Assert.Equal(68, All.Count());
        // (A card is found by its id, whichever shelf it is on.)
        var ids = Catalog.BuildShelf(new List<string>()).Select((e) => e.Id).ToList();
        Assert.All(All, (entry) => Assert.Equal(1, ids.Count((id) => id == entry.Id)));
        foreach (var entry in All)
        {
            var model = Of(entry);
            Assert.InRange(model.Triangles, 500, 6000);
            var width = model.Max[0] - model.Min[0];
            var depth = model.Max[2] - model.Min[2];
            // (Nothing on the shelf takes less than 0.4 m, and leaves may lean out of their pot.)
            var lean = entry.Use == "plant" ? 0.13 : 0.06;
            Assert.True(width <= entry.Footprint!.Width + lean && depth <= entry.Footprint.Depth + lean, $"{entry.Id} is {width:0.00} by {depth:0.00}");
            Assert.True(width >= entry.Footprint.Width - 0.12 || entry.Footprint.Width <= 0.5, $"{entry.Id} is only {width:0.00} wide");
            // The floor is at its foot, but for what hangs.
            if (entry.Mount != "wall") Assert.InRange(model.Min[1], -0.005, 0.02);
        }
    }

    [Fact]
    public void ASwatchOnTheCardHasSomethingOfThePieceToColour()
    {
        string[] wood = { "wood", "board" }, cloth = { "cloth", "shade" };
        foreach (var entry in All)
        {
            var names = Of(entry).Materials;
            foreach (var group in (entry.Swatches ?? "").Split('+', StringSplitOptions.RemoveEmptyEntries))
                Assert.True(names.Any((n) => (group == Swatches.FABRIC ? cloth : wood).Any(n.Contains)), $"{entry.Id} has nothing to take a {group} swatch");
        }
    }

    [Fact]
    public void EachKindComesPlainGoodAndFineAndEachIsAnotherThing()
    {
        var kinds = HomeShelf.GRADED.GroupBy((e) => e.Id[..e.Id.LastIndexOf('-')]).ToList();
        Assert.Equal(new[] { "bed", "sofa", "chair", "table", "stove", "fridge", "sink", "bath", "desk", "tv", "lamp", "treadmill", "weights" }, kinds.Select((k) => k.Key));
        foreach (var kind in kinds)
        {
            var three = kind.ToList();
            Assert.Equal(new[] { 0, 1, 2 }, three.Select((e) => e.Grade));
            Assert.Single(three.Select((e) => e.Use).Distinct());
            for (var i = 1; i < 3; i++)
            {
                Assert.True(three[i].Price >= three[i - 1].Price * 2, $"{three[i].Id} is hardly dearer");
                Assert.True(three[i].Decor > three[i - 1].Decor);
                // Told apart at a glance: other materials, not the last one's shape in another size.
                Assert.NotEqual(Of(three[i - 1]).Materials.OrderBy((m) => m), Of(three[i]).Materials.OrderBy((m) => m));
            }
        }
    }

    [Fact]
    public void WhatHasAUseOffersSomethingToDo()
    {
        foreach (var entry in All.Where((e) => e.Use != null))
        {
            var piece = new FurniturePiece { Id = "x", Kind = "prop", Catalog = entry.Catalog, Position = new Vec2(0, 0), Footprint = entry.Footprint! };
            var fixture = BuildLife.FixtureOfPiece(piece);
            Assert.NotNull(fixture);
            Assert.NotEmpty(ObjectActions.OffersFor(new SimObject { Id = "raised-x", Kind = fixture!, Fixture = fixture, Label = entry.Label }));
        }
    }

    [Fact]
    public void ASmallThingStandsOnTheTableItIsPutOn()
    {
        FurniturePiece Put(string id, double x, double z) => new() { Id = id, Kind = "prop", Catalog = "home/" + id, Position = new Vec2(x, z), Footprint = Catalog.FURNISH_SHELF.Single((e) => e.Id == id).Footprint! };
        var table = Put("table-plain", 0, 0);
        var jug = Put("vase-flowers", 0.2, 0.1);
        var model = new HouseholdModel { Furniture = new List<FurniturePiece> { table, jug } };
        Assert.Equal(0.75, Catalog.TopUnder(model, jug.Position, 0));
        Assert.Equal(0, Catalog.TopUnder(model, new Vec2(2, 2), 0));
        Assert.Equal(0, Catalog.TopUnder(model, jug.Position, 1));
        Assert.False(Occupy.Blocks(jug));
        // A click takes the jug, not the table under it.
        Assert.Equal("vase-flowers", Edit.FurnitureAt(model, jug.Position)!.Id);
        Assert.Equal("table-plain", Edit.FurnitureAt(model, new Vec2(-0.4, 0))!.Id);
    }

    [Fact]
    public void AnEaselIsPaintedAtAndAGuitarTeachesMusic()
    {
        Assert.Contains(Crafts.EveryOffer, (o) => o.Fixture == "easel" && o.Offer.Label == Crafts.PAINT);
        Assert.Equal("paint at easel", Acts.ForUse("craft", "easel", Crafts.PAINT).Id);
        Assert.Equal("play guitar", Acts.ForUse("strum", "guitar", ObjectActions.GUITAR).Id);
        var mat = new SimObject { Id = "raised-mat", Kind = "mat", Fixture = "mat" };
        Assert.Equal(Crafts.EXERCISE, ObjectActions.OffersFor(mat).Single().Label);
    }

    static (World World, BuildingSession Session) Adopted()
    {
        BuildLife.ResetPublished();
        var world = Worlds.CreateLane(7);
        Life.Ensure(world);
        var session = new BuildingSession("cinder-lane", world.Building);
        session.Replace(BuildLife.AdoptStructure(session.Model, "ash-house"));
        BuildPlayTests.Commit(world, session);
        return (world, session);
    }

    static FurniturePiece Lay(BuildingSession session, string id, Vec2 near, double rotation = 0)
    {
        var entry = Catalog.FURNISH_SHELF.Single((e) => e.Id == id);
        for (var ring = 0; ring < 24; ring++)
            for (var k = 0; k < Math.Max(1, ring * 6); k++)
            {
                var angle = k * Math.PI * 2 / Math.Max(1, ring * 6);
                var piece = new FurniturePiece { Id = id + "-1", Kind = "prop", Catalog = entry.Catalog, Position = new Vec2(near.X + Math.Cos(angle) * ring * 0.25, near.Z + Math.Sin(angle) * ring * 0.25), Rotation = rotation, Footprint = entry.Footprint!, Story = 0 };
                if (session.AddFurniture(piece).Ok) return piece;
            }
        throw new InvalidOperationException("no room for " + id);
    }

    [Fact]
    public void AFineOneOffTheShelfWorksAsWellAsOneBetteredFromThePurse()
    {
        try
        {
            var (world, session) = Adopted();
            Lay(session, "chair-fine", new Vec2(9.6, 11.2));
            Lay(session, "chair-plain", new Vec2(8.2, 11.2));
            Lay(session, "tv-good", new Vec2(7, 10.5));
            BuildPlayTests.Commit(world, session);
            Assert.Equal(2, HomePurse.Grade(world, "raised-chair-fine-1"));
            Assert.Equal(0, HomePurse.Grade(world, "raised-chair-plain-1"));
            Assert.Equal(1, HomePurse.Grade(world, "raised-tv-good-1"));
            Assert.Equal(0, HomePurse.Grade(world, "raised-no-such"));
            Assert.Equal("television", world.Objects.Single((o) => o.Id == "raised-tv-good-1").Fixture);
            // It is felt in the room it stands in.
            var things = HomeRooms.RoomAt(world, 9.6, 11.2, 0)!;
            Assert.Contains(things.Factors, (f) => f.Label is "Good things" or "Fine things");
        }
        finally
        {
            BuildLife.ResetPublished();
            Occupy.SetWalkField(null);
        }
    }

    [Fact]
    public void WhoeverSitsOnATuckedInChairFacesItsTable()
    {
        var chair = new SimObject { Id = "raised-chair-1", Kind = "sofa", Fixture = "seat", X = 1, Z = 1, UseX = 1.7, UseZ = 1, Front = 0 };
        var faces = ObjectActions.SeatFacing(chair);
        Assert.Equal(0, faces.X, 6);
        Assert.Equal(1, faces.Z, 6);
        chair.Front = null;
        Assert.Equal(1, ObjectActions.SeatFacing(chair).X, 6);
    }
}

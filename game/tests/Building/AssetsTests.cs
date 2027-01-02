using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using Hearth.Core.Building;
using Xunit;

namespace Hearth.Core.Tests.Building;

/// <summary>test/building/assets.ts: the JSON chunk of a Blender .glb under src/building/assets.</summary>
internal static class Gltf
{
    static string SourceDirectory([System.Runtime.CompilerServices.CallerFilePath] string file = "") =>
        Path.GetDirectoryName(file)!;

    public static string RepoRoot()
    {
        foreach (var root in new[] { AppContext.BaseDirectory, Directory.GetCurrentDirectory(), SourceDirectory() })
        for (var dir = new DirectoryInfo(root); dir != null; dir = dir.Parent)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "src", "building", "assets"))) return dir.FullName;
        }
        throw new DirectoryNotFoundException("src/building/assets above the test binary");
    }

    public static JsonElement Document(string name)
    {
        var bytes = File.ReadAllBytes(Path.Combine(RepoRoot(), "src", "building", "assets", name));
        var jsonLength = (int)BitConverter.ToUInt32(bytes, 12);
        using var document = JsonDocument.Parse(Encoding.UTF8.GetString(bytes, 20, jsonLength));
        return document.RootElement.Clone();
    }

    public static IEnumerable<JsonElement> Array(JsonElement document, string key) =>
        document.TryGetProperty(key, out var items) && items.ValueKind == JsonValueKind.Array ? items.EnumerateArray() : Enumerable.Empty<JsonElement>();

    public static string Generator(JsonElement document) =>
        document.TryGetProperty("asset", out var asset) && asset.TryGetProperty("generator", out var generator) ? generator.GetString() ?? "" : "";

    public static HashSet<string> NodeNames(JsonElement document) =>
        Array(document, "nodes")
            .Where((node) => node.TryGetProperty("name", out _))
            .Select((node) => node.GetProperty("name").GetString()!)
            .ToHashSet();
}

// assets.test.ts: Blender household assets
public class AssetsTests
{
    [Fact]
    public void ExportsWallsDoorsWindowsRoomsAndFurnitureFromBlender()
    {
        foreach (var (_, file) in Assets.BUILDING_ASSET_FILES)
        {
            var gen = Gltf.Generator(Gltf.Document(file));
            if (file is "table.glb" or "bed.glb" or "pantry.glb" or "seat.glb") Assert.Equal("Hearth fittings", gen);
            else Assert.True(gen.Contains("Blender"), file);
        }
        var house = Gltf.Document(Assets.AssetFile("house"));
        var names = Gltf.NodeNames(house);
        foreach (var name in new[] { "Wall.south", "Wall.south.clapboard", "Wall.south.stone", "Roof.main", "Roof.main.shingle", "Door.front-door", "Window.bay-window-a", "Room.room-0", "Bed.bed", "Pantry.pantry", "Sleeper.bed", "Food.pantry.loaf" })
        {
            Assert.True(names.Contains(name), name);
        }
        var neighborNames = Gltf.NodeNames(Gltf.Document(Assets.AssetFile("stoneHouse")));
        foreach (var name in new[] { "Wall.n-south.stone", "Roof.n-main.slate", "Door.n-door" })
        {
            Assert.True(neighborNames.Contains(name), name);
        }
        var vertices = Gltf.Array(house, "accessors").Sum((accessor) => accessor.TryGetProperty("count", out var count) ? count.GetDouble() : 0);
        Assert.True(vertices > 1000, $"expected a modeled house, got {vertices} accessor elements");
    }

    [Fact]
    public void ExportsTheBathroomFixturesWithTheirKitNames()
    {
        foreach (var (file, node) in new[] { ("toilet.glb", "Toilet.kit"), ("bathroom-sink.glb", "Sink.kit"), ("shower.glb", "Shower.kit"), ("tub.glb", "Tub.kit") })
        {
            var document = Gltf.Document(file);
            if (file == "shower.glb")
            {
                Assert.Equal("Hearth fittings", Gltf.Generator(document));
                var hinge = Gltf.Array(document, "nodes").Single(n => n.GetProperty("name").GetString() == "ShowerDoor");
                Assert.Equal(new[] { -0.431, 0.14, 0.428 }, Gltf.Array(hinge, "translation").Select(v => v.GetDouble()).ToArray());
            }
            else if (file is "tub.glb" or "toilet.glb") Assert.Equal("Hearth fittings", Gltf.Generator(document));
            else Assert.True(Gltf.Generator(document).Contains("Blender"), file);
            Assert.True(Gltf.NodeNames(document).Contains(node), node);
        }
    }

    [Fact]
    public void SetsTheYardTreeAndShrubOnTheGround()
    {
        foreach (var (file, nodeName) in new[] { ("yard-tree.glb", "Trunk"), ("shrub.glb", "Stem") })
        {
            var document = Gltf.Document(file);
            var node = Gltf.Array(document, "nodes").FirstOrDefault((item) => item.TryGetProperty("name", out var name) && name.GetString() == nodeName);
            Assert.True(node.ValueKind == JsonValueKind.Object && node.TryGetProperty("mesh", out _), nodeName);
            var mesh = Gltf.Array(document, "meshes").ElementAt(node.GetProperty("mesh").GetInt32());
            var position = mesh.GetProperty("primitives")[0].GetProperty("attributes").GetProperty("POSITION").GetInt32();
            var accessor = Gltf.Array(document, "accessors").ElementAt(position);
            Assert.Equal(0, accessor.GetProperty("min")[1].GetDouble());
        }
    }
}

/// <summary>
/// view.test.ts, without Three.js: the scene graph (syncHouseholdView) belongs to the Godot view and
/// is not ported. What the test checks of the model and of the Blender files is checked here: the
/// session edits the shell in the same city, and every node the view would show exists in its file.
/// </summary>
public class ViewTests
{
    [Fact]
    public void PlacesTheBlenderHouseAKitYardWallAndASleeperWithoutLeavingTheCity()
    {
        var session = new BuildingSession("cinder-reach", Sample.SampleHousehold());
        session.SetTool("wall");
        var added = session.AddWall(B.Wall("extra-yard", 6.4, -2.2, 7.8, -0.4, 0.16, 1));
        Assert.True(added.Ok);
        Assert.True(session.Sleep("bed", "resident", 15).Ok);
        Assert.Equal("cinder-reach", session.WorldId);
        Assert.Equal("resident", session.Model.Beds.Get("bed")?.OccupantId);
        Assert.Equal(0, session.Model.CityAnchor.X);
        Assert.Equal(0, session.Model.CityAnchor.Z);
        var yard = session.Model.Walls.First((wall) => wall.Id == "extra-yard");
        Assert.Equal(B.P(6.4, -2.2), yard.A);
        Assert.Equal(B.P(7.8, -0.4), yard.B);

        var house = Gltf.NodeNames(Gltf.Document(Assets.AssetFile("house")));
        foreach (var name in new[] { "Sleeper.bed", "Window.bay-window-a", "Food.pantry.loaf", "Stair.hall-stair", "Seat.bedroom-seat", "Roof.main", "Roof.main.shingle", "Roof.main.slate", "Wall.south.clapboard", "Wall.south.stone" })
        {
            Assert.True(house.Contains(name), name);
        }

        var neighbor = Sample.StoneNeighbor();
        Assert.True(Math.Abs(neighbor.CityAnchor.X - 12.5) < 0.01);
        var stone = Gltf.NodeNames(Gltf.Document(Assets.AssetFile("stoneHouse")));
        foreach (var name in new[] { "Wall.n-south.stone", "Wall.n-south.clapboard", "Roof.n-main.slate", "Roof.n-main.shingle" })
        {
            Assert.True(stone.Contains(name), name);
        }

        var timber = Sample.TimberHouse();
        Assert.True(timber.CityAnchor.X < -8);
        var timberNodes = Gltf.NodeNames(Gltf.Document(Assets.AssetFile("timberHouse")));
        foreach (var name in new[] { "Wall.t-south.timber", "Wall.t-south.clapboard", "Wall.t-south.brick", "Door.t-door" })
        {
            Assert.True(timberNodes.Contains(name), name);
        }

        var brick = Sample.BrickHouse();
        Assert.True(brick.CityAnchor.X > 18);
        var brickNodes = Gltf.NodeNames(Gltf.Document(Assets.AssetFile("brickHouse")));
        foreach (var name in new[] { "Wall.b-south.brick", "Wall.b-south.stone", "Roof.b-main.slate" })
        {
            Assert.True(brickNodes.Contains(name), name);
        }
    }
}

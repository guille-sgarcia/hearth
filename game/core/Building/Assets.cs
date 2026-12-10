using System.Collections.Generic;

namespace Hearth.Core.Building;

/// <summary>
/// The engine-free part of assets.ts: which Blender glTF files the build tools place, and the kit
/// module sizes. Loading the meshes (`loadBuildingAssets`, Three.js) belongs to the Godot view.
/// </summary>
public static class Assets
{
    /// <summary>glTF written by Blender, under src/building/assets. Keys as in the TypeScript.</summary>
    public static readonly IReadOnlyList<KeyValuePair<string, string>> BUILDING_ASSET_FILES = new KeyValuePair<string, string>[]
    {
        new("house", "ellison-house.glb"),
        new("stoneHouse", "masonry-house.glb"),
        new("timberHouse", "timber-house.glb"),
        new("brickHouse", "brick-row.glb"),
        new("wall", "wall.glb"),
        new("roof", "roof.glb"),
        new("shed", "roof-shed.glb"),
        new("door", "door.glb"),
        new("plankDoor", "door-plank.glb"),
        new("window", "window.glb"),
        new("casement", "window-casement.glb"),
        new("floor", "floor-oak.glb"),
        new("tile", "floor-tile.glb"),
        new("painted", "floor-painted.glb"),
        new("brickFloor", "floor-brick.glb"),
        new("stair", "stair.glb"),
        new("returnStair", "stair-return.glb"),
        new("bed", "bed.glb"),
        new("pantry", "pantry.glb"),
        new("seat", "seat.glb"),
        new("table", "table.glb"),
        new("person", "person.glb"),
    };

    public static string AssetFile(string key)
    {
        foreach (var (name, file) in BUILDING_ASSET_FILES)
        {
            if (name == key) return file;
        }
        throw new KeyNotFoundException(key);
    }

    /// <summary>Unit wall exported along city +X: 1 m long, 2.4 m tall, 0.22 m thick.</summary>
    public static class KIT_WALL
    {
        public const double length = 1;
        public const double height = 2.4;
        public const double thickness = 0.22;
    }

    public static class KIT_DOOR
    {
        public const double width = 1;
        public const double height = 2.05;
    }

    public static class KIT_WINDOW
    {
        public const double width = 1;
        public const double height = 1;
    }

    public static class KIT_STAIR
    {
        public const double run = 2.2;
        public const double rise = 1.6;
        public const double width = 0.9;
    }

    public static class KIT_RETURN
    {
        public const double run = 1.8;
        public const double rise = 1.6;
        public const double width = 1.7;
    }

    public const double FLOOR_MODULE = 0.5;

    public static class KIT_ROOF
    {
        public const double length = 1;
        public const double depth = 4;
        public const double rise = 1.2;
    }
}

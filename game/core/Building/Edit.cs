using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Js;

namespace Hearth.Core.Building;

public readonly record struct Vec3(double X, double Y, double Z);

public readonly record struct Ray(Vec3 Origin, Vec3 Direction);

public sealed record WallHit(string WallId, double Along, double Y, double T);

/// <summary>edit.ts</summary>
public static class Edit
{
    public const double BUILD_GRID = 0.25;
    public static readonly IReadOnlyList<string> FLOOR_CYCLE = new[] { "oak", "tile", "painted", "brick" };
    public static readonly IReadOnlyList<string> EXTERIOR_CYCLE = new[] { "clapboard", "stone", "timber", "brick" };

    public static Vec2 Snap(Vec2 point, double grid = BUILD_GRID) =>
        new(JsMath.Round(point.X / grid) * grid, JsMath.Round(point.Z / grid) * grid);

    /// <summary>Ground hit in household-local meters. Direction does not need to be unit length.</summary>
    public static Vec2? RayOnFloor(Ray ray)
    {
        if (Math.Abs(ray.Direction.Y) < 1e-8) return null;
        var t = -ray.Origin.Y / ray.Direction.Y;
        if (t < 0) return null;
        return new Vec2(ray.Origin.X + ray.Direction.X * t, ray.Origin.Z + ray.Direction.Z * t);
    }

    public static WallHit? HitWall(HouseholdModel model, Ray ray, double? story = null)
    {
        WallHit? best = null;
        var groundTop = Stories.GroundWallTop(model);
        foreach (var wall in model.Walls)
        {
            var wallStory = Stories.StoryOf(wall.Story);
            if (story != null && wallStory != story) continue;
            if (Geom.WallFrame(wall.A, wall.B) is not { } frame) continue;
            var nx = -frame.Uz;
            var nz = frame.Ux;
            var denom = ray.Direction.X * nx + ray.Direction.Z * nz;
            if (Math.Abs(denom) < 1e-6) continue;
            var t = ((wall.A.X - ray.Origin.X) * nx + (wall.A.Z - ray.Origin.Z) * nz) / denom;
            if (t < 0.02) continue;
            var x = ray.Origin.X + ray.Direction.X * t;
            var y = ray.Origin.Y + ray.Direction.Y * t;
            var z = ray.Origin.Z + ray.Direction.Z * t;
            var along = (x - wall.A.X) * frame.Ux + (z - wall.A.Z) * frame.Uz;
            if (along < -0.08 || along > frame.Length + 0.08) continue;
            var localY = y - Stories.StoryBaseY(wallStory, groundTop);
            if (localY < -0.05 || localY > wall.Height + 0.05) continue;
            if (best == null || t < best.T) best = new WallHit(wall.Id, along, localY, t);
        }
        return best;
    }

    public static Opening? OpeningAt(HouseholdModel model, string wallId, double along) =>
        model.Openings.FirstOrDefault((opening) =>
            opening.WallId == wallId && along >= opening.Along - 0.02 && along <= opening.Along + opening.Width + 0.02);

    public static Room? RoomAt(HouseholdModel model, Vec2 point, double story = 0) =>
        Rooms.DeriveRooms(model, story).FirstOrDefault((room) => Geom.PointInPolygon(point, room.Polygon));

    internal static bool InFootprint(Vec2 point, Vec2 position, double rotation, double width, double depth)
    {
        var dx = point.X - position.X;
        var dz = point.Z - position.Z;
        var c = Math.Cos(-rotation);
        var s = Math.Sin(-rotation);
        var lx = dx * c + dz * s;
        var lz = -dx * s + dz * c;
        return Math.Abs(lx) <= width / 2 && Math.Abs(lz) <= depth / 2;
    }

    /// <summary>The piece under a point (on <paramref name="story"/> when given): a small thing before the table it is on, and that before the rug under it.</summary>
    public static FurniturePiece? FurnitureAt(HouseholdModel model, Vec2 point, double? story = null)
    {
        FurniturePiece? rug = null, stands = null;
        foreach (var piece in model.Furniture)
        {
            if (story is { } level && Stories.StoryOf(piece.Story) != level) continue;
            if (!InFootprint(point, piece.Position, piece.Rotation, piece.Footprint.Width, piece.Footprint.Depth)) continue;
            var mount = Catalog.MountOf(piece);
            if (mount == "top") return piece;
            if (mount != "flat") stands ??= piece;
            else rug ??= piece;
        }
        return stands ?? rug;
    }

    /// <summary>The player-placed floor under a point on this story.</summary>
    public static FloorSpan? FloorAt(HouseholdModel model, Vec2 point, double story = 0) =>
        (model.Floors ?? new List<FloorSpan>()).FirstOrDefault((span) =>
            Stories.StoryOf(span.Story) == story && Geom.PointInPolygon(point, Stories.FloorPolygon(span)));

    public static StairRun? StairAt(HouseholdModel model, Vec2 point, double? story = null) =>
        model.Stairs.FirstOrDefault((stair) =>
            (story == null || Stories.StoryOf(stair.Story) == story) &&
            InFootprint(point, stair.Position, stair.Rotation, stair.Run, stair.Width));

    public static string CycleFinish(string? current)
    {
        var index = IndexOf(FLOOR_CYCLE, current ?? "oak");
        return FLOOR_CYCLE[(index + 1) % FLOOR_CYCLE.Count];
    }

    public static string OtherExterior(string? current) => current == "stone" ? "clapboard" : "stone";

    public static string NextExterior(string? current)
    {
        var index = IndexOf(EXTERIOR_CYCLE, current ?? "clapboard");
        return EXTERIOR_CYCLE[(index + 1) % EXTERIOR_CYCLE.Count];
    }

    private static int IndexOf(IReadOnlyList<string> list, string value)
    {
        for (var i = 0; i < list.Count; i += 1)
        {
            if (list[i] == value) return i;
        }
        return -1;
    }

    /// <summary>Distance from a floor point to the ridge segment.</summary>
    public static double RidgeDistance(RoofSpan roof, Vec2 point)
    {
        var dx = roof.B.X - roof.A.X;
        var dz = roof.B.Z - roof.A.Z;
        var len2 = dx * dx + dz * dz;
        if (len2 == 0 || double.IsNaN(len2)) len2 = 1;
        var t = Math.Max(0, Math.Min(1, ((point.X - roof.A.X) * dx + (point.Z - roof.A.Z) * dz) / len2));
        return JsMath.Hypot(point.X - (roof.A.X + dx * t), point.Z - (roof.A.Z + dz * t));
    }

    public static RoofSpan? RoofAt(HouseholdModel model, Vec2 point, double? story = null)
    {
        RoofSpan? best = null;
        var bestDistance = double.PositiveInfinity;
        foreach (var roof in model.Roofs ?? new List<RoofSpan>())
        {
            if (story != null && Stories.StoryOf(roof.Story) != story) continue;
            var dx = roof.B.X - roof.A.X;
            var dz = roof.B.Z - roof.A.Z;
            var len2 = dx * dx + dz * dz;
            if (len2 == 0 || double.IsNaN(len2)) len2 = 1;
            var t = ((point.X - roof.A.X) * dx + (point.Z - roof.A.Z) * dz) / len2;
            if (t < -0.08 || t > 1.08) continue;
            var distance = RidgeDistance(roof, point);
            if (distance > roof.Depth / 2 + 0.15) continue;
            if (distance < bestDistance)
            {
                best = roof;
                bestDistance = distance;
            }
        }
        return best;
    }
}

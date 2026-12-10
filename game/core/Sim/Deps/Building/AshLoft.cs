using System;
using System.Collections.Generic;
using System.Linq;
using static Hearth.Core.Sim.Deps.Building.Stories;

namespace Hearth.Core.Sim.Deps.Building;

// TODO(merge): ported by the sim agent from src/building/ash-loft.ts; replace with Hearth.Core.Building.AshLoft.

/// <summary>A piece of the loft's furniture: where it stands, its footprint, and where a body uses it.</summary>
public sealed record LoftPiece(string Id, string Kind, string Label, double X, double Z, double Yaw, double UseX, double UseZ, double BlockSx, double BlockSz);

public sealed record SolidSpanDef(double Story, Vec2 A, Vec2 B, double Thickness);

/// <summary>ash-loft.ts</summary>
public static class AshLoft
{
    public const double ASH_WALL_TOP = 2.7;

    public static class ASH_SHELL
    {
        public const double minX = 4, maxX = 16, minZ = 3, maxZ = 13;
    }

    private const double THICK = 0.22;

    public static StairRun ASH_STAIR => new()
    {
        Id = "ash-stair",
        Position = new Vec2(15.28, 6.1),
        Rotation = -Math.PI / 2,
        Width = 0.88,
        Run = 3.2,
        Rise = FlightRise(0, 1, ASH_WALL_TOP),
        Steps = FlightSteps(FlightRise(0, 1, ASH_WALL_TOP)),
        Form = "straight",
        Direction = "up",
        Story = 0,
        Paid = 0,
    };

    public const string ASH_STAIR_ID = "ash-stair";

    public static double AshSlabTop() => FinishedFloorY(1, ASH_WALL_TOP);

    public static double AshSlabBottom() => ASH_WALL_TOP;

    public static List<Vec2> AshLoftPolygon()
    {
        const double inset = 0.32;
        return new()
        {
            new(ASH_SHELL.minX + inset, ASH_SHELL.minZ + inset),
            new(ASH_SHELL.maxX - inset, ASH_SHELL.minZ + inset),
            new(ASH_SHELL.maxX - inset, ASH_SHELL.maxZ - inset),
            new(ASH_SHELL.minX + inset, ASH_SHELL.maxZ - inset),
        };
    }

    public static List<Vec2> AshSlabPolygon()
    {
        const double lip = 0.12;
        return new()
        {
            new(ASH_SHELL.minX - lip, ASH_SHELL.minZ - lip),
            new(ASH_SHELL.maxX + lip, ASH_SHELL.minZ - lip),
            new(ASH_SHELL.maxX + lip, ASH_SHELL.maxZ + lip),
            new(ASH_SHELL.minX - lip, ASH_SHELL.maxZ + lip),
        };
    }

    public static List<WallSegment> AshUpperWalls()
    {
        WallSegment Wall(string id, double x1, double z1, double x2, double z2) => new()
        {
            Id = id,
            A = new Vec2(x1, z1),
            B = new Vec2(x2, z2),
            Thickness = THICK,
            Height = STORY_HEIGHT,
            Exterior = "clapboard",
            Interior = "plaster",
            Story = 1,
            Paid = 0,
        };
        return new()
        {
            Wall("ash-loft-south", ASH_SHELL.minX, ASH_SHELL.minZ, ASH_SHELL.maxX, ASH_SHELL.minZ),
            Wall("ash-loft-east", ASH_SHELL.maxX, ASH_SHELL.minZ, ASH_SHELL.maxX, ASH_SHELL.maxZ),
            Wall("ash-loft-north", ASH_SHELL.maxX, ASH_SHELL.maxZ, ASH_SHELL.minX, ASH_SHELL.maxZ),
            Wall("ash-loft-west", ASH_SHELL.minX, ASH_SHELL.maxZ, ASH_SHELL.minX, ASH_SHELL.minZ),
        };
    }

    public static HouseholdModel AddAshLoft(HouseholdModel model)
    {
        var next = Model.CloneModel(model);
        if (!next.Stairs.Any((stair) => stair.Id == ASH_STAIR_ID)) next.Stairs.Add(ASH_STAIR);
        foreach (var wall in AshUpperWalls())
        {
            if (next.Walls.Any((item) => item.Id == wall.Id)) continue;
            var added = Validate.TryAddWall(next, wall);
            if (added.Ok) next = added.Value;
        }
        var covered = CoverClosedRooms(next);
        foreach (var roof in covered.Roofs) if (roof.RoomId != null) roof.Paid = 0;
        foreach (var wall in covered.Walls) if (StoryOf(wall.Story) > 0) wall.Paid = 0;
        foreach (var stair in covered.Stairs) if (stair.Id == ASH_STAIR_ID) stair.Paid = 0;
        return covered;
    }

    public static readonly IReadOnlyList<LoftPiece> ASH_LOFT_PIECES = new[]
    {
        new LoftPiece("ash-loft-sofa", "sofa", "Loft sofa", 7.2, 12.1, Math.PI, 7.2, 10.8, 1.7, 0.88),
        new LoftPiece("ash-loft-bookcase", "bookcase", "Loft bookcase", 10.4, 12.67, 0, 10.4, 11.85, 0.92, 0.36),
    };

    public static List<SolidSpanDef> AshLoftSolids() => ASH_LOFT_PIECES.Select((piece) =>
    {
        var alongX = piece.BlockSx >= piece.BlockSz;
        var lng = (alongX ? piece.BlockSx : piece.BlockSz) - (alongX ? piece.BlockSz : piece.BlockSx);
        var thickness = alongX ? piece.BlockSz : piece.BlockSx;
        var half = Math.Max(0, lng / 2);
        return alongX
            ? new SolidSpanDef(1, new Vec2(piece.X - half, piece.Z), new Vec2(piece.X + half, piece.Z), thickness)
            : new SolidSpanDef(1, new Vec2(piece.X, piece.Z - half), new Vec2(piece.X, piece.Z + half), thickness);
    }).ToList();

    private const double RAIL_OUT = 0.06;

    public static List<(Vec2 A, Vec2 B)> AshStairRails()
    {
        var stair = ASH_STAIR;
        var position = stair.Position;
        var hx = stair.Run / 2 + 0.02 + RAIL_OUT;
        var hz = stair.Width / 2 + 0.02 + RAIL_OUT;
        var c = Math.Cos(stair.Rotation);
        var s = Math.Sin(stair.Rotation);
        Vec2 At(double x, double z) => new(position.X + x * c + z * s, position.Z - x * s + z * c);
        var rails = new List<(Vec2, Vec2)>();
        var edges = new (Vec2, Vec2)[]
        {
            (At(-hx, -hz), At(-hx, hz)),
            (At(-hx, -hz), At(hx, -hz)),
            (At(-hx, hz), At(hx, hz)),
        };
        var inner = ASH_SHELL.maxX - THICK / 2;
        foreach (var (a, b) in edges)
        {
            if (Math.Min(a.X, b.X) > inner - 0.45 && Math.Abs(a.X - b.X) < 0.01) continue;
            rails.Add((a, b));
        }
        return rails;
    }
}

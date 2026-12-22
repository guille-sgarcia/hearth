using System;
using System.Collections.Generic;
using System.Linq;

namespace Hearth.Core.Building;

/// <summary>A piece of the loft's furniture: where it stands, its footprint, and where a body uses it.</summary>
public sealed record LoftPiece(string Id, string Kind, string Label, double X, double Z, double Yaw, double UseX, double UseZ, double BlockSx, double BlockSz);

/// <summary>A solid run a walker cannot pass, on one story, in city meters.</summary>
public sealed record SolidSpan(double Story, Vec2 A, Vec2 B, double Thickness);

/// <summary>ash-loft.ts</summary>
public static class AshLoft
{
    /// <summary>Top of the baked Ash House walls. The second-floor slab bears on them.</summary>
    public const double ASH_WALL_TOP = 2.7;

    public static readonly (double MinX, double MaxX, double MinZ, double MaxZ) ASH_SHELL = (4, 16, 3, 13);

    private const double THICK = 0.22;

    /// <summary>
    /// Straight run along the east wall of the bedroom, climbing north toward the
    /// hall partition. The landing sits on the upper slab.
    /// </summary>
    public static StairRun ASH_STAIR => AshStair();

    private static StairRun AshStair()
    {
        var stair = new StairRun
        {
        Id = "ash-stair",
        Position = new Vec2(15.28, 6.1),
        Rotation = -Math.PI / 2,
        // Narrow enough to pass between the desk and the east window's curtains.
        Width = 0.88,
        Run = 3.2,
        Rise = Stories.FlightRise(0, 1, ASH_WALL_TOP),
        Steps = Stories.FlightSteps(Stories.FlightRise(0, 1, ASH_WALL_TOP)),
        Form = "straight",
        Direction = "up",
        Story = 0,
        Paid = 0,
        };
        // The literal's key order (direction before story).
        stair.JsonKeyOrder = new[] { "id", "position", "rotation", "width", "run", "rise", "steps", "form", "direction", "story", "paid" };
        return stair;
    }

    public static double AshSlabTop() => Stories.FinishedFloorY(1, ASH_WALL_TOP);

    public static double AshSlabBottom() => ASH_WALL_TOP;

    /// <summary>Walkable loft, inset from the wall faces so a body is not inside the plaster.</summary>
    public static List<Vec2> AshLoftPolygon()
    {
        const double inset = 0.32;
        var (minX, maxX, minZ, maxZ) = ASH_SHELL;
        return new List<Vec2> { new(minX + inset, minZ + inset), new(maxX - inset, minZ + inset), new(maxX - inset, maxZ - inset), new(minX + inset, maxZ - inset) };
    }

    /// <summary>Slab footprint, wide enough that the upper walls stand on it.</summary>
    public static List<Vec2> AshSlabPolygon()
    {
        const double lip = 0.12;
        var (minX, maxX, minZ, maxZ) = ASH_SHELL;
        return new List<Vec2> { new(minX - lip, minZ - lip), new(maxX + lip, minZ - lip), new(maxX + lip, maxZ + lip), new(minX - lip, maxZ + lip) };
    }

    /// <summary>Exterior shell on the upper story. The ground-floor door is filled in.</summary>
    public static List<WallSegment> AshUpperWalls()
    {
        var (minX, maxX, minZ, maxZ) = ASH_SHELL;
        const double height = Stories.STORY_HEIGHT;
        WallSegment Wall(string id, double x1, double z1, double x2, double z2) => new()
        {
            Id = id,
            A = new Vec2(x1, z1),
            B = new Vec2(x2, z2),
            Thickness = THICK,
            Height = height,
            Exterior = "clapboard",
            Interior = "plaster",
            Story = 1,
            Paid = 0,
            // The object literal's key order, which differs from the type's.
            JsonKeyOrder = new[] { "id", "a", "b", "thickness", "height", "exterior", "interior", "story", "paid" },
        };
        return new List<WallSegment>
        {
            Wall("ash-loft-south", minX, minZ, maxX, minZ),
            Wall("ash-loft-east", maxX, minZ, maxX, maxZ),
            Wall("ash-loft-north", maxX, maxZ, minX, maxZ),
            Wall("ash-loft-west", minX, maxZ, minX, minZ),
        };
    }

    /// <summary>
    /// Open the whole Ash shell on the story above, with one stair.
    /// Interior partitions stay on the ground so the loft is one room.
    /// </summary>
    public static HouseholdModel AddAshLoft(HouseholdModel model)
    {
        var next = Model.CloneModel(model);
        // The front door is a gap in the wall graph, so the ground floor is not a closed
        // room and the stair tool refuses it. The run is authored to sit in the bedroom.
        if (!next.Stairs.Any((stair) => stair.Id == ASH_STAIR.Id)) next.Stairs.Add(ASH_STAIR);
        foreach (var wall in AshUpperWalls())
        {
            if (next.Walls.Any((item) => item.Id == wall.Id)) continue;
            var added = Validate.TryAddWall(next, wall);
            if (added.Ok) next = added.Value;
        }
        var covered = Stories.CoverClosedRooms(next);
        foreach (var roof in covered.Roofs)
        {
            if (roof.RoomId != null) roof.Paid = 0;
        }
        foreach (var wall in covered.Walls)
        {
            if (Stories.StoryOf(wall.Story) > 0) wall.Paid = 0;
        }
        foreach (var stair in covered.Stairs)
        {
            if (stair.Id == ASH_STAIR.Id) stair.Paid = 0;
        }
        return covered;
    }

    /// <summary>
    /// The loft is a den under the roof: a sofa against the north wall and a bookcase beside it,
    /// clear of the stair hole (which runs along the east wall) and of the landing at its top.
    /// </summary>
    public static readonly IReadOnlyList<LoftPiece> ASH_LOFT_PIECES = new[]
    {
        new LoftPiece("ash-loft-sofa", "sofa", "Loft sofa", 7.2, 12.1, Math.PI, 7.2, 10.8, 1.7, 0.88),
        new LoftPiece("ash-loft-bookcase", "bookcase", "Loft bookcase", 10.4, 12.67, 0, 10.4, 11.85, 0.92, 0.36),
    };

    /// <summary>The loft pieces as solid spans on the upper story: nobody walks through the sofa.</summary>
    public static List<SolidSpan> AshLoftSolids() => AshLoftSolids(null);

    /// <summary>The same, without the pieces a shell has taken in (<paramref name="taken"/>): those are its own to block with.</summary>
    public static List<SolidSpan> AshLoftSolids(IReadOnlyCollection<string>? taken) => ASH_LOFT_PIECES.Where((piece) => taken == null || !taken.Contains(piece.Id)).Select((piece) =>
    {
        var alongX = piece.BlockSx >= piece.BlockSz;
        var @long = (alongX ? piece.BlockSx : piece.BlockSz) - (alongX ? piece.BlockSz : piece.BlockSx);
        var thickness = alongX ? piece.BlockSz : piece.BlockSx;
        var half = Math.Max(0, @long / 2);
        return alongX
            ? new SolidSpan(1, new Vec2(piece.X - half, piece.Z), new Vec2(piece.X + half, piece.Z), thickness)
            : new SolidSpan(1, new Vec2(piece.X, piece.Z - half), new Vec2(piece.X, piece.Z + half), thickness);
    }).ToList();

    /// <summary>How far out from the stair hole's edge its railing stands.</summary>
    private const double RAIL_OUT = 0.06;

    /// <summary>
    /// The railing round the stair hole in the loft floor: along every edge of the opening that a
    /// loft floor (not the shell wall) borders, except the top end, where the flight comes up.
    /// </summary>
    public static List<(Vec2 A, Vec2 B)> AshStairRails()
    {
        var stair = ASH_STAIR;
        var hx = stair.Run / 2 + 0.02 + RAIL_OUT;
        var hz = stair.Width / 2 + 0.02 + RAIL_OUT;
        var c = Math.Cos(stair.Rotation);
        var s = Math.Sin(stair.Rotation);
        Vec2 At(double x, double z) => new(stair.Position.X + x * c + z * s, stair.Position.Z - x * s + z * c);
        var rails = new List<(Vec2 A, Vec2 B)>();
        // The low end (the flight's foot is below it) and both long sides; the top end stays open.
        var edges = new[]
        {
            (At(-hx, -hz), At(-hx, hz)),
            (At(-hx, -hz), At(hx, -hz)),
            (At(-hx, hz), At(hx, hz)),
        };
        var inner = ASH_SHELL.MaxX - THICK / 2;
        foreach (var (a, b) in edges)
        {
            // A side that runs along the inside face of the shell wall needs no rail.
            if (Math.Min(a.X, b.X) > inner - 0.45 && Math.Abs(a.X - b.X) < 0.01) continue;
            rails.Add((a, b));
        }
        return rails;
    }
}

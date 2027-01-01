using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Building;

namespace Hearth.Core.Sim;

/// <summary>
/// Where the Bellows stands and what is in it (docs/swarm/CLUB.md). None of it is in the layout, which the parity world
/// replays: the walk field carries the walls (<see cref="Close"/>) and the world its pieces (<see cref="Club.Ensure"/>)
/// on the lane alone. The view draws the building and each piece from here.
/// </summary>
public static class ClubPlan
{
    public const double MinX = 41, MaxX = 49, MinZ = 3.2, MaxZ = 19.4;
    /// <summary>The wall between the lounge and the gym, and the changing room's two walls.</summary>
    public const double LoungeZ = 9.6, ChangeX = 44.9, ChangeZ = 15.8;
    public const double Thick = 0.22, Height = 3.2;
    /// <summary>The middle of the street door, and its clear width.</summary>
    public const double DoorX = 45, DoorWide = 1.5;
    /// <summary>Just inside, before the desk; and out on the pavement.</summary>
    public static readonly Spot Inside = new(45.6, 5), Outside = new(45.4, 1.9);
    /// <summary>The middle of the lounge floor, where the club evening is.</summary>
    public static readonly Spot Lounge = new(44.7, 6.7);
    /// <summary>Behind the desk, where whoever minds it stands, facing the room.</summary>
    public static readonly Spot Minder = new(48.35, 5.9);

    /// <summary>A piece: its middle, where it is walked up to, its footprint (0 across: walked over).</summary>
    public sealed record Piece(string Id, string Kind, string Label, double X, double Z, double UseX, double UseZ, double Sx, double Sz, string Model)
    {
        public string? As { get; init; }
        public string Fixture => As ?? Kind;
        /// <summary>Facing away from where it is walked up to: the way whoever trains on it faces.</summary>
        public double Forward => Math.Atan2(X - UseX, Z - UseZ);
    }

    public static readonly IReadOnlyList<Piece> PIECES = new Piece[]
    {
        new("club-desk", "clubdesk", "Front desk", 47.6, 5, 46.8, 5, 0.6, 1.8, "club/desk.glb"),
        new("club-bar", "clubbar", "Drinks counter", 47.6, 7.2, 46.8, 7.2, 0.6, 1.8, "club/bar.glb"),
        new("club-sofa-1", "sofa", "Club sofa", 41.68, 4.45, 42.62, 4.45, 0.92, 1, "club/sofa.glb") { As = "lounge" },
        new("club-sofa-2", "sofa", "Club sofa", 41.68, 5.45, 42.62, 5.45, 0.92, 1, "club/sofa.glb") { As = "lounge" },
        new("club-chair-1", "clubchair", "Draughts table", 42.35, 7.2, 41.62, 7.2, 0.46, 0.46, "home/chair-good.glb"),
        new("club-chair-2", "clubchair", "Draughts table", 43.65, 7.2, 44.4, 7.2, 0.46, 0.46, "home/chair-good.glb"),
        // (A table between them and the sofas; the way from the door to the gym passes behind.)
        new("club-armchair-1", "sofa", "Club armchair", 44.75, 4.95, 43.87, 4.95, 0.87, 0.9, "living/armchair.glb") { As = "lounge" },
        new("club-armchair-2", "sofa", "Club armchair", 44.75, 5.9, 43.87, 5.9, 0.87, 0.9, "living/armchair.glb") { As = "lounge" },
        new("club-stool-1", "clubstool", "Counter stool", 46.75, 6.55, 46.1, 6.55, 0.45, 0.45, "dining/counter-stool.glb"),
        new("club-stool-2", "clubstool", "Counter stool", 46.75, 7.85, 46.1, 7.85, 0.45, 0.45, "dining/counter-stool.glb"),
        new("club-board", "clubboard", "Notice board", 47.7, 9.24, 47.7, 8.6, 1.16, 0.36, "club/board.glb"),
        new("club-cooler", "clubcooler", "Water cooler", 44.98, 15.48, 44.98, 14.85, 0.36, 0.36, "club/cooler.glb"),
        new("club-floor-1", "clubfloor", "Dance floor", 42.6, 9.1, 42.6, 8.55, 0, 0, ""),
        new("club-floor-2", "clubfloor", "Dance floor", 43.8, 9.1, 43.8, 8.55, 0, 0, ""),
        new("club-treadmill-1", "treadmill", "Treadmill", 42.35, 10.8, 43.77, 10.8, 1.9, 0.85, "club/treadmill.glb"),
        new("club-treadmill-2", "treadmill", "Treadmill", 42.35, 12.1, 43.77, 12.1, 1.9, 0.85, "club/treadmill.glb"),
        new("club-bike", "bike", "Exercise bike", 42.3, 13.4, 43.35, 13.4, 1.15, 0.55, "club/bike.glb"),
        new("club-bag", "punchbag", "Punch bag", 42, 14.8, 42.8, 14.8, 0.36, 0.36, "club/punchbag.glb"),
        new("club-dumbbells", "dumbbells", "Dumbbells", 48.55, 10.7, 47.6, 10.7, 0.5, 1.6, "club/dumbbells.glb"),
        new("club-press", "press", "Weight bench", 47.95, 12.8, 46.68, 12.8, 1.6, 1.9, "club/press.glb"),
        new("club-bar-up", "pullup", "Pull-up bar", 48.35, 14.75, 47.4, 14.75, 0.95, 1.25, "club/pullup.glb"),
        new("club-mat-1", "mat", "Mat", 42, 17.9, 42, 17, 0, 0, "club/mat.glb"),
        new("club-mat-2", "mat", "Mat", 43.1, 17.9, 43.1, 17, 0, 0, "club/mat.glb"),
        new("club-mat-3", "mat", "Mat", 44.2, 17.9, 44.2, 17, 0, 0, "club/mat.glb"),
        new("club-lockers", "clublocker", "Lockers", 48.62, 17.3, 47.9, 17.3, 0.5, 2.2, "club/lockers.glb"),
        new("club-lockers-2", "clublocker", "Lockers", 48.62, 17.95, 47.9, 17.95, 0, 0, ""),
        new("club-shower-1", "shower", "Shower", 45.6, 18.8, 45.6, 17.85, 0.95, 0.95, "club/shower.glb"),
        new("club-shower-2", "shower", "Shower", 46.9, 18.8, 46.9, 17.85, 0.95, 0.95, "club/shower.glb"),
    };

    /// <summary>Set down and used by nobody: only in the way.</summary>
    public static readonly IReadOnlyList<Piece> STILL = new Piece[]
    {
        new("club-game", "still", "Draughts table", 43, 7.2, 43, 8, 0.66, 0.66, "home/chess-table.glb"),
        new("club-music", "still", "Record player", 41.4, 9.25, 41.4, 8.4, 0.5, 0.42, "home/record-player.glb"),
        new("club-table", "still", "Side table", 43.25, 5.1, 43.25, 6, 0.48, 0.48, "living/side-table.glb"),
        new("club-rug", "still", "Rug", 43.4, 5.2, 43.4, 6, 0, 0, "home/rug-woven.glb"),
        new("club-runner", "still", "Rug", 45.5, 7.7, 46.5, 7.7, 0, 0, "home/rug-woven.glb"),
        new("club-rug-round", "still", "Rug", 43, 7.2, 43, 8, 0, 0, "home/rug-round.glb"),
        new("club-palm", "still", "Palm", 41.55, 3.72, 41.55, 4.5, 0.4, 0.4, "home/plant-palm.glb"),
        new("club-planter", "still", "Planter", 48.3, 3.62, 48.3, 4.5, 1, 0.4, "home/planter.glb"),
        new("club-snake", "still", "Snake plant", 48.6, 9.22, 48.6, 8.4, 0.3, 0.3, "home/plant-snake.glb"),
        new("club-snake-2", "still", "Snake plant", 41.38, 16.2, 42.2, 16.2, 0.3, 0.3, "home/plant-snake.glb"),
    };

    /// <summary>Close to the draughts table, where whoever stands is in the players' way.</summary>
    public static bool ByTheGame(double x, double z) => Math.Pow(x - 43, 2) + Math.Pow(z - 7.2, 2) < 2.1 * 2.1;

    static SolidSpan Wall(double ax, double az, double bx, double bz) => new(0, new Vec2(ax, az), new Vec2(bx, bz), Thick);

    public static readonly IReadOnlyList<SolidSpan> WALLS = new SolidSpan[]
    {
        Wall(MinX, MinZ, DoorX - DoorWide / 2 - 0.11, MinZ), Wall(DoorX + DoorWide / 2 + 0.11, MinZ, MaxX, MinZ),
        Wall(MinX, MinZ, MinX, MaxZ), Wall(MaxX, MinZ, MaxX, MaxZ), Wall(MinX, MaxZ, MaxX, MaxZ),
        Wall(MinX, LoungeZ, 44.5, LoungeZ), Wall(46.7, LoungeZ, MaxX, LoungeZ),
        Wall(ChangeX, ChangeZ, ChangeX, MaxZ), Wall(ChangeX, ChangeZ, 45.2, ChangeZ), Wall(46.9, ChangeZ, MaxX, ChangeZ),
    };

    static SolidSpan Span(Piece piece)
    {
        var w = Math.Max(0.1, piece.Sx - Occupy.PIECE_CLEARANCE * 2);
        var d = Math.Max(0.1, piece.Sz - Occupy.PIECE_CLEARANCE * 2);
        var (ux, uz, half, thick) = w >= d ? (1.0, 0.0, (w - d) / 2, d) : (0.0, 1.0, (d - w) / 2, w);
        return new(0, new Vec2(piece.X - ux * half, piece.Z - uz * half), new Vec2(piece.X + ux * half, piece.Z + uz * half), thick);
    }

    static readonly SolidSpan[] SOLIDS = WALLS.Concat(PIECES.Concat(STILL).Where((piece) => piece.Sx > 0).Select(Span)).ToArray();

    /// <summary>The walk field with the club in it. Its solids are asked only of steps close by, so it costs the rest of the lane nothing.</summary>
    public static WalkField Close(WalkField field) => field with { Club = true, Walls = field.Walls.Concat(WALLS).ToList() };

    /// <summary>Whether the walk field now in force has the club in it.</summary>
    public static bool Stands => Occupy.WalkField().Club;

    public static bool Within(double x, double z, double grow = 0) => x > MinX - grow && x < MaxX + grow && z > MinZ - grow && z < MaxZ + grow;

    /// <summary>The club's own part of <see cref="Occupy.LiveBlocked"/> (ground floor).</summary>
    internal static bool Blocks(Vec2 point, double radius)
    {
        if (!Within(point.X, point.Z, 1)) return false;
        foreach (var span in SOLIDS)
            if (Geom.DistToSegment(span.A, span.B, point) <= span.Thickness / 2 + radius) return true;
        return false;
    }

    static readonly string[] KEYS = { "id", "kind", "chunkId", "label", "x", "z", "yaw", "useX", "useZ", "block", "servings", "fixture", "lit", "occupantId" };

    internal static SimObject ObjectOf(Piece piece) => Hearth.Core.Js.JsJson.WithKeys(new SimObject
    {
        Id = piece.Id, Kind = piece.Kind, ChunkId = Club.ID, Label = piece.Label, X = piece.X, Z = piece.Z,
        Yaw = Math.Atan2(piece.UseX - piece.X, piece.UseZ - piece.Z), UseX = piece.UseX, UseZ = piece.UseZ,
        Block = piece.Sx > 0 ? new Block(piece.Sx, piece.Sz) : null, Fixture = piece.Fixture,
    }, KEYS);
}

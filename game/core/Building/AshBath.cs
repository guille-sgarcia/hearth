using System.Collections.Generic;
using System.Linq;

namespace Hearth.Core.Building;

/// <summary>
/// Ash House's bathroom. The layout (the TypeScript's, which the parity world replays) stands the tub, basin,
/// shower and toilet in the open back room with two stubs of a wall beside them. New games close that wall:
/// it runs from the hall partition to the north wall at the stubs' line, with one door between them
/// (<c>TownState.AshBath</c>, set by <c>Worlds.CreateLane</c>). A save from before it has no flag and keeps the
/// open room. Nothing here is in the lane file: the view draws the wall from <see cref="Wall"/> and <see cref="Door"/>.
/// </summary>
public static class AshBath
{
    public const string HOUSE = "ash-house";
    public const string WALL_ID = "ash-bath-wall";
    public const string DOOR_ID = "ash-bath-door";
    public const string TUB = "ash-tub";

    /// <summary>The wall's line, from the hall partition to the north wall (m).</summary>
    public const double X = 12.75, FROM_Z = 8.15, TO_Z = 13;
    /// <summary>The doorway: in the gap the layout's two stubs already leave.</summary>
    public const double DOOR_FROM = 10.35, DOOR_TO = 11.25;
    const double THICK = 0.22, HEIGHT = 2.7;

    /// <summary>Where the tub is used from once the wall is up: beside it, inside the room (the layout's spot is in the wall).</summary>
    public static readonly Vec2 TUB_USE = new(14.15, 9.75);

    /// <summary>The wall, already paid for.</summary>
    public static WallSegment Wall() => new()
    {
        Id = WALL_ID,
        A = new Vec2(X, FROM_Z),
        B = new Vec2(X, TO_Z),
        Thickness = THICK,
        Height = HEIGHT,
        Interior = "plaster",
        Story = 0,
        Paid = 0,
    };

    /// <summary>
    /// Its door. An adopted house's floor lies a third of a metre above the foot of its walls, so the leaf is cut
    /// tall enough to clear a head once it stands on the boards.
    /// </summary>
    public static Opening Door() => new()
    {
        Id = DOOR_ID,
        WallId = WALL_ID,
        Kind = "door",
        Along = DOOR_FROM - FROM_Z,
        Width = DOOR_TO - DOOR_FROM,
        Height = 2.4,
        Sill = 0,
        Paid = 0,
    };

    /// <summary>What the wall adds to the walk field while the lane's own drawing of the house stands: solid either side of the doorway.</summary>
    public static readonly IReadOnlyList<SolidSpan> SOLIDS = new SolidSpan[]
    {
        new(0, new Vec2(X, FROM_Z), new Vec2(X, DOOR_FROM), THICK),
        new(0, new Vec2(X, DOOR_TO), new Vec2(X, TO_Z), THICK),
    };

    /// <summary>
    /// The walk field with the bathroom's wall in it, unless the edited shell is Ash House (its own walls are the truth:
    /// the player may have moved or taken this one down).
    /// </summary>
    public static WalkField Close(WalkField field) =>
        field.OmitStructures.Contains(HOUSE) ? field : field with { Solids = field.Solids.Concat(SOLIDS).ToList(), Walls = field.Walls.Concat(SOLIDS).ToList() };

    /// <summary>Whether this wall of the layout is one of the stubs the bathroom's wall takes the place of.</summary>
    public static bool Stub(double x, double z, double sx, double sz) =>
        System.Math.Abs(x - X) < 0.01 && sx < 0.4 && z - sz / 2 > FROM_Z && z + sz / 2 < TO_Z;
}

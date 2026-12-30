using System.Linq;
using Godot;
using Hearth.Build;
using Hearth.Core.Building;
using Hearth.Core.Sim;

namespace Hearth.Play;

/// <summary>
/// What the lane file's Ash House lacks and the sim has: the stair and the loft over it (people climb there whether or
/// not anyone has opened build mode), and the bathroom's wall and door in a world that has one. It is the shell build mode
/// would adopt (<see cref="BuildLife.AdoptStructure"/>), with only those parts drawn, so the house looks the same before
/// and after the first edit.
/// </summary>
public static class AshParts
{
    public static HouseholdModel Model(bool bath) =>
        BuildLife.AdoptStructure(Sample.CreateHousehold("ash-parts", AshBath.HOUSE), AshBath.HOUSE, bath);

    /// <summary>Whether this part of that shell is one the lane does not draw.</summary>
    public static bool Draws(string id) =>
        id is AshBath.WALL_ID or AshBath.DOOR_ID || id == AshLoft.ASH_STAIR.Id
        || id.StartsWith("ash-loft-", System.StringComparison.Ordinal)
        || AshLoft.ASH_LOFT_PIECES.Any((piece) => id == Builtins.PieceId(piece.Id));

    /// <summary>
    /// Finish the bathroom's wall as the lane finishes the walls it meets: the house's own paint, and its skirting board
    /// along both faces either side of the door.
    /// </summary>
    public static void Match(HouseholdView parts, Node city, bool bath, bool painted = false)
    {
        if (!bath) return;
        Material? Of(string name) => city.FindChild(name, true, false) is MeshInstance3D { Mesh: { } mesh } ? mesh.SurfaceGetMaterial(0) : null;
        if (!painted && Of("ash-house_wall_n_7") is { } paint && parts.GetNodeOrNull($"Wall_{AshBath.WALL_ID}") is Node3D wall)
        {
            foreach (var part in BuildKit.Meshes(wall))
                for (var i = 0; part.Mesh != null && i < part.Mesh.GetSurfaceCount(); i++) part.SetSurfaceOverrideMaterial(i, paint);
        }
        if (Of("ash-house_base_10_0") is not { } board) return;
        var lip = Of("ash-house_base_10_0_lip") ?? board;
        var skirt = new Node3D { Name = "AshBathSkirt" };
        HouseholdView.Tag(skirt, "fixture", 0);
        // (Heights and depths are the lane's own boards'.)
        var runs = new[] { (AshBath.FROM_Z + 0.11, AshBath.DOOR_FROM - 0.02), (AshBath.DOOR_TO + 0.02, AshBath.TO_Z - 0.11) };
        foreach (var side in new[] { -1f, 1f })
        {
            foreach (var (from, to) in runs)
            {
                void Strip(float y, float height, float depth, Material material) => skirt.AddChild(new MeshInstance3D
                {
                    Mesh = new BoxMesh { Size = new Vector3(depth, height, (float)(to - from)), Material = material },
                    Position = new Vector3((float)AshBath.X + side * (0.108f + depth / 2), y, (float)(from + to) / 2),
                });
                Strip(0.4f, 0.12f, 0.065f, board);
                Strip(0.473f, 0.026f, 0.09f, board);
                Strip(0.493f, 0.02f, 0.09f, lip);
            }
        }
        parts.AddChild(skirt);
    }
}

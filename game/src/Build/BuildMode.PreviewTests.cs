#if DEBUG || HOUSEHOLD_TESTS
using System;
using Godot;
using Hearth.Core.Building;

namespace Hearth.Build;

public partial class BuildMode
{
    public static void CheckPreview(HouseholdModel house)
    {
        CheckGroundPreview();
        var lamp = new Card { Kind = "prop", Catalog = "decor/floor-lamp" };
        var at = new Vec2(1, 2);
        var added = house with { Furniture = [.. house.Furniture, new FurniturePiece { Id = "prop-1" }] };
        var preview = new CheckedPiece(house, 4, lamp, at, 0, 0,
            new Proposal(Model.Ok(added), 6, "Lamp", "Placed", "prop-1"));
        if (!preview.Matches(house, 4, lamp, at, 0, 0, "prop-1") ||
            preview.Matches(house, 4, lamp, at, 0, 0, "prop-2") ||
            preview.Matches(house, 4, lamp, at, 0, 1, "prop-1") ||
            preview.Matches(house, 4, lamp, at, 1, 0, "prop-1") ||
            preview.Matches(house, 4, lamp, new Vec2(1.1, 2), 0, 0, "prop-1") ||
            preview.Matches(house, 4, lamp with { Catalog = "stereo" }, at, 0, 0, "prop-1") ||
            preview.Matches(house, 5, lamp, at, 0, 0, "prop-1") ||
            preview.Matches(Model.CloneModel(house), 4, lamp, at, 0, 0, "prop-1") ||
            preview.Matches(added, 5, lamp, at, 0, 0, "prop-2"))
            throw new Exception("Ghost did not match the exact edit, or was reusable on a second click");
        GD.Print("PASS furniture preview and second click");
    }

    static void CheckGroundPreview()
    {
        // A dip on a hill can still be above street level. Compare against the existing lawn.
        var hill = new FieldTerrain("hill", "rise", 4, -2, 3.2, 1.1);
        foreach (var (kind, height) in new[] { ("rise", 1.1), ("dip", -.7), ("terrace", .28) })
        {
            var held = new TerrainPatch { Id = "held", Kind = kind, X = 4, Z = -2, Radius = 3.2, Height = height };
            FieldTerrain[] after = [hill, new(held.Id, kind, held.X, held.Z, held.Radius, height)];
            var (mesh, below) = GroundGhostMesh(held, [hill], after);
            using (mesh)
            using (var arrays = mesh.SurfaceGetArrays(0))
            {
                var points = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
                if (below != (kind == "dip") || points.Length < 3 ||
                    !points[0].IsEqualApprox(new Vector3(4, (float)(hill.Height + height + .03), -2)))
                    throw new Exception($"Wrong centre or depth test for {kind} on a hill");
                foreach (var point in points)
                    if (Math.Abs(point.Y - .03 - Occupy.TerrainHeight(after, point.X, point.Z)) > .0001)
                        throw new Exception($"Ground preview differs from {kind} at {point}");
            }
        }
        GD.Print("PASS rise, dip and terrace previews on a hill");
    }
}
#endif

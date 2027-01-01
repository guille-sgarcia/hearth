#if DEBUG || HOUSEHOLD_TESTS
using System;
using Godot;
using Hearth.Core.Building;

namespace Hearth.Build;

public partial class BuildMode
{
    public static void CheckPreview(HouseholdModel house)
    {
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
}
#endif

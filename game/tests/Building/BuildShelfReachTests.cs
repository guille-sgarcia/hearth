using System.Collections.Generic;
using System.Linq;
using Hearth.Audio;
using Hearth.Build;
using Hearth.Core.Building;
using Xunit;

namespace Hearth.Core.Tests.Building;

/// <summary>
/// Verifies every piece, door, window, floor, wall skin/paint, roof and fence is reachable from the new
/// build shelf (<see cref="Cards"/>), validator codes translate to plain player-facing text, and the new
/// SoundSettings sliders (Voice, Activity) serialize cleanly.
/// </summary>
public class BuildShelfReachTests
{
    [Fact]
    public void EveryFurniturePieceIsReachableFromTheEightCategories()
    {
        var allFurniture = Cards.Shelf.Where((c) => c.Kind != null).Select((c) => c.Id).ToHashSet();
        Assert.True(allFurniture.Count >= 253, $"Expected at least 253 furniture pieces, found {allFurniture.Count}");

        var reachable = new HashSet<string>();
        foreach (var (id, _, _) in Cards.Categories)
            foreach (var card in Cards.In(id))
                reachable.Add(card.Id);

        var missing = allFurniture.Except(reachable).ToList();
        Assert.Empty(missing);
    }

    [Fact]
    public void EveryDoorWindowFinishFloorWallRoofAndFenceIsReachableFromTheHouse()
    {
        var reachable = new HashSet<string>();
        foreach (var part in Cards.HouseParts)
        {
            reachable.Add(part.Id);
            if (part.SubCategory != null)
                foreach (var card in Cards.In(part.SubCategory))
                    reachable.Add(card.Id);
        }

        // All 12 doors and 16 windows
        foreach (var opening in Joinery.All)
            Assert.Contains(opening.Id, reachable);

        // All floor finishes
        foreach (var floor in Cards.Floors)
            Assert.Contains(floor.Id, reachable);

        // All exterior skins and interior paints
        foreach (var skin in Cards.WallSkins)
            Assert.Contains(skin.Id, reachable);

        // All wall heights and roof options
        foreach (var height in Cards.WallHeights)
            Assert.Contains(height.Id, reachable);
        foreach (var roof in Cards.Roofs)
            Assert.Contains(roof.Id, reachable);

        // All four fence kinds from design section 12
        foreach (var fence in new[] { "rail", "hedge", "wood-fence", "picket" })
            Assert.Contains(fence, reachable);
    }

    [Fact]
    public void AllSearchableCoversPiecesOpeningsFinishesAndStructure()
    {
        var searchable = Cards.AllSearchable().Select((c) => c.Id).ToHashSet();
        Assert.Contains("loveseat", searchable);
        Assert.Contains("bed-plain", searchable);
        Assert.Contains("door-orchard", searchable);
        Assert.Contains("window-porch", searchable);
        Assert.Contains("floor-oak", searchable);
        Assert.Contains("interior-sage", searchable);
        Assert.Contains("exterior-brick", searchable);
        Assert.Contains("roof-hip", searchable);
        Assert.Contains("picket", searchable);
    }

    [Theory]
    [InlineData("furniture-outside", "It has to stand inside one room.")]
    [InlineData("furniture-blocks-door", "It would block the door. Leave the way clear.")]
    [InlineData("wall-crosses", "A wall already runs here.")]
    [InlineData("wall-overlaps", "A wall already runs here.")]
    [InlineData("opening-fit", "There is no room for it on this wall.")]
    [InlineData("opening-overlap", "There is no room for it on this wall.")]
    [InlineData("floor-support", "It needs a floor under it.")]
    [InlineData("stair-floor", "It needs a floor under it.")]
    [InlineData("unknown-code", "It can't go here.")]
    [InlineData("floor-stair", "A stair stands on this floor. Take the stair out first.")]
    public void ValidatorCodesMapToPlainReasons(string code, string expected)
    {
        var model = new HouseholdModel();
        var line = Cards.PlainReason(new BuildingIssue(code, "internal-id-99 failed"), model, "new-1");
        Assert.Equal(expected, line);
    }

    [Theory]
    // The building says why in words of its own: they are passed on, but never the name of a part.
    [InlineData("roof", "This story has no roof", "This story has no roof.")]
    [InlineData("yard", "Nothing to clear here", "Nothing to clear here.")]
    [InlineData("address", "Too close to another address", "Too close to another address.")]
    [InlineData("wall-size", "A wall run sits between 2.2 and 4 m", "A wall run sits between 2.2 and 4 m.")]
    [InlineData("floor-support", "slab-2 is holding the floor above", "The floor above stands on this one. Take that out first.")]
    [InlineData("not-found", "No furnishing prop-12", "That is not there any more.")]
    [InlineData("fence", "fence-3 is shorter than a fence", "It is shorter than a fence.")]
    [InlineData("floor-size", "floor-1 is not a walkable floor", "A floor has to be 1.2 to 40 m each way.")]
    [InlineData("roof-size", "roof-1 span must sit between 1.2 and 30 m", "A roof has to be 1.2 to 30 m long and 2 to 16 m deep.")]
    [InlineData("other", "wall-3 is not on this floor", "It is not on this floor.")]
    public void TheBuildingsOwnReasonIsPassedOn(string code, string message, string expected) =>
        Assert.Equal(expected, Cards.PlainReason(new BuildingIssue(code, message), new HouseholdModel(), "new-1"));

    [Fact]
    public void OverlapReasonNamesTheBlockingPieceNotItsInternalId()
    {
        var model = new HouseholdModel();
        model.Furniture.Add(new FurniturePiece
        {
            Id = "prop-7",
            Kind = "prop",
            Catalog = "living/side-table",
            Footprint = new Footprint(0.48, 0.48),
            Position = new Vec2(2, 2),
        });
        var line = Cards.PlainReason(new BuildingIssue("furniture-overlap", "prop-8 overlaps prop-7"), model, "prop-8");
        Assert.Contains("side table", line);
        Assert.DoesNotContain("prop-7", line);
        Assert.DoesNotContain("prop-8", line);
    }

    [Fact]
    public void SoundSettingsPersistsVoiceAndActivityAndDefaultsOldJson()
    {
        var saved = new SoundSettings { Master = 0.9f, Voice = 0.55f, Activity = 0.4f, Music = 0.25f };
        var roundTrip = SoundSettings.FromJson(saved.ToJson());
        Assert.Equal(0.55f, roundTrip.Voice);
        Assert.Equal(0.4f, roundTrip.Activity);

        var legacy = SoundSettings.FromJson("{\"master\":0.7,\"music\":0.3}");
        Assert.Equal(0.75f, legacy.Voice);
        Assert.Equal(0.65f, legacy.Activity);
    }
}

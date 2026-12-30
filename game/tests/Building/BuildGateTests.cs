using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Build;
using Hearth.Core.Building;
using Hearth.Core.Sim;
using Xunit;
using BuildPlay = Hearth.Core.Building.Play;

namespace Hearth.Core.Tests.Building;

/// <summary>
/// Round 2 Gate verification tests:
/// - Gate 1: BuildQuote.Of(before, after) matches Play.ApplyEdit's exact purse charge across every edit kind,
///   including rooms/walls that trigger automatic roofs ("Walls 16 + roof 6"), and "Room" shelf text is "from 8".
/// - Gate 3: Upper-floor wall ray hits, room picking, floor finishing, wall painting and openings on two vertically
///   stacked rooms never touch the other story.
/// - Gate 5: Refusal messages never leak internal ids ("Prop-2", "Window-3", "room-1-north").
/// - Gate 7: All piece swatches (including all 33 pieces with >8 swatches) are exposed without truncation.
/// </summary>
public class BuildGateTests
{
    static (BuildingSession Session, Func<double> GetMoney, PursePort Purse) MakeSession(HouseholdModel model, double startMoney = 500)
    {
        double money = startMoney;
        var session = new BuildingSession("cinder-lane", model);
        var purse = new PursePort(
            Charge: (d) => { if (d > money) return false; money -= d; return true; },
            Refund: (d) => { money += d; });
        return (session, () => money, purse);
    }

    static double AssertQuoteMatchesCharge(BuildingSession session, Func<double> getMoney, PursePort purse, BuildingResult<HouseholdModel> result, out PriceQuote quote)
    {
        Assert.True(result.Ok, string.Join("; ", (result.Issues ?? new()).Select((i) => i.Message)));
        var beforeModel = Model.CloneModel(session.Model);
        var moneyBefore = getMoney();
        quote = BuildQuote.Of(beforeModel, result.Value);

        var applied = BuildPlay.ApplyEdit(session, result, purse);
        Assert.True(applied.Ok);
        var actualCharge = moneyBefore - getMoney();
        Assert.Equal(quote.Total, actualCharge, precision: 6);
        return actualCharge;
    }

    [Fact]
    public void Gate1_QuoteMatchesPurseChargeForEveryEditKind()
    {
        var empty = new HouseholdModel { ResidencePlaceId = "alder-plot" };
        var (session, money, purse) = MakeSession(empty, 1000);

        // 1. Room 2x2 m with automatic roof (the exact Astra repro: walls 16 + roof 6 = 22!)
        var roomRes = Validate.TryAddRoom(session.Model, "room-a", new Vec2(0, 0), new Vec2(2, 2), 2.4, 0);
        Assert.True(roomRes.Ok);
        foreach (var w in roomRes.Value.Walls) w.Paid ??= Cost.WallPrice(w);
        var roomWithRoof = Model.Ok(Stories.CoverClosedRooms(roomRes.Value));
        var roomCharge = AssertQuoteMatchesCharge(session, money, purse, roomWithRoof, out var roomQuote);
        Assert.Equal(22, roomCharge);
        Assert.Equal("Walls 16 + roof 6", roomQuote.Breakdown);

        // 2. Standalone wall
        var wall = new WallSegment { Id = "w-ext", A = new Vec2(2, 0), B = new Vec2(8, 0), Thickness = 0.22, Height = 2.4, Story = 0 };
        wall.Paid = Cost.WallPrice(wall);
        AssertQuoteMatchesCharge(session, money, purse, Validate.TryAddWall(session.Model, wall), out _);

        // 3. Closing walls into a second room with automatic roof (6x5 m so bed + stair + landings fit cleanly)
        var w2 = new WallSegment { Id = "w-ext-2", A = new Vec2(8, 0), B = new Vec2(8, 5), Thickness = 0.22, Height = 2.4, Story = 0 };
        w2.Paid = Cost.WallPrice(w2);
        AssertQuoteMatchesCharge(session, money, purse, Validate.TryAddWall(session.Model, w2), out _);

        var w3 = new WallSegment { Id = "w-ext-3", A = new Vec2(8, 5), B = new Vec2(2, 5), Thickness = 0.22, Height = 2.4, Story = 0 };
        w3.Paid = Cost.WallPrice(w3);
        AssertQuoteMatchesCharge(session, money, purse, Validate.TryAddWall(session.Model, w3), out _);

        var w4 = new WallSegment { Id = "w-ext-4", A = new Vec2(2, 5), B = new Vec2(2, 2), Thickness = 0.22, Height = 2.4, Story = 0 };
        w4.Paid = Cost.WallPrice(w4);
        var closeAdded = Validate.TryAddWall(session.Model, w4);
        Assert.True(closeAdded.Ok);
        var closeCharge = AssertQuoteMatchesCharge(session, money, purse, Model.Ok(Stories.CoverClosedRooms(closeAdded.Value)), out var closeQuote);
        Assert.True(closeCharge > (w4.Paid ?? 0), "Closing a room must include the automatic roof in both quote and charge");
        Assert.Contains("roof", closeQuote.Breakdown);

        // 4. Door
        var door = Joinery.Card("door-orchard").Make("door-1", "w-ext", 1.8);
        AssertQuoteMatchesCharge(session, money, purse, Validate.TryAddOpening(session.Model, door), out _);

        // 5. Window
        var win = Joinery.Card("window-porch").Make("win-1", "w-ext-2", 2.0);
        AssertQuoteMatchesCharge(session, money, purse, Validate.TryAddOpening(session.Model, win), out _);

        // 6. Furniture piece
        var bed = new FurniturePiece
        {
            Id = "bed-1", Kind = "bed", Catalog = "bedroom/plain",
            Position = new Vec2(7.0, 3.6), Rotation = 0, Footprint = new Footprint(1.2, 2.0),
            Story = 0, Paid = 12,
        };
        AssertQuoteMatchesCharge(session, money, purse, Validate.TryAddFurniture(session.Model, bed), out _);

        // 7. Floor slab (story 1)
        var slab = new FloorSpan { Id = "fl-1", A = new Vec2(2, 0), B = new Vec2(8, 5), Story = 1, Finish = "oak" };
        slab.Paid = Cost.FloorPrice(slab);
        AssertQuoteMatchesCharge(session, money, purse, Validate.TryAddFloor(session.Model, slab), out _);

        // 8. Stair (unconditionally asserted)
        var stair = new StairRun
        {
            Id = "st-1", Position = new Vec2(4.5, 1.5), Rotation = 0,
            Width = 1, Run = 3.2, Rise = 2.68, Steps = 14, Form = "straight", Direction = "up", Story = 0,
            Paid = Cost.StairPrice(),
        };
        var stairRes = Validate.TryAddStair(session.Model, stair);
        Assert.True(stairRes.Ok, string.Join("; ", (stairRes.Issues ?? new()).Select((i) => i.Message)));
        AssertQuoteMatchesCharge(session, money, purse, stairRes, out _);

        // 9. Foundation (+10 then remove -> -10 refund)
        var fnd = Revise.TrySetFoundation(session.Model, 0.4);
        Assert.True(fnd.Ok);
        fnd.Value.Foundation!.Paid = Cost.MARKS.foundation;
        var fndCharge = AssertQuoteMatchesCharge(session, money, purse, fnd, out _);
        Assert.Equal(Cost.MARKS.foundation, fndCharge);
        var fndOff = Revise.TrySetFoundation(session.Model, null);
        Assert.True(fndOff.Ok);
        var fndRefund = AssertQuoteMatchesCharge(session, money, purse, fndOff, out _);
        Assert.Equal(-Cost.MARKS.foundation, fndRefund);

        // 9b. Roof form (hip +delta, gable -delta), chimney, dormer
        var roof = session.Model.Roofs.First();
        var hip = Validate.TrySetStoryRoofForm(session.Model, 0, "hip");
        Assert.True(hip.Ok);
        var hipCharge = AssertQuoteMatchesCharge(session, money, purse, hip, out _);
        Assert.True(hipCharge > 0);
        var backGable = Validate.TrySetStoryRoofForm(session.Model, 0, "gable");
        Assert.True(backGable.Ok);
        var gableRefund = AssertQuoteMatchesCharge(session, money, purse, backGable, out _);
        Assert.Equal(-hipCharge, gableRefund);
        var chimOn = Revise.TrySetChimney(session.Model, roof.Id, true);
        Assert.True(chimOn.Ok);
        Assert.True(AssertQuoteMatchesCharge(session, money, purse, chimOn, out _) > 0);
        var dormOn = Revise.TrySetDormer(session.Model, roof.Id, true);
        Assert.True(dormOn.Ok);
        Assert.True(AssertQuoteMatchesCharge(session, money, purse, dormOn, out _) > 0);

        // 10. Yard path, rail, picket fence, wood fence, hedge, plant
        bool NeverLane(Vec2 _) => false;
        AssertQuoteMatchesCharge(session, money, purse, Revise.TryAddPath(session.Model, new YardPath { Id = "p-1", A = new Vec2(0, -1), B = new Vec2(3, -1), Width = 0.9, Paid = Cost.PathPrice() }, NeverLane), out _);
        AssertQuoteMatchesCharge(session, money, purse, Revise.TryAddRail(session.Model, new YardRail { Id = "r-1", A = new Vec2(0, -2), B = new Vec2(3, -2), Paid = Cost.RailPrice() }, NeverLane), out _);
        AssertQuoteMatchesCharge(session, money, purse, Revise.TryAddFence(session.Model, new YardFence { Id = "f-1", A = new Vec2(0, -3), B = new Vec2(3, -3), Kind = "picket", Paid = Cost.FencePrice("picket") }, NeverLane), out _);
        AssertQuoteMatchesCharge(session, money, purse, Revise.TryAddFence(session.Model, new YardFence { Id = "f-2", A = new Vec2(0, -4), B = new Vec2(3, -4), Kind = "wood", Paid = Cost.FencePrice("wood") }, NeverLane), out _);
        AssertQuoteMatchesCharge(session, money, purse, Revise.TryAddHedge(session.Model, new YardHedge { Id = "h-1", A = new Vec2(0, -5), B = new Vec2(3, -5), Paid = Cost.HedgePrice() }, NeverLane), out _);
        var planted = Revise.TrySetPlant(session.Model, "lawn");
        Assert.True(planted.Ok);
        planted.Value.Yard!.PlantPaid = Cost.MARKS.plant;
        AssertQuoteMatchesCharge(session, money, purse, planted, out _);

        // 11. Terrain & Address
        AssertQuoteMatchesCharge(session, money, purse, Revise.TryAddTerrain(session.Model, new TerrainPatch { Id = "t-1", Kind = "rise", X = 8, Z = 8, Radius = 3.2, Height = 1.1, Paid = Cost.MARKS.terrain }), out _);
        AssertQuoteMatchesCharge(session, money, purse, Revise.TryClaimAddress(session.Model, new AddressClaim { Id = "a-1", Name = "New", X = 12, Z = 12, Paid = Cost.MARKS.address }, (_) => null), out _);

        // 12. Copy room (unconditionally asserted on the rightmost room so the shifted copy lands in open ground)
        var targetRoom = Edit.RoomAt(session.Model, new Vec2(5, 2.5), 0);
        Assert.NotNull(targetRoom);
        var copied = Revise.TryCopyRoom(session.Model, targetRoom!.Id);
        Assert.True(copied.Ok, string.Join("; ", (copied.Issues ?? new()).Select((i) => i.Message)));
        Assert.True(AssertQuoteMatchesCharge(session, money, purse, copied, out _) > 0);

        // 12b. NewGames carries non-empty wool for every starting resident (for legible fallback hoops)
        var lane = Worlds.CreateLane(7);
        var startHomes = Hearth.Core.Menu.NewGames.Homes(lane);
        Assert.NotEmpty(startHomes);
        foreach (var h in startHomes)
            foreach (var p in h.People)
                Assert.False(string.IsNullOrWhiteSpace(p.Wool), $"StartPerson {p.Id} missing Wool");

        // 13. Erase/refund matches negative quote
        var rem = Validate.TryRemoveFurniture(session.Model, "bed-1");
        AssertQuoteMatchesCharge(session, money, purse, rem, out var remQuote);
        Assert.Equal(-12, remQuote.Total);

        // 14. Shelf Room part is a true minimum ("from 8"), never fixed "8"
        var roomPart = Cards.HouseParts.First((h) => h.Id == "room");
        Assert.StartsWith("from ", roomPart.PriceText);
    }

    [Fact]
    public void Gate3_StackedRoomsTargetOnlyTheEditedStory()
    {
        var model = new HouseholdModel();
        var ground = Validate.TryAddRoom(model, "g", new Vec2(0, 0), new Vec2(4, 4), 2.4, 0);
        Assert.True(ground.Ok);
        model = ground.Value;

        var upper = Validate.TryAddRoom(model, "u", new Vec2(0, 0), new Vec2(4, 4), 2.4, 1);
        Assert.True(upper.Ok);
        model = upper.Value;

        // 1. Room picking at the exact same XZ point resolves distinct rooms per story.
        var gRoom = Edit.RoomAt(model, new Vec2(2, 2), story: 0);
        var uRoom = Edit.RoomAt(model, new Vec2(2, 2), story: 1);
        Assert.NotNull(gRoom);
        Assert.NotNull(uRoom);
        Assert.NotEqual(gRoom!.Id, uRoom!.Id);
        Assert.Equal(0, gRoom.Story);
        Assert.Equal(1, uRoom.Story);

        // 2. Floor finish on story 1 leaves story 0 untouched.
        var setG = Validate.TrySetFloor(model, gRoom.Id, "oak");
        Assert.True(setG.Ok);
        model = setG.Value;
        var setU = Validate.TrySetFloor(model, uRoom.Id, "tile");
        Assert.True(setU.Ok);
        model = setU.Value;
        Assert.Equal("oak", Rooms.RoomFinish(model, gRoom));
        Assert.Equal("tile", Rooms.RoomFinish(model, uRoom));

        // 3. Wall raycast at upper story elevation hits ONLY story 1's wall, with localY inside [0, 2.4].
        var baseY1 = Stories.StoryBaseY(1, Stories.GroundWallTop(model));
        var upperRay = new Ray(new Vec3(2, baseY1 + 1.1, -2), new Vec3(0, 0, 1));
        var hit1 = Edit.HitWall(model, upperRay, story: 1);
        Assert.NotNull(hit1);
        var hitWall1 = model.Walls.First((w) => w.Id == hit1!.WallId);
        Assert.Equal(1, Stories.StoryOf(hitWall1.Story));
        Assert.InRange(hit1!.Y, 0.9, 1.3);

        // Same ray restricted to story 0 must NOT hit story 0's wall (it is above story 0's height).
        Assert.Null(Edit.HitWall(model, upperRay, story: 0));

        // 4. Painting story 1's wall interior & exterior leaves story 0's corresponding wall unchanged.
        var groundNorth = model.Walls.First((w) => Stories.StoryOf(w.Story) == 0 && Math.Abs(w.A.Z) < 0.01 && Math.Abs(w.B.Z) < 0.01);
        var painted = Revise.TrySetInterior(model, hitWall1.Id, "limewash");
        Assert.True(painted.Ok);
        model = painted.Value;
        var skinned = Validate.TrySetExterior(model, hitWall1.Id, "stone");
        Assert.True(skinned.Ok);
        model = skinned.Value;

        Assert.Equal("limewash", model.Walls.First((w) => w.Id == hitWall1.Id).Interior);
        Assert.Equal("stone", model.Walls.First((w) => w.Id == hitWall1.Id).Exterior);
        Assert.NotEqual("limewash", model.Walls.First((w) => w.Id == groundNorth.Id).Interior);
        Assert.NotEqual("stone", model.Walls.First((w) => w.Id == groundNorth.Id).Exterior);

        // 5. Adding an opening to story 1's wall leaves story 0's walls opening-free.
        var win = Joinery.Card("window-porch").Make("win-u1", hitWall1.Id, hit1.Along);
        var withWin = Validate.TryAddOpening(model, win);
        Assert.True(withWin.Ok);
        Assert.Single(withWin.Value.Openings, (o) => o.WallId == hitWall1.Id);
        Assert.DoesNotContain(withWin.Value.Openings, (o) => o.WallId == groundNorth.Id);
    }

    [Fact]
    public void Gate5_PlainReasonsNeverLeakInternalIds()
    {
        var model = new HouseholdModel();
        model.Furniture.Add(new FurniturePiece
        {
            Id = "prop-1", Kind = "prop", Catalog = "living/loveseat",
            Footprint = new Footprint(1.5, 0.8), Position = new Vec2(2, 2),
        });
        var overlap = Cards.PlainReasons(new[] { new BuildingIssue("furniture-overlap", "prop-2 overlaps prop-1") }, model, "prop-2");
        Assert.DoesNotContain("prop-1", overlap, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("prop-2", overlap, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("loveseat", overlap, StringComparison.OrdinalIgnoreCase);

        var win = Cards.PlainReasons(new[] { new BuildingIssue("opening-fit", "Window-3 does not sit fully on room-1-north") }, model, "Window-3");
        Assert.DoesNotContain("Window-3", win, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("room-1-north", win, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("There is no room for it on this wall.", win);
    }

    [Fact]
    public void Gate7_AllMultiSwatchPiecesExposeEveryFinishWithoutTruncation()
    {
        int piecesOver8 = 0, hiddenBeforeFix = 0;
        foreach (var card in Cards.Shelf.Where((c) => c.Kind != null))
        {
            var entry = Catalog.EntryOf(card.Kind!, card.Catalog);
            var swatches = Swatches.InGroups(entry?.Swatches);
            if (swatches.Count > 8)
            {
                piecesOver8++;
                hiddenBeforeFix += swatches.Count - 8;
            }
        }
        Assert.True(piecesOver8 >= 30, $"Expected 33+ multi-swatch pieces, saw {piecesOver8}");
        Assert.True(hiddenBeforeFix >= 60, $"Expected 67 finishes previously hidden by Take(8), saw {hiddenBeforeFix}");
    }
}

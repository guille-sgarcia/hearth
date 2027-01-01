using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Building;
using Hearth.Core.Creator;
using Hearth.Core.Menu;
using Hearth.Core.Sim;
using Xunit;

namespace Hearth.Core.Tests.Sim;

/// <summary>
/// What anybody who has furnished a house sees at a glance: a headboard is against a wall, nobody sleeps by the stove, a bed is not pushed up to the sofa, and
/// there is a chair at the table for each. For every house, and for as many as it can be begun with.
/// </summary>
[Collection("Walk field")]
public class HousePlanTests : IDisposable
{
    public void Dispose()
    {
        BuildLife.ResetPublished();
        Occupy.SetWalkField(null);
    }

    const double HEAD = 0.35, STOVE = 1.5, SOFA = 0.5, NEXT = 0.2;

    /// <summary>Where there truly is no room: the house, from how many people on, which rule, and what is kept instead.</summary>
    static readonly (string House, int From, string Rule, double Least)[] EXCEPTIONS =
    {
    };

    static double Least(string house, int people, string rule, double asked) => EXCEPTIONS.Where((row) => row.House == house && people >= row.From && row.Rule == rule).Select((row) => row.Least).DefaultIfEmpty(asked).Min();

    static string? Fixture(FurniturePiece piece) => BuildLife.FixtureOfPiece(piece);
    static bool Hot(FurniturePiece piece) => piece.Catalog?.Contains("stove") == true || Fixture(piece) == "larder";

    /// <summary>The floor between two pieces that stand square to the walls.</summary>
    static double Gap(FurniturePiece a, FurniturePiece b)
    {
        if ((a.Story ?? 0) != (b.Story ?? 0)) return 99;
        static (double L, double R, double T, double B) Box(FurniturePiece p)
        {
            var side = Math.Abs(Math.Sin(p.Rotation)) > 0.7;
            var (w, d) = side ? (p.Footprint.Depth, p.Footprint.Width) : (p.Footprint.Width, p.Footprint.Depth);
            return (p.Position.X - w / 2, p.Position.X + w / 2, p.Position.Z - d / 2, p.Position.Z + d / 2);
        }
        var (p, q) = (Box(a), Box(b));
        return Math.Sqrt(Math.Pow(Math.Max(0, Math.Max(p.L - q.R, q.L - p.R)), 2) + Math.Pow(Math.Max(0, Math.Max(p.T - q.B, q.T - p.B)), 2));
    }

    /// <summary>From the head of the bed to the face of the nearest wall.</summary>
    static double HeadGap(HouseholdModel m, FurniturePiece bed)
    {
        var (feet, half) = (LaneInteriors.FeetOf(bed), Math.Max(bed.Footprint.Width, bed.Footprint.Depth) / 2);
        var head = new Vec2(bed.Position.X - Math.Sin(feet) * half, bed.Position.Z - Math.Cos(feet) * half);
        return m.Walls.Where((wall) => (wall.Story ?? 0) == (bed.Story ?? 0)).Min((wall) => Geom.DistToSegment(wall.A, wall.B, head) - wall.Thickness / 2);
    }

    static void Heads(string why, HouseholdModel m)
    {
        foreach (var bed in m.Furniture.Where((piece) => piece.Kind == "bed"))
            Assert.True(HeadGap(m, bed) <= HEAD, $"{why}: the head of {bed.Id} is {HeadGap(m, bed):0.00} m from a wall");
    }

    [Fact]
    public void EveryHeadboardOfTheClassicLaneIsAgainstAWall()
    {
        var w = NewGames.Begin(new NewGame(NewGames.CLASSIC, NewGames.CLASSIC_SEED), 0.5);
        foreach (var home in w.Households) Heads(home.HomeChunkId, w.Buildings[home.HomeChunkId]);
    }

    public static IEnumerable<object[]> Houses() => Lodging.HOUSES.Select((house) => new object[] { house });

    [Theory]
    [MemberData(nameof(Houses))]
    public void APlanIsRightForHoweverManyLiveThere(string house)
    {
        for (var people = 1; people <= Math.Min(8, LaneInteriors.Sleeps(house)); people++)
        {
            var plan = HouseholdPlan.Fresh(people) with { House = house };
            for (var i = 1; i < people; i++) plan = plan.Add(i, i == 2 ? 7 : 20 + i);
            // (With a little one where there is room in the plan for one more, so the cot is looked at too.)
            if (people < 8) plan = plan.Add(99, 1).Relate(0, people, "parent");
            var w = NewGames.Begin(new NewGame(NewGames.FRESH, 5) { Own = plan }, 0.5);
            var m = w.Buildings[house];
            var why = $"{house} for {people}";
            Heads(why, m);
            var beds = m.Furniture.Where((piece) => piece.Kind == "bed").ToList();
            Assert.True(beds.Count >= people, $"{why}: {beds.Count} beds");
            foreach (var bed in beds.Concat(m.Furniture.Where((piece) => Fixture(piece) == "cot")))
            {
                foreach (var hot in m.Furniture.Where(Hot)) Assert.True(Gap(bed, hot) >= Least(house, people, "stove", STOVE) - 0.005, $"{why}: {bed.Id} is {Gap(bed, hot):0.00} m from {hot.Id}");
                if (bed.Kind == "bed") foreach (var sofa in m.Furniture.Where((piece) => Fixture(piece) == "lounge")) Assert.True(Gap(bed, sofa) >= Least(house, people, "sofa", SOFA) - 0.005, $"{why}: {bed.Id} is {Gap(bed, sofa):0.00} m from {sofa.Id}");
            }
            // (Build mode lets one bed stand in another.)
            foreach (var bed in beds) foreach (var next in m.Furniture.Where((piece) => piece != bed && (piece.Kind == "bed" || Fixture(piece) == "cot"))) Assert.True(Gap(bed, next) >= (next.Kind == "bed" ? NEXT : 0.1), $"{why}: {bed.Id} is {Gap(bed, next):0.00} m from {next.Id}");
            // A chair at one table for each: drawn up to it, and turned to it.
            var table = m.Furniture.Single((piece) => LaneInteriors.AtTable(piece) && Fixture(piece) == "table");
            var seats = m.Furniture.Count((piece) => Fixture(piece) == "seat" && Gap(piece, table) <= 0.45 && Math.Sin(piece.Rotation) * (table.Position.X - piece.Position.X) + Math.Cos(piece.Rotation) * (table.Position.Z - piece.Position.Z) > 0.2);
            Assert.True(seats >= Math.Min(6, people), $"{why}: {seats} chairs at the table");
        }
    }
}

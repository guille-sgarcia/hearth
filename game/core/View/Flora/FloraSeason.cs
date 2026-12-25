using System;

namespace Hearth.Core.View.Flora;

/// <summary>A kind of tree at a time of the year.</summary>
/// <param name="Leaves">Share of its leaves out, 0 bare to 1 full.</param>
/// <param name="Turned">How far they have turned to their autumn colour.</param>
/// <param name="Fresh">How new and light the green is.</param>
/// <param name="Blossom">Share of its sprays in flower.</param>
public readonly record struct TreeYear(double Leaves, double Turned, double Fresh, double Blossom);

/// <summary>
/// The year on the plants, by the share of it gone (0 the first of spring, a quarter to each season): when each tree
/// buds, flowers, turns and drops, when each flower is up, how long the grass is, and what small things are about.
/// Every curve closes on itself, so the last of winter runs on into the first of spring.
/// </summary>
public static class FloraSeason
{
    static double Smooth(double a, double b, double x)
    {
        var t = Math.Clamp((x - a) / (b - a), 0, 1);
        return t * t * (3 - 2 * t);
    }

    static double Wrap(double year) => year - Math.Floor(year);

    /// <summary>Up from <paramref name="a"/> to <paramref name="b"/>, down from <paramref name="c"/> to <paramref name="d"/>, round the turn of the year.</summary>
    static double Span(double year, double a, double b, double c, double d)
    {
        var y = Wrap(year - a);
        return Smooth(0, b - a, y) * (1 - Smooth(c - a, d - a, y));
    }

    public static TreeYear Tree(TreeKind kind, double year)
    {
        year = Wrap(year);
        if (kind == TreeKind.Fir) return new TreeYear(1, 0, Span(year, 0.02, 0.08, 0.16, 0.26) * 0.6, 0);
        // Each its own calendar: birch and cherry are early, oak is last out and last down.
        var (bud, turn, drop) = kind switch
        {
            TreeKind.Birch => (-0.045, 0.505, 0.60),
            TreeKind.Cherry => (-0.03, 0.51, 0.60),
            TreeKind.Maple => (-0.035, 0.50, 0.62),
            TreeKind.Oak => (-0.02, 0.55, 0.66),
            _ => (-0.04, 0.52, 0.61),
        };
        var leaves = Span(year, bud, bud + 0.085, drop, drop + 0.13);
        var turned = Smooth(turn, turn + 0.1, year) * (1 - Smooth(0.86, 0.94, year));
        var fresh = Span(year, bud, bud + 0.02, 0.09, 0.24);
        var blossom = kind == TreeKind.Cherry ? Span(year, -0.03, 0.012, 0.075, 0.12) : 0;
        return new TreeYear(leaves, turned, fresh, blossom);
    }

    /// <summary>How far up and out a flower is, 0 to 1.</summary>
    public static double Flower(FlowerKind kind, double year) => kind switch
    {
        FlowerKind.Daffodil => Span(year, -0.05, 0.0, 0.13, 0.19),
        FlowerKind.Tulip => Span(year, -0.02, 0.03, 0.17, 0.24),
        FlowerKind.Daisy => Span(year, 0.07, 0.17, 0.5, 0.6),
        FlowerKind.Lavender => Span(year, 0.17, 0.26, 0.5, 0.6),
        FlowerKind.Poppy => Span(year, 0.15, 0.23, 0.43, 0.5),
        FlowerKind.Aster => Span(year, 0.42, 0.5, 0.66, 0.74),
        FlowerKind.Rose => Span(year, 0.14, 0.24, 0.55, 0.66),
        FlowerKind.LongGrass => Grass(year),
        // (Ferns die back but never quite go.)
        _ => 0.35 + 0.65 * Span(year, -0.02, 0.08, 0.56, 0.68),
    };

    /// <summary>The long grass's height: quick in spring, long in summer, cut down by winter.</summary>
    public static double Grass(double year) => 0.62 + 0.38 * Span(year, -0.06, 0.12, 0.5, 0.72);

    /// <summary>Leaves in the air, and lying.</summary>
    public static (double Falling, double Lying) Fall(double year) => (Span(year, 0.53, 0.6, 0.68, 0.76), Span(year, 0.55, 0.66, 0.76, 0.9));

    /// <summary>Butterflies about: warm months, by day, in dry quiet weather.</summary>
    public static double Butterflies(double year, double dark, bool fair) => fair ? Span(year, 0.06, 0.14, 0.48, 0.56) * (1 - Smooth(0.05, 0.3, dark)) : 0;

    /// <summary>Fireflies: high summer nights, out of the rain.</summary>
    public static double Fireflies(double year, double dark, bool fair) => fair ? Span(year, 0.2, 0.27, 0.44, 0.51) * Smooth(0.45, 0.85, dark) : 0;
}

/// <summary>How much of the garden a picture preset draws. The plan is the same: a lower one leaves more of it out.</summary>
/// <param name="Flowers">Share of the flowers and long grass near by.</param>
/// <param name="FlowersNear">Metres to which they stay that thick.</param>
/// <param name="FlowersFar">Metres at which the last is gone.</param>
/// <param name="Near">Metres to which a tree is drawn in full.</param>
/// <param name="Mid">Metres to which the lighter tree is drawn; past it, the plain one.</param>
/// <param name="Small">Metres to which shrubs and hedges are drawn in full.</param>
public readonly record struct FloraDetail(double Flowers, double FlowersNear, double FlowersFar, double Near, double Mid, double Small)
{
    /// <param name="quality">0 low, 1 medium, 2 high.</param>
    public static FloraDetail Of(int quality) => quality switch
    {
        <= 0 => new(0.5, 10, 30, 7, 26, 9),
        1 => new(0.8, 16, 48, 11, 36, 15),
        _ => new(1, 22, 65, 16, 46, 22),
    };

    /// <summary>The highest rank of flower still drawn at a distance: all near by, thinning on the way out.</summary>
    public double Rank(double distance)
    {
        if (distance <= FlowersNear) return Flowers;
        if (distance >= FlowersFar) return 0;
        var t = 1 - (distance - FlowersNear) / (FlowersFar - FlowersNear);
        return Flowers * t;
    }
}

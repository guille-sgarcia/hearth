using System;
using System.Collections.Generic;
using System.Linq;

namespace Hearth.Core.Building;

/// <summary>
/// What a piece out in the yard stands on, in city metres: the plane through the lawn under its feet. Rise is
/// the plane's height at <see cref="At"/>, SlopeX and SlopeZ how much it climbs for each metre east and south.
/// </summary>
public readonly record struct Stand(Vec2 At, double Yaw, double Width, double Depth, double Rise, double SlopeX, double SlopeZ)
{
    public double HeightAt(Vec2 p) => Rise + (p.X - At.X) * SlopeX + (p.Z - At.Z) * SlopeZ;

    public bool Holds(Vec2 p) => Edit.InFootprint(p, At, Yaw, Width, Depth);

    /// <summary>The climb along the axes of something turned by <paramref name="yaw"/>.</summary>
    public (double X, double Z) SlopeFor(double yaw)
    {
        double c = Math.Cos(yaw), s = Math.Sin(yaw);
        return (SlopeX * c - SlopeZ * s, SlopeX * s + SlopeZ * c);
    }
}

/// <summary>
/// Things on a shaped lawn. Furniture follows the ground at its four corners, upright, with its feet at the height
/// of the grass under each. A run (fence, rail, hedge) is cut into lengths that follow the ground. What lies flat
/// (paths, planting) is laid over it in small squares.
/// </summary>
public static class YardGround
{
    /// <summary>A piece leans no further than this (metres a metre): on a steeper bank its uphill feet stand in the ground.</summary>
    public const double MostLean = .7;

    public static Stand Under(IReadOnlyList<FieldTerrain> lawn, Vec2 at, double yaw, double width, double depth)
    {
        double c = Math.Cos(yaw), s = Math.Sin(yaw), w = Math.Max(.1, width) / 2, d = Math.Max(.1, depth) / 2;
        double H(double x, double z) => Occupy.TerrainHeight(lawn, at.X + x * c + z * s, at.Z - x * s + z * c);
        double nw = H(-w, -d), ne = H(w, -d), sw = H(-w, d), se = H(w, d);
        var alongX = Math.Clamp((ne + se - nw - sw) / (4 * w), -MostLean, MostLean);
        var alongZ = Math.Clamp((sw + se - nw - ne) / (4 * d), -MostLean, MostLean);
        // The lowest corner is on the grass and the others in it: none hangs in the air.
        var rise = Math.Min(Math.Min(nw + alongX * w + alongZ * d, ne - alongX * w + alongZ * d),
            Math.Min(sw + alongX * w - alongZ * d, se - alongX * w - alongZ * d));
        return new(at, yaw, width, depth, rise, alongX * c + alongZ * s, -alongX * s + alongZ * c);
    }

    /// <summary>Null: it stands on a floor, hangs, or the lawn is level everywhere.</summary>
    public static Stand? Of(HouseholdModel model, FurniturePiece piece, IReadOnlyList<FieldTerrain>? lawn)
    {
        if (lawn is not { Count: > 0 } || Stories.StoryOf(piece.Story) != 0 || Catalog.MountOf(piece) is "wall" or "ceiling" ||
            Stories.OnWalkableFloor(model, 0, piece.Position)) return null;
        var at = Geom.LocalToCity(model.CityAnchor, piece.Position);
        var yaw = piece.Rotation + model.CityAnchor.Yaw;
        // What stands on a table leans with it.
        if (Catalog.MountOf(piece) == "top" && Catalog.SupportOf(model, piece) is { } table && Of(model, table, lawn) is { } under)
            return under with { At = at, Yaw = yaw, Width = piece.Footprint.Width, Depth = piece.Footprint.Depth, Rise = under.HeightAt(at) };
        return Under(lawn, at, yaw, piece.Footprint.Width, piece.Footprint.Depth);
    }

    /// <summary>
    /// Where a run from a to b is cut (0 to 1, both ends included): every <paramref name="bay"/> metres (0: nowhere of itself),
    /// and between those wherever a straight length would leave the ground by more than <paramref name="error"/>.
    /// </summary>
    public static List<double> Cuts(IReadOnlyList<FieldTerrain>? lawn, Vec2 a, Vec2 b, double bay, double error)
    {
        var length = Geom.Dist(a, b);
        var bays = bay <= 0 ? 1 : Math.Max(1, (int)Math.Round(length / bay));
        var cuts = new List<double> { 0 };
        double H(double t) => Occupy.TerrainHeight(lawn!, a.X + (b.X - a.X) * t, a.Z + (b.Z - a.Z) * t);
        void Add(double from, double to)
        {
            var off = 0.0;
            if ((to - from) * length > .3)
                for (int i = 1; i < 8; i++)
                {
                    var part = i / 8.0;
                    off = Math.Max(off, Math.Abs(H(from + (to - from) * part) - H(from) - (H(to) - H(from)) * part));
                }
            if (off > error)
            {
                Add(from, (from + to) / 2);
                Add((from + to) / 2, to);
            }
            else cuts.Add(to);
        }
        for (int i = 0; i < bays; i++)
            if (lawn is { Count: > 0 }) Add(i / (double)bays, (i + 1) / (double)bays);
            else cuts.Add((i + 1) / (double)bays);
        return cuts;
    }

    /// <summary>
    /// What other households have shaped of the ground this one's yard is drawn on, as a key: when it changes, what stands here
    /// is drawn again. (New ground keeps to its own lot; an older save's may cross.)
    /// </summary>
    public static string Others(IReadOnlyList<HouseholdModel> models, HouseholdModel model)
    {
        var lot = model.AdoptedStructureId is { } id ? Sim.Layout.ChunkById(id)?.Bounds : null;
        return string.Join(";", models.Where(m => m.ResidencePlaceId != model.ResidencePlaceId).SelectMany(m => m.Terrain ?? new())
            .Where(p => lot is not { } b || p.X + p.Radius > b.MinX && p.X - p.Radius < b.MaxX && p.Z + p.Radius > b.MinZ && p.Z - p.Radius < b.MaxZ)
            .Select(p => FormattableString.Invariant($"{p.Kind} {p.X} {p.Z} {p.Radius} {p.Height}")));
    }

    /// <summary>Whether the lawn is shaped anywhere within <paramref name="reach"/> of the line a to b.</summary>
    public static bool Shaped(IReadOnlyList<FieldTerrain>? lawn, Vec2 a, Vec2 b, double reach) =>
        lawn != null && lawn.Any(p => Geom.DistToSegment(a, b, new(p.X, p.Z)) < p.Radius + reach);
}

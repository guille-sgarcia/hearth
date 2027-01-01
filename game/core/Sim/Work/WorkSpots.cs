using System;
using System.Collections.Generic;

namespace Hearth.Core.Sim;

/// <summary>
/// Who works where in a furnished workplace. The sim has them stand on clear floor beside the piece (so they can always
/// leave it, and others go round them); they are drawn at the piece itself. Measured on the shells (art/fittings/shops.py).
/// </summary>
public static class WorkSpots
{
    /// <summary>Where they are drawn, which way they face, how high what their hands are on is, the seat if they sit.</summary>
    public readonly record struct Spot(float X, float Z, float Yaw, float Top, float? Seat = null, string Act = "shift");

    const float EAST = MathF.PI / 2;

    /// <summary>How near its stand somebody must be to be drawn at the piece.</summary>
    const double NEAR = 0.6;

    /// <summary>From the middle of the plan, for the first on shift and the second: the floor they stand on, and the spot.</summary>
    static readonly Dictionary<string, (double X, double Z, Spot At)[]> SPOTS = new()
    {
        ["bakery"] = new[] { (0, 0.3, new Spot(0.5f, 0.3f, EAST, 0.92f, null, "bake")), (-0.25, 1.1, new Spot(-0.2f, 1.22f, 0, 0.87f, null, "bake")) },
        ["clinic"] = new[] { (0, 0.3, new Spot(0.4f, 0.45f, EAST, 0.75f, 0.47f, "write")), (-0.95, 1.6, new Spot(-0.95f, 1.8f, 0, 0.9f)) },
    };

    public static bool Has(WorkSite site) => SPOTS.ContainsKey(site.Id);

    static (double X, double Z) Middle(WorkSite site) => ((site.MinX + site.MaxX) / 2, (site.MinZ + site.MaxZ) / 2);

    /// <summary>The floor beside each piece, in the world.</summary>
    public static IEnumerable<(double X, double Z)> Stands(WorkSite site)
    {
        if (!SPOTS.TryGetValue(site.Id, out var spots)) yield break;
        var (mx, mz) = Middle(site);
        foreach (var (x, z, _) in spots) yield return (mx + x, mz + z);
    }

    /// <summary>
    /// Brings whoever begins a shift from anywhere in the room to the first stand nobody is at. (Shifts begin where the
    /// walk in ended, or where the player pressed the key.) False where the site has none or both are taken.
    /// </summary>
    internal static bool Take(World world, Agent agent, WorkSite site)
    {
        if (!Has(site) || (agent.Story ?? 0) != 0 || Workplaces.InsideWorkplace(agent.X, agent.Z) != site) return false;
        foreach (var (x, z) in Stands(site))
        {
            if (Grid.BodyBlocked(x, z, Grid.BODY_RADIUS) || Bodies.BlockedByBody(world, agent, x, z)) continue;
            (agent.X, agent.Z) = (x, z);
            return true;
        }
        return false;
    }

    public static Spot? Of(in AgentSnapshot agent)
    {
        if (agent.Action != "shift" && agent.Posture != "shift" || agent.Action is "go" or "use" || agent.Story != 0 || agent.Posture == "go") return null;
        if (Workplaces.InsideWorkplace(agent.X, agent.Z) is not { } site || !SPOTS.TryGetValue(site.Id, out var spots)) return null;
        var (mx, mz) = Middle(site);
        Spot? best = null;
        var nearest = NEAR;
        foreach (var (x, z, at) in spots)
        {
            var off = Math.Sqrt((agent.X - mx - x) * (agent.X - mx - x) + (agent.Z - mz - z) * (agent.Z - mz - z));
            if (off >= nearest) continue;
            (nearest, best) = (off, at with { X = at.X + (float)mx, Z = at.Z + (float)mz });
        }
        return best;
    }
}

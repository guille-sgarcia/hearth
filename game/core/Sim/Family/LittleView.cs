using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Sim.Look;

namespace Hearth.Core.Sim;

/// <summary>A child under school age as the view draws them: a bundle in arms or in the cot, later someone small standing by it.</summary>
public readonly record struct InfantSnapshot(string Id, string Name, double Years, LookV2? Look, string Skin, string? HeldBy, string? CotId, bool Asleep, bool Crying)
{
    /// <summary>Where one who can stand is, and which way they face.</summary>
    public double X { get; init; }
    public double Z { get; init; }
    public double Yaw { get; init; }
    /// <summary>Still carried and laid down in a wrap.</summary>
    public bool Swaddled => Years < LittleView.STANDS;
}

/// <summary>What the view needs of the little ones, read out of the world with each snapshot.</summary>
public static class LittleView
{
    /// <summary>From this age they are on their feet.</summary>
    public const double STANDS = 2;

    public static void Fill(World world, List<InfantSnapshot> into)
    {
        into.Clear();
        if (world.Life?.Family?.Infants is not { Count: > 0 } infants) return;
        foreach (var infant in infants)
        {
            if (infant.StaysWith != null) continue;
            var cot = Care.CotOf(world, infant.HouseholdId);
            var place = infant.Years < STANDS || cot == null ? (0.0, 0.0, 0.0) : Spot(world, infant, cot);
            into.Add(new InfantSnapshot(infant.Id, infant.Name, infant.Years, infant.Look, infant.Look is { } look ? look.Person.Skin.Tone : "#cf9468", infant.Held, cot?.Id, infant.Asleep, infant.Crying != null)
            { X = place.Item1, Z = place.Item2, Yaw = place.Item3 });
        }
    }

    /// <summary>By the cot, to one side of where a grown-up stands at it; or beside whoever has them by the hand.</summary>
    static (double, double, double) Spot(World world, Infant infant, SimObject cot)
    {
        if (world.Agents.FirstOrDefault((agent) => agent.Id == infant.Held) is { } with)
            return (with.X + Math.Cos(with.Yaw) * 0.42, with.Z - Math.Sin(with.Yaw) * 0.42, with.Yaw);
        var (dx, dz) = (cot.UseX - cot.X, cot.UseZ - cot.Z);
        var far = Math.Max(1e-6, Math.Sqrt(dx * dx + dz * dz));
        (dx, dz) = (dx / far, dz / far);
        var best = (cot.UseX, cot.UseZ);
        var room = double.NegativeInfinity;
        foreach (var side in new[] { 0.55, -0.55 })
        {
            var (x, z) = (cot.UseX - dz * side - dx * 0.1, cot.UseZ + dx * side - dz * 0.1);
            var clear = 1.0;
            foreach (var other in world.Objects)
                if (other.Block is { } block && other.ChunkId == cot.ChunkId)
                    clear = Math.Min(clear, Math.Max(Math.Abs(other.X - x) - block.Sx / 2, Math.Abs(other.Z - z) - block.Sz / 2));
            if (clear > room) (best, room) = ((x, z), clear);
        }
        return (best.Item1, best.Item2, Math.Atan2(dx, dz));
    }
}

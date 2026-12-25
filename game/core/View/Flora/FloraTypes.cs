namespace Hearth.Core.View.Flora;

/// <summary>The trees of the lane. Each has its own habit, leaf, bark and year (<see cref="FloraSeason"/>).</summary>
public enum TreeKind { Linden, Maple, Birch, Oak, Cherry, Fir }

public enum ShrubKind { Box, Hydrangea, Loose }

/// <summary>What stands in a bed or a border, by its cell in the flower sheet.</summary>
public enum FlowerKind { Daffodil, Tulip, Daisy, Lavender, Poppy, Aster, Fern, Rose, LongGrass }

/// <summary>A tree: where the trunk stands, how tall and how wide the crown may be.</summary>
public readonly record struct TreeSpot(int Index, TreeKind Kind, double X, double Z, double Yaw, double Height, double Crown, bool Backdrop);

public readonly record struct ShrubSpot(int Index, ShrubKind Kind, double X, double Z, double Yaw, double Radius);

/// <summary>A clipped hedge along x, from X0 to X1.</summary>
public readonly record struct HedgeRun(string House, double X0, double X1, double Z, double Height, double Depth);

/// <summary>
/// One flower or clump of long grass; <paramref name="Kind"/> is its <see cref="FlowerKind"/>. <paramref name="Rank"/> runs 0 to 1: a thinner picture leaves out the high ranks first, so what
/// stays does not move. <paramref name="Tone"/> is its own shade.
/// </summary>
public readonly record struct Sprig(double X, double Z, double Yaw, double Size, double Rank, double Tone, int Kind);

/// <summary>A rectangle of the ground.</summary>
public readonly record struct Patch(double MinX, double MinZ, double MaxX, double MaxZ)
{
    public bool Holds(double x, double z, double grow = 0) => x > MinX - grow && x < MaxX + grow && z > MinZ - grow && z < MaxZ + grow;
}

/// <summary>A fixed stream of numbers from a seed: the same garden every time.</summary>
public struct Dice
{
    ulong _state;

    public Dice(long seed) => _state = unchecked((ulong)seed * 0x9E3779B97F4A7C15UL + 0x632BE59BD9B4E019UL);

    public double Next()
    {
        unchecked
        {
            _state += 0x9E3779B97F4A7C15UL;
            var z = _state;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return ((z ^ (z >> 31)) >> 11) / 9007199254740992.0;
        }
    }

    public double Range(double a, double b) => a + (b - a) * Next();
    public int Pick(int count) => (int)(Next() * count);
}

namespace Hearth.Sim;

/// <summary>
/// The Ash loft. The stair runs north along the east bedroom wall, from the
/// ground floor at y=0.34 up to the slab at y=2.88.
/// </summary>
public static class Loft
{
    public const double CenterX = 15.28;
    public const double CenterZ = 6.1;
    public const double Run = 3.2;
    public const double Width = 0.88;
    public const double FootX = CenterX;
    public const double FootZ = CenterZ - Run / 2;
    public const double HeadX = CenterX;
    public const double HeadZ = CenterZ + Run / 2;

    public static bool Contains(double x, double z)
    {
        var house = Catalog.HouseById("ash-house");
        if (house == null) return false;
        const double inset = 0.32;
        return x >= house.MinX + inset && x <= house.MaxX - inset
            && z >= house.MinZ + inset && z <= house.MaxZ - inset;
    }

    public static bool OnStair(double x, double z) =>
        Math.Abs(x - CenterX) <= Width / 2 + 0.25
        && z >= FootZ - 0.25 && z <= HeadZ + 0.25;

    public static int ClickStory(bool cameraUpstairs, double x, double z)
    {
        if (cameraUpstairs) return Contains(x, z) ? 1 : 0;
        return OnStair(x, z) ? 1 : 0;
    }
}

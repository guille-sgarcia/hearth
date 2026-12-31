using Godot;

namespace Hearth.People;

/// <summary>Hearth's 17 bones (src/view/figure/body.ts).</summary>
public static class Bone
{
    public const int Hips = 0, Spine = 1, Chest = 2, Neck = 3, Head = 4;
    public const int ArmL = 5, ForeL = 6, HandL = 7, ArmR = 8, ForeR = 9, HandR = 10;
    public const int LegL = 11, ShinL = 12, FootL = 13, LegR = 14, ShinR = 15, FootR = 16;
    public const int Count = 17;
    public static readonly string[] Names =
    [
        "hips", "spine", "chest", "neck", "head",
        "armL", "foreL", "handL",
        "armR", "foreR", "handR",
        "legL", "shinL", "footL",
        "legR", "shinR", "footR",
    ];
    public static readonly int[] Parent = [-1, 0, 1, 2, 3, 2, 5, 6, 2, 8, 9, 0, 11, 12, 0, 14, 15];

    /// <summary>A hand on the hip rests this far below the waist.</summary>
    public const float HipRestDrop = 0.065f;
    /// <summary>Seated in a skirt or a dress, the knees are this many hip joints' widths apart.</summary>
    public const float SitKneesSkirt = 0.75f;

    /// <summary>Slider at 0, 0.5, 1 gives lo, mid, hi.</summary>
    public static double Tri(double value, double lo, double mid, double hi) =>
        value < 0.5 ? lo + (mid - lo) * value * 2 : mid + (hi - mid) * (value - 0.5) * 2;
}

/// <summary>The measurements clothes, shoes and poses are cut to (Landmarks in body.ts). Body metres before <see cref="Scale"/>.</summary>
public sealed class Landmarks
{
    public Landmarks Copy() => (Landmarks)MemberwiseClone();
    public bool Feminine;
    public float Fat, Muscle, Lift;
    public float HipY, CrotchY, WaistY, RibY, ShoulderY;
    public Vector3 NeckBase, HeadPivot;
    public float NeckRadius;
    public Vector3 Shoulder, Elbow, Wrist;
    public float WristRadius, ArmRadius;
    public Vector3 Hip, Knee, Ankle;
    public float ThighRadius, AnkleRadius;
    public Vector3 Toe, Heel;
    public float WaistHalf, HipHalf, SeatHalf, ChestHalf, ChestFront, ChestBack;
    /// <summary>The top of the head, standing.</summary>
    public float Crown;
    /// <summary>How far forward the belly comes, level with the waist.</summary>
    public float BellyFront;
    /// <summary>How far the arms hang out from straight down at rest, radians.</summary>
    public float ArmAngle;
    /// <summary>Seated, how high the hips' joint stands above the seat, before scale.</summary>
    public float SitHeight;
    public float? HipReach;
    /// <summary>Uniform scale applied to the finished figure.</summary>
    public float Scale = 1;
}

/// <summary>A person's body plan: the marks, the rest joints and the box the body's field covers.</summary>
public sealed class BodyPlan
{
    public required Landmarks Marks;
    public required Vector3[] Joints;
    public Vector3 Min, Max;
    /// <summary>The skin another body lies against, measured the first time it is wanted.</summary>
    public BodySkin Contact => _contact ??= Measure?.Invoke() ?? throw new System.InvalidOperationException("a body with no skin");
    BodySkin? _contact;
    public System.Func<BodySkin>? Measure;
}

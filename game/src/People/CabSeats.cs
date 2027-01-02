using System;
using Godot;
using Hearth.Core.Sim;

namespace Hearth.People;

/// <summary>Somebody's place in a car this frame: the car in the world, the hips of whoever sits there in the car's own space, and what goes on.</summary>
public struct CabSeat
{
    public Transform3D Cab;
    public Vector3 Hips;
    /// <summary>Behind the wheel, and there for the whole ride.</summary>
    public bool Driver;
    /// <summary>The passenger is getting in or out, and for how long (seconds).</summary>
    public CabStage Stage;
    public float Time;
}

public enum CabStage : byte { Drives, In, Out }

/// <summary>Whoever draws the cars says where the people in them are (StreetRides).</summary>
public interface ICabs
{
    /// <summary>The place of this rider (or of a driver); false when nobody is to be seen in it.</summary>
    bool Seat(string id, out CabSeat seat);
}

/// <summary>
/// How somebody gets into a car at the kerb and out of it, by the sim's clock (<see cref="Actions.GET_IN"/>): the front door on the
/// kerb side opens, they step beside the seat with their back half to it, sit down into it, bring their legs in and the
/// door shuts. In the car's space: it looks along +Z and the kerb is at its right, -X.
/// </summary>
public static class CabDoor
{
    /// <summary>Dark panes hide distant seats. Passengers remain visible while crossing the doorway.</summary>
    public static bool Visible(bool enabled, bool near, bool driver, CabStage stage) =>
        enabled && (near || !driver && stage != CabStage.Drives);

    /// <summary>How far the door opens (radians).</summary>
    public const float Wide = 1.3f;
    /// <summary>Half turned out while they let themselves down.</summary>
    const float Turned = -0.87f;
    /// <summary>The cabin's floor over the road, and the seat they come to sit on from outside.</summary>
    const float CabinFloor = 0.316f;
    /// <summary>What there is under the roof for a head, and the least a tall one's hips go down to.</summary>
    const float Headroom = 1.265f, LowestHips = 0.30f;
    /// <summary>Beside the open door, and where the sim has them stand on the pavement (Road.WaitZ).</summary>
    public static readonly Vector2 Beside = new(-1.02f, -0.28f);
    public static readonly Vector2 Kerb = new(-1.42f, 0);
    public const float In = (float)Actions.GET_IN, Out = (float)Actions.GET_OUT;

    /// <summary>The short way round from one heading to another.</summary>
    public static float Turn(float from, float to) => Mathf.AngleDifference(from, to);

    static float Smooth(float v)
    {
        var x = Math.Clamp(v, 0, 1);
        return x * x * (3 - 2 * x);
    }

    /// <summary>How far open it is (0..1).</summary>
    public static float Open(CabStage stage, float t) => stage switch
    {
        CabStage.In => Smooth((t - 0.32f) / 0.43f) * (1 - Smooth((t - 1.5f) / 0.4f)),
        CabStage.Out => Smooth(t / 0.4f) * (1 - Smooth((t - 1.38f) / 0.38f)),
        _ => 0,
    };

    /// <summary>The height of the hips of somebody sat in the car: as its maker has them, or lower for a head that would be in the roof.</summary>
    public static float HipsFor(float marked, float hipsToCrown) => Math.Clamp(Headroom - hipsToCrown, LowestHips, marked);

    /// <summary>
    /// Where they are in the car's space: <paramref name="from"/> and <paramref name="turned"/> are where they came from and how they
    /// stood there, <paramref name="hips"/> the seat, <paramref name="perch"/> how high the hips are over the pavement when they
    /// have let themselves down outside. <c>Hips</c> and <c>Floor</c> (what the feet are on) are heights over the road, for sitting.
    /// </summary>
    public static (Vector2 At, float Yaw, bool Sits, float Hips, float Floor) Place(CabStage stage, float t, Vector3 hips, Vector2 from, float turned, float perch, float pavement)
    {
        var seat = new Vector2(hips.X, hips.Z);
        if (stage == CabStage.In)
        {
            var at = from.Lerp(Beside, Smooth(t / 0.5f)).Lerp(seat, Smooth((t - 0.85f) / 0.55f));
            var yaw = turned + Turn(turned, Turned) * Smooth((t - 0.15f) / 0.55f);
            yaw += Turn(yaw, 0) * Smooth((t - 1.3f) / 0.35f);
            var legs = Smooth((t - 1.25f) / 0.4f);
            return (at, yaw, t > 0.8f, Mathf.Lerp(pavement + perch, hips.Y, Smooth((t - 0.95f) / 0.35f)), Mathf.Lerp(pavement, CabinFloor, legs));
        }
        if (stage == CabStage.Out)
        {
            var at = seat.Lerp(Beside, Smooth((t - 0.5f) / 0.5f)).Lerp(Kerb, Smooth((t - 1.0f) / 0.45f));
            var yaw = Turned * Smooth((t - 0.25f) / 0.4f) + (-MathF.PI / 2 - Turned) * Smooth((t - 1.05f) / 0.5f);
            return (at, yaw, t < 0.9f, Mathf.Lerp(hips.Y, pavement + perch, Smooth((t - 0.55f) / 0.35f)), Mathf.Lerp(CabinFloor, pavement, Smooth((t - 0.25f) / 0.4f)));
        }
        return (seat, 0, true, hips.Y, CabinFloor);
    }
}

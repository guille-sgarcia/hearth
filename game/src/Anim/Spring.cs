using System;

namespace Hearth.Anim;

/// <summary>
/// A critically damped spring (the "smooth damp" of game cameras): it reaches a moving target
/// without overshoot, half the gap gone every <c>halfLife</c> seconds, the same at any frame rate.
/// </summary>
public struct Spring
{
    public float Value, Velocity;

    public Spring(float value) { Value = value; Velocity = 0; }

    public float Step(float target, float halfLife, float dt)
    {
        if (dt <= 0) return Value;
        if (halfLife <= 1e-5f) { Value = target; Velocity = 0; return Value; }
        float y = 0.6931472f * 4 / halfLife / 2; // damping / 2, with damping = 4 ln2 / halfLife
        float j0 = Value - target;
        float j1 = Velocity + j0 * y;
        float e = MathF.Exp(-y * dt);
        Value = e * (j0 + j1 * dt) + target;
        Velocity = e * (Velocity - j1 * y * dt);
        return Value;
    }

    /// <summary>For an angle: steps the short way round toward <paramref name="target"/>.</summary>
    public float StepAngle(float target, float halfLife, float dt)
    {
        float d = target - Value;
        d -= MathF.Floor((d + MathF.PI) / (2 * MathF.PI)) * 2 * MathF.PI;
        return Step(Value + d, halfLife, dt);
    }
}

/// <summary>
/// Turning the head toward something: how a yaw and a pitch (radians, from the chest's forward) are
/// shared out over the chest, the neck and the head, and how far each may go.
/// </summary>
public static class LookAt
{
    /// <summary>Beyond this yaw the target is behind the shoulder: the body does not try.</summary>
    public const float MostYaw = 1.75f;
    const float HeadYaw = 0.75f, NeckYaw = 0.45f, ChestYaw = 0.35f, MostPitchUp = 0.4f, MostPitchDown = 0.55f;

    /// <summary>The share of a look each bone takes: (chest, neck, head) turns about up and about the side.</summary>
    public static (float ChestY, float NeckY, float HeadY, float NeckX, float HeadX) Share(float yaw, float pitch)
    {
        if (MathF.Abs(yaw) > MostYaw) { yaw = 0; pitch = 0; }
        pitch = Math.Clamp(pitch, -MostPitchUp, MostPitchDown);
        // The head first, then the neck, then the chest takes what is left.
        float head = Math.Clamp(yaw * 0.6f, -HeadYaw, HeadYaw);
        float neck = Math.Clamp((yaw - head) * 0.75f, -NeckYaw, NeckYaw);
        float chest = Math.Clamp(yaw - head - neck, -ChestYaw, ChestYaw);
        return (chest, neck, head, pitch * 0.4f, pitch * 0.6f);
    }

    /// <summary>The yaw (about up, +x side positive like the rig) and pitch (down positive) from a forward-facing point to a target, in the body's own frame (x left, z forward).</summary>
    public static (float Yaw, float Pitch) Angles(float dx, float dy, float dz)
    {
        float flat = MathF.Sqrt(dx * dx + dz * dz);
        return (MathF.Atan2(dx, dz), MathF.Atan2(-dy, MathF.Max(0.05f, flat)));
    }
}

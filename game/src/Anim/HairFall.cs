using System;

namespace Hearth.Anim;

/// <summary>
/// How long hair goes on below the chin: straight down in its own column, sliding forward or back over
/// the top of a shoulder it meets, never sideways along its slope. Head space (y up, the face along +z).
/// Godot-free.
/// </summary>
public static class HairFall
{
    /// <summary>
    /// The way on from a point: <paramref name="skin"/> is the body's outward normal there and
    /// <paramref name="clear"/> how far the hair is off where it would lie on it; <paramref name="front"/>
    /// for hair that falls on the chest. <paramref name="column"/> is how far out from the middle it hangs
    /// at most; <paramref name="settled"/> (0..1) how far it has come from the head's own flow.
    /// </summary>
    public static (float X, float Y, float Z) Way((float X, float Y, float Z) at, (float X, float Y, float Z) skin, float clear, bool front, float column, float settled)
    {
        settled = Math.Clamp(settled, 0, 1);
        float side = front ? 1 : -1;
        float y = -1, z = side * 0.25f * settled;
        // Near the skin: along it, in the plane of the fall (its sideways slope is left out).
        float near = Math.Clamp(1 - clear / 0.012f, 0, 1);
        float l = MathF.Sqrt(skin.Y * skin.Y + skin.Z * skin.Z);
        if (near > 0 && l > 0.35f)
        {
            float ny = skin.Y / l, nz = skin.Z / l;
            // Of the two ways along it, the one that leads down, or over the top to its own side.
            float ty = -nz, tz = ny;
            if (ty * -1 + tz * side * 0.6f < 0) { ty = -ty; tz = -tz; }
            y += (ty - y) * near; z += (tz - z) * near;
        }
        float over = MathF.Abs(at.X) - column;
        float x = over > 0 ? -MathF.Sign(at.X) * MathF.Min(0.6f, over * 14) * settled : 0;
        return (x, y, z);
    }

    /// <summary>Which way hair is lifted off what is under it: out, without its sideways part unless that is all there is (the side of the neck).</summary>
    public static (float X, float Y, float Z) Lift((float X, float Y, float Z) normal, bool front)
    {
        float l = MathF.Sqrt(normal.Y * normal.Y + normal.Z * normal.Z);
        if (l < 0.35f) return normal;
        return (0, normal.Y / l, normal.Z / l);
    }
}

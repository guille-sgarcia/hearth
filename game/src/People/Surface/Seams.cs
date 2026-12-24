using System;
using Godot;

namespace Hearth.People.Surfaces;

/// <summary>
/// Where a garment is sewn, found from the garment itself: a hem turned up and stitched above its lowest edge, and a
/// seam down each side, in the plane that parts front from back. <see cref="ClothShader"/> draws them. Knitted wool has neither.
/// </summary>
public static class Seams
{
    /// <summary>Set a cloth's seams from the garment's vertices (body metres, x y z after one another).</summary>
    public static void Sew(ShaderMaterial m, string name, float[] positions, Landmarks marks)
    {
        if (name is "under" or "sweater" or "croptop" or "cardigan" or "leggings" or "hood" || positions.Length < 3) return;
        float low = float.PositiveInfinity;
        for (int i = 1; i < positions.Length; i += 3) low = MathF.Min(low, positions[i]);
        bool legs = name is "jeans" or "trousers" or "shorts";
        // The side seam's depth as a line in height: from the hip down the leg's own middle, or from the armpit to the hip.
        Vector3 a = marks.Hip, b = legs ? marks.Ankle : marks.Shoulder;
        float slope = (b.Z - a.Z) / (b.Y - a.Y);
        m.SetShaderParameter("hem_at", low);
        m.SetShaderParameter("hem_wide", legs ? 0.014f : name is "skirt" or "mini" or "dress" ? 0.02f : 0.018f);
        m.SetShaderParameter("side_seam", new Vector2(a.Z - slope * a.Y, slope));
        m.SetShaderParameter("sewn", name is "tank" ? 0.6f : 1f);
    }
}

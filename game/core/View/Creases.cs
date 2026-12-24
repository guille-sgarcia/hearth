using System;
using System.Collections.Generic;
using System.Numerics;

namespace Hearth.Core.View;

/// <summary>
/// Gives a mesh its hard edges back. The lane file's boxes (every wall, sill and slab) share one corner between
/// the three faces that meet there, so a flat wall's normals lean 55 degrees at its ends and the light slides over
/// it as over polished metal. Here each corner is split wherever its faces turn more than an angle apart, and what
/// is left smooth is averaged by angle. Corners the file already keeps apart (different normals at one place) stay apart.
/// </summary>
public static class Creases
{
    /// <summary>The split mesh: for each new vertex the one it was, its normal, and the triangles over them.</summary>
    public sealed record Cut(int[] From, Vector3[] Normal, int[] Index);

    /// <summary>Split at edges sharper than <paramref name="degrees"/>; null where the mesh is right as it is.</summary>
    public static Cut? Split(IReadOnlyList<Vector3> at, IReadOnlyList<Vector3> normal, IReadOnlyList<int> index, float degrees)
    {
        var faces = index.Count / 3;
        if (faces == 0 || normal.Count < at.Count) return null;
        var limit = MathF.Cos(degrees * MathF.PI / 180f);
        var face = new Vector3[faces];
        var weight = new float[faces * 3];
        for (var f = 0; f < faces; f++)
        {
            int a = index[f * 3], b = index[f * 3 + 1], c = index[f * 3 + 2];
            var turn = Vector3.Cross(at[b] - at[a], at[c] - at[a]);
            var size = turn.Length();
            if (size < 1e-12f) continue;
            turn /= size;
            // Whichever way the file winds, the face looks out the way its corners do.
            if (Vector3.Dot(turn, normal[a] + normal[b] + normal[c]) < 0) turn = -turn;
            face[f] = turn;
            weight[f * 3] = Angle(at[a], at[b], at[c]);
            weight[f * 3 + 1] = Angle(at[b], at[c], at[a]);
            weight[f * 3 + 2] = Angle(at[c], at[a], at[b]);
        }

        // The faces round each corner: one place, and one normal as the file has it.
        var ids = new Dictionary<(int, int, int, int, int, int), int>();
        var weld = new int[at.Count];
        for (var i = 0; i < weld.Length; i++)
        {
            var (p, n) = (at[i] * 5000f, normal[i] * 50f);
            var key = ((int)MathF.Round(p.X), (int)MathF.Round(p.Y), (int)MathF.Round(p.Z), (int)MathF.Round(n.X), (int)MathF.Round(n.Y), (int)MathF.Round(n.Z));
            if (!ids.TryGetValue(key, out var id)) ids[key] = id = ids.Count;
            weld[i] = id;
        }
        var round = new List<int>[ids.Count];
        for (var k = 0; k < faces * 3; k++)
        {
            if (face[k / 3] == Vector3.Zero) continue;
            (round[weld[index[k]]] ??= new List<int>()).Add(k);
        }

        var from = new List<int>(at.Count);
        var normals = new List<Vector3>(at.Count);
        var made = new Dictionary<(int, int, int, int), int>();
        var turned = new int[faces * 3];
        var changed = false;
        for (var k = 0; k < faces * 3; k++)
        {
            var own = face[k / 3];
            var vertex = index[k];
            var lean = Vector3.Zero;
            if (own == Vector3.Zero) lean = normal[vertex];
            else foreach (var other in round[weld[vertex]]) if (Vector3.Dot(face[other / 3], own) >= limit) lean += face[other / 3] * weight[other];
            lean = lean.LengthSquared() > 1e-12f ? Vector3.Normalize(lean) : own;
            if (Vector3.Dot(lean, normal[vertex]) < 0.985f) changed = true;
            var key = (vertex, (int)MathF.Round(lean.X * 200f), (int)MathF.Round(lean.Y * 200f), (int)MathF.Round(lean.Z * 200f));
            if (!made.TryGetValue(key, out var now))
            {
                made[key] = now = from.Count;
                from.Add(vertex);
                normals.Add(lean);
            }
            turned[k] = now;
        }
        return changed ? new Cut(from.ToArray(), normals.ToArray(), turned) : null;
    }

    static float Angle(Vector3 at, Vector3 b, Vector3 c)
    {
        var (u, v) = (b - at, c - at);
        var length = u.Length() * v.Length();
        return length < 1e-12f ? 0 : MathF.Acos(Math.Clamp(Vector3.Dot(u, v) / length, -1f, 1f));
    }
}

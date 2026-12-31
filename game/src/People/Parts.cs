using System;
using System.Collections.Generic;
using Godot;
using Hearth.People.LookData;

namespace Hearth.People;

/// <summary>
/// The small rigid parts on the head bone (buildLashes and the teeth in build.ts; the
/// eyeballs are <see cref="Surfaces.EyeBall"/>'s): lashes on the upper lid margin
/// carrying their own copy of the blink; the upper and lower teeth and the tongue.
/// </summary>
public static class Parts
{
    static ArrayMesh Mesh(Vector3[] v, Vector3[] n, Vector2[]? uv, int[] idx, Color[]? c = null)
    {
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Godot.Mesh.ArrayType.Max);
        arrays[(int)Godot.Mesh.ArrayType.Vertex] = v;
        arrays[(int)Godot.Mesh.ArrayType.Normal] = n;
        if (uv is not null) arrays[(int)Godot.Mesh.ArrayType.TexUV] = uv;
        if (c is not null) arrays[(int)Godot.Mesh.ArrayType.Color] = c;
        arrays[(int)Godot.Mesh.ArrayType.Index] = idx;
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Godot.Mesh.PrimitiveType.Triangles, arrays);
        arrays.Dispose();
        return mesh;
    }

    /// <summary>
    /// The upper lashes of one eye (side 1 left, -1 right): a strip standing out from the upper lid
    /// margin, in body space, all on the head bone, with the blink as its blend shape.
    /// </summary>
    public static ArrayMesh? Lashes(ShapedPerson person, int side, float[] blinkDelta)
    {
        var look = person.Look; bool fem = look.Feminine;
        var P = person.Human.Positions; var N = person.Human.Normals;
        var loop = person.Human.Asset.Landmarks[side == 1 ? "eyeLidL" : "eyeLidR"];
        var centre = side == 1 ? person.EyeL : person.EyeR;
        int inner = loop[0], outer = loop[0];
        foreach (int v in loop)
        {
            if (side * P[v * 3] < side * P[inner * 3]) inner = v;
            if (side * P[v * 3] > side * P[outer * 3]) outer = v;
        }
        float ax = P[inner * 3], ay = P[inner * 3 + 1], bx = P[outer * 3], by = P[outer * 3 + 1];
        float LineY(float x) => ay + (x - ax) / (bx - ax) * (by - ay);
        var upper = new List<int>();
        foreach (int v in loop) if (P[v * 3 + 1] >= LineY(P[v * 3]) - 1e-5f) upper.Add(v);
        upper.Sort((a, b) => (side * (P[a * 3] - P[b * 3])).CompareTo(0));
        if (upper.Count < 3) return null;
        float length = fem ? 0.0074f + 0.0012f * (float)look.Liner : 0.0042f;
        const int rows = 4;
        var verts = new List<Vector3>(); var moved = new List<Vector3>(); var cols = new List<Color>();
        int steps = upper.Count - 1;
        for (int i = 0; i < upper.Count; i++)
        {
            int v = upper[i];
            float u = (float)i / steps;
            var root = new Vector3(P[v * 3] + N[v * 3] * 0.0004f, P[v * 3 + 1] + N[v * 3 + 1] * 0.0004f, P[v * 3 + 2] + N[v * 3 + 2] * 0.0004f);
            var line = root + new Vector3(0, fem ? -0.0012f : -0.0004f, -0.0006f);
            var outD = (root - centre).Normalized() * 0.7f;
            outD.Z += 0.55f; outD.Y += 0.45f;
            outD.X += side * ((u - 0.45f) * 0.05f + (fem ? 0.6f * MathF.Pow(MathF.Max(0, u - 0.6f), 2) : 0));
            outD = outD.Normalized();
            float end = Math.Clamp((u - 0.82f) / 0.18f, 0, 1);
            float rise = Math.Clamp((u - 0.05f) / 0.7f, 0, 1);
            float grow = fem
                ? (0.16f + 0.84f * rise * rise * (3 - 2 * rise)) * length * (1 - 0.15f * end * end)
                : (0.3f + 0.7f * MathF.Sin(MathF.Min(1, u * 1.05f) * MathF.PI * 0.62f)) * length * (1 - 0.45f * end * end);
            var p2 = root + outD * grow * 0.45f; p2.Y += grow * 0.08f;
            var p3 = root + outD * grow; p3.Y += grow * (0.4f + (fem ? 0.35f * end : 0)); p3.Z -= grow * 0.05f;
            Vector3[] pts = [line, root, p2, p3];
            float[] alpha = [1, 1, 1, 1];
            var d = new Vector3(blinkDelta[v * 3], blinkDelta[v * 3 + 1], blinkDelta[v * 3 + 2]);
            for (int k = 0; k < rows; k++)
            {
                // (Shut, they lie down over the line where the lids meet; standing up as they were, that line was bare.)
                var off = pts[k] - root; var away = (root + d - centre).Normalized() * 0.0021f; var laid = k == 0 ? away + new Vector3(0, 0.0013f, 0) : k == 1 ? away : away + new Vector3(off.X * 0.9f, -MathF.Abs(off.Y) * 0.45f - off.Length() * 0.22f, off.Z * 0.8f);
                verts.Add(pts[k]); moved.Add(d + laid - off);
                // (Where along the lid and how far out, for the lash shader to draw hairs by.)
                cols.Add(new Color(u, k / (rows - 1f), 0, alpha[k] * (fem ? 1 : 0.75f)));
            }
        }
        var idx = new List<int>();
        for (int i = 0; i < steps; i++)
            for (int k = 0; k < rows - 1; k++)
            {
                int a = i * rows + k, b = a + rows;
                idx.Add(a); idx.Add(a + 1); idx.Add(b);
                idx.Add(b); idx.Add(a + 1); idx.Add(b + 1);
            }
        var vArr = verts.ToArray();
        var normals = new Vector3[vArr.Length];
        for (int i = 0; i < normals.Length; i++) normals[i] = Vector3.Up;
        var bones = new int[vArr.Length * 4]; var weights = new float[vArr.Length * 4];
        for (int i = 0; i < vArr.Length; i++) { bones[i * 4] = Bone.Head; weights[i * 4] = 1; }
        var shape = new Godot.Collections.Array(); shape.Resize((int)Godot.Mesh.ArrayType.Max);
        shape[(int)Godot.Mesh.ArrayType.Vertex] = moved.ToArray();
        shape[(int)Godot.Mesh.ArrayType.Normal] = normals;
        return BodyMesh.Skinned(vArr, normals, cols.ToArray(), idx.ToArray(), bones, weights, null,
            new Godot.Collections.Array<Godot.Collections.Array> { shape }, ["blink"]);
    }

    // (Once, whoever comes first: figures are made side by side.)
    static Lazy<Shader> _enamel = new(() => new Shader { Code = EnamelCode });
    /// <summary>The game closes: handed back with what else all figures share (<see cref="WayOut.HandBack"/>).</summary>
    public static void Drop() { if (_enamel.IsValueCreated) _enamel.Value.Dispose(); _enamel = new(() => new Shader { Code = EnamelCode }); }
    /// <summary>
    /// Teeth: ivory whatever way they face. They stand in the shade of the lips, and lit as anything else they were slate; light that
    /// falls on the face is taken to reach them, and the shade of the mouth is painted on toward the back.
    /// </summary>
    public static Shader Enamel => _enamel.Value;
    const string EnamelCode = @"shader_type spatial;
render_mode cull_disabled, shadows_disabled;
void fragment() {
	ALBEDO = COLOR.rgb;
	ROUGHNESS = 0.4;
	SPECULAR = 0.25;
	AO = 0.8;
}
void light() {
	float facing = 0.5 + 0.5 * clamp(dot(NORMAL, LIGHT), 0.0, 1.0);
	DIFFUSE_LIGHT += facing * (LIGHT_IS_DIRECTIONAL ? 1.0 : ATTENUATION) * LIGHT_COLOR * vec3(1.0, 0.95, 0.86) / PI;
}
";

    /// <summary>The upper row, fitted to the mouth it is in (<see cref="Sculpt.Teeth"/>), about <paramref name="from"/>.</summary>
    public static ArrayMesh TeethFitted(ShapedPerson person, Vector3 from)
    {
        var (at, tooth, far) = Sculpt.Teeth(person); int steps = tooth.Length - 1;
        var v = new Vector3[at.Length]; var n = new Vector3[at.Length]; var c = new Color[at.Length]; var idx = new List<int>();
        for (int i = 0; i <= steps; i++)
        {
            var along = at[Math.Min(steps, i + 1) * 3 + 1] - at[Math.Max(0, i - 1) * 3 + 1];
            var facing = (new Vector3(-along.Z, 0, along.X).Normalized() + new Vector3(0, 0.6f, 0)).Normalized();
            // (Ivory, a soft line between two of them, the lip's shade over them, and the dark of the mouth toward the back.)
            var ivory = new Color(0.90f, 0.83f, 0.71f) * (0.86f + 0.14f * MathF.Pow(tooth[i], 0.35f)) * (1 - 0.55f * MathF.Pow(far[i], 2.6f));
            for (int k = 0; k < 3; k++) { v[i * 3 + k] = at[i * 3 + k] - from; n[i * 3 + k] = facing; var ink = ivory * (k == 0 ? 0.60f : k == 1 ? 0.90f : 1); ink.A = 1; c[i * 3 + k] = ink; }
            if (i < steps) for (int k = 0; k < 2; k++) { int a = i * 3 + k, b = a + 3; idx.Add(a); idx.Add(a + 1); idx.Add(b); idx.Add(a + 1); idx.Add(b + 1); idx.Add(b); }
        }
        return Mesh(v, n, null, idx.ToArray(), c);
    }

    /// <summary>A row of teeth: an open cylinder wrapped round the front of the mouth, painted with gaps.</summary>
    public static ArrayMesh TeethRow(float arch, float wrap, bool lower)
    {
        const int around = 24;
        var v = new List<Vector3>(); var n = new List<Vector3>(); var c = new List<Color>(); var idx = new List<int>();
        float h = 0.011f;
        for (int i = 0; i <= around; i++)
        {
            float t = -wrap + 2 * wrap * i / around;
            var d = new Vector3(MathF.Sin(t), 0, MathF.Cos(t));
            // Each tooth a soft ivory with a shaded gap either side, darker toward the back.
            float tooth = MathF.Abs(MathF.Sin(t / (2 * wrap) * MathF.PI * 8));
            var ivory = new Color(0.93f, 0.83f, 0.67f) * (0.92f + 0.08f * MathF.Pow(tooth, 0.3f)) * (1 - 0.5f * MathF.Pow(MathF.Abs(t) / wrap, 2.4f)); ivory.A = 1;
            // (Turned a little to the sky, or lips keep all light off them and they are slate.)
            var up = lower ? d : (d + new Vector3(0, 0.75f, 0)).Normalized();
            // (Of the lower row only the edge is tooth, in the lip's shade; under it the mouth's own red.)
            var gum = lower ? new Color(0.24f, 0.06f, 0.06f) : new Color(0.55f, 0.22f, 0.22f);
            // (Their edge is an arc, as the lower lip is in a smile; and the lip's shade lies on them.)
            float arc = lower ? 0 : 0.0032f * (t / wrap) * (t / wrap), top = lower ? -h / 2 : h / 2, bottom = lower ? h / 2 : -h / 2 + arc;
            v.Add(d * arch + new Vector3(0, top, 0)); n.Add(up); c.Add(gum);
            v.Add(d * arch + new Vector3(0, top * 0.5f, 0)); n.Add(up); c.Add(lower ? new Color(0.30f, 0.085f, 0.085f) : ivory * 0.80f);
            v.Add(d * arch + new Vector3(0, bottom, 0)); n.Add(up); c.Add(lower ? new Color(0.52f, 0.36f, 0.29f) : ivory);
        }
        for (int i = 0; i < around; i++)
            for (int k = 0; k < 2; k++)
            {
                int a = i * 3 + k, b = a + 3;
                if (lower) { idx.Add(a); idx.Add(b); idx.Add(a + 1); idx.Add(a + 1); idx.Add(b); idx.Add(b + 1); }
                else { idx.Add(a); idx.Add(a + 1); idx.Add(b); idx.Add(a + 1); idx.Add(b + 1); idx.Add(b); }
            }
        return Mesh(v.ToArray(), n.ToArray(), null, idx.ToArray(), c.ToArray());
    }
}

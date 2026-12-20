using System;
using System.Collections.Generic;
using Godot;
using Hearth.People.LookData;

namespace Hearth.People;

/// <summary>
/// The small rigid parts on the head bone (buildEye, buildLashes and the teeth in build.ts):
/// eyeballs with a painted iris, a cornea and the lid's shadow; lashes on the upper lid margin
/// carrying their own copy of the blink; the upper and lower teeth and the tongue.
/// </summary>
public static class Parts
{
    /// <summary>A sphere about +z from polar angle a0 to a1 (0 at the front pole).</summary>
    public static (Vector3[] v, Vector3[] n, Vector2[] uv, int[] idx) Cap(float r, float a0, float a1, int around, int rings)
    {
        var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var idx = new List<int>();
        for (int j = 0; j <= rings; j++)
        {
            float a = a0 + (a1 - a0) * j / rings;
            for (int i = 0; i <= around; i++)
            {
                float t = MathF.Tau * i / around;
                var d = new Vector3(MathF.Sin(a) * MathF.Cos(t), MathF.Sin(a) * MathF.Sin(t), MathF.Cos(a));
                v.Add(d * r); n.Add(d); uv.Add(new Vector2((float)i / around, (float)j / rings));
            }
        }
        int w = around + 1;
        for (int j = 0; j < rings; j++)
            for (int i = 0; i < around; i++)
            {
                int a = j * w + i, b = a + w;
                idx.Add(a); idx.Add(a + 1); idx.Add(b);
                idx.Add(b); idx.Add(a + 1); idx.Add(b + 1);
            }
        return (v.ToArray(), n.ToArray(), uv.ToArray(), idx.ToArray());
    }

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

    /// <summary>The iris as a texture: radial fibres, a darker limbal ring, the pupil (paintIris).</summary>
    public static ImageTexture PaintIris(string hex)
    {
        const int S = 128;
        var img = Image.CreateEmpty(S, S, false, Image.Format.Rgb8);
        var baseC = Hex.Srgb(hex);
        var rng = new Random(hex.GetHashCode());
        var fibre = new float[180];
        for (int i = 0; i < fibre.Length; i++) fibre[i] = (float)rng.NextDouble();
        for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                // The texture's u runs round the cap, v from the front pole out.
                float u = (float)x / S, rr = (float)y / (S - 1);
                float f = fibre[(int)(u * fibre.Length) % fibre.Length] * 0.6f + fibre[(int)(u * fibre.Length * 0.5f + 7) % fibre.Length] * 0.4f;
                var c = baseC.Lerp(baseC.Lightened(0.35f), 0.35f * f * (1 - MathF.Abs(rr - 0.55f) * 1.5f));
                c = c.Lerp(baseC.Darkened(0.45f), Math.Clamp((rr - 0.78f) / 0.2f, 0, 1));
                // A warm ring round the pupil.
                c = c.Lerp(new Color(0.55f, 0.38f, 0.16f), 0.25f * MathF.Exp(-MathF.Pow((rr - 0.38f) / 0.08f, 2)));
                if (rr < 0.3f) c = new Color(0.02f, 0.02f, 0.025f).Lerp(c, Math.Clamp((rr - 0.26f) / 0.04f, 0, 1));
                img.SetPixel(x, y, c);
            }
        var texture = ImageTexture.CreateFromImage(img);
        img.Dispose();
        return texture;
    }

    /// <summary>One eye at the origin looking down +z: the white, the iris, the cornea and the lid's shade.</summary>
    public static Node3D Eye(Appearance look, float r, bool feminine)
    {
        var eye = new Node3D { Name = "Eye" };
        var ball = new Node3D { Name = "Ball" };
        eye.AddChild(ball);
        float reach = feminine ? 0.65f : 0.63f;
        var (wv, wn, _, wi) = Cap(r, reach - 0.01f, MathF.PI, 40, 20);
        var tones = new Color[wv.Length];
        Color clear = Hex.Linear("#ccc2b8"), corner = Hex.Linear("#c29a92"), rim = Hex.Linear("#9e9292");
        for (int i = 0; i < wv.Length; i++)
        {
            float outW = MathF.Abs(wv[i].X) / r, front = wv[i].Z / r;
            tones[i] = clear.Lerp(corner, MathF.Max(0, outW - 0.5f) * 1.1f).Lerp(rim, MathF.Max(0, 0.75f - front) * 0.5f);
        }
        ball.AddChild(new MeshInstance3D
        {
            Name = "White", Mesh = Mesh(wv, wn, null, wi, tones),
            MaterialOverride = new StandardMaterial3D { VertexColorUseAsAlbedo = true, Roughness = 0.3f, EmissionEnabled = true, Emission = new Color(0.02f, 0.02f, 0.02f) },
        });
        var (iv, inn, iuv, ii) = Cap(r, 0, reach, 48, 12);
        float rimZ = r * MathF.Cos(reach);
        for (int i = 0; i < iv.Length; i++) iv[i].Z = rimZ + (iv[i].Z - rimZ) * 0.4f - r * 0.004f;
        ball.AddChild(new MeshInstance3D
        {
            Name = "Iris", Mesh = Mesh(iv, inn, iuv, ii),
            MaterialOverride = new StandardMaterial3D { AlbedoTexture = PaintIris(look.Eye), Roughness = 0.25f },
        });
        var (cv, cn, _, ci) = Cap(r * 1.035f, 0, reach + 0.14f, 32, 10);
        ball.AddChild(new MeshInstance3D
        {
            Name = "Cornea", Mesh = Mesh(cv, cn, null, ci), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            MaterialOverride = new StandardMaterial3D { Transparency = BaseMaterial3D.TransparencyEnum.Alpha, AlbedoColor = new Color(1, 1, 1, 0.06f), Roughness = 0.03f, ClearcoatEnabled = true, Clearcoat = 1, ClearcoatRoughness = 0.03f },
        });
        // The upper lid's shadow over the top of the ball and the corners in shade.
        var (sv, sn, _, si) = Cap(r * 1.03f, 0, MathF.PI * 0.62f, 40, 16);
        var shades = new Color[sv.Length];
        for (int i = 0; i < sv.Length; i++)
        {
            float up = sv[i].Y / r, outW = MathF.Abs(sv[i].X) / r;
            float fromLid = Math.Clamp((up + 0.2f) / 0.5f, 0, 1);
            float alpha = MathF.Min(0.85f, fromLid * fromLid * 0.72f + MathF.Max(0, outW - 0.6f) * 0.5f);
            shades[i] = new Color(0.16f, 0.1f, 0.09f, alpha);
        }
        eye.AddChild(new MeshInstance3D
        {
            Name = "LidShade", Mesh = Mesh(sv, sn, null, si, shades), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            MaterialOverride = new StandardMaterial3D { VertexColorUseAsAlbedo = true, Transparency = BaseMaterial3D.TransparencyEnum.Alpha, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, RenderPriority = 1 },
        });
        var glint = new MeshInstance3D
        {
            Name = "Glint", Mesh = new SphereMesh { Radius = r * (feminine ? 0.075f : 0.06f), Height = 2 * r * (feminine ? 0.075f : 0.06f), RadialSegments = 10, Rings = 6 },
            Position = new Vector3(-r * 0.18f, r * 0.12f, r * 1.0f), Scale = new Vector3(1.2f, 0.95f, 0.5f), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            MaterialOverride = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(1, 1, 1, 0.8f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha, RenderPriority = 2 },
        };
        eye.AddChild(glint);
        return eye;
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
        float length = fem ? 0.0074f + 0.0012f * (float)look.Liner : 0.0016f;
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
            float[] alpha = [1, 1, 0.85f, fem ? 0.15f : 0.4f];
            var d = new Vector3(blinkDelta[v * 3], blinkDelta[v * 3 + 1], blinkDelta[v * 3 + 2]);
            for (int k = 0; k < rows; k++)
            {
                verts.Add(pts[k]); moved.Add(d);
                cols.Add(new Color(0.03f, 0.022f, 0.02f, alpha[k] * (fem ? 1 : 0.75f)));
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
            float tooth = MathF.Abs(MathF.Sin(t / (2 * wrap) * MathF.PI * 6));
            var ivory = new Color(0.82f, 0.78f, 0.7f) * (0.75f + 0.25f * MathF.Pow(tooth, 0.3f)) * (1 - 0.6f * MathF.Abs(t) / wrap);
            var gum = new Color(0.55f, 0.22f, 0.22f);
            float top = lower ? -h / 2 : h / 2, bottom = lower ? h / 2 : -h / 2;
            v.Add(d * arch + new Vector3(0, top, 0)); n.Add(d); c.Add(gum);
            v.Add(d * arch + new Vector3(0, top * 0.5f, 0)); n.Add(d); c.Add(ivory);
            v.Add(d * arch + new Vector3(0, bottom, 0)); n.Add(d); c.Add(ivory);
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

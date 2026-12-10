using System;
using System.Collections.Generic;
using Godot;
using Hearth.People.LookData;

namespace Hearth.People;

/// <summary>
/// Shoes made round the person's own foot. The web build (shoes.ts) lofts a last of rings fitted
/// to the foot skin; this port cuts them from the body's field like the clothes: a shell a few
/// millimetres off the foot, cut at the style's topline (shoes.ts' own toplines), on a sole that
/// fills each column of the footprint down to the ground. Sneakers, boots and flats follow the
/// web shapes closely; heels come out as wedges (the stiletto heel and the pump's vamp are not yet
/// ported), and there are no laces, eyelets or stitching.
/// </summary>
public static class Shoes
{
    const float Cell = 0.0025f;

    static float Smooth(float lo, float hi, float v)
    {
        float t = Math.Clamp((v - lo) / (hi - lo), 0, 1);
        return t * t * (3 - 2 * t);
    }

    public static void Make(ShapedPerson person, Dressing d)
    {
        var look = person.Look;
        string style = look.ShoeStyle;
        if (style == "barefoot") return;
        var m = person.Plan.Marks;
        var body = d.BodyField ?? Field.OfBody(person, Outfit.BodyCell);
        d.BodyField = body;
        var weigher = new SkinWeigher(person);
        var shoeC = Hex.Linear(look.Shoes);
        var white = Hex.Linear("#f3f0ea");
        float ankleY = m.Ankle.Y;
        bool open = style is "heels" or "flats";
        float toeRoom = style == "heels" ? 0.024f : style == "boots" ? 0.016f : style == "sneakers" ? 0.015f : 0.013f;
        float z0 = m.Heel.Z - 0.032f, z1 = m.Toe.Z + 0.012f;
        float U(float z) => (z - z0) / (z1 - z0);
        float footBottom = person.Lift;
        float Topline(float u) => style switch
        {
            "sneakers" => ankleY + 0.014f - 0.009f * Smooth(0.1f, 0.24f, u) * (1 - Smooth(0.26f, 0.36f, u)) + 0.2f * Smooth(0.36f, 0.5f, u),
            "boots" => ankleY + 0.075f + 0.2f * Smooth(0.44f, 0.56f, u),
            "flats" => footBottom + 0.024f + 0.014f * (1 - Smooth(0.02f, 0.24f, u)) + 0.08f * Smooth(0.6f, 0.74f, u),
            _ => (u < 0.3f ? footBottom + 0.045f : 0.012f + 0.03f * Smooth(0.5f, 0.8f, u)) + 0.08f * Smooth(0.78f, 0.86f, u),
        };
        float inner = open ? 0.0005f : 0.001f;
        float outer = style == "boots" ? 0.0075f : open ? 0.0045f : 0.0065f;
        float soleTop = style switch { "sneakers" => 0.009f, "boots" => 0.007f, _ => 0.003f };
        // The upper is cut round a softened foot, a last: the toes do not show through.
        var last = body.Smoothed(3);

        var soles = new List<Vector3>(); var soleBones = new List<int>();
        var shoeCovers = new List<Func<float, float, float, bool>>();
        foreach (float s in new[] { 1f, -1f })
        {
            float cx = s * MathF.Abs(m.Ankle.X);
            float top = Topline(0) + 0.02f;
            if (style == "boots") top = ankleY + 0.1f;
            var min = new Vector3(cx - 0.085f, -0.004f, z0 - 0.02f);
            var max = new Vector3(cx + 0.085f, MathF.Max(top, ankleY + 0.03f), z1 + toeRoom + 0.02f);
            var f = Field.Create(min, max, Cell);
            int nx = f.Nx, ny = f.Ny, nz = f.Nz;
            // Per column of the footprint: the nearest the foot comes, and the height of its underside.
            var fp = new float[nx * nz]; var under = new float[nx * nz];
            float SoleY(int c) => style == "heels" ? under[c] + 0.004f : person.Lift + soleTop;
            float band = MathF.Min(ankleY - 0.03f, person.Lift + 0.05f);
            for (int k = 0; k < nz; k++)
                for (int i = 0; i < nx; i++)
                {
                    float x = f.Ox + i * Cell, z = f.Oz + k * Cell;
                    // (Toe room: the last runs on past the toes, so the footprint is drawn forward.)
                    float zz = z - toeRoom * Smooth(0.75f, 1.0f, U(z));
                    float best = Field.Far, bestY = person.Lift; bool found = false;
                    for (float y = 0; y <= band; y += Cell)
                    {
                        float dd = last.Sample(x, y, zz);
                        if (dd < 0 && !found) { found = true; bestY = y; }
                        if (dd < best) { best = dd; if (!found) bestY = y; }
                    }
                    fp[i + k * nx] = best;
                    under[i + k * nx] = bestY;
                }
            for (int k = 0; k < nz; k++)
            {
                float z = f.Oz + k * Cell, u = U(z);
                float zz = z - toeRoom * Smooth(0.75f, 1.0f, u);
                float topAt = Topline(u);
                for (int j = 0; j < ny; j++)
                {
                    float y = f.Oy + j * Cell;
                    for (int i = 0; i < nx; i++)
                    {
                        float x = f.Ox + i * Cell;
                        float skin = last.Sample(x, y, zz);
                        float shell = MathF.Max(skin - outer, -(skin - inner));
                        shell = MathF.Max(shell, y - topAt);
                        int c = i + k * nx;
                        float sole = MathF.Max(fp[c] - outer - 0.001f, MathF.Max(-y, y - SoleY(c)));
                        f.Data[i + j * nx + k * nx * ny] = Field.Smin(shell, sole, 0.003f);
                    }
                }
            }
            f = f.Smoothed(1);
            var surface = Field.DropCrumbs(f.Mesh());
            float Paint(float x, float y, float z, out Color c)
            {
                int i = Math.Clamp((int)MathF.Round((x - f.Ox) / Cell), 0, nx - 1), k = Math.Clamp((int)MathF.Round((z - f.Oz) / Cell), 0, nz - 1);
                float soleLine = SoleY(i + k * nx) - 0.002f;
                if (style == "sneakers")
                {
                    if (y < 0.0035f) c = shoeC * 0.3f;
                    else if (y < soleLine || (U(z) > 0.93f && y < soleLine + 0.012f)) c = white;
                    else c = shoeC;
                }
                else if (y < soleLine) c = style == "boots" ? shoeC * 0.32f : shoeC * (style == "heels" ? 0.45f : 0.55f);
                else c = shoeC;
                c.A = 1;
                return 0;
            }
            int n = surface.Positions.Length / 3;
            var verts = new Vector3[n]; var normals = new Vector3[n]; var colors = new Color[n];
            var bones = new int[n * 4]; var weights = new float[n * 4];
            int footBone = s > 0 ? Bone.FootL : Bone.FootR, shinBone = s > 0 ? Bone.ShinL : Bone.ShinR;
            for (int v = 0; v < n; v++)
            {
                float x = surface.Positions[v * 3], y = surface.Positions[v * 3 + 1], z = surface.Positions[v * 3 + 2];
                verts[v] = new Vector3(x, y, z);
                normals[v] = new Vector3(surface.Normals[v * 3], surface.Normals[v * 3 + 1], surface.Normals[v * 3 + 2]);
                Paint(x, y, z, out colors[v]);
                if (y < ankleY - 0.015f)
                {
                    // The foot of the shoe is rigid on the foot.
                    bones[v * 4] = footBone; weights[v * 4] = 1;
                }
                else weigher.Weigh(x, y, z, bones, weights, v * 4);
                if (y < 0.0015f && v % 4 == 0) { soles.Add(verts[v]); soleBones.Add(footBone); }
            }
            _ = shinBone;
            var index = new int[surface.Indices.Length];
            for (int t = 0; t < index.Length; t += 3) { index[t] = surface.Indices[t]; index[t + 1] = surface.Indices[t + 2]; index[t + 2] = surface.Indices[t + 1]; }
            d.Meshes.Add(new SkinnedPiece(s > 0 ? "shoeL" : "shoeR", BodyMesh.Skinned(verts, normals, colors, index, bones, weights), Materials.Cloth(style == "sneakers" ? 0.75f : 0.5f, style == "sneakers" ? "knit" : "leather")));
            d.Solids.Add(f);
            float side = s;
            shoeCovers.Add((x, y, z) => x * side > 0 && y < Topline(U(z)) - 0.008f && z > z0 - 0.01f && y < ankleY + 0.2f);
        }
        d.Soles = soles.ToArray();
        d.SoleBones = soleBones.ToArray();
        var before = d.Covered;
        d.Covered = (x, y, z) => (before?.Invoke(x, y, z) ?? false) || (y < m.Knee.Y - 0.05f && shoeCovers.Exists(c => c(x, y, z)));
    }
}

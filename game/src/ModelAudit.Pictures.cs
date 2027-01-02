using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Build;

namespace Hearth;

public partial class ModelAudit
{
    // Unlit orthographic colour plates keep CI independent of the runner's graphics driver.
    // Looking along both horizontal axes catches the +X-front kit as well as +Z-front props.
    const int Resolution = 96;
    sealed class Plate
    {
        /// <summary>Points along each edge.</summary>
        public readonly int Wide;
        public readonly Vector3[] Paint;
        public readonly float[] Depth;
        /// <summary>The nearest pane of smoked glass, and which material is seen at each spot.</summary>
        public readonly Vector3[] Glass;
        public readonly float[] GlassDepth;
        public readonly string[] Owner;

        public Plate(int wide)
        {
            Wide = wide;
            (Paint, Glass) = (new Vector3[wide * wide], new Vector3[wide * wide]);
            (Depth, GlassDepth, Owner) = (new float[wide * wide], new float[wide * wide], new string[wide * wide]);
            Array.Fill(Depth, float.NegativeInfinity);
            Array.Fill(GlassDepth, float.NegativeInfinity);
        }

        public bool Smoked(int at) => GlassDepth[at] > Depth[at];

        public void Draw(Vector3 a, Vector3 b, Vector3 c, Vector3 ca, Vector3 cb, Vector3 cc, string owner, bool glass, int front)
        {
            var (deep, paint) = glass ? (GlassDepth, Glass) : (Depth, Paint);
            var u = b - a;
            var v = c - a;
            var area = u.X * v.Y - u.Y * v.X;
            // (As the driver does: a face that looks away is not seen, unless its material has two sides.)
            if (Math.Abs(area) < .0001f || area * front < 0) return;
            var lo = a.Min(b).Min(c).Max(Vector3.Zero);
            var hi = a.Max(b).Max(c).Min(Vector3.One * (Wide - 1));
            for (int y = (int)lo.Y; y <= hi.Y; y++)
            for (int x = (int)lo.X; x <= hi.X; x++)
            {
                float dx = x + .5f - a.X, dy = y + .5f - a.Y;
                float i = (dx * v.Y - dy * v.X) / area, j = (dy * u.X - dx * u.Y) / area;
                if (i < 0 || j < 0 || i + j > 1) continue;
                var z = a.Z + i * u.Z + j * v.Z;
                int at = y * Wide + x;
                if (z <= deep[at]) continue;
                deep[at] = z;
                paint[at] = ca * (1-i-j) + cb * i + cc * j;
                if (!glass) Owner[at] = owner;
            }
        }
    }

    // The distance at which a piece gives way to its copy (HomeCopies.Far with its margin), and what a point of a screen
    // 1,920 wide covers there: half the picture's width at one metre is .83 (OrbitCamera: 50 degrees high, 16:9).
    const float Switch = HomeCopies.Far + .6f, Point = Switch * .83f * 2 / 1920;
    // How many points a coarser version may be off on Medium (PictureRecipe.Lod).
    const float Slack = 1.5f;
    // A quarter of a metre at that scale, about a wheel's ring.
    const int Patch = 24;

    /// <summary>The corners the driver draws of a surface at the switch: the coarsest version whose error Medium still allows.</summary>
    static int[] Drawn(Mesh mesh, int surface, float bias)
    {
        var made = RenderingServer.MeshGetSurface(mesh.GetRid(), surface);
        int[] drawn = mesh.SurfaceGetArrays(surface)[(int)Mesh.ArrayType.Index].AsInt32Array();
        if (!made.TryGetValue("lods", out var lods)) return drawn;
        bool small = made["vertex_count"].AsInt32() <= 65536;
        foreach (var lod in lods.AsGodotArray<Godot.Collections.Dictionary>())
        {
            if (lod["edge_length"].AsSingle() > Point * Slack / bias) break;
            var bytes = lod["index_data"].AsByteArray();
            drawn = small ? System.Runtime.InteropServices.MemoryMarshal.Cast<byte, ushort>(bytes).ToArray().Select((i) => (int)i).ToArray()
                : System.Runtime.InteropServices.MemoryMarshal.Cast<byte, int>(bytes).ToArray();
        }
        return drawn;
    }

    /// <summary>Four sides. With <paramref name="bias"/> as the driver draws them at the switch, otherwise whole.</summary>
    static Plate[] Plates(Node3D root, IEnumerable<MeshInstance3D> meshes, Aabb box, int wide = Resolution, float bias = 0)
    {
        var plates = new[] { new Plate(wide), new Plate(wide), new Plate(wide), new Plate(wide) };
        foreach (var mesh in meshes)
        for (int s = 0; s < mesh.Mesh.GetSurfaceCount(); ++s)
        {
            if (mesh.GetActiveMaterial(s) is not BaseMaterial3D material) continue;
            var glass = material.Transparency != BaseMaterial3D.TransparencyEnum.Disabled && material.AlbedoColor.A < .9f;
            if (glass && material.AlbedoColor.A < HomeCopies.Smoked) continue;
            var owner = material.ResourceName;
            var paint = glass ? HomeCopies.Pane(material) : Diffuse(material);
            var arrays = mesh.Mesh.SurfaceGetArrays(s);
            var p = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            var indices = bias > 0 ? Drawn(mesh.Mesh, s, bias * mesh.LodBias) : arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
            var colors = material.VertexColorUseAsAlbedo ? arrays[(int)Mesh.ArrayType.Color].AsColorArray() : Array.Empty<Color>();
            // Front faces are wound clockwise. Two of the four views are mirrored, and so may the mesh be.
            int front = material.CullMode == BaseMaterial3D.CullModeEnum.Disabled ? 0 : HomeCopies.Under(mesh, root).Basis.Determinant() < 0 ? -1 : 1;
            var rgb = new Vector3[p.Length];
            var transform = HomeCopies.Under(mesh, root);
            for (int i = 0; i < p.Length; ++i)
            {
                var tint = colors.Length == 0 ? Colors.White : colors[i];
                rgb[i] = RGB(paint * (material.VertexColorIsSrgb ? tint : tint.LinearToSrgb()));
                p[i] = (transform * p[i] - box.GetCenter()) * ((wide - 4) / Mathf.Max(box.Size.X, Mathf.Max(box.Size.Y, box.Size.Z))) + Vector3.One * (wide * .5f);
            }
            int Index(int i) => indices.Length == 0 ? i : indices[i];
            for (int k = 0; k + 2 < (indices.Length == 0 ? p.Length : indices.Length); k += 3)
            {
                int a = Index(k), b = Index(k+1), c = Index(k+2);
                for (int side = 0; side < 4; side++)
                {
                    Vector3 View(Vector3 v) => side switch
                    {
                        0 => v, 1 => new(v.X,v.Y,-v.Z), 2 => new(v.Z,v.Y,v.X), _ => new(v.Z,v.Y,-v.X)
                    };
                    plates[side].Draw(View(p[a]), View(p[b]), View(p[c]), rgb[a], rgb[b], rgb[c], owner, glass, front * (side is 1 or 2 ? 1 : -1));
                }
            }
        }
        return plates;
    }

    void Regions(string stem, Node3D root, List<MeshInstance3D> near, MeshInstance3D far, Aabb box)
    {
        var source = Plates(root, near, box);
        var copy = Plates(root, new[] { far }, box);
        if (stem == "bookcase")
        {
            var patch = copy[0].Paint;
            var backup = (Vector3[])patch.Clone();
            for (int y = 36; y < 60; ++y)
            for (int x = 36; x < 60; ++x)
                patch[y*Resolution+x] = Vector3.Zero;
            if (Mismatch(source, copy) == null) errors.Add("missed dark bookcase patch");
            backup.CopyTo(patch, 0);
        }
        if (Mismatch(source, copy) is string error) errors.Add($"{stem}: {error}");
        // What one knows a piece by is looked for as finely as the screen shows it at the switch, in the version drawn there.
        int wide = Math.Clamp((int)(Mathf.Max(box.Size.X, Mathf.Max(box.Size.Y, box.Size.Z)) / Point) + 4, Resolution, 512);
        source = Plates(root, near, box, wide);
        copy = Plates(root, new[] { far }, box, wide, 1);
        if (Lost(source, copy) is string lost) errors.Add($"{stem}: {lost}");
        // The shadow's mesh has no panes: it must not pass for a copy of a piece that has them.
        if (source.Any((plate) => Enumerable.Range(0, plate.Depth.Length).Count(plate.Smoked) >= 60) &&
            root.GetNodeOrNull<MeshInstance3D>("Shade") is { } shade && Lost(source, Plates(root, new[] { shade }, box, wide)) == null)
            errors.Add($"{stem}: missed the panes that are not there");
    }

    /// <summary>
    /// What one knows the piece by has to be there still: the smoked panes, and at least half of what shows of each
    /// material, all in all and patch by patch, in its own place and near its own colour. (The copy is made here from the
    /// file itself, not from what the editor imports, and it is not lit: pictures from the game still have the last word.)
    /// </summary>
    static string? Lost(Plate[] source, Plate[] copy) => Losses(source, copy).FirstOrDefault();

    static IEnumerable<string> Losses(Plate[] source, Plate[] copy)
    {
        for (int side = 0; side < 4; ++side)
        {
            var (near, far) = (source[side], copy[side]);
            var shown = new Dictionary<string, (int All, int Kept)>();
            // (One metal makes a car's rings and its long side strip: what goes in one patch does not count against the rest.)
            var patches = new Dictionary<(string Owner, int X, int Y), (int All, int Kept)>();
            const string pane = "smoked glass";
            for (int y = 1; y < near.Wide - 1; ++y)
            for (int x = 1; x < near.Wide - 1; ++x)
            {
                int at = y * near.Wide + x;
                bool smoked = near.Smoked(at);
                if (!smoked && float.IsNegativeInfinity(near.Depth[at])) continue;
                var target = smoked ? near.Glass[at] : near.Paint[at];
                bool kept = false;
                for (int dy = -1; dy <= 1 && !kept; dy++)
                for (int dx = -1; dx <= 1 && !kept; dx++)
                {
                    int other = at + dy * near.Wide + dx;
                    kept = !float.IsNegativeInfinity(far.Depth[other]) && (target - far.Paint[other]).Length() < (smoked ? .1f : .25f);
                }
                var owner = smoked ? pane : near.Owner[at];
                var (all, had) = shown.GetValueOrDefault(owner);
                shown[owner] = (all + 1, had + (kept ? 1 : 0));
                var patch = (owner, x / Patch, y / Patch);
                (all, had) = patches.GetValueOrDefault(patch);
                patches[patch] = (all + 1, had + (kept ? 1 : 0));
            }
            foreach (var (owner, (all, kept)) in shown)
                if (all >= 60 && kept < all * (owner == pane ? .8f : .5f))
                    yield return $"side {side} keeps {kept} of {all} points of its {owner}";
            foreach (var ((owner, x, y), (all, kept)) in patches)
                if (all >= 40 && kept < all * .4f)
                    yield return $"side {side} patch {x},{y} keeps {kept} of {all} points of its {owner}";
        }
    }

    static string? Mismatch(Plate[] source, Plate[] copy)
    {
        for (int side = 0; side < 4; ++side)
        for (int row = 0; row < Resolution; row += 12)
        for (int col = 0; col < Resolution; col += 12)
        {
            var delta = Vector3.Zero;
            int count = 0;
            for (int y = row; y < row + 12; ++y)
            for (int x = col; x < col + 12; ++x)
            {
                var at = y * Resolution + x;
                if (float.IsNegativeInfinity(source[side].Depth[at])) continue;
                // A simplified bevel can shift a seam or silhouette by one pixel.
                // A missing or recoloured patch has no adjacent match.
                var target = source[side].Paint[at];
                var difference = (target - copy[side].Paint[at]).Abs();
                for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    var candidate = (target - copy[side].Paint[at+dy*Resolution+dx]).Abs();
                    if (candidate.LengthSquared() < difference.LengthSquared()) difference = candidate;
                }
                delta += difference;
                ++count;
            }
            if (count < 54 || (delta / count).Length() < .32f) continue;
            return $"side {side} region {col},{row} mean absolute RGB error {delta / count}";
        }
        return null;
    }
}

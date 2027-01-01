using Godot;
using System;
using System.Collections.Generic;
using Hearth.Build;

namespace Hearth;

public partial class ModelAudit
{
    // Unlit orthographic colour plates keep CI independent of the runner's graphics driver.
    // Looking along both horizontal axes catches the +X-front kit as well as +Z-front props.
    const int Resolution = 96;
    sealed class Plate
    {
        public readonly Vector3[] Paint = new Vector3[Resolution * Resolution];
        public readonly float[] Depth = new float[Resolution * Resolution];

        public Plate() => Array.Fill(Depth, float.NegativeInfinity);

        public void Draw(Vector3 a, Vector3 b, Vector3 c, Vector3 ca, Vector3 cb, Vector3 cc)
        {
            var u = b - a;
            var v = c - a;
            var area = u.X * v.Y - u.Y * v.X;
            if (Math.Abs(area) < .0001f) return;
            var lo = a.Min(b).Min(c).Max(Vector3.Zero);
            var hi = a.Max(b).Max(c).Min(Vector3.One * (Resolution - 1));
            for (int y = (int)lo.Y; y <= hi.Y; y++)
            for (int x = (int)lo.X; x <= hi.X; x++)
            {
                float dx = x + .5f - a.X, dy = y + .5f - a.Y;
                float i = (dx * v.Y - dy * v.X) / area, j = (dy * u.X - dx * u.Y) / area;
                if (i < 0 || j < 0 || i + j > 1) continue;
                var z = a.Z + i * u.Z + j * v.Z;
                int at = y * Resolution + x;
                if (z <= Depth[at]) continue;
                Depth[at] = z;
                Paint[at] = ca * (1-i-j) + cb * i + cc * j;
            }
        }
    }

    static Plate[] Plates(Node3D root, IEnumerable<MeshInstance3D> meshes, Aabb box)
    {
        var plates = new[] { new Plate(), new Plate(), new Plate(), new Plate() };
        foreach (var mesh in meshes)
        for (int s = 0; s < mesh.Mesh.GetSurfaceCount(); ++s)
        {
            if (mesh.GetActiveMaterial(s) is not BaseMaterial3D material) continue;
            if (material.Transparency != BaseMaterial3D.TransparencyEnum.Disabled && material.AlbedoColor.A < .9f) continue;
            var paint = Diffuse(material);
            var arrays = mesh.Mesh.SurfaceGetArrays(s);
            var p = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            var indices = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
            var colors = material.VertexColorUseAsAlbedo ? arrays[(int)Mesh.ArrayType.Color].AsColorArray() : Array.Empty<Color>();
            var rgb = new Vector3[p.Length];
            var transform = HomeCopies.Under(mesh, root);
            for (int i = 0; i < p.Length; ++i)
            {
                var tint = colors.Length == 0 ? Colors.White : colors[i];
                rgb[i] = RGB(paint * (material.VertexColorIsSrgb ? tint : tint.LinearToSrgb()));
                p[i] = (transform * p[i] - box.GetCenter()) * ((Resolution - 4) / Mathf.Max(box.Size.X, Mathf.Max(box.Size.Y, box.Size.Z))) + Vector3.One * (Resolution * .5f);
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
                    plates[side].Draw(View(p[a]), View(p[b]), View(p[c]), rgb[a], rgb[b], rgb[c]);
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

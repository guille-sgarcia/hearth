using System;
using System.Collections.Generic;
using Godot;
using Hearth.Core.Building;

namespace Hearth.Build;

/// <summary>What stands or lies on a shaped lawn. On a level one everything is laid as it always was.</summary>
public partial class HouseholdView
{
    /// <summary>Every hill and hollow of the lane, for a yard a neighbour's hill runs into; null: only this house's own.</summary>
    public IReadOnlyList<FieldTerrain>? Lawn { get; set; }
    IReadOnlyList<FieldTerrain>? _lawn;

    IReadOnlyList<FieldTerrain>? LawnOf(HouseholdModel model) =>
        Lawn ?? (model.Terrain is { Count: > 0 } ? FieldTerrain.Of(model) : null);

    /// <summary>Whether a piece that has not moved would stand the same on this model's ground as it is drawn now.</summary>
    public bool StandsTheSame(HouseholdModel before, HouseholdModel model, FurniturePiece piece) =>
        YardGround.Of(before, piece, _lawn) == YardGround.Of(model, piece, LawnOf(model));

    static float YardHeight(HouseholdModel model, Vec2 at, IReadOnlyList<FieldTerrain>? lawn)
    {
        var ground = Stories.EXTERIOR_GROUND - (model.Foundation?.Height ?? 0);
        if (lawn is not { Count: > 0 }) return (float)ground;
        var city = Geom.LocalToCity(model.CityAnchor, at);
        return (float)(ground + Occupy.TerrainHeight(lawn, city.X, city.Z));
    }

    bool Shaped(HouseholdModel model, Vec2 a, Vec2 b, double reach) =>
        YardGround.Shaped(_lawn, Geom.LocalToCity(model.CityAnchor, a), Geom.LocalToCity(model.CityAnchor, b), reach);

    const string LeanKey = "hearth_lean";
    public static bool Leans(Node3D node) => node.HasMeta(LeanKey) && node.GetMeta(LeanKey).AsVector2() != Vector2.Zero;

    void StandUp(Node3D node, HouseholdModel model, FurniturePiece piece, int story)
    {
        var stand = YardGround.Of(model, piece, _lawn);
        Lean(node, null);
        node.Position = RestOf(node, piece.Kind, piece.Catalog, piece.Footprint.Depth, piece.Rotation, piece.Position.X, piece.Position.Z, story, model, _lawn, stand);
        Lean(node, stand);
    }

    /// <summary>
    /// Follow the slope: every part is raised by the ground under it and stays upright. (The parts, not the piece's own node:
    /// what turns or moves the piece, and the body it is clicked by, keep a plain transform.)
    /// </summary>
    public static void Lean(Node3D node, Stand? stand)
    {
        const string kept = LeanKey;
        var was = node.HasMeta(kept) ? node.GetMeta(kept).AsVector2() : Vector2.Zero;
        var want = Vector2.Zero;
        if (stand is { } s)
        {
            var (x, z) = s.SlopeFor(s.Yaw);
            want = new Vector2((float)x, (float)z);
        }
        if (want == was) return;
        node.SetMeta(kept, want);
        var by = want - was;
        var shear = new Transform3D(new Basis(new Vector3(1, by.X, 0), Vector3.Up, new Vector3(0, by.Y, 1)), Vector3.Zero);
        foreach (var child in node.GetChildren())
            if (child is Node3D part and not CollisionObject3D) part.Transform = shear * part.Transform;
    }

    /// <summary>The lengths a run is laid in, each end at the height of the ground there (house frame).</summary>
    IEnumerable<(Vector3 A, Vector3 B)> Lengths(HouseholdModel model, Vec2 a, Vec2 b, double bay, double error) => Lengths(model, a, b, bay, error, _lawn);

    public static IEnumerable<(Vector3 A, Vector3 B)> Lengths(HouseholdModel model, Vec2 a, Vec2 b, double bay, double error, IReadOnlyList<FieldTerrain>? lawn)
    {
        var cuts = YardGround.Cuts(lawn, Geom.LocalToCity(model.CityAnchor, a), Geom.LocalToCity(model.CityAnchor, b), bay, error);
        Vector3 At(double t)
        {
            var p = new Vec2(a.X + (b.X - a.X) * t, a.Z + (b.Z - a.Z) * t);
            return new Vector3((float)p.X, YardHeight(model, p, lawn), (float)p.Z);
        }
        var from = At(0);
        for (int i = 1; i < cuts.Count; i++)
        {
            var to = At(cuts[i]);
            yield return (from, to);
            from = to;
        }
    }

    /// <summary>A mesh one metre long in X put between two points: it climbs with them, and what is upright in it stays so.</summary>
    public static Transform3D Between(Vector3 a, Vector3 b)
    {
        var along = b - a;
        var flat = new Vector3(along.X, 0, along.Z).Normalized();
        return new Transform3D(new Basis(along, Vector3.Up, new Vector3(-flat.Z, 0, flat.X)), (a + b) / 2);
    }

    /// <summary>Paving and planting laid over a shaped lawn: one mesh, a surface a material, the top a given height over the grass.</summary>
    sealed class Laid(HouseholdModel model, IReadOnlyList<FieldTerrain>? lawn)
    {
        const float Cell = 0.125f, Skirt = 0.09f;
        sealed class Sheet { public readonly List<Vector3> At = new(), Normal = new(); public readonly List<int> Index = new(); }
        readonly Dictionary<Material, Sheet> _sheets = new();

        /// <summary>A rectangle along a to b, <paramref name="width"/> across.</summary>
        public void Add(Vec2 a, Vec2 b, double width, float over, Material material)
        {
            if (!_sheets.TryGetValue(material, out var sheet)) _sheets[material] = sheet = new Sheet();
            var length = Geom.Dist(a, b);
            if (length < 1e-3) return;
            double ux = (b.X - a.X) / length, uz = (b.Z - a.Z) / length;
            int n = Math.Max(1, (int)Math.Ceiling(length / Cell)), m = Math.Max(1, (int)Math.Ceiling(width / Cell));
            float H(double s, double t) => YardHeight(model, new Vec2(a.X + ux * s - uz * t, a.Z + uz * s + ux * t), lawn);
            Vector3 P(double s, double t, float y) => new((float)(a.X + ux * s - uz * t), y, (float)(a.Z + uz * s + ux * t));
            var first = sheet.At.Count;
            for (int j = 0; j <= m; j++)
                for (int i = 0; i <= n; i++)
                {
                    double s = length * i / n, t = width * j / m - width / 2;
                    const double e = 0.06;
                    float along = (H(s + e, t) - H(s - e, t)) / (float)(2 * e), across = (H(s, t + e) - H(s, t - e)) / (float)(2 * e);
                    sheet.At.Add(P(s, t, H(s, t) + over));
                    sheet.Normal.Add(new Vector3((float)(-ux * along + uz * across), 1, (float)(-uz * along - ux * across)).Normalized());
                }
            void Tri(int p, int q, int r, Vector3 outward)
            {
                // (Godot's front faces run clockwise.)
                if ((sheet.At[q] - sheet.At[p]).Cross(sheet.At[r] - sheet.At[p]).Dot(outward) > 0) (q, r) = (r, q);
                sheet.Index.Add(p); sheet.Index.Add(q); sheet.Index.Add(r);
            }
            for (int j = 0; j < m; j++)
                for (int i = 0; i < n; i++)
                {
                    int p = first + j * (n + 1) + i;
                    Tri(p, p + 1, p + n + 2, Vector3.Up);
                    Tri(p, p + n + 2, p + n + 1, Vector3.Up);
                }
            void Side(int p, int q, Vector3 outward)
            {
                int at = sheet.At.Count;
                foreach (var corner in new[] { sheet.At[p], sheet.At[q], sheet.At[q] + Vector3.Down * Skirt, sheet.At[p] + Vector3.Down * Skirt })
                {
                    sheet.At.Add(corner);
                    sheet.Normal.Add(outward);
                }
                Tri(at, at + 1, at + 2, outward);
                Tri(at, at + 2, at + 3, outward);
            }
            Vector3 u = new((float)ux, 0, (float)uz), v = new((float)-uz, 0, (float)ux);
            for (int i = 0; i < n; i++)
            {
                Side(first + i, first + i + 1, -v);
                Side(first + m * (n + 1) + i, first + m * (n + 1) + i + 1, v);
            }
            for (int j = 0; j < m; j++)
            {
                Side(first + j * (n + 1), first + (j + 1) * (n + 1), -u);
                Side(first + j * (n + 1) + n, first + (j + 1) * (n + 1) + n, u);
            }
        }

        public ArrayMesh Commit()
        {
            var mesh = new ArrayMesh();
            foreach (var (material, sheet) in _sheets)
            {
                if (sheet.Index.Count == 0) continue;
                using var arrays = new Godot.Collections.Array();
                arrays.Resize((int)Mesh.ArrayType.Max);
                arrays[(int)Mesh.ArrayType.Vertex] = sheet.At.ToArray();
                arrays[(int)Mesh.ArrayType.Normal] = sheet.Normal.ToArray();
                arrays[(int)Mesh.ArrayType.Index] = sheet.Index.ToArray();
                mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
                mesh.SurfaceSetMaterial(mesh.GetSurfaceCount() - 1, material);
            }
            return mesh;
        }
    }
}

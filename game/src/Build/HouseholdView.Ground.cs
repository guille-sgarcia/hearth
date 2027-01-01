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
    public bool StandsTheSame(HouseholdModel before, HouseholdModel model, FurniturePiece piece) => StandsTheSame(before, model, piece, LawnOf(model));

    /// <summary>(<paramref name="floors"/>: the ground story's floors, where both models have the same.)</summary>
    bool StandsTheSame(HouseholdModel before, HouseholdModel model, FurniturePiece piece, IReadOnlyList<FieldTerrain>? lawn, List<List<Vec2>>? floors = null)
    {
        // What hangs has no stand, but out in the yard it hangs over the ground.
        if (Catalog.MountOf(piece) is "wall" or "ceiling")
            return Stories.StoryOf(piece.Story) != 0 || YardHeight(before, piece.Position, _lawn) == YardHeight(model, piece.Position, lawn) || YardGround.Indoors(model, piece.Position, floors);
        return YardGround.Of(before, piece, _lawn, floors) == YardGround.Of(model, piece, lawn, floors) && LaidUnder(before, piece, floors) == LaidUnder(model, piece, floors);
    }

    /// <summary>The top of the paving or planting under a rug out in the yard: it lies on that.</summary>
    static double LaidUnder(HouseholdModel model, FurniturePiece piece, List<List<Vec2>>? floors = null) =>
        Catalog.MountOf(piece) == "flat" && Stories.StoryOf(piece.Story) == 0 && !YardGround.Indoors(model, piece.Position, floors) ? YardGround.LaidUnder(model, piece) : 0;

    static float YardHeight(HouseholdModel model, Vec2 at, IReadOnlyList<FieldTerrain>? lawn)
    {
        var ground = Stories.EXTERIOR_GROUND - (model.Foundation?.Height ?? 0);
        if (lawn is not { Count: > 0 }) return (float)ground;
        var city = Geom.LocalToCity(model.CityAnchor, at);
        return (float)(ground + Occupy.TerrainHeight(lawn, city.X, city.Z));
    }

    bool Shaped(HouseholdModel model, Vec2 a, Vec2 b, double reach) =>
        YardGround.Shaped(_lawn, Geom.LocalToCity(model.CityAnchor, a), Geom.LocalToCity(model.CityAnchor, b), reach);

    /// <summary>How much higher a rug lies out in the yard: on the paving or planting under it, and on a slope a finger's breadth more, where its squares and the lawn's are not the same.</summary>
    public static double RugLift(HouseholdModel model, FurniturePiece piece, Stand? stand) => LaidUnder(model, piece) + (stand is { Lies: true } ? .02 : 0);

    const string Footing = "Footing", Bent = "hearth_bent", Unbent = "hearth_unbent";

    /// <summary>Whether the ground has given it a shape of its own: a footing under it, or a rug's folds.</summary>
    public static bool Shaped(Node3D node) => node.HasNode(Footing) || node.HasMeta(Bent);

    void StandUp(Node3D node, HouseholdModel model, FurniturePiece piece, int story) => StandUp(node, model, piece, story, _lawn);

    /// <summary>Stand a piece where it belongs: on its floor, or out in the yard on the ground as that is there.</summary>
    public static void StandUp(Node3D node, HouseholdModel model, FurniturePiece piece, int story, IReadOnlyList<FieldTerrain>? lawn)
    {
        var stand = YardGround.Of(model, piece, lawn);
        Settle(node, null, null, 0);
        node.Position = RestOf(node, piece.Kind, piece.Catalog, piece.Footprint.Depth, piece.Rotation, piece.Position.X, piece.Position.Z, story, model, lawn, stand);
        node.Position += Vector3.Up * (float)RugLift(model, piece, stand);
        Settle(node, stand, lawn, (float)(model.Foundation?.Height ?? 0));
    }

    /// <summary>
    /// What a slope does to a piece that stands where it belongs already. Furniture keeps level, on a footing of stone that goes down to
    /// the lowest grass under it; a rug is bent to the ground. Without a stand, as it was made. (<paramref name="floor"/>: the height over the street that the
    /// node's own place is counted from.)
    /// </summary>
    public static void Settle(Node3D node, Stand? stand, IReadOnlyList<FieldTerrain>? lawn, float floor)
    {
        if (node.GetNodeOrNull(Footing) is { } old)
        {
            node.RemoveChild(old);
            old.Free();
        }
        Unbend(node);
        if (stand is not { } s) return;
        if (s.Lies && lawn != null) Bend(node, new Transform3D(new Basis(Vector3.Up, (float)s.Yaw), new Vector3((float)s.At.X, 0, (float)s.At.Z)), s, lawn);
        else if (s.HasFooting) node.AddChild(FootingOf(s, (float)s.Rise - floor - node.Position.Y));
    }

    public static void Unbend(Node3D node)
    {
        foreach (var part in new List<MeshInstance3D>(BuildKit.Meshes(node)))
        {
            if (!part.HasMeta(Unbent)) continue;
            Exchange(part, (Mesh)part.GetMeta(Unbent));
            part.RemoveMeta(Unbent);
        }
        if (node.HasMeta(Bent)) node.RemoveMeta(Bent);
    }

    /// <summary>(Setting a mesh drops the materials put over it.)</summary>
    static void Exchange(MeshInstance3D part, Mesh mesh)
    {
        var over = new Material?[part.GetSurfaceOverrideMaterialCount()];
        for (var i = 0; i < over.Length; i++) over[i] = part.GetSurfaceOverrideMaterial(i);
        part.Mesh = mesh;
        for (var i = 0; i < over.Length; i++) if (over[i] != null) part.SetSurfaceOverrideMaterial(i, over[i]);
    }

    /// <summary>A flagstone as wide as the piece with a lip, on a block of stone down to the lowest ground. <paramref name="top"/> is in the piece's own frame.</summary>
    public static Node3D FootingOf(Stand stand, float top)
    {
        var footing = new View.Footstone(stand) { Name = Footing };
        float deep = (float)(stand.Rise - stand.Low), slab = Mathf.Min(.05f, deep);
        void Block(float grow, float from, float to, Material material) => footing.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3((float)stand.Width + grow, from - to, (float)stand.Depth + grow) }, MaterialOverride = material,
            Position = Vector3.Up * (from + to) / 2, VisibilityRangeEnd = 70,
        });
        Block((float)YardGround.Lip, top, top - slab, Plain("flagstone", Color.FromHtml("#d6c6b0")));
        // (A little into the ground: the drawn lawn and the one asked differ by a centimetre.)
        Block(0, top - slab, top - deep - .05f, Plain("step", Color.FromHtml("#bcab92")));
        return footing;
    }

    /// <summary>Bend a rug's meshes to the ground, cut finely enough to follow it. <paramref name="place"/> takes the node's own frame to the city's.</summary>
    public static void Bend(Node3D node, Transform3D place, Stand stand, IReadOnlyList<FieldTerrain> lawn)
    {
        // The ground under it is asked once, on a grid: its meshes have thousands of corners.
        const float step = .1f;
        float reach = (float)Math.Sqrt(stand.Width * stand.Width + stand.Depth * stand.Depth) / 2 + .3f, left = (float)stand.At.X - reach, top = (float)stand.At.Z - reach;
        int side = Mathf.CeilToInt(reach * 2 / step) + 2;
        var high = new float[side * side];
        for (var j = 0; j < side; j++)
            for (var i = 0; i < side; i++) high[j * side + i] = (float)(Occupy.TerrainHeight(lawn, left + i * step, top + j * step) - stand.Rise);
        float H(float x, float z)
        {
            float u = Mathf.Clamp((x - left) / step, 0, side - 1.001f), v = Mathf.Clamp((z - top) / step, 0, side - 1.001f);
            int i = (int)u, j = (int)v;
            (u, v) = (u - i, v - j);
            return Mathf.Lerp(Mathf.Lerp(high[j * side + i], high[j * side + i + 1], u), Mathf.Lerp(high[(j + 1) * side + i], high[(j + 1) * side + i + 1], u), v);
        }
        foreach (var part in new List<MeshInstance3D>(BuildKit.Meshes(node)))
        {
            if (part.Mesh is not { } whole || part.Skin != null) continue;
            var to = place * (part == node ? Transform3D.Identity : HomeCopies.Under(part, node));
            var back = to.Basis.Inverse();
            var turn = back.Transposed();
            var bent = new ArrayMesh();
            for (var surface = 0; surface < whole.GetSurfaceCount(); surface++)
            {
                using var arrays = whole.SurfaceGetArrays(surface);
                var at = new List<Vector3>(arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array());
                var index = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
                if (index.Length == 0) { index = new int[at.Count]; for (var i = 0; i < index.Length; i++) index[i] = i; }
                var (middles, cut) = Draped.Cut(at.ConvertAll(v => { var p = to * v; return new Vec2(p.X, p.Z); }), index, .15);
                List<T> More<T>(T[] of, Func<T, T, T> mix)
                {
                    var all = new List<T>(of);
                    foreach (var (a, b) in middles) all.Add(mix(all[a], all[b]));
                    return all;
                }
                foreach (var (a, b) in middles) at.Add((at[a] + at[b]) / 2);
                using var made = new Godot.Collections.Array();
                made.Resize((int)Mesh.ArrayType.Max);
                var normal = arrays[(int)Mesh.ArrayType.Normal].AsVector3Array() is { Length: > 0 } had ? More(had, (a, b) => (a + b).Normalized()) : null;
                for (var i = 0; i < at.Count; i++)
                {
                    var p = to * at[i];
                    at[i] += back * new Vector3(0, H(p.X, p.Z), 0);
                    if (normal == null) continue;
                    const float e = .06f;
                    float east = (H(p.X + e, p.Z) - H(p.X - e, p.Z)) / (2 * e), south = (H(p.X, p.Z + e) - H(p.X, p.Z - e)) / (2 * e);
                    // (What climbs leans its normal back.)
                    var n = turn * normal[i];
                    normal[i] = (to.Basis.Transposed() * new Vector3(n.X - east * n.Y, n.Y, n.Z - south * n.Y)).Normalized();
                }
                made[(int)Mesh.ArrayType.Vertex] = at.ToArray();
                if (normal != null) made[(int)Mesh.ArrayType.Normal] = normal.ToArray();
                if (arrays[(int)Mesh.ArrayType.TexUV].AsVector2Array() is { Length: > 0 } uv) made[(int)Mesh.ArrayType.TexUV] = More(uv, (a, b) => (a + b) / 2).ToArray();
                if (arrays[(int)Mesh.ArrayType.TexUV2].AsVector2Array() is { Length: > 0 } uv2) made[(int)Mesh.ArrayType.TexUV2] = More(uv2, (a, b) => (a + b) / 2).ToArray();
                if (arrays[(int)Mesh.ArrayType.Color].AsColorArray() is { Length: > 0 } colour) made[(int)Mesh.ArrayType.Color] = More(colour, (a, b) => a.Lerp(b, .5f)).ToArray();
                if (arrays[(int)Mesh.ArrayType.Tangent].AsFloat32Array() is { Length: > 0 } tangent)
                {
                    var four = new Vector4[tangent.Length / 4];
                    for (var i = 0; i < four.Length; i++) four[i] = new(tangent[i * 4], tangent[i * 4 + 1], tangent[i * 4 + 2], tangent[i * 4 + 3]);
                    var flat = new List<float>();
                    foreach (var t in More(four, (a, b) => ((a + b) / 2) with { W = a.W })) { flat.Add(t.X); flat.Add(t.Y); flat.Add(t.Z); flat.Add(t.W); }
                    made[(int)Mesh.ArrayType.Tangent] = flat.ToArray();
                }
                made[(int)Mesh.ArrayType.Index] = cut.ToArray();
                bent.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, made);
                bent.SurfaceSetMaterial(surface, whole.SurfaceGetMaterial(surface));
            }
            part.SetMeta(Unbent, whole);
            Exchange(part, bent);
        }
        node.SetMeta(Bent, true);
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

    /// <summary>Paving and planting laid over a shaped lawn (<see cref="Draped"/>): one mesh, a surface a material.</summary>
    sealed class Laid(HouseholdModel model, IReadOnlyList<FieldTerrain>? lawn)
    {
        readonly Dictionary<Material, Draped> _sheets = new();

        /// <summary>A rectangle along a to b, <paramref name="width"/> across.</summary>
        public void Add(Vec2 a, Vec2 b, double width, Func<Vec2, double> over, Material material)
        {
            if (!_sheets.TryGetValue(material, out var sheet)) _sheets[material] = sheet = new Draped();
            sheet.Add(a, b, width, p => YardHeight(model, p, lawn), over);
        }

        public ArrayMesh Commit()
        {
            var mesh = new ArrayMesh();
            static Vector3[] Packed(List<Vec3> all)
            {
                var packed = new Vector3[all.Count];
                for (var i = 0; i < packed.Length; i++) packed[i] = new((float)all[i].X, (float)all[i].Y, (float)all[i].Z);
                return packed;
            }
            foreach (var (material, sheet) in _sheets)
            {
                if (sheet.Index.Count == 0) continue;
                using var arrays = new Godot.Collections.Array();
                arrays.Resize((int)Mesh.ArrayType.Max);
                arrays[(int)Mesh.ArrayType.Vertex] = Packed(sheet.At);
                arrays[(int)Mesh.ArrayType.Normal] = Packed(sheet.Normal);
                arrays[(int)Mesh.ArrayType.Index] = sheet.Index.ToArray();
                mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
                mesh.SurfaceSetMaterial(mesh.GetSurfaceCount() - 1, material);
            }
            return mesh;
        }
    }
}

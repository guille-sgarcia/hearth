using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

namespace Hearth.People;

/// <summary>The arrays of a skinned piece: four bones a vertex, body metres, Godot's winding.</summary>
public sealed class MeshData
{
    public required Vector3[] Verts, Normals;
    public required int[] Index, Bones;
    public required float[] Weights;
    public Color[]? Colors;
    public Vector2[]? Uvs;
    public float[]? Tangents, Inks;
    /// <summary>Coarser index lists over the same vertices, from a maker that knows them better than a search would (<see cref="FigureMesh.Lods"/>); null to have them found.</summary>
    public (float Error, int[] Index)[]? Lods;
    /// <summary>How far the shape itself is off in each of them, metres (what a shadow goes by); null: as far as their errors say.</summary>
    public float[]? LodSizes;
    /// <summary>It casts no shadow of its own: what it lies on does.</summary>
    public bool NoShade;

    /// <summary>For what sits on the face: the point of skin (welded) each vertex goes with as the face moves, and how far each move takes the skin.</summary>
    public int[]? Follow;
    public Dictionary<HumanMove, float[]>? Moves;

    public ArrayMesh Make()
    {
        if (Follow is null || Moves is null) return BodyMesh.Skinned(Verts, Normals, Colors, Index, Bones, Weights, Uvs, tangents: Tangents, inks: Inks, lods: Lods, lodSizes: LodSizes, noShade: NoShade);
        var shapes = new Godot.Collections.Array<Godot.Collections.Array>(); var names = new List<string>();
        for (int i = 0; i < HumanMorph.MoveNames.Length; i++)
        {
            var by = Moves[(HumanMove)i];
            var moved = new Vector3[Verts.Length]; float most = 0;
            for (int v = 0; v < moved.Length; v++)
            {
                int f = Follow[v] * 3;
                moved[v] = new Vector3(by[f], by[f + 1], by[f + 2]);
                most = MathF.Max(most, moved[v].LengthSquared());
            }
            if (most < 1e-8f) continue; // (A tenth of a millimetre.)
            var shape = new Godot.Collections.Array(); shape.Resize((int)Godot.Mesh.ArrayType.Max);
            shape[(int)Godot.Mesh.ArrayType.Vertex] = moved;
            shape[(int)Godot.Mesh.ArrayType.Normal] = Normals;
            shapes.Add(shape); names.Add(HumanMorph.MoveNames[i]);
        }
        return names.Count == 0 ? BodyMesh.Skinned(Verts, Normals, Colors, Index, Bones, Weights, Uvs, tangents: Tangents, inks: Inks, lods: Lods, lodSizes: LodSizes, noShade: NoShade)
            : BodyMesh.Skinned(Verts, Normals, Colors, Index, Bones, Weights, Uvs, shapes, names.ToArray(), Tangents, Inks, Lods, LodSizes, NoShade);
    }
}

/// <summary>
/// A garment, shoe or hair mesh ready to skin to the figure's skeleton. Its arrays are worked out
/// on any thread; the Godot mesh and material are made on first use, on the main thread.
/// </summary>
public sealed class SkinnedPiece
{
    public readonly string Name;
    // The makers are let go once used: they hold the vertex streams and, through their closures, the
    // build's Dressing with its body fields, which a built figure keeps the piece for (to recolour it).
    MeshData? _data;
    Func<Material>? _makeMaterial;
    ArrayMesh? _mesh;
    Material? _material;

    public SkinnedPiece(string name, MeshData data, Func<Material> material) { Name = name; _data = data; _makeMaterial = material; OnFace = data.Follow is not null; }
    /// <summary>It sits on the face, and its mesh has the face's moves as blend shapes.</summary>
    public readonly bool OnFace;
    public SkinnedPiece(string name, ArrayMesh mesh, Material material) { Name = name; _mesh = mesh; _material = material; }

    public ArrayMesh Mesh
    {
        get
        {
            if (_mesh is null) { _mesh = _data!.Make(); _data = null; }
            return _mesh;
        }
    }

    /// <summary>The figure holds the mesh from here on, and may put it away (<see cref="Figure.KeepNear"/>).</summary>
    public void LetGo() => _mesh = null;

    /// <summary>The arrays the mesh is made from, until it is made (measured and drawn without a renderer).</summary>
    public MeshData? Data => _data;

    public Material Material
    {
        get
        {
            if (_material is null) { _material = _makeMaterial!(); _makeMaterial = null; }
            return _material;
        }
    }
    /// <summary>Repaint the piece's material for a look whose colours changed (the colour fast path); null when its colours are fixed.</summary>
    public Action<Material, LookData.Appearance>? Recolour { get; init; }
}

/// <summary>What the clothes and shoes give the figure. Garments are cut side by side: add through the methods.</summary>
public sealed class Dressing
{
    public readonly List<SkinnedPiece> Meshes = new();
    /// <summary>True where skin is well under cloth and need not be drawn (body metres).</summary>
    public Func<float, float, float, bool>? Covered => _covers.Count == 0 ? null : (x, y, z) =>
    {
        foreach (var c in _covers) if (c(x, y, z)) return true;
        return false;
    };
    readonly List<Func<float, float, float, bool>> _covers = new();
    public void AddCover(Func<float, float, float, bool> cover) { lock (_sync) _covers.Add(cover); }
    /// <summary>Sole points (rest body space) and their bones.</summary>
    public Vector3[] Soles = [];
    public int[] SoleBones = [];
    /// <summary>Solid things (garment fields) the hair must lie outside of, body metres.</summary>
    public readonly List<Field> Solids = new();
    /// <summary>The body's distance field (body metres), and the softened copy cloth is cut from.</summary>
    public Field? BodyField, SoftField;
    /// <summary>Bone weights for points near the skin (thread-safe).</summary>
    public SkinWeigher? Weigher;
    /// <summary>Bones the clothes add to the skeleton (a skirt's hem), indexed from Bone.Count on.</summary>
    public readonly List<ExtraBone> Bones = new();
    /// <summary>What swings those bones each frame.</summary>
    public readonly List<Swing> Swings = new();

    readonly object _sync = new();
    public void Add(SkinnedPiece piece) { lock (_sync) Meshes.Add(piece); }
    public void AddSolid(Field f) { lock (_sync) Solids.Add(f); }
    /// <summary>Put what was cut side by side in one fixed order, whoever was ready first: the same person comes out the same every time.</summary>
    public void Settle()
    {
        lock (_sync)
        {
            var pieces = Meshes.OrderBy(m => m.Name, StringComparer.Ordinal).ToArray();
            Meshes.Clear(); Meshes.AddRange(pieces);
            var solids = Solids.OrderBy(f => (f.Oy, f.Ox, f.Oz, f.Nx, f.Ny, f.Nz)).ToArray();
            Solids.Clear(); Solids.AddRange(solids);
        }
    }

    /// <summary>
    /// Lets go of what only the build needs (the body fields, the garments' fields, the weigher, the
    /// covers), once the meshes are made. A recolour closure that captured this dressing then keeps
    /// a few lists, not tens of megabytes of distance fields per person.
    /// </summary>
    public void Release()
    {
        lock (_sync)
        {
            BodyField = null;
            SoftField = null;
            Weigher = null;
            Solids.Clear();
            Solids.TrimExcess();
            _covers.Clear();
        }
    }
}

/// <summary>
/// The body's fields, kept for the next build of the same shape (the web build's remember("field")):
/// a new top, hair or colour keeps them. Flat shoes share one field, moved to each lift.
/// </summary>
public static class BodyFields
{
    sealed record Kept(Field Hard, Field Soft, float Lift);
    static readonly LinkedList<(string key, Kept kept)> _kept = new();
    const int Most = 4;

    /// <summary>The look keys that change the body's shape (not its world scale, paint or clothes).</summary>
    static readonly HashSet<string> NotShape = new()
    {
        "height", "blush", "lipTint", "liner", "freckles", "skin", "eye", "lipColor", "hair", "hairColor",
        "topStyle", "top", "topAccent", "print", "belt", "necklace", "earrings", "bottomStyle", "bottom", "shoeStyle", "shoes",
        "makeup", "glasses", "brows",
    };

    public static string ShapeKey(LookData.Appearance look, float lift)
    {
        var json = System.Text.Json.Nodes.JsonNode.Parse(look.ToJson())!.AsObject();
        var parts = new List<string> { lift.ToString(System.Globalization.CultureInfo.InvariantCulture), $"style={Style.Step}" };
        foreach (var kv in json) if (!NotShape.Contains(kv.Key)) parts.Add($"{kv.Key}={kv.Value?.ToJsonString()}");
        parts.Sort(StringComparer.Ordinal);
        return string.Join("|", parts);
    }

    /// <summary>Fill the dressing's fields and weigher for this person: kept, or made now.</summary>
    public static void For(ShapedPerson person, Dressing d)
    {
        float lift = person.Lift;
        // (A heel's lift tips the feet, so only flat shoes share.)
        string key = ShapeKey(person.Look, lift > 0.03f ? lift : -1);
        Kept? kept = null;
        lock (_kept)
            for (var node = _kept.First; node is not null; node = node.Next)
                if (node.Value.key == key) { kept = node.Value.kept; _kept.Remove(node); _kept.AddLast(node); break; }
        Figure.LastBuild["(field kept)"] = kept is null ? 0 : 1;
        if (kept is null)
        {
            var hard = Field.OfBody(person, Outfit.BodyCell);
            var soft = hard.Smoothed(3);
            kept = new Kept(hard, soft, lift);
            lock (_kept)
            {
                _kept.AddLast((key, kept));
                while (_kept.Count > Most) _kept.RemoveFirst();
            }
        }
        d.BodyField = Raise(kept.Hard, lift - kept.Lift);
        d.SoftField = Raise(kept.Soft, lift - kept.Lift);
        d.Weigher = new SkinWeigher(person);
    }

    /// <summary>The same field, moved up (it shares the data).</summary>
    static Field Raise(Field f, float by) => by == 0 ? f : new Field { Nx = f.Nx, Ny = f.Ny, Nz = f.Nz, Cell = f.Cell, Ox = f.Ox, Oy = f.Oy + by, Oz = f.Oz, Data = f.Data };

    public static void Forget() { lock (_kept) _kept.Clear(); }
}

/// <summary>Dresses a shaped person: the clothes (Outfit), the shoes (Shoes) and the sole points.</summary>
public static class Wardrobe
{
    /// <summary>Cut the clothes and make the shoes, side by side, on a dressing whose fields are filled (<see cref="BodyFields.For"/>).</summary>
    public static Dressing Dress(ShapedPerson person, Dressing d)
    {
        Parallel.Invoke(() => Outfit.Cut(person, d), () => Shoes.Make(person, d), () => Wear.Make(person, d), () => Beard.Grow(person, d), () => Hat.Make(person, d));
        d.Settle();
        if (d.Soles.Length == 0) SkinSoles(person, d);
        return d;
    }

    public static Dressing Dress(ShapedPerson person)
    {
        var d = new Dressing();
        BodyFields.For(person, d);
        return Dress(person, d);
    }

    /// <summary>The bare feet's soles: the lowest skin of each foot (SOLE_BAND).</summary>
    static void SkinSoles(ShapedPerson person, Dressing d)
    {
        var P = person.Human.Positions;
        var soles = new List<Vector3>(); var bones = new List<int>();
        for (int v = 0; v < person.Human.Asset.Welded; v++)
        {
            int b = person.Major[v];
            if ((b == Bone.FootL || b == Bone.FootR) && P[v * 3 + 1] < 0.03f + person.Lift && (v % 3 == 0))
            {
                soles.Add(new Vector3(P[v * 3], P[v * 3 + 1], P[v * 3 + 2]));
                bones.Add(b);
            }
        }
        d.Soles = soles.ToArray();
        d.SoleBones = bones.ToArray();
    }
}

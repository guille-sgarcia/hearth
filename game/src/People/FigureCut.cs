using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Hearth.People.LookData;

namespace Hearth.People;

/// <summary>
/// Everything a look is cut into, before any node is made: the shaped body, its mesh and painted face, the clothes,
/// shoes and hair with their bones and swings, and the lighter copies for far away. Made once by <see cref="Of"/>
/// (seconds of work), or read back from the <see cref="FigureCache"/>; <see cref="Figure"/> builds its nodes from it.
/// </summary>
public sealed class FigureCut
{
    public required ShapedPerson Person;
    public required ArrayMesh Body;
    public required FacePainting Face;
    public ArrayMesh?[] Lashes = new ArrayMesh?[2];
    public required float[] JawMove;
    public Vector3[] Soles = [];
    public int[] SoleBones = [];
    public required BodySets Sets;
    public readonly List<SkinnedPiece> Clothes = new(), Hair = new();
    /// <summary>Bones after the body's own: the clothes', then the hair's.</summary>
    public readonly List<ExtraBone> Bones = new();
    public readonly List<HairSwing> Swings = new();
    /// <summary>Lighter copies of the body and of each piece (clothes, then hair), by <see cref="Tiers"/>; null where the whole one will do.</summary>
    public MeshData?[][] Light = [];
    ArrayMesh?[][] _light = [];
    public ArrayMesh? LightMesh(int number, int tier) => number < _light.Length ? _light[number][tier] : null;

    /// <summary>Make the lighter copies' meshes, side by side.</summary>
    public void MakeLight()
    {
        var made = new ArrayMesh?[Light.Length][];
        using (MeshSource.Plain())
            Parallel.For(0, Light.Length * Tiers.Length, i =>
            {
                int number = i / Tiers.Length;
                lock (made) made[number] ??= new ArrayMesh?[Tiers.Length];
                made[number][i % Tiers.Length] = Light[number][i % Tiers.Length]?.Make();
            });
        _light = made;
    }
    /// <summary>Read from the cache, not cut.</summary>
    public bool FromDisk;

    /// <summary>
    /// How much each lighter copy may be out, in body metres, and from how far it is shown on a screen 1080 lines high:
    /// where that error is under one pixel.
    /// </summary>
    public static readonly (float Error, float From)[] Tiers = [(0.0045f, 9f), (0.013f, 26f)];

    public static FigureCut Of(Appearance look, Action<string> mark)
    {
        float lift = PersonShape.ShoeLift(look.ShoeStyle);
        var person = PersonShape.ShapeKept(look, lift);
        mark("shape");
        // Side by side, across the cores: the body's blend shapes and paint; the body's field (kept
        // per shape), then the clothes, the shoes and the hair cut from it.
        var prepTask = Task.Run(() => BodyMesh.Prepare(person));
        var paintTask = Task.Run(() => SkinPaint.Paint(person));
        var faceTask = Task.Run(() => FacePaint.Paint(person));
        var outfit = new Dressing();
        BodyFields.For(person, outfit);
        mark("body field");
        int hairBase = Bone.Count + Outfit.BoneCount(look);
        var hairTask = Task.Run(() => { using (Prof.Lap("hair (worker)")) return HairBuilder.Build(person, outfit, hairBase); });
        using (Prof.Lap("outfit (worker)")) Wardrobe.Dress(person, outfit);
        if (outfit.Bones.Count != Outfit.BoneCount(look)) throw new InvalidOperationException("the clothes' bone count changed");
        mark("outfit");
        var asset = person.Human.Asset;
        Func<int, bool>? keep = null;
        if (outfit.Covered is not null)
        {
            var P = person.Human.Positions;
            var hidden = new bool[asset.Welded];
            var covered = outfit.Covered;
            Parallel.For(0, asset.Welded, v => hidden[v] = covered(P[v * 3], P[v * 3 + 1], P[v * 3 + 2]));
            keep = t => !(hidden[asset.Remap[asset.Index[t * 3]]] && hidden[asset.Remap[asset.Index[t * 3 + 1]]] && hidden[asset.Remap[asset.Index[t * 3 + 2]]]);
        }
        var sets = BodySets.Of(person, outfit.Soles, outfit.SoleBones);
        if (outfit.Drape is { } drape && !sets.Seat.Empty)
        {
            // (The skirt's lying shape is laid on the body as it sleeps.)
            var asleep = new Posing(person.Plan) { Skirted = Skirted(look), Sets = sets };
            asleep.Pose(PoseKind.Sleep, 0);
            drape.LieOn(asleep.Frames(), sets.Seat);
        }
        // The meshes, side by side too: each is its own arrays, LODs and upload.
        ArrayMesh? body = null;
        Dictionary<HumanMove, float[]>? moves = null;
        var lashes = new ArrayMesh?[2];
        var jobs = new List<Action>
        {
            () =>
            {
                body = BodyMesh.Build(person, paintTask.Result, keep, out moves, prepTask.Result);
                lashes[0] = Parts.Lashes(person, 1, moves[HumanMove.Blink]);
                lashes[1] = Parts.Lashes(person, -1, moves[HumanMove.Blink]);
            },
        };
        foreach (var piece in outfit.Meshes) jobs.Add(() => { _ = piece.Mesh; _ = piece.Material; });
        HairBuild? hair = null;
        jobs.Add(() =>
        {
            hair = hairTask.Result;
            if (hair is not null) Parallel.ForEach(hair.Meshes, piece => { _ = piece.Mesh; _ = piece.Material; });
        });
        Task.WaitAll(jobs.Select(Task.Run).ToArray());
        mark("meshes");
        var cut = new FigureCut
        {
            Person = person, Body = body!, Face = faceTask.Result, Lashes = lashes, JawMove = moves![HumanMove.Jaw],
            Soles = outfit.Soles, SoleBones = outfit.SoleBones, Sets = sets,
        };
        mark("face");
        cut.Clothes.AddRange(outfit.Meshes);
        cut.Bones.AddRange(outfit.Bones);
        cut.Swings.AddRange(outfit.Swings);
        if (hair is not null)
        {
            cut.Hair.AddRange(hair.Meshes);
            cut.Bones.AddRange(hair.Bones);
            cut.Swings.AddRange(hair.Swings);
        }
        // Every mesh is made: the build's fields can go.
        outfit.Release();
        cut.Lighten();
        mark("lighter copies");
        cut.BindPacked();
        mark("bound");
        return cut;
    }

    public static bool Skirted(Appearance look) => look.BottomStyle is "skirt" or "mini" || look.TopStyle == "dress";

    /// <summary>Bind the packed meshes (<see cref="MeshSource.Packing"/>) to the body, for a live morph.</summary>
    void BindPacked()
    {
        if (!MeshSource.IsPacking) return;
        using var lap = Prof.Lap("pack");
        var grid = new LiveShape.Nearest(Person.Human.Positions, Person.Human.Asset.Welded);
        var follow = new List<ArrayMesh>();
        foreach (var l in Lashes) if (l is not null) follow.Add(l);
        foreach (var piece in Clothes.Concat(Hair)) follow.Add(piece.Mesh);
        Parallel.ForEach(follow, mesh => MeshSource.PackedOf(mesh)?.Bind(grid));
        MeshSource.PackedOf(Body)?.Settle();
    }

    void Lighten()
    {
        if (MeshData.NoLods) return;
        var whole = new List<ArrayMesh> { Body };
        foreach (var piece in Clothes) whole.Add(piece.Mesh);
        foreach (var piece in Hair) whole.Add(piece.Mesh);
        Light = new MeshData?[whole.Count][];
        Parallel.For(0, whole.Count, i =>
        {
            Light[i] = new MeshData?[Tiers.Length];
            // (The face's moves are under a pixel by then; the hands' shapes and a skirt's lie are not.)
            if (MeshData.Of(whole[i]) is { } data)
                for (int t = 0; t < Tiers.Length; t++) Light[i][t] = data.Lighter(Tiers[t].Error, name => !(i == 0) || name.StartsWith("hand-", StringComparison.Ordinal));
        });
    }

    /// <summary>The meshes are in the renderer and (if they are to be) on disk: their plain arrays can go.</summary>
    public void Settle()
    {
        MeshData.Drop(Body);
        foreach (var l in Lashes) if (l is not null) MeshData.Drop(l);
        foreach (var piece in Clothes) MeshData.Drop(piece.Mesh);
        foreach (var piece in Hair) MeshData.Drop(piece.Mesh);
        Light = [];
        _light = [];
    }
}

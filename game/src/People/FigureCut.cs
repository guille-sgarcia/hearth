using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Hearth.People.LookData;

namespace Hearth.People;

/// <summary>Where a figure came from: cut on this machine just now, read from the folder where cut ones are kept, or ready-cut with the game.</summary>
public enum Origin { Cut, Kept, Shipped }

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
    /// <summary>The pose, with its measuring sets; the swings hold on to it too.</summary>
    public required Posing Posing;
    public readonly List<SkinnedPiece> Clothes = new(), Hair = new();
    /// <summary>Bones after the body's own: the clothes', then the hair's.</summary>
    public readonly List<ExtraBone> Bones = new();
    public readonly List<Swing> Swings = new();
    /// <summary>Lighter copies of the body and of each piece (clothes, then hair), by <see cref="Tiers"/>; null where the whole one will do.</summary>
    public FigureMesh?[][] Light = [];
    ArrayMesh?[][] _light = [];
    /// <summary>What throws the figure's shadow, close by and from afar (<see cref="FigureShade"/>).</summary>
    public FigureMesh?[] Shade = [];
    public ArrayMesh?[] ShadeMeshes = [];
    public ArrayMesh? LightMesh(int number, int tier) => number < _light.Length ? _light[number][tier] : null;

    /// <summary>The body's mesh and each piece's (clothes, then hair), in the order of <see cref="Light"/>.</summary>
    public IEnumerable<ArrayMesh> Whole() => Clothes.Concat(Hair).Select(piece => piece.Mesh).Prepend(Body);

    /// <summary>Where the full meshes that have lighter copies are kept on disk; null if they are not (<see cref="Figure.KeepNear"/>).</summary>
    public string? NearPath;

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
        ShadeMeshes = Array.ConvertAll(Shade, s => s?.Make());
    }
    /// <summary>Where this one came from.</summary>
    public Origin Origin;

    const float FirstAtMost = 0.006f;
    /// <summary>
    /// How much each lighter copy may be out, in body metres, and from how far it is shown on a screen 1080 lines high:
    /// where that error is under one pixel.
    /// </summary>
    public static readonly (float Error, float From)[] Tiers = [(0.0045f, 9f), (0.013f, 26f)];

    public static FigureCut Of(Appearance look, Action<string> mark)
    {
        var parts = FigureParts.Of(look);
        var person = parts.Person;
        mark("shape");
        // Side by side, across the cores: the body's blend shapes and paint; the body's field (kept
        // per shape), then the clothes, the shoes and the hair cut from it.
        var prepTask = Task.Run(() => BodyMesh.Prepare(person));
        var paintTask = Task.Run(() => SkinPaint.Paint(person));
        var faceTask = Task.Run(() => FacePaint.Paint(person));
        parts.Dress(mark);
        var outfit = parts.Outfit;
        var hair = parts.Hair;
        // The meshes, side by side too: each is its own arrays, LODs and upload.
        ArrayMesh? body = null;
        Dictionary<HumanMove, float[]>? moves = null;
        var lashes = new ArrayMesh?[2];
        var jobs = new List<Action>
        {
            () =>
            {
                body = BodyMesh.Build(person, paintTask.Result, parts.Shows, out moves, prepTask.Result);
                lashes[0] = Parts.Lashes(person, 1, moves[HumanMove.Blink]);
                lashes[1] = Parts.Lashes(person, -1, moves[HumanMove.Blink]);
            },
        };
        foreach (var piece in outfit.Meshes) if (piece.OnFace && piece.Data is { } worn) worn.Moves = prepTask.Result.Moves;
        foreach (var piece in outfit.Meshes) jobs.Add(() => { _ = piece.Mesh; _ = piece.Material; });
        if (hair is not null) foreach (var piece in hair.Meshes) jobs.Add(() => { _ = piece.Mesh; _ = piece.Material; });
        Task.WaitAll(jobs.Select(Task.Run).ToArray());
        mark("meshes");
        var cut = new FigureCut
        {
            Person = person, Body = body!, Face = faceTask.Result, Lashes = lashes, JawMove = moves![HumanMove.Jaw],
            Soles = outfit.Soles, SoleBones = outfit.SoleBones, Posing = parts.Posing,
        };
        mark("face");
        cut.Clothes.AddRange(outfit.Meshes);
        cut.Bones.AddRange(parts.ExtraBones());
        cut.Swings.AddRange(outfit.Swings);
        if (hair is not null)
        {
            cut.Hair.AddRange(hair.Meshes);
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
        if (FigureMesh.NoLods) return;
        var whole = Whole().ToList();
        Light = new FigureMesh?[whole.Count][];
        var shade = Task.Run(() => FigureShade.Of(whole.Select(FigureMesh.Of)));
        Parallel.For(0, whole.Count, i =>
        {
            Light[i] = new FigureMesh?[Tiers.Length];
            // (The face's moves are under a pixel by then; the hands' shapes and a skirt's lie are not.)
            if (FigureMesh.Of(whole[i]) is { } data)
                for (int t = 0; t < Tiers.Length; t++)
                {
                    Func<string, bool> kept = name => Array.IndexOf(HumanMorph.MoveNames, name) < 0;
                    Light[i][t] = data.Lighter(Tiers[t].Error, kept);
                    // (A little over, still within the pixel, for a piece that would have no first copy: its full mesh could never be put away.)
                    if (t == 0) Light[i][t] ??= data.Lighter(FirstAtMost, kept);
                    // (Before it is kept on disk, so that reading it back has no more to do.)
                    Light[i][t]?.MakeLods();
                }
        });
        Shade = shade.Result;
        if (Counting) Count(whole);
    }

    /// <summary>Print what each piece comes to, near and in each copy, with every coarser level (<c>ArrivalCheck --pieces</c>).</summary>
    public static bool Counting;

    void Count(List<ArrayMesh> whole)
    {
        static string Of(FigureMesh? m) => m is null ? "-" : $"{m.Triangles}" + string.Concat(m.Lods.Select(l => $" {l.Error * 1000:0.0}mm:{l.Index.Length / 3}"));
        var names = Clothes.Concat(Hair).Select(p => p.Name).Prepend("body").ToArray();
        var text = new System.Text.StringBuilder($"PIECES {Person.Look.Hair} {Person.Look.TopStyle} {Person.Look.BottomStyle}");
        for (int i = 0; i < whole.Count; i++) text.Append($"\n  {names[i]}: near {Of(FigureMesh.Of(whole[i]))} | 1: {Of(Light[i][0])} | 2: {Of(Light[i][1])}");
        text.Append($"\n  shadow: near {Of(Shade.ElementAtOrDefault(0))} | far {Of(Shade.ElementAtOrDefault(1))}");
        GD.Print(text.ToString());
    }

    /// <summary>The meshes are in the renderer and (if they are to be) on disk: their plain arrays can go.</summary>
    public void Settle()
    {
        FigureMesh.Drop(Body);
        foreach (var l in Lashes) if (l is not null) FigureMesh.Drop(l);
        // (The nodes hold the meshes now, and may put them away.)
        foreach (var piece in Clothes.Concat(Hair)) { FigureMesh.Drop(piece.Mesh); piece.LetGo(); }
        Light = [];
        _light = [];
        Shade = [];
        ShadeMeshes = [];
    }
}

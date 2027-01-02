using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Layout = Hearth.Core.Sim.Layout;
using Hearth.Core.View.Flora;

namespace Hearth.View.Flora;

/// <summary>
/// The lane's plants and small creatures, drawn from <see cref="FloraPlan"/>. The lane file's own trees, bushes and hedges
/// stay in the tree for picking and collision but are not drawn. Everything is grown on worker threads as the lane loads and
/// stood a piece a frame, and never moves after: the wind, the seasons and the snow are the shaders' work.
/// </summary>
public sealed partial class FloraView : Node3D
{
    /// <summary>The plants off (<c>--flora=off</c>): the lane file's own are drawn, for comparing.</summary>
    public static bool Off = OS.GetCmdlineUserArgs().Contains("--flora=off");

    sealed class Grown
    {
        public required FloraPlan Plan;
        public required Image Leaves, Ground;
        public required Dictionary<(int Kind, int Variant), PlantShape> Trees;
        public required List<Garden> Gardens;
        public required FoliageMesh StationHedge;
        /// <summary>Every plant's lighter copies and the trees out in the fields, in one mesh and one draw.</summary>
        public required FoliageMesh Afar;
        public required List<(Climber Spec, FoliageMesh Mesh)> Climbers;
    }

    /// <summary>One house's bushes and hedges, drawn as one.</summary>
    sealed class Garden
    {
        public Vector3 At;
        public readonly PlantShape Shape = new();

        public void Add(PlantShape plant, Transform3D to, float shade)
        {
            to.Origin -= At;
            Shape.Leaves.Add(plant.Leaves, to, shade);
            Shape.Mid.Add(plant.Mid, to, shade);
            Shape.Far.Add(plant.Far, to, shade);
        }
    }

    /// <summary>A climber on one wall of the lane: the wall, its resting transform before cutaway, where along it the root is (0 to 1), how far it reaches, and what it is.</summary>
    sealed record Climber(MeshInstance3D Wall, Transform3D Rest, bool AlongX, float Start, float Length, float Top, float Face, float Out, List<Patch> Openings, float Root, float Reach, int Kind, long Seed);

    static readonly (string House, string Face, int Segment, float Root, float Reach, bool Rose)[] Walls =
    {
        ("ash-house", "w", 0, 0.12f, 2.6f, false), ("ash-house", "s", 1, 0.9f, 1.9f, true), ("birch-house", "s", 0, 0.1f, 1.9f, true),
        ("cedar-house", "e", 0, 0.1f, 2.6f, false), ("maple-house", "n", 0, 0.08f, 1.9f, true), ("maple-house", "w", 0, 0.94f, 2.4f, false),
        ("willow-house", "n", 1, 0.92f, 2.2f, false), ("willow-house", "e", 0, 0.93f, 2.8f, false), ("moss-house", "n", 0, 0.1f, 2f, false),
        ("orchard-house", "n", 1, 0.9f, 1.9f, true), ("orchard-house", "w", 0, 0.94f, 2.6f, false),
    };

    /// <summary>Metres between the flowers' batches, along the lane.</summary>
    const float Bay = 46f;

    readonly LaneIndex _lane;
    readonly Task<Grown>? _growing;
    readonly Queue<Action> _planting = new();
    readonly List<(GeometryInstance3D Node, bool Shadow, bool Tree)> _plants = new();
    readonly List<(MultiMeshInstance3D Node, List<Sprig> Flowers, Aabb Box)> _beds = new();
    FloraPalette? _palette;
    LawnHeights? _lawn;

    public void Shape(LawnHeights? lawn)
    {
        _lawn = lawn;
        if (_palette == null) return;
        foreach (var material in new[] { _palette.Leaf, _palette.Bark, _palette.Flower, _palette.Fallen })
            LawnHeights.Bind(material, lawn);
    }

    MultiMeshInstance3D? _falling;
    Critters? _critters;
    PictureQuality? _quality;
    FloraDetail _detail = FloraDetail.Of(2);
    float _year = 0.1f, _snow, _wet;
    (float Year, float Snow) _shown = (-1, -1);

    /// <summary>All of it stands.</summary>
    public Node3D? StationFrontage { get; set; }
    public bool Done => Off || (_palette != null && _planting.Count == 0);

    readonly Tufts? _grass;

    public FloraView(LaneIndex lane, Tufts? grass = null)
    {
        Name = "Flora";
        _lane = lane;
        _grass = grass;
        if (Off) return;
        foreach (var (mesh, kind) in lane.Meshes)
        {
            if (kind is not ("tree" or "hedge") && !mesh.Name.ToString().Contains("_shrub_")) continue;
            RenderLayers.Set(mesh, 0);
            mesh.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            mesh.GIMode = GeometryInstance3D.GIModeEnum.Disabled;
        }
        var climbers = FindWalls().ToList();
        // (The land's noise is asked for its height here: it is the engine's, and not for other threads.)
        var plan = new FloraPlan();
        var heights = plan.Trees.Where((t) => t.Backdrop).ToDictionary((t) => t.Index, (t) => Land.HeightAt((float)t.X, (float)t.Z));
        _growing = Beside.Run(Task.Run(() => Grow(plan, heights, climbers)));
    }

    // ---- Off the main thread ---------------------------------------------------------------------------------------

    /// <summary>Two shapes of the kinds the street has most of.</summary>
    static int Variants(TreeKind kind) => kind is TreeKind.Linden or TreeKind.Maple ? 2 : 1;

    static Grown Grow(FloraPlan plan, Dictionary<int, float> heights, List<Climber> climbers)
    {
        var leaves = Task.Run(() => LeafSheet.Leaves().Picture());
        var ground = Task.Run(() => LeafSheet.Ground().Picture());
        var trees = new Dictionary<(int, int), PlantShape>();
        foreach (var kind in Enum.GetValues<TreeKind>()) for (var v = 0; v < Variants(kind); v++) trees[((int)kind, v)] = TreeMaker.Tree(kind, 3 + v);
        var afar = new FoliageMesh();
        foreach (var t in plan.Trees)
        {
            if (t.Backdrop)
            {
                if (heights[t.Index] > -0.3f) afar.Add(trees[((int)t.Kind, 0)].Far, Stood(t, heights[t.Index] - 0.1f), (float)(t.Yaw / Math.Tau), new Vector4((float)t.X, 0, (float)t.Z, .25f));
                continue;
            }
            var shape = trees[Shape(t)];
            var middle = new Vector4((float)t.X, (float)t.Height / 2, (float)t.Z, 1);
            afar.Add(shape.Mid, Stood(t, 0), null, middle);
            afar.Add(shape.Far, Stood(t, 0), null, middle with { W = 2 });
        }
        var bushes = Enum.GetValues<ShrubKind>().Select((k) => TreeMaker.Shrub(k, 3)).ToArray();
        var hedge = TreeMaker.Hedge(3);
        var station = new Garden { At = new Vector3(76, 0, -19) };
        foreach (var part in Hearth.Core.Sim.Station.Pieces.Where(p => p.Name == "Hedge"))
        {
            var box = part.Bounds;
            int count = Mathf.CeilToInt((float)box.Sx / TreeMaker.HedgePiece);
            float width = (float)box.Sx / count;
            for (int i = 0; i < count; i++)
            {
                var scale = new Vector3(width / TreeMaker.HedgePiece, .75f, 1);
                var at = new Vector3((float)(box.X - box.Sx / 2) + width * (i + .5f), .19f, (float)box.Z);
                station.Add(hedge, new Transform3D(new Basis(Vector3.Up, i * Mathf.Pi) * Basis.FromScale(scale), at), .5f);
            }
        }
        var gardens = new Dictionary<int, Garden>();
        Garden By(double x, double z)
        {
            var (best, near) = (0, double.MaxValue);
            for (var i = 0; i < Layout.STRUCTURES.Count; i++)
            {
                var s = Layout.STRUCTURES[i];
                double dx = (s.MinX + s.MaxX) / 2 - x, dz = (s.MinZ + s.MaxZ) / 2 - z;
                if (dx * dx + dz * dz < near) (best, near) = (i, dx * dx + dz * dz);
            }
            if (!gardens.TryGetValue(best, out var g))
            {
                var s = Layout.STRUCTURES[best];
                gardens[best] = g = new Garden { At = new Vector3((float)(s.MinX + s.MaxX) / 2, 0, (float)(s.MinZ > 0 ? s.MinZ : s.MaxZ)) };
            }
            return g;
        }
        foreach (var s in plan.Shrubs)
            By(s.X, s.Z).Add(bushes[(int)s.Kind], new Transform3D(new Basis(Vector3.Up, (float)s.Yaw) * Basis.FromScale(Vector3.One * (float)s.Radius), new Vector3((float)s.X, 0, (float)s.Z)), s.Index * 0.37f % 1);
        foreach (var h in plan.Hedges)
        {
            var length = (float)(h.X1 - h.X0);
            var pieces = Math.Max(1, Mathf.RoundToInt(length / TreeMaker.HedgePiece));
            for (var i = 0; i < pieces; i++)
            {
                // (Every other one turned about, or the pattern shows.)
                var basis = new Basis(Vector3.Up, i % 2 * Mathf.Pi) * Basis.FromScale(new Vector3(length / pieces / TreeMaker.HedgePiece, (float)h.Height / 0.82f, 1));
                By(h.X0, h.Z).Add(hedge, new Transform3D(basis, new Vector3((float)h.X0 + length * (i + 0.5f) / pieces, 0, (float)h.Z)), 0.5f);
            }
        }
        foreach (var g in gardens.Values)
        {
            var middle = new Vector4(g.At.X, g.At.Y + 0.4f, g.At.Z, 3);
            var to = new Transform3D(Basis.Identity, g.At);
            afar.Add(g.Shape.Mid, to, null, middle);
            afar.Add(g.Shape.Far, to, null, middle with { W = 4 });
        }
        return new Grown
        {
            Plan = plan,
            Trees = trees,
            Gardens = gardens.Values.ToList(), StationHedge = station.Shape.Leaves,
            Afar = afar,
            Climbers = climbers.Select((c) => (c, Climb(c))).ToList(),
            Leaves = leaves.Result,
            Ground = ground.Result,
        };
    }

    static (int, int) Shape(TreeSpot tree) => ((int)tree.Kind, tree.Index / 2 % Variants(tree.Kind));

    static Transform3D Stood(TreeSpot t, float y)
    {
        var (height, crown) = FloraPlan.Habit(t.Kind);
        float up = (float)(t.Height / height), wide = (float)(t.Crown / crown);
        return new Transform3D(new Basis(Vector3.Up, (float)t.Yaw) * Basis.FromScale(new Vector3(wide, up, wide)), new Vector3((float)t.X, y, (float)t.Z));
    }

    static FoliageMesh Climb(Climber c)
    {
        var mesh = new FoliageMesh();
        var dice = new Dice(c.Seed + 500);
        float R(double a, double b) => (float)dice.Range(a, b);
        var n = c.AlongX ? new Vector3(0, 0, c.Out) : new Vector3(c.Out, 0, 0);
        foreach (var (along, up, depth) in FloraPlan.Climb(c.Length, c.Top, c.Root * c.Length, c.Reach, c.Openings, 170, c.Seed))
        {
            var at = (c.AlongX ? new Vector3(c.Start + (float)along, (float)up, c.Face) : new Vector3(c.Face, (float)up, c.Start + (float)along)) + n * (0.03f + (float)depth);
            var face = (n + new Vector3(R(-1, 1), R(-0.4, 0.9), R(-1, 1)) * 0.45f).Normalized();
            mesh.Card(at, new Vector3(R(-0.6, 0.6), -1, R(-0.6, 0.6)), face, R(0.3, 0.44), (n + Vector3.Up * 0.45f).Normalized(), 0.05f, R(0, 1), Mathf.Clamp(0.45f + (float)depth * 5, 0, 1), R(0, 1), c.Kind, R(0.004, 0.996), 0.3f);
        }
        return mesh;
    }

    // ---- Walls for the climbers --------------------------------------------------------------------------------------

    IEnumerable<Climber> FindWalls()
    {
        long seed = 90;
        foreach (var (house, face, segment, root, reach, rose) in Walls)
        {
            seed++;
            if (!_lane.Structures.TryGetValue(house, out var s)) continue;
            var alongX = face is "s" or "n";
            // The solid pieces of that side, in order along it.
            var pieces = s.Walls.Where((w) => w.Name.ToString().EndsWith("_solid") && HearthMeta.Str(w, "hearth_facing") == face && HearthMeta.Num(w, "hearth_exterior") == 1)
                .Select((w) => (Wall: w, Box: LaneIndex.WorldBox(w))).OrderBy((w) => alongX ? w.Box.Position.X : w.Box.Position.Z).ToList();
            if (pieces.Count == 0) continue;
            var (wall, box) = pieces[Math.Min(segment, pieces.Count - 1)];
            var out_ = face is "n" or "e" ? 1f : -1f;
            float start = alongX ? box.Position.X : box.Position.Z, length = alongX ? box.Size.X : box.Size.Z;
            var line = alongX ? (out_ > 0 ? box.End.Z : box.Position.Z) : out_ > 0 ? box.End.X : box.Position.X;
            var openings = new List<Patch>();
            foreach (var glass in s.Glass)
            {
                var g = LaneIndex.WorldBox(glass);
                if (Mathf.Abs((alongX ? g.GetCenter().Z : g.GetCenter().X) - line) > 0.4f) continue;
                openings.AddRange(Panes(glass, alongX, start));
            }
            yield return new Climber(wall, wall.GlobalTransform, alongX, start, length, box.End.Y - 0.08f, line, out_, openings, root, reach, rose ? TreeMaker.RoseKind : TreeMaker.IvyKind, seed);
        }
    }

    /// <summary>The windows in one mesh of glass: a side's panes are one mesh, so they are told apart by the gaps along it.</summary>
    static IEnumerable<Patch> Panes(MeshInstance3D glass, bool alongX, float start)
    {
        var points = new List<(float Along, float Up)>();
        for (var i = 0; i < glass.Mesh.GetSurfaceCount(); i++)
            foreach (var v in glass.Mesh.SurfaceGetArrays(i)[(int)Mesh.ArrayType.Vertex].AsVector3Array())
            {
                var p = glass.GlobalTransform * v;
                points.Add(((alongX ? p.X : p.Z) - start, p.Y));
            }
        if (points.Count == 0) yield break;
        points.Sort((a, b) => a.Along.CompareTo(b.Along));
        float low = points.Min((p) => p.Up), high = points.Max((p) => p.Up), from = points[0].Along, to = from;
        foreach (var (along, _) in points)
        {
            // (A pane's own corners are its width apart: a gap that is wall is found by asking whether glass spans it.)
            if (along - to > 1.6f) { yield return new Patch(from, low, to, high); from = along; }
            to = along;
        }
        yield return new Patch(from, low, to, high);
    }

    // ---- Standing it all ------------------------------------------------------------------------------------------------

    /// <summary>On the wall itself, so it comes down with it and goes when the wall does. The leaves were grown against the wall as it stood when it was measured
    /// (<see cref="Climber.Rest"/>). By now it may be down to its stub, a fiftieth of its height: hung by that, they stood fifty times too tall once it was up again.</summary>
    static MeshInstance3D Hang(Climber spec, FoliageMesh mesh, FloraPalette palette)
    {
        var node = new MeshInstance3D { Name = "Climber", Mesh = FoliageMesh.Join((mesh, palette.Leaf)), GIMode = GeometryInstance3D.GIModeEnum.Dynamic, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, VisibilityRangeEnd = 45 };
        spec.Wall.AddChild(node);
        node.Transform = spec.Rest.AffineInverse();
        return node;
    }

    void Lay(Grown grown)
    {
        var palette = _palette = new FloraPalette(ImageTexture.CreateFromImage(grown.Leaves), ImageTexture.CreateFromImage(grown.Ground));
        Shape(_lawn);
        _grass?.Lend(palette.Flower);
        palette.Season(_year, _snow);
        palette.Wet(_wet);
        var plan = grown.Plan;

        var trees = new Dictionary<(int, int), (Mesh Near, Mesh Shadow)>();
        foreach (var tree in plan.StreetTrees)
        {
            var key = Shape(tree);
            _planting.Enqueue(() =>
            {
                if (!trees.TryGetValue(key, out var made))
                {
                    var shape = grown.Trees[key];
                    trees[key] = made = (FoliageMesh.Join((shape.Wood, palette.Bark), (shape.Leaves, palette.Leaf)), FoliageMesh.Join((shape.Mid, palette.Leaf)));
                }
                Stand($"Tree{tree.Index}", Stood(tree, 0), made, true);
            });
        }
        _planting.Enqueue(() => AddChild(new MeshInstance3D { Name = "Afar", Mesh = FoliageMesh.Join((grown.Afar, palette.Leaf)), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, GIMode = GeometryInstance3D.GIModeEnum.Dynamic }));
        if (StationFrontage is { } frontage)
            _planting.Enqueue(() => frontage.AddChild(new MeshInstance3D
            {
                Name = "Hedge", Mesh = FoliageMesh.Join((grown.StationHedge, palette.Leaf)),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, VisibilityRangeEnd = 52
            }));
        foreach (var garden in grown.Gardens)
            _planting.Enqueue(() => Stand("Garden", new Transform3D(Basis.Identity, garden.At), (FoliageMesh.Join((garden.Shape.Leaves, palette.Leaf)), FoliageMesh.Join((garden.Shape.Far, palette.Leaf))), false));
        foreach (var (spec, mesh) in grown.Climbers)
        {
            if (mesh.Empty) continue;
            _planting.Enqueue(() =>
            {
                if (!IsInstanceValid(spec.Wall)) return;
#if DEBUG || HOUSEHOLD_TESTS
                if (Checking) { Check(spec, mesh, palette); return; }
#endif
                Hang(spec, mesh, palette);
            });
        }
        _planting.Enqueue(() => LayBeds(plan, palette));
        _planting.Enqueue(() => LayFallen(plan, palette));
        _planting.Enqueue(() => AddChild(_critters = new Critters(_lane, plan)));
        _planting.Enqueue(() => { _quality = null; Detail(); });
    }

    /// <summary>One plant in full, close to, and its shadow, always a lighter copy's. (Its lighter copies are drawn with all the rest's, in "Afar".)</summary>
    void Stand(string name, Transform3D at, (Mesh Near, Mesh Shadow) shape, bool tree)
    {
        foreach (var shadow in new[] { false, true })
        {
            var node = new MeshInstance3D
            {
                Name = shadow ? $"{name}_shadow" : name, Mesh = shadow ? shape.Shadow : shape.Near, Transform = at, GIMode = GeometryInstance3D.GIModeEnum.Dynamic,
                CastShadow = shadow ? GeometryInstance3D.ShadowCastingSetting.ShadowsOnly : GeometryInstance3D.ShadowCastingSetting.Off,
            };
            AddChild(node);
            _plants.Add((node, shadow, tree));
        }
    }

    void Detail()
    {
        var quality = PictureSettings.Applied ?? PictureQuality.High;
        if (_quality == quality) return;
        _quality = quality;
        _detail = FloraDetail.Of((int)quality);
        foreach (var (node, shadow, tree) in _plants) node.VisibilityRangeEnd = shadow ? (tree ? 62 : 38) : (float)(tree ? _detail.Near : _detail.Small);
        _palette?.Leaf.SetShaderParameter("reach", new Vector4((float)_detail.Near, (float)_detail.Mid, (float)_detail.Small, (float)_detail.Small * 2.2f));
        _palette?.Flower.SetShaderParameter("thin", new Vector3((float)_detail.Flowers, (float)_detail.FlowersNear, (float)_detail.FlowersFar));
    }

    // ---- Beds and fallen leaves ------------------------------------------------------------------------------------------

    /// <summary>Two crossed squares a metre high, their foot on the ground, facing out from their middle.</summary>
    public static ArrayMesh Cross(Material material)
    {
        var at = new List<Vector3>();
        var normal = new List<Vector3>();
        var uv = new List<Vector2>();
        var index = new List<int>();
        for (var i = 0; i < 2; i++)
        {
            var (sin, cos) = Mathf.SinCos(i * Mathf.Pi / 2 + 0.3f);
            Vector3 side = new(cos, 0, sin), face = new(-sin, 0, cos);
            foreach (var (x, y) in new[] { (-1f, 0f), (1f, 0f), (1f, 1f), (-1f, 1f) })
            {
                at.Add(side * x * 0.5f + face * (0.05f + 0.12f * y) + new Vector3(0, y, 0));
                normal.Add(face);
                uv.Add(new Vector2(x * 0.5f + 0.5f, 1 - y));
            }
            foreach (var k in new[] { 0, 2, 1, 0, 3, 2 }) index.Add(i * 4 + k);
        }
        return Sheet(at, normal, uv, index, material);
    }

    static ArrayMesh Sheet(List<Vector3> at, List<Vector3> normal, List<Vector2> uv, List<int> index, Material material)
    {
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = at.ToArray();
        arrays[(int)Mesh.ArrayType.Normal] = normal.ToArray();
        arrays[(int)Mesh.ArrayType.TexUV] = uv.ToArray();
        arrays[(int)Mesh.ArrayType.Index] = index.ToArray();
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        mesh.SurfaceSetMaterial(0, material);
        return mesh;
    }

    /// <summary>A flat square across x and z, facing up.</summary>
    public static ArrayMesh Flat(float width, float length, Material material) => Sheet(
        new() { new(-width / 2, 0, -length / 2), new(width / 2, 0, -length / 2), new(width / 2, 0, length / 2), new(-width / 2, 0, length / 2) },
        new() { Vector3.Up, Vector3.Up, Vector3.Up, Vector3.Up }, new() { new(0, 0), new(1, 0), new(1, 1), new(0, 1) }, new() { 0, 1, 2, 0, 2, 3 }, material);

    /// <summary>One draw of many: each its place, turn and size, and four numbers of its own.</summary>
    public static MultiMesh Many(Mesh mesh, IReadOnlyList<(Vector3 At, float Yaw, float Size, Color Own)> all)
    {
        var buffer = new float[all.Count * 16];
        for (var i = 0; i < all.Count; i++)
        {
            var (at, yaw, size, own) = all[i];
            var (sin, cos) = Mathf.SinCos(yaw);
            var o = i * 16;
            (buffer[o], buffer[o + 2], buffer[o + 3]) = (cos * size, sin * size, at.X);
            (buffer[o + 5], buffer[o + 7]) = (size, at.Y);
            (buffer[o + 8], buffer[o + 10], buffer[o + 11]) = (-sin * size, cos * size, at.Z);
            (buffer[o + 12], buffer[o + 13], buffer[o + 14], buffer[o + 15]) = (own.R, own.G, own.B, own.A);
        }
        return new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseCustomData = true, Mesh = mesh, InstanceCount = all.Count, Buffer = buffer };
    }

    void LayBeds(FloraPlan plan, FloraPalette palette)
    {
        var mesh = Cross(palette.Flower);
        foreach (var bay in plan.Flowers.GroupBy((f) => (int)Math.Floor(f.X / Bay)))
        {
            // (Still in the order of their ranks.)
            var flowers = bay.ToList();
            var box = new Aabb(new Vector3((float)flowers[0].X, 0, (float)flowers[0].Z), new Vector3(0, 0.7f, 0));
            foreach (var f in flowers) box = box.Expand(new Vector3((float)f.X, 0, (float)f.Z));
            var node = new MultiMeshInstance3D
            {
                Name = $"Beds{bay.Key}", CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, GIMode = GeometryInstance3D.GIModeEnum.Dynamic, CustomAabb = box.Grow(0.5f),
                Multimesh = Many(mesh, flowers.Select((f) => (new Vector3((float)f.X, 0, (float)f.Z), (float)f.Yaw, (float)f.Size, new Color((f.Kind + 0.01f) / 16f, (float)f.Rank, (float)f.Tone, 0))).ToList()),
            };
            AddChild(node);
            _beds.Add((node, flowers, box));
        }
    }

    /// <summary>The height of what lies underfoot: the walks stand proud of the road and the lawns.</summary>
    static float Underfoot(double z) => z is > -3.18 and < -1 or > -10.55 and < -9.5 ? 0.215f : z is >= -9.5 and <= -3.18 ? 0.012f : 0.055f;

    void LayFallen(FloraPlan plan, FloraPalette palette)
    {
        var dice = new Dice(77);
        var leaves = new List<(Vector3, float, float, Color)>();
        foreach (var tree in plan.StreetTrees)
        {
            if (tree.Kind == TreeKind.Fir) continue;
            for (var i = 0; i < 46; i++)
            {
                var air = i < 12;
                double a = dice.Range(0, Math.Tau), r = tree.Crown * (air ? 0.95 : 1.35) * Math.Sqrt(dice.Next()), x = tree.X + Math.Cos(a) * r, z = tree.Z + Math.Sin(a) * r;
                if (FloraGround.ToWall(x, z) < 0.3) continue;
                leaves.Add((new Vector3((float)x, Underfoot(z) + (float)dice.Range(0, 0.008), (float)z), (float)dice.Range(0, Math.Tau), (float)dice.Range(0.85, 1.3), new Color((float)dice.Next(), air ? (float)(tree.Height * dice.Range(0.45, 0.8) / 8) : 0, (float)dice.Next(), (float)dice.Next())));
            }
        }
        _falling = new MultiMeshInstance3D { Name = "FallenLeaves", Multimesh = Many(Flat(0.13f, 0.13f, palette.Fallen), leaves), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, GIMode = GeometryInstance3D.GIModeEnum.Dynamic, Visible = false };
        AddChild(_falling);
        _shown = (-1, -1);
    }

    // ---- Every frame ---------------------------------------------------------------------------------------------------------

    public void SetSeason(float year, float snow) => (_year, _snow) = (year, snow);

    /// <summary>People who are out but not in the lane's state (passers-by), for the birds.</summary>
    public List<(double X, double Z)> Others { get; } = new();

    public void Follow(LaneState state, Vector3 eye, float dt, float dark, float wet)
    {
        if (Off) return;
        if (_palette is null)
        {
            if (_growing is not { IsCompleted: true }) return;
            if (_growing.IsFaulted) { GD.PushError($"The plants did not grow: {_growing.Exception}"); Off = true; return; }
            Play.Preparing.Between();
            Lay(_growing.Result);
            Play.Preparing.Between();
        }
        // A few milliseconds of planting a frame.
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (_planting.Count > 0 && clock.ElapsedMilliseconds < 4) _planting.Dequeue()();
        Detail();
        if (Mathf.Abs(_year - _shown.Year) > 0.0004f || Mathf.Abs(_snow - _shown.Snow) > 0.004f)
        {
            _shown = (_year, _snow);
            _palette!.Season(_year, _snow);
            var (falling, lying) = FloraSeason.Fall(_year);
            if (_falling != null) _falling.Visible = falling + lying > 0.01;
        }
        if (Mathf.Abs(wet - _wet) > 0.004f) { _wet = wet; _palette!.Wet(wet); }
        _palette!.Stir(Wind.Now, Wind.Time, eye, state.Player is { } feet ? feet + new Vector3(0, LaneView.LifeHeight, 0) : null);
        foreach (var (node, flowers, box) in _beds)
        {
            var near = new Vector3(Mathf.Clamp(eye.X, box.Position.X, box.End.X), 0, Mathf.Clamp(eye.Z, box.Position.Z, box.End.Z));
            var rank = _detail.Rank(near.DistanceTo(eye));
            node.Visible = rank > 0;
            if (rank > 0) node.Multimesh.VisibleInstanceCount = Upto(flowers, rank);
        }
        _critters?.Follow(state, Others, eye, dt, dark, _year);
    }

    /// <summary>How many of the flowers are of this rank or lower.</summary>
    static int Upto(List<Sprig> flowers, double rank)
    {
        int low = 0, high = flowers.Count;
        while (low < high) { var mid = (low + high) / 2; if (flowers[mid].Rank <= rank) low = mid + 1; else high = mid; }
        return low;
    }
}

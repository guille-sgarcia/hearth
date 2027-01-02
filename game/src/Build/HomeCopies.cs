using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Hearth.Build;

/// <summary>
/// The lighter copies of the home set (<c>models/props/home</c>). A piece is authored in up to ten materials, each a
/// draw of its own, and another in every shadow map. One copy of it, made once for a model and finish, carries its
/// colours in its corners: it is drawn past <see cref="Far"/> metres, with fewer triangles the further off it is, and
/// it throws the near piece's shadow.
/// </summary>
public static class HomeCopies
{
    static bool HasDistanceMesh(List<MeshInstance3D> meshes) =>
        meshes.Any(m => m.VisibilityRangeBegin > 0 || m.VisibilityRangeEnd > 0);

    // Extra shop models can also use a vertex-coloured distance copy, provided
    // it can represent every material. Keep detailed texture maps on the originals.
    public static void AddIfComplex(Node3D root, string stem, string? finish)
    {
        if (Has(stem) || stem is "washer" or "dryer" or "fridge") return;
        var meshes = BuildKit.Meshes(root).Where(m => m.Mesh != null).ToList();
        if (meshes.Sum(m => m.Mesh.GetSurfaceCount()) < 3 ||
            HasDistanceMesh(meshes) || meshes.Any(m => m.Skin != null || !m.Visible) ||
            root.FindChildren("*", "AnimationPlayer", true, false).Count != 0) return;
        var materials = meshes.SelectMany(m => Enumerable.Range(0, m.Mesh.GetSurfaceCount())
            .Select(i => m.GetSurfaceOverrideMaterial(i) ?? m.Mesh.SurfaceGetMaterial(i))).ToList();
        if (materials.Any(m => m is not BaseMaterial3D { Transparency: BaseMaterial3D.TransparencyEnum.Disabled })) return;
        if (materials.All(m => m is BaseMaterial3D { AlbedoTexture: null, VertexColorUseAsAlbedo: false, NormalEnabled: false }))
            Add(root, stem, finish);
        else Hearth.View.LaneBatches.ShadowOf(root, stem, meshes);
    }

    /// <summary>Metres from the camera at which the copy takes over.</summary>
    public const float Far = 12f;
    const float Margin = 0.6f;

    static readonly Dictionary<(string Stem, string? Finish, bool PropTint), (ArrayMesh Whole, ArrayMesh Few)?> Made = new();
#if DEBUG || HOUSEHOLD_TESTS
    internal static bool Cached(string stem, string? finish, bool propTint) =>
        Made.ContainsKey((stem, finish, finish != null && propTint));
#endif
    static StandardMaterial3D? _painted;
    static StandardMaterial3D? _linear;
    static StandardMaterial3D LinearPaint => _linear ??= Even(new StandardMaterial3D
    {
        ResourceName = "fitting_copy", VertexColorUseAsAlbedo = true, VertexColorIsSrgb = false, Roughness = .7f
    });

    internal static StandardMaterial3D Painted => _painted ??= Even(new StandardMaterial3D { ResourceName = "home_copy", VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true, Roughness = 0.7f });

    /// <summary>
    /// As it will be once it is in the tree, before anything is made with it. Evened out only then, its first shader had been asked for already, was let go of with the next piece, and the
    /// engine waited until all of that shader's forms were through the queue: ten seconds of a first start, twice.
    /// </summary>
    static StandardMaterial3D Even(StandardMaterial3D paint)
    {
        Hearth.View.MaterialVariants.Normalize(paint);
        return paint;
    }

    public static bool Has(string stem) => stem.StartsWith("home/") || stem is "phone" or "kitchen/sink" or "kitchen/counter" or "kitchen/stove" or "kitchen/fridge" or "bathroom/arched-mirror" or "bathroom/basin-vanity" or "bathroom/linen-column" or "living/bookshelf" or "bedroom/dresser" or "washer" or "shower" or "bookcase" or "bedroom/double-bed" or "study/bookshelf"
        or "market-stall" or "market-stall-orchard" or "market-stall-garden" or "cider-stall"
        or "bench" or "yard-bench" or "garden-bench" or "patio-table" or "mailbox" or "curb-bin" or "planter" or "grill" or "lidded-grill" or "flower-bed"
        or "planting-bed" or "garden-lantern" or "picnic-blanket" or "picnic-blanket-blue" or "picnic-blanket-gold" or "picnic-blanket-green"
        or "dryer" or "fridge" or "range" or "counter" or "sink" or "bath-sink" or "toilet" or "tub"
        or "bedroom/single-bed" or "bedroom/nightstand" or "bedroom/bedside-lamp" or "bedroom/floor-lamp"
        or "decor/table-lamp" or "decor/floor-lamp"
        or "living/table-lamp" or "living/floor-lamp" or "living/side-table" or "living/loveseat"
        or "sofa" or "living/sofa" or "living/armchair" or "living/coffee-table"
        or "bed" or "pantry" or "cupboard" or "stereo" or "desk" or "seat" or "larder" or "hood" or "microwave" or "wall-oven" or "dishwasher" or "bin" or "dining/host-chair" or "study/office-chair" or "study/guitar" or "acts/fork" or "acts/knife" or "acts/turner" or "acts/pen" or "acts/toothbrush"
        or "town-cab" or "town-patrol" or "bathroom/shower-stall" or "table" or "dining/dining-chair" or "television" or "living/television"
        or "club/bar" or "club/bike" or "club/board" or "club/cooler" or "club/desk" or "club/dumbbells" or "club/lockers" or "club/mat"
        or "club/press" or "club/pullup" or "club/punchbag" or "club/shower" or "club/sofa" or "club/treadmill"
        or "shells/bellows-club" or "shells/bakery" or "shells/clinic" or "shells/reading-room" or "shells/ellison-stall"
        // (Held while something is done with them: <see cref="AddHeld"/>.)
        or "acts/apple" or "acts/barbell" or "acts/camera" or "acts/chessman" or "acts/dough" or "acts/dumbbell" or "acts/griddle" or "acts/handcuffs" or "acts/lap-towel" or "acts/laundry" or "acts/lowered-trousers" or "acts/notepad" or "acts/paddle" or "acts/pot" or "acts/sample-card" or "acts/sprigs" or "acts/swab";

    /// <summary>Give a placed piece (tinted already) its copy.</summary>
    public static void Add(Node3D node, string stem, string? finish, bool propTint = false)
    {
        People.MainThread.Only(stem);
        var meshes = BuildKit.Meshes(node).Where((m) => m.Mesh != null && !Comes(m)).ToList();
        if (HasDistanceMesh(meshes)) return;
        KeepPaint(meshes, stem);
        var key = (stem, finish, finish != null && propTint);
        // (On the main thread only, those of things in hand too: <see cref="People.Person.FetchNext"/>.)
        if (!Made.TryGetValue(key, out var copy)) Made[key] = copy = Join(node, meshes, stem);
        if (copy is not { } made) return;
        // One culling decision for the entire assembly, including independently pivoted doors.
        node.SetMeta(Stem, stem);
        var far = new MeshInstance3D { Name = "Far", GIMode = GeometryInstance3D.GIModeEnum.Dynamic, Mesh = made.Few, VisibilityRangeBegin = Far, VisibilityRangeBeginMargin = Margin };
        // At 152 triangles the swab is already small. A coarser automatic LOD collapses the cotton tip.
        if (stem == "acts/swab") far.LodBias = 64;
        node.AddChild(far);
        foreach (var mesh in meshes)
        {
            // Static GI voxelises the closed case and its two stand-ins into the wall.
            // Match the movable furniture in LaneBatches. Keep direct shadows on the proxy.
            mesh.GIMode = stem is "washer" or "dryer" or "fridge"
                ? GeometryInstance3D.GIModeEnum.Disabled : GeometryInstance3D.GIModeEnum.Dynamic;
            mesh.VisibilityParent = mesh.GetPathTo(far);
            mesh.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        }
        // (In full: a coarser one would throw its shadow on the piece itself.)
        node.AddChild(new MeshInstance3D { Name = "Shade", GIMode = GeometryInstance3D.GIModeEnum.Disabled, Mesh = made.Whole, VisibilityParent = "../Far", CastShadow = GeometryInstance3D.ShadowCastingSetting.ShadowsOnly, LodBias = 64 });
        // Bed measurement must see the authored surfaces once, even under a sleeping person.
        if (stem is "bed" or "bedroom/double-bed" or "bedroom/single-bed" || stem.StartsWith("home/bed-"))
        {
            node.GetNode("Far").SetMeta(Hearth.People.DuvetView.StandIn, true);
            node.GetNode("Shade").SetMeta(Hearth.People.DuvetView.StandIn, true);
        }
    }

    /// <summary>The loaf in a pantry is there only while there is food: it draws itself at any distance.</summary>
    internal static bool Comes(MeshInstance3D mesh) => mesh.Name.ToString().StartsWith("Food_");

    static readonly StringName Stem = "hearth_copied";

    /// <summary>Whether a mesh is one of the two made here, not the piece's own.</summary>
    public static bool IsCopy(MeshInstance3D mesh) => mesh.Name.ToString() is "Far" or "Shade" && mesh.GetParent() is { } piece && piece.HasMeta(Stem);

    /// <summary>A piece that has its copy already was painted in another finish: its copy in that finish.</summary>
    public static void Repaint(Node3D root, string? finish, bool propTint)
    {
        // (A house's own sofa has its model, and so its copy, under the node the house knows it by.)
        foreach (var piece in BuildKit.Walk(root).OfType<Node3D>().Where((node) => node.HasMeta(Stem)).ToList()) RepaintOne(piece, finish, propTint);
    }

    static void RepaintOne(Node3D node, string? finish, bool propTint)
    {
        if (node.GetNodeOrNull<MeshInstance3D>("Far") is not { } far || node.GetNodeOrNull<MeshInstance3D>("Shade") is not { } shade || !node.HasMeta(Stem)) return;
        var stem = node.GetMeta(Stem).AsString();
        var key = (stem, finish, finish != null && propTint);
        if (!Made.TryGetValue(key, out var copy))
            Made[key] = copy = Join(node, BuildKit.Meshes(node).Where((m) => m.Mesh != null && m != far && m != shade && !Comes(m)).ToList(), stem);
        if (copy is not { } made) return;
        Change(far, made.Few);
        Change(shade, made.Whole);
    }

    /// <summary>Give a mesh another shape. The piece's own meshes are seen or not with its far copy: they let go of it meanwhile, for the engine loses count of them otherwise.</summary>
    public static void Change(MeshInstance3D mesh, Mesh to)
    {
        if (mesh.Mesh == to) return;
        var held = IsCopy(mesh) ? BuildKit.Meshes((Node3D)mesh.GetParent()).Where((m) => m.GetNodeOrNull(m.VisibilityParent) == mesh).ToList() : new();
        foreach (var m in held) m.VisibilityParent = new NodePath();
        mesh.Mesh = to;
        foreach (var m in held) m.VisibilityParent = m.GetPathTo(mesh);
    }

    /// <summary>
    /// Godot 4.7.2's glTF reader forgets the vertex colours of the first surface of every mesh, unless its material comes up
    /// again later in the file: washing and an apple were white. Put right only where a piece was painted with that in mind;
    /// the older fittings were judged as they are drawn without.
    /// </summary>
    static void KeepPaint(List<MeshInstance3D> meshes, string stem)
    {
        foreach (var mesh in meshes)
            if (stem.StartsWith("acts/") || mesh.Name == "Load" && stem is ("washer" or "dryer"))
                for (int i = 0; i < mesh.Mesh.GetSurfaceCount(); i++)
                    if (mesh.Mesh is ArrayMesh made && (made.SurfaceGetFormat(i) & Mesh.ArrayFormat.FormatColor) != 0 && made.SurfaceGetMaterial(i) is BaseMaterial3D { VertexColorUseAsAlbedo: false } paint)
                        paint.VertexColorUseAsAlbedo = true;
    }

    /// <summary>A thing in somebody's hands (<c>props/acts/cup.glb</c>): the same copy, and nothing at all from further than its size tells (<paramref name="until"/>). False: it has none.</summary>
    public static bool AddHeld(Node3D node, string model, System.Func<Aabb, float> until)
    {
        var stem = model.StartsWith("props/") ? model["props/".Length..^".glb".Length] : model;
        if (!Has(stem)) return false;
        var box = new Aabb();
        foreach (var mesh in BuildKit.Meshes(node)) if (mesh.Mesh != null) box = box.Merge(Under(mesh, node) * mesh.GetAabb());
        Add(node, stem, null);
        // (What hangs on a copy is drawn only while the copy is too near to be: past its end neither is.)
        if (node.GetNodeOrNull<MeshInstance3D>("Far") is { } far) far.VisibilityRangeEnd = until(box);
        return true;
    }

    /// <summary>
    /// A piece with a door open or a part turning. Its copy is made of it at rest, so until it is at rest again the piece
    /// itself is drawn from any distance, and throws its own shadow.
    /// </summary>
    public static void Moved(Node3D piece, bool moved)
    {
        if (piece.FindChild("Far", true, false) is not MeshInstance3D far) return;
        far.VisibilityRangeBegin = moved ? 1e5f : Far;
        if (far.GetParent().GetNodeOrNull<MeshInstance3D>("Shade") is { } shade) shade.Visible = !moved;
        foreach (var mesh in BuildKit.Meshes(far.GetParent<Node3D>()))
            if (!mesh.VisibilityParent.IsEmpty && mesh.Name != "Shade")
                mesh.CastShadow = moved ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off;
    }

    /// <summary>
    /// Pieces known by something small or thin that goes when close corners are made one: a bright arm, the hanging ends of a
    /// cloth, the hearts of flowers, the mortar between bricks. Their copy keeps every corner and is thinned by its size on the screen alone.
    /// </summary>
    static readonly HashSet<string> Whole = new() { "town-cab", "town-patrol", "home/record-player", "home/table-good", "home/vase-flowers", "home/brick-grill", "acts/handcuffs", "acts/swab", "acts/toothbrush" };

    /// <summary>Clear glass at least this dense is kept as a pane far off. A thinner one shows what is behind it.</summary>
    public const float Smoked = .35f;

    /// <summary>What a smoked pane looks like past a few metres: its own colour over the dark inside, and the sky on it.</summary>
    public static Color Pane(BaseMaterial3D glass)
    {
        var (own, dark) = (glass.AlbedoColor, new Color(.25f, .29f, .32f));
        return dark.Lerp(own with { A = 1 }, Mathf.Clamp(own.A + .1f, 0, 1)) with { A = 1 };
    }

    /// <summary>
    /// Every mesh under <paramref name="root"/> as one, in root's frame: the plain surfaces in one with their colours in the
    /// corners, a lit one (a lamp's shade) kept in its own material, glass left out. Whole, and with its bevels taken off.
    /// </summary>
    static (ArrayMesh Whole, ArrayMesh Few)? Join(Node3D root, List<MeshInstance3D> meshes, string stem)
    {
        bool matching = stem is "washer" or "dryer" or "fridge" or "bookcase" or "study/bookshelf" or "kitchen/sink" || stem.StartsWith("shells/") || stem.StartsWith("club/");
        // Compatibility multiplies the sampled diffuse tile by the raw vertex
        // channel in display space. Only the original vertex paint is linear.
        bool display = matching && RenderingServer.GetCurrentRenderingMethod() == "gl_compatibility";
        var plain = new Gathered();
        var lit = new Dictionary<Material, Gathered>();
        Gathered? privacy = null;
        foreach (var mesh in meshes)
        {
            var at = Under(mesh, root);
            for (var i = 0; i < mesh.Mesh.GetSurfaceCount(); i++)
            {
                if ((mesh.GetSurfaceOverrideMaterial(i) ?? mesh.Mesh.SurfaceGetMaterial(i)) is not BaseMaterial3D material) continue;
                if (material.Transparency != BaseMaterial3D.TransparencyEnum.Disabled)
                {
                    // Keep the frosted band when the clear glass drops away. It casts no solid shadow up close.
                    if (material.ResourceName == "Mist" || material.AlbedoColor.A is >= .9f and < 1f)
                        (privacy ??= new Gathered()).Add(mesh.Mesh.SurfaceGetArrays(i), at, Colors.White, true, !material.VertexColorIsSrgb);
                    // Smoked glass turns into the pane it looks like from there. Without it a car has holes for windows.
                    else if (material.AlbedoColor.A >= Smoked)
                        (privacy ??= new Gathered()).Add(mesh.Mesh.SurfaceGetArrays(i), at, Pane(material), material.VertexColorUseAsAlbedo, !material.VertexColorIsSrgb);
                    continue;
                }
                if (material.EmissionEnabled)
                {
                    // A screen or lamp keeps its own material, including its albedo and
                    // vertex colour space. Baking that tint again darkens the distant copy.
                    if (!lit.TryGetValue(material, out var part)) lit[material] = part = new Gathered();
                    part.Add(mesh.Mesh.SurfaceGetArrays(i), at, Colors.White, material.VertexColorUseAsAlbedo);
                    continue;
                }
                var tint = material.AlbedoColor;
                if (material.AlbedoTexture is { } texture) tint *= Mean(texture);
                if (display) tint = tint.LinearToSrgb();
                plain.Add(mesh.Mesh.SurfaceGetArrays(i), at, tint, material.VertexColorUseAsAlbedo, !material.VertexColorIsSrgb);
            }
        }
        var made = new List<(Gathered, Material)>();
        if (plain.Index.Count > 0) made.Add((plain, Painted));
        foreach (var (material, part) in lit) made.Add((part, material));
        if (made.Count == 0) return null;
        var whole = Lighter(made);
        var far = made.Select((m) => (Whole.Contains(stem) ? m.Item1.Copy() : m.Item1.Fewer(), m.Item2)).ToList();
        if (privacy != null && plain.Index.Count > 0)
        {
            var band = far[0].Item1;
            // A pane has only one face. The opaque shared material culls back faces.
            foreach (var side in new[] { 1, -1 })
            {
                var offset = band.At.Count;
                band.At.AddRange(privacy.At);
                band.Normal.AddRange(privacy.Normal.Select(n => n * side));
                band.Tint.AddRange(privacy.Tint);
                foreach (var i in privacy.Index) band.Index.Add(offset + i);
                if (side < 0) band.Index.Reverse(band.Index.Count - privacy.Index.Count, privacy.Index.Count);
            }
        }
        var details = FrontDetails(stem);
        if (matching && far.Count == 1)
        {
            // Use the same linear vertex format as the glTF originals. Compatibility
            // and Forward+ otherwise disagree on the transfer curve of dark cloth.
            var part = far[0].Item1;
            for (int i = 0; i < part.Tint.Count; i++) part.Tint[i] = part.Tint[i].SrgbToLinear();
            if (details != null)
                for (int i = 0; i < details.Tint.Count; i++)
                {
                    var paint = details.Tint[i];
                    var linear = paint.SrgbToLinear();
                    // The opaque inset replaces both metal and reflected glass.
                    float reflection = (stem, display) switch
                    {
                        ("washer", true) => .82f,
                        ("washer", false) => i == 0 ? .27f : i <= 20 ? .045f : .075f,
                        (_, true) => .3f,
                        ("dryer", false) => .05f,
                        _ => 0f
                    };
                    details.Tint[i] = linear.Lerp(paint, reflection);
                }
            far[0] = (part, LinearPaint);
        }
        return (whole, Lighter(far, details));
    }

    // Cache the diffuse tile once across finishes. Importers can rename materials.
    static readonly Dictionary<ulong, Color> Means = new();
    /// <summary>The middle colour of a tile made in the code, which need not be read back.</summary>
    internal static void Know(Texture2D texture, Color mean) => Means[texture.GetInstanceId()] = mean;

    static Color Mean(Texture2D texture)
    {
        var id = texture.GetInstanceId();
        if (Means.TryGetValue(id, out var known)) return known;
        using var image = texture.GetImage();
        if (image == null || image.IsEmpty() || (image.IsCompressed() && image.Decompress() != Error.Ok))
            { GD.PushWarning($"Unreadable furniture texture {texture.ResourcePath}"); return Colors.White; }
        var total = new Color(0, 0, 0, 0);
        for (int y = 0; y < 16; ++y)
            for (int x = 0; x < 16; ++x)
                total += image.GetPixel((2*x+1)*image.GetWidth()/32, (2*y+1)*image.GetHeight()/32);
        return Means[id] = total / 256f;
    }

    public static Transform3D Under(Node3D mesh, Node3D root)
    {
        var at = Transform3D.Identity;
        for (Node? n = mesh; n != null && n != root; n = n.GetParent())
            if (n is Node3D n3) at = n3.Transform * at;
        return at;
    }

    /// <summary>The surfaces as one mesh, with coarser versions for further off.</summary>
    public static ArrayMesh Lighter(List<(Gathered Part, Material Material)> surfaces, Gathered? details = null)
    {
        using var importer = new ImporterMesh();
        foreach (var (part, material) in surfaces) importer.AddSurface(Mesh.PrimitiveType.Triangles, part.Arrays(), null, null, material);
        importer.GenerateLods(60, 25, new Godot.Collections.Array());
        if (details == null || surfaces.Count != 1) return importer.GetMesh();

        // Generated LODs can remove thin or coplanar islands. Append the same front
        // indices to every level after simplification, still in the one opaque draw.
        var body = new Gathered();
        body.Add(importer.GetSurfaceArrays(0), Transform3D.Identity, Colors.White, true);
        var extra = details.Index.Select(i => i + body.At.Count).ToArray();
        body.At.AddRange(details.At);
        body.Normal.AddRange(details.Normal);
        body.Tint.AddRange(details.Tint);
        body.Index.AddRange(extra);
        var lods = new Godot.Collections.Dictionary();
        for (int i = 0; i < importer.GetSurfaceLodCount(0); i++)
            lods[importer.GetSurfaceLodSize(0,i)] = importer.GetSurfaceLodIndices(0,i).Concat(extra).ToArray();
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, body.Arrays(), null, lods);
        mesh.SurfaceSetMaterial(0, surfaces[0].Material);
        return mesh;
    }

    static Gathered? FrontDetails(string stem)
    {
        if (stem is not ("washer" or "dryer" or "fridge")) return null;
        var g = new Gathered();
        bool side = stem != "fridge";
        void Point(float x, float y, float z, string tint)
        {
            g.At.Add(side ? new Vector3(z,y,-x) : new Vector3(x,y,z));
            g.Normal.Add(side ? Vector3.Right : Vector3.Back);
            g.Tint.Add(Color.FromHtml(tint));
        }
        void Card(float x,float y,float z,float w,float h,string tint,float slope = 0)
        {
            int k = g.At.Count;
            Point(x-w/2,y-h/2-slope,z,tint);
            Point(x-w/2,y+h/2-slope,z,tint);
            Point(x+w/2,y+h/2+slope,z,tint);
            Point(x+w/2,y-h/2+slope,z,tint);
            g.Index.AddRange(new[] { k,k+1,k+2,k,k+2,k+3 });
        }
        if (!side)
        {
            foreach (float y in new[] { 1.01f, 1.408f })
                Card(-.262f,y,.341f,.029f,.282f,"#839397");
            Card(.105f,1.018f,.307f,.15f,.19f,"#e9dcba",-.008f);
            Card(-.071f,1.434f,.308f,.154f,.098f,"#548687",.01f);
            Card(.10f,1.102f,.31f,.037f,.036f,"#ca6140");
            return g;
        }

        bool wash = stem == "washer";
        float centre = wash ? .441f : .44f;
        // (The dryer's stays inside its dark seal, which shows round it.)
        float radius = wash ? .167f : .15f;
        var glass = wash ? "#233745" : "#687c86";
        Point(0,centre,.345f,glass);
        for (int i = 0; i < 20; i++)
        {
            float a = -i*Mathf.Tau/20;
            Point(radius*Mathf.Cos(a),centre+radius*Mathf.Sin(a),.345f,glass);
            g.Index.AddRange(new[] { 0,i+1,1+(i+1)%20 });
        }
        if (wash)
        {
            // Keep the pale drum paddles in the shaded half of the port.
            Card(-.058f,.541f,.346f,.045f,.021f,"#b7c6ca",.013f);
            Card(.115f,.441f,.346f,.05f,.021f,"#b7c6ca");
        }
        Card(-.046f,.403f,.347f,.137f,.066f,wash ? "#815450" : "#cc8155",-.021f);
        Card(.052f,.421f,.348f,.105f,.073f,wash ? "#436a7a" : "#79b4a9",.018f);
        Card(0,.366f,.349f,.153f,.04f,wash ? "#b69c7d" : "#e3cc9a",.006f);
        return g;
    }

    /// <summary>Triangles gathered from several meshes.</summary>
    public sealed class Gathered
    {
        public readonly List<Vector3> At = new(), Normal = new();
        public readonly List<Color> Tint = new();
        public readonly List<int> Index = new();

        public void Add(Godot.Collections.Array arrays, Transform3D by, Color tint, bool useColors = false, bool linear = false)
        {
            var at = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            var normal = arrays[(int)Mesh.ArrayType.Normal].AsVector3Array();
            var index = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
            var colors = useColors ? arrays[(int)Mesh.ArrayType.Color].AsColorArray() : System.Array.Empty<Color>();
            var first = At.Count;
            var turn = by.Basis.Inverse().Transposed();
            for (var i = 0; i < at.Length; i++)
            {
                At.Add(by * at[i]);
                Normal.Add((turn * normal[i]).Normalized());
                // glTF paints vertices in linear light. The consolidated material expects sRGB.
                var color = colors.Length == at.Length ? colors[i] : Colors.White;
                Tint.Add(tint * (linear ? color.LinearToSrgb() : color));
            }
            if (index.Length == 0) for (var i = 0; i < at.Length; i++) Index.Add(first + i);
            else foreach (var i in index) Index.Add(first + i);
        }

        public Gathered Copy()
        {
            var same = new Gathered();
            same.At.AddRange(At);
            same.Normal.AddRange(Normal);
            same.Tint.AddRange(Tint);
            same.Index.AddRange(Index);
            return same;
        }

        /// <summary>
        /// The same with corners that lie close together made one, so bevels and round edges go and flat faces stay. Each
        /// separate part has its own closeness, never more than about half its thickness: a chair's rungs do not vanish.
        /// </summary>
        public Gathered Fewer()
        {
            var over = new int[At.Count];
            for (var i = 0; i < over.Length; i++) over[i] = i;
            int Find(int i) { while (over[i] != i) i = over[i] = over[over[i]]; return i; }
            // (Corners in the same place are one corner: a hard edge is not a gap.)
            var same = new Dictionary<Vector3, int>();
            for (var i = 0; i < over.Length; i++) if (!same.TryAdd(At[i], i)) over[i] = Find(same[At[i]]);
            for (var t = 0; t < Index.Count; t += 3)
            {
                over[Find(Index[t + 1])] = Find(Index[t]);
                over[Find(Index[t + 2])] = Find(Index[t]);
            }
            var parts = new Dictionary<int, (Vector3 Low, float Volume, float Area)>();
            for (var t = 0; t < Index.Count; t += 3)
            {
                Vector3 a = At[Index[t]], b = At[Index[t + 1]], c = At[Index[t + 2]];
                var part = parts.TryGetValue(Find(Index[t]), out var had) ? had : (a, 0, 0);
                var cross = (b - part.Low).Cross(c - part.Low);
                parts[Find(Index[t])] = (part.Low, part.Volume + (a - part.Low).Dot(cross) / 6, part.Area + (b - a).Cross(c - a).Length() / 2);
            }
            var cells = new Dictionary<(int, int, int, int), (Vector3 Sum, int Count, int Id)>();
            var cellOf = new int[At.Count];
            for (var i = 0; i < At.Count; i++)
            {
                if (!parts.TryGetValue(Find(i), out var part)) continue;
                var size = Mathf.Clamp(1.6f * Mathf.Abs(part.Volume) / Mathf.Max(part.Area, 1e-9f), 0.003f, 0.03f);
                var step = (At[i] - part.Low) / size;
                var cell = (Find(i), Mathf.RoundToInt(step.X), Mathf.RoundToInt(step.Y), Mathf.RoundToInt(step.Z));
                var held = cells.TryGetValue(cell, out var before) ? before : (Vector3.Zero, 0, cells.Count);
                cells[cell] = (held.Item1 + At[i], held.Item2 + 1, held.Item3);
                cellOf[i] = held.Item3;
            }
            var middle = new Vector3[cells.Count];
            foreach (var (sum, count, id) in cells.Values) middle[id] = sum / count;
            var few = new Gathered();
            var corners = new Dictionary<(int, int, Color), int>();
            for (var t = 0; t < Index.Count; t += 3)
            {
                int a = cellOf[Index[t]], b = cellOf[Index[t + 1]], c = cellOf[Index[t + 2]];
                if (a == b || b == c || c == a) continue;
                // (Godot's front faces are wound clockwise.)
                var up = (middle[c] - middle[a]).Cross(middle[b] - middle[a]).Normalized();
                if (up == Vector3.Zero) continue;
                foreach (var i in new[] { Index[t], Index[t + 1], Index[t + 2] })
                {
                    // The side a face looks to, in steps of about thirty degrees, is a corner of its own.
                    var side = (Mathf.RoundToInt(up.X * 2) + 2) * 25 + (Mathf.RoundToInt(up.Y * 2) + 2) * 5 + Mathf.RoundToInt(up.Z * 2) + 2;
                    var key = (cellOf[i], side, Tint[i]);
                    if (!corners.TryGetValue(key, out var at))
                    {
                        corners[key] = at = few.At.Count;
                        few.At.Add(middle[cellOf[i]]);
                        few.Normal.Add(Vector3.Zero);
                        few.Tint.Add(Tint[i]);
                    }
                    few.Normal[at] += up;
                    few.Index.Add(at);
                }
            }
            for (var i = 0; i < few.Normal.Count; i++) few.Normal[i] = few.Normal[i].Normalized();
            return few;
        }

        public Godot.Collections.Array Arrays()
        {
            var arrays = new Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = At.ToArray();
            arrays[(int)Mesh.ArrayType.Normal] = Normal.ToArray();
            arrays[(int)Mesh.ArrayType.Color] = Tint.ToArray();
            arrays[(int)Mesh.ArrayType.Index] = Index.ToArray();
            return arrays;
        }
    }
}

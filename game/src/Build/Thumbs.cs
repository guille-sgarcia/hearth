using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Hearth.Core.Building;
using KitRules = Hearth.Hud.Glass.KitRules;
using Snap = Hearth.Hud.Glass.Snap;

namespace Hearth.Build;

/// <summary>
/// Catalogue pictures: each card's kit mesh rendered once in a small SubViewport with its own world
/// (warm three-quarter camera and lights), framed from the real visible mesh bounds with ~8% margin
/// on every edge, verified pixel-by-pixel against edge clipping, and cached on disk for this build of the
/// game and this version of the model (<c>thumbs</c>), so a changed piece never shows its old picture.
/// Also extracts each piece's real primary colour (<see cref="DominantColor"/>) for the first swatch.
/// </summary>
public partial class Thumbs : Node
{
    public const int Width = 240, Height = 144;
    const int EdgeMarginPx = 4;

    static readonly Dictionary<string, Texture2D?> Cache = new();
    static readonly Dictionary<string, Color?> DominantCache = new();
    static string _user = "";

    /// <summary>Where this build of the game keeps them; those of other builds go. (First asked for beside the game.)</summary>
    static readonly Lazy<string> DiskDir = new(() =>
    {
        // Doors, windows and stairs are drawn by code: another build may draw them differently.
        var all = System.IO.Path.Combine(_user, "thumbs");
        var mine = System.IO.Path.Combine(all, typeof(Thumbs).Module.ModuleVersionId.ToString("N")[..12]);
        try
        {
            var before = System.IO.Path.Combine(_user, "thumb-cache-v2");
            if (System.IO.Directory.Exists(before)) System.IO.Directory.Delete(before, true);
            if (System.IO.Directory.Exists(all))
                foreach (var old in System.IO.Directory.GetDirectories(all))
                    if (old != mine) System.IO.Directory.Delete(old, true);
        }
        catch (System.IO.IOException) { }
        catch (UnauthorizedAccessException) { }
        return mine;
    });

    static string DiskPath(Card card)
    {
        var model = card.Kind == null ? 0 : BuildKit.SizeOf(HouseholdView.StemOf(card.Kind, card.Catalog));
        return System.IO.Path.Combine(DiskDir.Value, $"{card.Id.Replace('/', '_')}-{model:x}.png");
    }

    readonly Queue<(Card Card, Action<Texture2D?> Done)> _queue = new();
    SubViewport _port = null!;
    Camera3D _camera = null!;
    Node3D _stage = null!;
    (Card Card, Action<Texture2D?> Done)? _rendering;
    Vector3 _renderCentre, _renderDir;
    float _renderDist;
    int _renderRetries;
    int _wait;

    /// <summary>Those looked for on disk, in the order they were asked for.</summary>
    readonly Queue<(Card Card, Action<Texture2D?> Done, Task<(Image? Picture, Color? Main)> File)> _sought = new();
    /// <summary>The same by card: one asked for again after <see cref="ClearRequests"/> is not read twice.</summary>
    readonly Dictionary<string, Task<(Image? Picture, Color? Main)>> _files = new();
    /// <summary>A picture that was taken, looked at beside the game; <c>Again</c>: how much further off it is taken anew, 0 when it is good.</summary>
    readonly record struct Print(Image? Picture, float Again);
    Task<Print>? _print;

    public Func<bool>? YieldWhen { get; set; }

    public override void _Ready()
    {
        _user = ProjectSettings.GlobalizePath("user://");
        _port = new SubViewport
        {
            Name = "ThumbPort",
            Size = new Vector2I(Width, Height),
            OwnWorld3D = true,
            TransparentBg = true,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled,
            Msaa3D = Viewport.Msaa.Msaa2X,
        };
        AddChild(_port);
        var env = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.ClearColor,
            BackgroundColor = new Color(0, 0, 0, 0),
            AmbientLightSource = Godot.Environment.AmbientSource.Color,
            AmbientLightColor = Color.FromHtml("#fff4e4"),
            AmbientLightEnergy = 0.56f,
            TonemapMode = Godot.Environment.ToneMapper.Filmic,
        };
        _port.AddChild(new WorldEnvironment { Environment = env });
        var key = new DirectionalLight3D { LightEnergy = 1.15f, LightColor = Color.FromHtml("#fff1dc"), ShadowEnabled = false };
        key.RotationDegrees = new Vector3(-48, -35, 0);
        _port.AddChild(key);
        var fill = new DirectionalLight3D { LightEnergy = 0.42f, LightColor = Color.FromHtml("#dfe8ff") };
        fill.RotationDegrees = new Vector3(-20, 150, 0);
        _port.AddChild(fill);
        _camera = new Camera3D { Fov = 30, Current = true };
        _port.AddChild(_camera);
        _stage = new Node3D { Name = "Stage" };
        _port.AddChild(_stage);
    }

    /// <summary>The card's picture, now if it is kept, else when it has rendered (null: the card has none).</summary>
    public void Request(Card card, Action<Texture2D?> done)
    {
        if (Cache.TryGetValue(card.Id, out var kept))
        {
            done(kept);
            return;
        }
        if (!_files.TryGetValue(card.Id, out var file)) _files[card.Id] = file = Beside.Run(Task.Run(() => OnDisk(card)));
        _sought.Enqueue((card, done, file));
    }

    /// <summary>Beside the game: a flat chip drawn by code, or the picture that was kept; nothing when it is to be drawn.</summary>
    static (Image? Picture, Color? Main) OnDisk(Card card)
    {
        if (Cards.Chip(card.Id) is { } chip) return (chip, SampleDominant(chip));
        var path = DiskPath(card);
        if (!System.IO.File.Exists(path)) return default;
        var image = new Image();
        return image.LoadPngFromBuffer(System.IO.File.ReadAllBytes(path)) == Error.Ok && !image.IsEmpty() && AuditImage(image, card.Id) == null ? (image, null) : default;
    }

    /// <summary>Returns the real primary colour of a piece (preferring upholstery/fabric material colour over frame/wood).</summary>
    public static Color? DominantColor(Card card)
    {
        if (DominantCache.TryGetValue(card.Id, out var cached)) return cached;
        if (card.Kind != null)
        {
            var stem = HouseholdView.StemOf(card.Kind, card.Catalog);
            if (BuildKit.Shared.Make(stem) is { } node)
            {
                Color? found = SampleMeshColor(node);
                node.Free();
                if (found != null) return DominantCache[card.Id] = found;
            }
        }
        if (Cache.TryGetValue(card.Id, out var tex) && tex != null)
        {
            var img = tex.GetImage();
            if (img != null && !img.IsEmpty())
                return DominantCache[card.Id] = SampleDominant(img);
        }
        return null;
    }

    /// <summary>Returns the real primary colour of an already-placed piece when no override finish is worn.</summary>
    public static Color? DominantColor(FurniturePiece piece)
    {
        var id = piece.Catalog ?? piece.Kind;
        if (DominantCache.TryGetValue(id, out var cached)) return cached;
        var stem = HouseholdView.StemOf(piece.Kind, piece.Catalog);
        if (BuildKit.Shared.Make(stem) is { } node)
        {
            var found = SampleMeshColor(node);
            node.Free();
            if (found != null) return DominantCache[id] = found;
        }
        return null;
    }

    static Color? SampleMeshColor(Node3D root)
    {
        Color? fallback = null;
        foreach (var m in BuildKit.Meshes(root))
        {
            if (m.Mesh == null || !IsVisibleChain(m, root)) continue;
            for (var s = 0; s < m.Mesh.GetSurfaceCount(); s++)
            {
                var mat = m.GetActiveMaterial(s) ?? m.Mesh.SurfaceGetMaterial(s);
                if (mat is not BaseMaterial3D bm) continue;
                var c = bm.AlbedoColor;
                var name = (mat.ResourceName + " " + m.Name).ToLowerInvariant();
                if (name.Contains("cloth") || name.Contains("fabric") || name.Contains("cushion") || name.Contains("upholst") || name.Contains("linen") || name.Contains("sage") || name.Contains("seat") || name.Contains("sofa") || name.Contains("loveseat"))
                    return c;
                fallback ??= c;
            }
        }
        return fallback;
    }

    static Color? SampleDominant(Image img)
    {
        int w = img.GetWidth(), h = img.GetHeight();
        double rSum = 0, gSum = 0, bSum = 0, wSum = 0;
        double crSum = 0, cgSum = 0, cbSum = 0, cwSum = 0;
        for (int y = 0; y < h; y += 2)
        {
            for (int x = 0; x < w; x += 2)
            {
                var c = img.GetPixel(x, y);
                if (c.A < 0.6f) continue;
                float sat = Mathf.Max(c.R, Mathf.Max(c.G, c.B)) - Mathf.Min(c.R, Mathf.Min(c.G, c.B));
                rSum += c.R; gSum += c.G; bSum += c.B; wSum += 1;
                if (sat > 0.08f)
                {
                    double wt = 0.5 + sat * 2.5;
                    crSum += c.R * wt; cgSum += c.G * wt; cbSum += c.B * wt; cwSum += wt;
                }
            }
        }
        if (cwSum > 12) return new Color((float)(crSum / cwSum), (float)(cgSum / cwSum), (float)(cbSum / cwSum));
        if (wSum > 8) return new Color((float)(rSum / wSum), (float)(gSum / wSum), (float)(bSum / wSum));
        return null;
    }

    /// <summary>
    /// Audit a rendered catalogue picture: returns null when well-framed, or a plain fault string
    /// when empty, touching any edge, or filling the frame like a close-up.
    /// Flat paint/floor/wall chips intentionally fill their swatch card and are skipped.
    /// </summary>
    public static string? AuditImage(Image img, string cardId = "")
    {
        if (img.IsEmpty()) return "empty image";
        if (Cards.Chip(cardId) != null) return null; // Intentional flat material/height swatch chip

        int w = img.GetWidth(), h = img.GetHeight();
        int opaque = 0, edgeHits = 0;
        bool touchLeft = false, touchRight = false, touchTop = false, touchBottom = false;
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                if (img.GetPixel(x, y).A <= 0.14f) continue;
                opaque++;
                if (x < EdgeMarginPx) { touchLeft = true; edgeHits++; }
                if (x >= w - EdgeMarginPx) { touchRight = true; edgeHits++; }
                if (y < EdgeMarginPx) { touchTop = true; edgeHits++; }
                if (y >= h - EdgeMarginPx) { touchBottom = true; edgeHits++; }
            }
        }
        float fill = (float)opaque / (w * h);
        if (opaque < 32) return $"empty ({opaque} px)";
        if (fill > 0.88f) return $"fills frame ({fill * 100:0}% opaque)";
        if (touchLeft || touchRight || touchTop || touchBottom)
        {
            var edges = new List<string>(4);
            if (touchLeft) edges.Add("left");
            if (touchRight) edges.Add("right");
            if (touchTop) edges.Add("top");
            if (touchBottom) edges.Add("bottom");
            return $"touches {string.Join("/", edges)} edge ({edgeHits} px)";
        }
        return null;
    }

    /// <summary>How far from the middle of the picture the piece reaches, 1 being its edge.</summary>
    static float Reach(Image image)
    {
        var seen = image.GetUsedRect();
        if (seen.Size.X == 0 || seen.Size.Y == 0) return 0;
        var across = Mathf.Max(Width / 2f - seen.Position.X, seen.End.X - Width / 2f) / (Width / 2f);
        var down = Mathf.Max(Height / 2f - seen.Position.Y, seen.End.Y - Height / 2f) / (Height / 2f);
        return Mathf.Max(across, down);
    }

    /// <summary>Cached image lookup for full-catalogue verification checks.</summary>
    public static Image? CachedImage(string cardId) =>
        Cache.TryGetValue(cardId, out var tex) ? tex?.GetImage() : null;

    public void ClearRequests()
    {
        _queue.Clear();
        _sought.Clear();
    }

    public bool Busy => _rendering != null || _queue.Count > 0 || _sought.Count > 0;

    public override void _Process(double delta)
    {
        if (GetParent() is CanvasLayer { Visible: false }) return;
        if (YieldWhen?.Invoke() == true) return;
        Hang();
        if (_rendering is { } now) Take(now); else Begin();
    }

    /// <summary>Puts up what was found on disk, for two milliseconds of a frame; what was not there is drawn.</summary>
    void Hang()
    {
        var from = Godot.Time.GetTicksUsec();
        while (_sought.TryPeek(out var next) && next.File.IsCompleted && Godot.Time.GetTicksUsec() - from < 2000)
        {
            _sought.Dequeue();
            _files.Remove(next.Card.Id);
            if (Cache.TryGetValue(next.Card.Id, out var kept)) { next.Done(kept); continue; }
            var (picture, main) = next.File.IsCompletedSuccessfully ? next.File.Result : default;
            if (picture == null) { _queue.Enqueue((next.Card, next.Done)); continue; }
            if (main != null) DominantCache[next.Card.Id] = main;
            next.Done(Cache[next.Card.Id] = ImageTexture.CreateFromImage(picture));
        }
    }

    /// <summary>The next piece goes on the stage once its model is there: at most one a frame, and the next few are read meanwhile.</summary>
    void Begin()
    {
        if (_queue.Count == 0) return;
        var kit = BuildKit.Shared;
        foreach (var soon in _queue.Take(3))
            foreach (var stem in Stems(soon.Card)) kit.Ask(stem);
        var next = _queue.Peek();
        var kept = Cache.TryGetValue(next.Card.Id, out var had);
        if (!kept && !Stems(next.Card).All(kit.Ask)) return;
        _queue.Dequeue();
        if (kept) { next.Done(had); return; }
        var subject = Subject(next.Card);
        if (subject == null)
        {
            Cache[next.Card.Id] = null;
            next.Done(null);
            return;
        }
        _stage.AddChild(subject);
        Frame(subject);
        _renderRetries = 0;
        _port.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
        _rendering = next;
        _wait = 2;
    }

    /// <summary>The picture is read back, looked at beside the game, and taken again where it must be.</summary>
    void Take((Card Card, Action<Texture2D?> Done) now)
    {
        if (_print == null)
        {
            if (--_wait > 0) return;
            _print = Develop(Snap.Of(_port), now.Card, _renderRetries);
            return;
        }
        if (!_print.IsCompleted) return;
        var (image, again) = _print.IsCompletedSuccessfully ? _print.Result : default;
        _print = null;
        if (again > 0)
        {
            _renderRetries++;
            _renderDist *= again;
            AimCamera(_renderCentre, _renderDir, _renderDist);
            _port.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
            _wait = 2;
            return;
        }
        Texture2D texture = image != null ? ImageTexture.CreateFromImage(image) : new PlaceholderTexture2D { Size = new Vector2(Width, Height) };
        Cache[now.Card.Id] = texture;
        _port.RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled;
        Clear();
        _rendering = null;
        now.Done(texture);
    }

    static async Task<Print> Develop(Task<Snap.Raw?> read, Card card, int tries)
    {
        if (await read is not { } raw) return default;
        return await Beside.Run(Task.Run(() =>
        {
            var image = raw.ToImage();
            var fault = AuditImage(image, card.Id);
            // (Back if the mesh touches the edge, as with uneven glTF bounds; nearer if its bounds say more than what is seen of it.)
            var again = KitRules.Retake(fault != null && !fault.StartsWith("empty"), Reach(image), tries);
            if (again == 0 && fault == null)
                try
                {
                    var path = DiskPath(card);
                    System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
                    image.SavePng(path);
                }
                catch (Exception error) when (error is System.IO.IOException or UnauthorizedAccessException) { }
            return new Print(image, again);
        }));
    }

    /// <summary>The kit files a card's picture is made of (<see cref="Subject"/>), to be read ahead; one left out is only read later.</summary>
    static string[] Stems(Card card) => card.Kind != null ? [HouseholdView.StemOf(card.Kind, card.Catalog)] : card.Id switch
    {
        "wall" or "room" or "copy" => ["wall"],
        "address" => ["wall", "door"],
        "roof" or "roof-shingle" or "roof-gable" or "roof-flat" or "roof-shingle-dark" or "roof-slate" => ["roof"],
        "roof-tile" or "roof-grout" => ["roof", "floor-tile"],
        "roof-shed" => ["roof-shed"],
        "roof-hip" => ["hip", "roof"],
        "stairs" => ["stair"],
        "picket" => ["picket-fence"],
        "foundation" or "path" or "rail" or "wood-fence" or "hedge" or "plant" => [card.Id],
        _ => [],
    };

    void Clear()
    {
        foreach (var child in _stage.GetChildren())
        {
            _stage.RemoveChild(child);
            child.QueueFree();
        }
    }

    static bool IsVisibleChain(Node3D leaf, Node3D root)
    {
        for (Node? n = leaf; n != null; n = n.GetParent())
        {
            if (n is Node3D n3 && !n3.Visible) return false;
            if (n == root) break;
        }
        return true;
    }

    /// <summary>
    /// Frame the whole model from its real visible mesh corners so every piece fits inside ~8% margin
    /// on all four sides (both horizontal and vertical FOV).
    /// </summary>
    void Frame(Node3D subject)
    {
        var corners = new List<Vector3>(32);
        Aabb? worldBox = null;
        foreach (var mesh in BuildKit.Meshes(subject))
        {
            if (mesh.Mesh == null || !IsVisibleChain(mesh, subject)) continue;
            var at = Transform3D.Identity;
            for (Node? n = mesh; n != null; n = n.GetParent())
            {
                if (n is Node3D n3) at = n3.Transform * at;
                if (n == subject) break;
            }
            var local = mesh.Mesh.GetAabb();
            for (int i = 0; i < 8; i++)
            {
                var c = at * local.GetEndpoint(i);
                corners.Add(c);
                worldBox = worldBox is { } have ? have.Expand(c) : new Aabb(c, Vector3.Zero);
            }
        }
        var box = worldBox ?? new Aabb(new Vector3(-0.3f, 0, -0.3f), new Vector3(0.6f, 0.6f, 0.6f));
        var centre = box.GetCenter();
        var dir = new Vector3(0.55f, 0.48f, 0.90f).Normalized();

        // Build exact camera right/up basis for LookAt(centre, Up)
        var camRight = Vector3.Up.Cross(dir).Normalized();
        var camUp = dir.Cross(camRight).Normalized();

        // Target 82% of viewport (~9% clear margin on every edge) for both vertical and horizontal FOV
        const float fill = 0.82f;
        float tanHalfY = Mathf.Tan(Mathf.DegToRad(_camera.Fov * 0.5f));
        float aspect = (float)Width / Height;
        float tanHalfX = tanHalfY * aspect;

        float dist = 0.5f;
        foreach (var c in corners)
        {
            var rel = c - centre;
            float x = Mathf.Abs(rel.Dot(camRight));
            float y = Mathf.Abs(rel.Dot(camUp));
            float z = rel.Dot(dir); // positive toward camera
            float reqX = z + x / (fill * tanHalfX);
            float reqY = z + y / (fill * tanHalfY);
            dist = Mathf.Max(dist, Mathf.Max(reqX, reqY));
        }

        _renderCentre = centre;
        _renderDir = dir;
        _renderDist = dist;
        AimCamera(centre, dir, dist);
    }

    void AimCamera(Vector3 centre, Vector3 dir, float dist)
    {
        _camera.LookAtFromPosition(centre + dir * dist, centre, Vector3.Up);
        _camera.Near = Mathf.Max(0.01f, dist * 0.05f);
        _camera.Far = Mathf.Max(20f, dist * 4f);
    }

    /// <summary>The kit mesh for a card, or null.</summary>
    static Node3D? Subject(Card card)
    {
        var kit = BuildKit.Shared;
        Node3D? Roof(string stem, string? material = null, string? hide = "_slate", float squash = 1)
        {
            var roof = kit.Make(stem);
            if (roof == null) return null;
            if (hide != null && BuildKit.FindSuffix(roof, hide) is { } off) off.Visible = false;
            if (material != null)
            {
                var (from, name) = material == "Tile" || material == "Grout" ? ("floor-tile", material) : ("roof", material);
                if (kit.MaterialNamed(from, name) is { } m && BuildKit.FindSuffix(roof, "_shingle") is MeshInstance3D slope) slope.MaterialOverride = m;
            }
            roof.Scale = new Vector3(2.4f, squash, 1);
            roof.RotationDegrees = new Vector3(0, -37, 0);
            return roof;
        }
        Node3D? Floor(string stem)
        {
            var tile = kit.FirstMesh(stem);
            if (tile is not { } t) return null;
            var holder = new Node3D();
            for (var x = 0; x < 3; x++)
                for (var z = 0; z < 2; z++)
                    holder.AddChild(new MeshInstance3D { Mesh = t.Mesh, Transform = new Transform3D(Basis.Identity, new Vector3(x * 0.5f, 0, z * 0.5f)) * t.At });
            return holder;
        }
        Node3D? Walled(bool porch)
        {
            var holder = new Node3D();
            for (var i = 0; i < 2; i++)
            {
                var wall = kit.Make("wall");
                if (wall == null) return null;
                foreach (var skin in new[] { "_brick", "_stone", "_timber" })
                    if (BuildKit.FindSuffix(wall, skin) is { } s) s.Visible = false;
                wall.Scale = new Vector3(2, 1, 1);
                wall.Rotation = new Vector3(0, i == 0 ? 0 : -Mathf.Pi / 2, 0);
                holder.AddChild(wall);
            }
            if (porch && kit.Make("door") is { } door)
            {
                door.Position = new Vector3(0.5f, 0, 0);
                holder.AddChild(door);
            }
            return holder;
        }
        if (card.Tool is "door" or "window")
        {
            var design = Joinery.Card(card.Id);
            var piece = HouseholdView.JoineryMesh(kit, design.Kind, design.Style);
            if (piece != null) piece.Scale = new((float)design.Width, (float)design.Height / (design.Kind == "door" ? BuildKit.DoorHeight : 1), 1);
            return piece;
        }
        if (card.Id.StartsWith("floor-") && HouseholdView.Pattern(card.Id[6..]) is { } surface)
        {
            var shape = new Shapes();
            shape.Box(Vector3.Zero, new(1.7f, .06f, 1.2f), _ => surface);
            return new MeshInstance3D { Mesh = shape.Commit() };
        }
        switch (card.Id)
        {
            case "wall":
            {
                var wall = kit.Make("wall");
                if (wall == null) return null;
                foreach (var skin in new[] { "_brick", "_stone", "_timber" })
                    if (BuildKit.FindSuffix(wall, skin) is { } s) s.Visible = false;
                wall.Scale = new Vector3(1.6f, 1, 1);
                return wall;
            }
            case "room":
            case "copy":
                return Walled(false);
            case "address":
                return Walled(true);
            case "floor-oak": return Floor("floor-oak");
            case "floor-tile": return Floor("floor-tile");
            case "floor-painted": return Floor("floor-painted");
            case "floor-brick": return Floor("floor-brick");
            case "roof":
            case "roof-shingle":
            case "roof-gable":
                return Roof("roof");
            case "roof-shed": return Roof("roof-shed");
            case "roof-hip": return kit.Has("hip") ? Roof("hip", hide: null) : Roof("roof");
            case "roof-tile": return Roof("roof", "Tile");
            case "roof-flat": return Roof("roof", squash: 0.14f);
            case "roof-shingle-dark": return Roof("roof", "ShingleDark");
            case "roof-slate": return Roof("roof", hide: "_shingle");
            case "roof-grout": return Roof("roof", "Grout");
            case "stairs": return kit.Make("stair");
            case "foundation": return kit.Make("foundation");
            case "path": return kit.Make("path");
            case "rail": return kit.Make("rail");
            case "picket": return kit.Make("picket-fence");
            case "wood-fence": return kit.Make("wood-fence");
            case "hedge": return kit.Make("hedge");
            case "plant": return kit.Make("plant");
        }
        if (card.Kind == null) return null;
        var node = kit.Make(HouseholdView.StemOf(card.Kind, card.Catalog));
        if (node != null && card.Kind is "bed" or "food_storage")
            foreach (var n in BuildKit.Walk(node))
                if (n is Node3D n3 && (n3.Name.ToString().StartsWith("Food_") || n3.Name.ToString().StartsWith("Sleeper"))) n3.Visible = false;
        return node;
    }
}

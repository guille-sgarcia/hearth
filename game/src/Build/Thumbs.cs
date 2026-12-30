using System;
using System.Collections.Generic;
using Godot;
using Hearth.Core.Building;

namespace Hearth.Build;

/// <summary>
/// Catalogue pictures (thumbs.ts): each card's kit mesh rendered once in a small SubViewport with its
/// own world (the same warm three-quarter camera and lights for every card), then kept as a texture
/// for the rest of the run. One card renders per couple of frames, so opening a category never stalls.
/// Cards without a mesh get the flat chips build-mode.ts draws.
/// </summary>
public partial class Thumbs : Node
{
    public const int Width = 160, Height = 144;

    static readonly Dictionary<string, Texture2D?> Cache = new();
    static string? _diskDir;

    static string DiskPath(string cardId)
    {
        _diskDir ??= System.IO.Path.Combine(ProjectSettings.GlobalizePath("user://"), "thumb-cache-v1");
        return System.IO.Path.Combine(_diskDir, $"{cardId.Replace('/', '_')}.png");
    }

    readonly Queue<(Card Card, Action<Texture2D?> Done)> _queue = new();
    SubViewport _port = null!;
    Camera3D _camera = null!;
    Node3D _stage = null!;
    (Card Card, Action<Texture2D?> Done)? _rendering;
    int _wait;

    public Func<bool>? YieldWhen { get; set; }

    public override void _Ready()
    {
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
            AmbientLightEnergy = 0.72f,
            TonemapMode = Godot.Environment.ToneMapper.Filmic,
        };
        _port.AddChild(new WorldEnvironment { Environment = env });
        var key = new DirectionalLight3D { LightEnergy = 1.25f, LightColor = Color.FromHtml("#fff1dc"), ShadowEnabled = false };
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
        if (Cards.Chip(card.Id) is { } chip)
        {
            var texture = ImageTexture.CreateFromImage(chip);
            Cache[card.Id] = texture;
            done(texture);
            return;
        }
        var disk = DiskPath(card.Id);
        if (System.IO.File.Exists(disk))
        {
            var img = new Image();
            if (img.LoadPngFromBuffer(System.IO.File.ReadAllBytes(disk)) == Error.Ok && !img.IsEmpty())
            {
                var tex = ImageTexture.CreateFromImage(img);
                Cache[card.Id] = tex;
                done(tex);
                return;
            }
        }
        _queue.Enqueue((card, done));
    }

    public void ClearRequests() => _queue.Clear();

    public bool Busy => _rendering != null || _queue.Count > 0;

    public override void _Process(double delta)
    {
        // The catalogue is made with the game, long before anyone opens it: its pictures wait until on show,
        // and yield while the player is actively dragging or moving a ghost so frame times stay smooth.
        if (GetParent() is CanvasLayer { Visible: false }) return;
        if (YieldWhen?.Invoke() == true) return;
        if (_rendering is { } now)
        {
            if (--_wait > 0) return;
            var image = _port.GetTexture().GetImage();
            Texture2D texture = image != null && !image.IsEmpty() ? ImageTexture.CreateFromImage(image) : new PlaceholderTexture2D { Size = new Vector2(Width, Height) };
            Cache[now.Card.Id] = texture;
            if (image != null && !image.IsEmpty())
            {
                try
                {
                    var path = DiskPath(now.Card.Id);
                    System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
                    image.SavePng(path);
                }
                catch { }
            }
            _port.RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled;
            Clear();
            _rendering = null;
            now.Done(texture);
            return;
        }
        while (_queue.Count > 0)
        {
            var next = _queue.Dequeue();
            if (Cache.TryGetValue(next.Card.Id, out var kept))
            {
                next.Done(kept);
                continue;
            }
            var subject = Subject(next.Card);
            if (subject == null)
            {
                Cache[next.Card.Id] = null;
                next.Done(null);
                continue;
            }
            _stage.AddChild(subject);
            Frame(subject);
            _port.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
            _rendering = next;
            _wait = 2;
            return;
        }
    }

    void Clear()
    {
        foreach (var child in _stage.GetChildren())
        {
            _stage.RemoveChild(child);
            child.QueueFree();
        }
    }

    /// <summary>Fit the camera to the subject from the front-left, a little above.</summary>
    void Frame(Node3D subject)
    {
        var box = HouseholdView.LocalBox(subject);
        box = subject.Transform * box;
        var centre = box.GetCenter();
        var radius = Mathf.Max(0.25f, box.Size.Length() / 2);
        var dir = new Vector3(0.55f, 0.5f, 0.9f).Normalized();
        var distance = radius / Mathf.Sin(Mathf.DegToRad(_camera.Fov / 2)) * 0.92f;
        _camera.LookAtFromPosition(centre + dir * distance, centre, Vector3.Up);
        _camera.Near = Mathf.Max(0.01f, distance - radius * 2);
        _camera.Far = distance + radius * 2;
    }

    /// <summary>The kit mesh for a card (thumbs.ts cardMesh), or null.</summary>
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

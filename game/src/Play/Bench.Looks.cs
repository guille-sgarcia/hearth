using System;
using System.Linq;
using Godot;
using Hearth.Core.Js;
using Hearth.Core.Sim;
using Hearth.Core.Sim.Look;
using Hearth.People;
using Hearth.View;

namespace Hearth.Play;

/// <summary>Opt-in stops. First mornings show the simulation; lighting studies share a posed cast.</summary>
public partial class Bench
{
    /// <summary>Stops asked for from outside: name,x,z,yaw,pitch,distance,hour,stems with their turns (stem@90), one after another with a bar.</summary>
    static Stop[] Asked() => (System.Environment.GetEnvironmentVariable("HEARTH_ROWS") ?? "").Split('|', StringSplitOptions.RemoveEmptyEntries).Select((line) =>
    {
        var p = line.Split(',');
        float N(int i) => float.Parse(p[i], System.Globalization.CultureInfo.InvariantCulture);
        return new Stop(p[0], new(N(1), N(7), N(2)), N(3), N(4), N(5), N(6), WeatherKind.Clear, Cast.Sim, p[8]);
    }).ToArray();

    /// <summary>A stop sit-… has its first person sitting on the bench nearest to it.</summary>
    SimSnapshot Seated(SimSnapshot sim)
    {
        if (Now is { } lie && lie.Name.StartsWith("lie-") && sim.Agents.Count > 0)
        {
            _cast.Agents.Clear();
            _cast.Objects.Clear();
            _cast.Objects.AddRange(sim.Objects);
            if (sim.Objects.Where((o) => o.Id == lie.Note).FirstOrDefault() is not { } bed) { GD.Print($"No bed {lie.Note}: {string.Join(" ", sim.Objects.Where((o) => o.Kind == "bed").Select((o) => $"{o.Id} {o.X} {o.Z}"))}"); return sim; }
            _cast.Agents.Add(sim.Agents[0] with { X = bed.UseX, Z = bed.UseZ, Story = 0, Action = "use", Clip = "sleep", Verb = "sleep", ObjectId = bed.Id, Stage = "hold", StageTime = 20, Posture = null, Attention = null, Speaking = false, PartnerId = null, HandsObjectId = null, HandsClip = null, ReactKind = null, Held = null });
            return _cast;
        }
        if (Now is not { } stop || !stop.Name.StartsWith("sit-") || sim.Agents.Count == 0) return sim;
        _cast.Agents.Clear();
        _cast.Objects.Clear();
        _cast.Objects.AddRange(sim.Objects);
        var all = sim.Objects.Where((o) => o.Fixture == "bench").ToList();
        if (all.Count == 0) return sim;
        var bench = all.MinBy((o) => (o.X - stop.At.X) * (o.X - stop.At.X) + (o.Z - stop.At.Z) * (o.Z - stop.At.Z));
        if (_sat != stop.Name) { _sat = stop.Name; GD.Print($"Sits on {bench.Id} {bench.X} {bench.Z} from {bench.UseX} {bench.UseZ}"); }
        _cast.Agents.Add(sim.Agents[0] with { X = bench.UseX, Z = bench.UseZ, Story = 0, Action = "use", Clip = "sit", Verb = "sit", ObjectId = bench.Id, Stage = "hold", StageTime = 5, Posture = null, Attention = null, Speaking = false, PartnerId = null, HandsObjectId = null, HandsClip = null, ReactKind = null, Held = null });
        return _cast;
    }
    string _sat = "";

    bool _told;
    static Vector3 Tone(MeshInstance3D mesh, int i)
    {
        if (LaneMaterials.Authored(mesh.GetActiveMaterial(i)) is not { } mat) return Vector3.Zero;
        var paint = mat.AlbedoColor.SrgbToLinear();
        if (mat.AlbedoTexture is { } sheet)
        {
            using var image = sheet.GetImage();
            if (image.IsCompressed()) image.Decompress();
            image.Resize(1, 1, Image.Interpolation.Lanczos);
            paint *= image.GetPixel(0, 0).SrgbToLinear();
        }
        var sum = Vector3.Zero;
        var corners = mesh.Mesh.SurfaceGetArrays(i);
        var n = corners[(int)Mesh.ArrayType.Vertex].AsVector3Array().Length;
        var colors = mat.VertexColorUseAsAlbedo ? corners[(int)Mesh.ArrayType.Color].AsColorArray() : Array.Empty<Color>();
        foreach (var c in colors) { var l = mat.VertexColorIsSrgb ? c.SrgbToLinear() : c; sum += new Vector3(l.R, l.G, l.B); }
        sum = colors.Length == 0 ? Vector3.One : sum / n;
        return sum * new Vector3(paint.R, paint.G, paint.B);
    }

    /// <summary>A stop find-STEM-N looks at the Nth piece drawn from that model where it stands, from its front turned by the stop's yaw.</summary>
    Stop Find(Stop s)
    {
        var all = new System.Collections.Generic.List<Node3D>();
        void Walk(Node at)
        {
            if (at is Node3D piece && at.SceneFilePath.EndsWith(".glb")) all.Add(piece);
            foreach (var child in at.GetChildren()) Walk(child);
        }
        Walk(GetTree().Root);
        if (!_told)
        {
            _told = true;
            foreach (var (mesh, kind) in _game.View.Lane.Meshes)
                for (var i = 0; mesh.Mesh != null && i < mesh.Mesh.GetSurfaceCount(); i++)
                    if (LaneMaterials.Authored(mesh.GetActiveMaterial(i)) is { } mat) GD.Print($"Lane colour {mesh.GetPath()} {i} {mat.ResourceName} {mat.AlbedoColor.R:0.0000} {mat.AlbedoColor.G:0.0000} {mat.AlbedoColor.B:0.0000} {mat.AlbedoColor.A:0.0000}");
            foreach (var piece in all)
            {
                if (piece.SceneFilePath.EndsWith("cinder-lane.glb")) continue;
                GD.Print($"Piece {piece.SceneFilePath} {piece.GlobalPosition} {piece.GlobalRotation.Y:0.00}");
                foreach (var mesh in Hearth.Build.BuildKit.Meshes(piece))
                    for (var i = 0; mesh.Mesh != null && i < mesh.Mesh.GetSurfaceCount(); i++)
                        GD.Print($"Piece tone {piece.SceneFilePath} {(mesh.VisibilityRangeBegin > 0 ? "far" : "near")} {mesh.GetActiveMaterial(i)?.ResourceName} {Tone(mesh, i)}");
            }
        }
        foreach (var lamp in all.Where((l) => l.SceneFilePath.Contains("ceiling-light") || l.SceneFilePath.Contains("pendant") || l.SceneFilePath.Contains("chandelier")))
        {
            foreach (var mesh in Hearth.Build.BuildKit.Meshes(lamp))
            {
                mesh.Layers = s.Name.Contains("-hide") ? 0u : 1u;
                mesh.Transparency = s.Name.Contains("-ghost") ? .7f : 0;
            }
        }
        if (!s.Name.StartsWith("find-")) return s;
        var parts = s.Name.Split('-');
        var stem = string.Join("-", parts.Skip(1).SkipLast(2));
        var found = all.Where((p) => p.SceneFilePath.EndsWith("/" + stem + ".glb")).ToList();
        var n = int.Parse(parts[^2]);
        if (n >= found.Count) { GD.Print($"No {s.Name}: {found.Count}"); return s; }
        return s with { At = found[n].GlobalPosition + new Vector3(0, s.At.Y, 0), Yaw = found[n].GlobalRotation.Y + s.Yaw };
    }

    string? _own;

    /// <summary>Ash's and Cedar's own pieces in a swatch, as build mode would leave them (own-navy-...).</summary>
    void Own(string? finish)
    {
        if (finish == _own) return;
        _own = finish;
        // The running game's own houses, as it last drew them.
        var shells = (System.Collections.Generic.List<Hearth.Core.Building.HouseholdModel>)typeof(Hearth.View.BuiltinDrawing).GetField("_models", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.GetValue(null)!;
        GD.Print($"Own houses {string.Join(" ", shells.Select((m) => m.AdoptedStructureId))}");
        foreach (var piece in shells.SelectMany((shell) => shell.Furniture).Where((p) => p.Builtin != null)) piece.Finish = finish;
        Hearth.View.BuiltinDrawing.ApplyAll(_game.View.Lane, shells.ToList());
        foreach (var piece in shells.SelectMany((shell) => shell.Furniture)) piece.Finish = finish;
        if (finish == null) Hearth.View.BuiltinDrawing.Apply(_game.View.Lane, null); else Hearth.View.BuiltinDrawing.ApplyAll(_game.View.Lane, shells);
        foreach (var piece in shells.SelectMany((shell) => shell.Furniture).Where((p) => p.Builtin is "ash-lamp" or "ash-sofa"))
        {
            GD.Print($"Own {piece.Builtin} {piece.Id} finish {piece.Finish} at {piece.Position}");
            foreach (var (node, _) in Hearth.View.BuiltinDrawing.NodesOf(piece.Id))
                foreach (var mesh in Hearth.Build.BuildKit.Meshes(node))
                    for (var i = 0; mesh.Mesh != null && i < mesh.Mesh.GetSurfaceCount(); i++)
                        GD.Print($"Own part {node.GetPath()} {node.IsVisibleInTree()} {mesh.Name} {i} {mesh.Mesh.SurfaceGetMaterial(i)?.ResourceName} override {mesh.GetSurfaceOverrideMaterial(i)?.ResourceName} {Tone(mesh, i)}");
        }
        foreach (var node in Hearth.Build.BuildKit.Walk(GetTree().Root).OfType<Node3D>().Where((n) => n.Name.ToString().StartsWith("ash_lamp") || n.Name.ToString().StartsWith("ash_stand")))
            GD.Print($"Own node {node.GetPath()} {node.IsVisibleInTree()} {node.GlobalPosition}");
    }

    /// <summary>Everything drawn by Ash's bed side.</summary>
    void Near()
    {
        var at = new Vector3(12.42f, 1, 5.24f);
        foreach (var mesh in Hearth.Build.BuildKit.Walk(GetTree().Root).OfType<MeshInstance3D>())
        {
            if (mesh.Mesh == null || !mesh.IsVisibleInTree()) continue;
            var box = LaneIndex.WorldBox(mesh);
            if (box.Size.Length() > 3 || !box.Grow(.1f).HasPoint(at)) continue;
            GD.Print($"Near {mesh.GetPath()} layers {mesh.Layers} {string.Join(" ", Enumerable.Range(0, mesh.Mesh.GetSurfaceCount()).Select((i) => $"{mesh.GetActiveMaterial(i)?.ResourceName}{Tone(mesh, i)}"))}");
        }
    }

    Node3D? _row;

    /// <summary>The pieces a row stop names, side by side, all turned to the camera.</summary>
    void Row(Stop s)
    {
        Own(s.Name.StartsWith("own-") ? s.Name.Split('-')[1] : null);
        _row?.Free();
        if (s.Name.StartsWith("own-")) Near();
        _row = null;
        if (!s.Name.StartsWith("row-")) return;
        AddChild(_row = new Node3D { Position = new Vector3(s.At.X, s.Name.StartsWith("row-in-") ? .34f : 0, s.At.Z), Rotation = new Vector3(0, s.Yaw, 0) });
        var made = s.Note.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select((text) =>
        {
            var parts = text.Split('@');
            var turned = new Node3D();
            if (parts[0] == "plate")
            {
                // (A plain block in the very colour of the swatch's button.)
                var plain = new StandardMaterial3D { AlbedoColor = Color.FromHtml(Hearth.Core.Building.Swatches.Of(parts[2])!.Hex), Roughness = .7f };
                turned.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(.6f, .6f, .6f), Material = plain }, RotationDegrees = new Vector3(0, float.Parse(parts[1]), 0) });
                return turned;
            }
            var piece = Hearth.Build.BuildKit.Shared.Make(parts[0]) ?? throw new System.InvalidOperationException(parts[0]);
            if (parts.Length > 2) { if (parts.Length > 3) Hearth.Build.HouseholdView.TintPiece(piece, parts[2]); else Hearth.Build.HouseholdView.TintProp(piece, parts[2]); }
            if (parts.Length > 1) piece.RotateY(Mathf.DegToRad(float.Parse(parts[1])));
            turned.AddChild(piece);
            return turned;
        }).ToList();
        if (made.Count == 0) return;
        var boxes = made.Select(Hearth.Build.HouseholdView.LocalBox).ToList();
        var wide = boxes.Sum((b) => b.Size.X) + .25f * (made.Count - 1);
        var x = -wide / 2;
        for (var i = 0; i < made.Count; i++)
        {
            made[i].Position = new Vector3(x - boxes[i].Position.X, .01f - boxes[i].Position.Y, 0);
            x += boxes[i].Size.X + .25f;
            _row.AddChild(made[i]);
        }
        if (s.Distance <= 0) _game.Camera.TargetDistance = System.Math.Max(1.6f, wide * .85f + .5f);
    }

    // PaintOriginal puts the room finish on a child of the imported lining.
    // Sample that material at the patch centre, independently of the rendered light.
    double PaintLuma(string name, Vector2 pixel)
    {
        if (!_game.View.Lane.Structures.TryGetValue(name[..^5] + "-house", out var house) ||
            GetViewport().GetCamera3D() is not { } camera) return 255;
        var origin = camera.ProjectRayOrigin(pixel);
        var end = origin + camera.ProjectRayNormal(pixel) * 60;
        foreach (var wall in house.Walls)
        {
            if (!wall.Name.ToString().EndsWith("_inside") || !wall.IsVisibleInTree() ||
                !LaneIndex.WorldBox(wall).Grow(.01f).IntersectsSegment(origin, end)) continue;
            foreach (var mesh in wall.GetChildren().OfType<MeshInstance3D>().Append(wall))
            {
                if (!mesh.IsVisibleInTree() || mesh.Mesh == null ||
                    !LaneIndex.WorldBox(mesh).Grow(.01f).IntersectsSegment(origin, end)) continue;
                var mat = mesh.GetActiveMaterial(0);
                Color colour;
                if (mat is BaseMaterial3D paint) colour = paint.AlbedoColor;
                else if (mat is ShaderMaterial finish && finish.GetShaderParameter("a").VariantType == Variant.Type.Color)
                    colour = finish.GetShaderParameter("a").AsColor();
                else continue;
                return 255 * (.2126 * colour.R + .7152 * colour.G + .0722 * colour.B);
            }
        }
        return 255;
    }

    // Clear patches of the shaded west wall in the fixed 1080p noon views.
    // Use screen-space luma (0–255) so the report can be checked against the PNG.
    void CheckWallShade(string name, Image? image)
    {
        var (x0, y0, x1, y1) = name switch
        {
            "ash-play" => (390, 138, 466, 210),
            "birch-play" => (149, 143, 226, 198),
            "cedar-play" => (466, 129, 520, 213),
            "maple-play" => (320, 146, 440, 222),
            "willow-play" => (286, 144, 354, 218),
            "moss-play" => (364, 140, 444, 216),
            "orchard-play" => (322, 138, 446, 206),
            _ => (0, 0, 0, 0),
        };
        if (x1 == 0) return;
        if (image == null || image.IsEmpty())
        {
            GD.PushError($"{name} daylight capture missing");
            _pictureFailed = true;
            return;
        }
        var h = image.GetHeight();
        int X(int x) => image.GetWidth() / 2 + (x - 960) * h / 1080;
        int Y(int y) => y * h / 1080;
        int left = X(x0), right = X(x1), top = Y(y0), bottom = Y(y1);
        if (left < 0 || right <= left || bottom <= top)
        {
            GD.PushError($"{name} daylight check needs a landscape view (use 1920x1080)");
            _pictureFailed = true;
            return;
        }
        double sum = 0;
        for (int y = top; y < bottom; ++y)
        for (int x = left; x < right; ++x)
        {
            var c = image.GetPixel(x, y);
            sum += .2126 * c.R + .7152 * c.G + .0722 * c.B;
        }
        var luma = 255 * sum / ((right - left) * (bottom - top));
        _rows[^1]!["wall_luma"] = Math.Round(luma, 2);
        Print($"{name} noon wall luma {luma:F2}/255");
        // The unlit Maple patch measured 8–15. Even dark Moss wallpaper was above 80.
        var paint = PaintLuma(name, new((left + right) / 2f, (top + bottom) / 2f));
        var minimum = Math.Clamp(paint * .24, 18, 45);
        _rows[^1]!["wall_paint_luma"] = Math.Round(paint, 2);
        if (luma < minimum)
        {
            GD.PushError($"{name} noon wall too dark ({luma:F2} < {minimum:F2})");
            _pictureFailed = true;
        }
    }

    const float PlayPitch = 50 * MathF.PI / 180;
    static readonly Stop[] LooksStops =
    [
        .. Asked(),
        new("morning", new(10, 1, 8), 0, PlayPitch, 11, 9.4f, WeatherKind.Clear, Cast.Sim, "Ash on the first morning"),
        new("ash-rain", new(7, 1.25f, 5.8f), 1.3f, PlayPitch, 6.2f, 11, WeatherKind.Rain, Cast.Kitchen, "Ash in rain"),
        new("ash-sun", new(7, 1.25f, 5.8f), 1.3f, PlayPitch, 6.2f, 11, WeatherKind.Clear, Cast.Kitchen, "Ash in sun"),
        new("ash-dusk", new(7, 1.25f, 5.8f), 1.3f, PlayPitch, 6.2f, 19, WeatherKind.Clear, Cast.Kitchen, "Ash at dusk"),
        new("ash-night", new(7, 1.25f, 5.8f), 1.3f, PlayPitch, 6.2f, 23, WeatherKind.Clear, Cast.Kitchen, "Ash at night"),
        new("ash-rain-talk", new(7, 1.53f, 5.8f), 1.3f, 0.16f, 2.9f, 11, WeatherKind.Rain, Cast.Kitchen, "Ash in rain"),
        new("ash-sun-talk", new(7, 1.53f, 5.8f), 1.3f, 0.16f, 2.9f, 11, WeatherKind.Clear, Cast.Kitchen, "Ash in sun"),
        new("ash-dusk-talk", new(7, 1.53f, 5.8f), 1.3f, 0.16f, 2.9f, 19, WeatherKind.Clear, Cast.Kitchen, "Ash at dusk"),
        new("ash-night-talk", new(7, 1.53f, 5.8f), 1.3f, 0.16f, 2.9f, 23, WeatherKind.Clear, Cast.Kitchen, "Ash at night"),
        new("walking", new(22, 1, -6), 0.32f, PlayPitch, 6.2f, 12, WeatherKind.Clear, Cast.Wardrobe, "twelve moving"),
        new("ash-play", new(11.72f, 1.39f, 4.08f), 1.09f, 0.54f, 5.8f, 12, WeatherKind.Clear, Cast.Sim, "Ash noon shade, cut walls"),
        new("birch-play", new(-10.28f, 1.39f, 4.08f), 1.09f, 0.54f, 5.8f, 12, WeatherKind.Clear, Cast.Sim, "Birch noon shade, cut walls"),
        new("cedar-play", new(-26.28f, 1.39f, 5.08f), 1.09f, 0.54f, 5.8f, 12, WeatherKind.Clear, Cast.Sim, "Cedar noon shade, cut walls"),
        new("maple-play", new(11.72f, 1.39f, -22.92f), 1.09f, 0.54f, 5.8f, 12, WeatherKind.Clear, Cast.Sim, "Maple noon shade, cut walls"),
        new("willow-play", new(-10.28f, 1.39f, -22.92f), 1.09f, 0.54f, 5.8f, 12, WeatherKind.Clear, Cast.Sim, "Willow noon shade, cut walls"),
        new("moss-play", new(-26.28f, 1.39f, -21.92f), 1.09f, 0.54f, 5.8f, 12, WeatherKind.Clear, Cast.Sim, "Moss noon shade, cut walls"),
        new("orchard-play", new(27.72f, 1.39f, -21.92f), 1.09f, 0.54f, 5.8f, 12, WeatherKind.Clear, Cast.Sim, "Orchard noon shade, cut walls"),
        new("twelve", new(22, 1, -6), 0.32f, PlayPitch, 6.2f, 12, WeatherKind.Clear, Cast.Wardrobe, "twelve standing, 50 degrees down"),
        new("day-talk", new(22, 1.15f, -6), 0.32f, 0.16f, 2.9f, 12, WeatherKind.Clear, Cast.Wardrobe, "noon"),
        new("dusk", new(22, 1, -6), 0.32f, PlayPitch, 6.2f, 18.75f, WeatherKind.Clear, Cast.Wardrobe, "evening"),
        new("dusk-talk", new(22, 1.15f, -6), 0.32f, 0.16f, 2.9f, 18.75f, WeatherKind.Clear, Cast.Wardrobe, "evening"),
        new("shower", new(22, 1, -6), 0.32f, PlayPitch, 6.2f, 15, WeatherKind.Rain, Cast.Wardrobe, "rain"),
        new("shower-talk", new(22, 1.15f, -6), 0.32f, 0.16f, 2.9f, 15, WeatherKind.Rain, Cast.Wardrobe, "rain"),
        new("kitchen", new(7, 1.25f, 5.8f), 1.3f, PlayPitch, 6.2f, 12, WeatherKind.Clear, Cast.Kitchen, "Ash kitchen"),
        new("kitchen-talk", new(7, 1.53f, 5.8f), 1.3f, 0.16f, 2.9f, 12, WeatherKind.Clear, Cast.Kitchen, "Ash kitchen"),
        new("lamp", new(7, 1.25f, 5.8f), 1.3f, PlayPitch, 6.2f, 21, WeatherKind.Clear, Cast.Kitchen, "Ash after dark"),
        new("lamp-talk", new(7, 1.53f, 5.8f), 1.3f, 0.16f, 2.9f, 21, WeatherKind.Clear, Cast.Kitchen, "Ash after dark"),
        new("pane-noon", new(12.48f, 1.38f, 3.55f), 0.14f, 0.18f, 3, 12, WeatherKind.Clear, Cast.All, "Ash bedside lamp in the window"),
        new("pane-dusk", new(12.48f, 1.38f, 3.55f), 0.14f, 0.18f, 3, 19, WeatherKind.Clear, Cast.All, "Ash bedroom at dusk"),
        new("pane-night", new(12.48f, 1.38f, 3.55f), 0.14f, 0.18f, 3, 21, WeatherKind.Clear, Cast.All, "Ash bedroom at night"),
        new("pane-birch", new(-13.8f, 1.25f, 11.6f), -2.86f, 0.10f, 2.4f, 21, WeatherKind.Clear, Cast.All, "Birch sitting room at night"),
        new("ash-overhead-rain", new(10, 1.2f, 8), -2.9f, 1.02f, 16, 11, WeatherKind.Rain, Cast.Sim, "Ash in rain from the reference camera"),
    ];

    // Before the session opens. The story generator isn't required to exercise
    // its wardrobe path: draw complete people into the real first-morning homes.
    public static void DrawCast(World world, int seed)
    {
        var next = new RngStream(seed).Next;
        for (int i = 0; i < world.Agents.Count; i++)
        {
            var a = world.Agents[i];
            var look = LookRandom.RandomLook(LookData.CATALOGUE, next);
            PlayWardrobe.Arriving(world.Agents.Take(i), look, Aging.YearsOf(a), next);
            LookApply.SetLook(a, look);
        }
    }

    static Stop[] FirstMorning(SimSnapshot sim) => sim.Agents.Select(a =>
        new Stop("home-" + a.Id, new((float)a.X, 1.14f, (float)a.Z), a.Id switch
            { "adele" => 2.9f, "ren" => -1.6f, _ => (float)a.Yaw + 0.24f }, 0.35f,
            2.9f, 9.4f, WeatherKind.Clear, Cast.Sim, a.Id)).ToArray();

    static readonly (string Hair, int Age, string Frame)[] Models =
    [
        ("waves", 31, "feminine"), ("sidepart", 36, "masculine"), ("bob", 6, "feminine"),
        ("curls", 23, "feminine"), ("crop", 72, "masculine"), ("pony", 16, "feminine"),
        ("tie", 42, "feminine"), ("buzz", 27, "masculine"), ("bald", 68, "masculine"),
        ("crop", 9, "masculine"), ("long", 26, "feminine"), ("curls", 32, "masculine"),
    ];

    readonly Appearance[] _looks = new Appearance[Models.Length];
    readonly bool _tones = OS.GetCmdlineUserArgs().Contains("--bench-tones");
    SimSnapshot DressRehearsal(SimSnapshot sim, Cast cast)
    {
        if (sim.Agents.Count == 0) return _cast;
        var room = cast == Cast.Kitchen;
        float turn = Now?.Yaw ?? 0.32f;
        bool close = Now?.Distance < 4;
        for (int i = 0; i < Models.Length; i++)
        {
            var original = sim.Agents[i % sim.Agents.Count];
            var (hair, age, frame) = Models[i];
            if (_looks[i] == null)
            {
                var look = Appearance.FromRender(original.Appearance.ToRender());
                look.Frame = frame;
                look.Hair = hair;
                if (age >= 65) look.HairColor = "#b6aea2";
                if (i == 3 || i == 11) { look.Skin = "#84482e"; look.HairColor = "#241917"; }
                PlayWardrobe.Collection[i].Dress(look);
                if (_tones && i is 6 or 7)
                {
                    look = Appearance.FromRender(sim.Agents[0].Appearance.ToRender());
                    look.Hair = "tie";
                    look.HairColor = "#231c1a";
                    look.Skin = i == 6 ? "#3a2418" : "#f6d7c3";
                }
                if (age < 18) look = YoungLook.Apply(look, age);
                _looks[i] = look;
            }
            double side = (i % 6 - 2.5) * 0.93 + (i < 6 ? -0.17 : 0.17);
            double front = i < 6 ? 0.86 : -0.86;
            bool moving = Now?.Name == "walking";
            double yaw = turn + (i % 2 == 0 ? 0.47 : -0.48);
            if (moving)
            {
                double stride = _clock * 1.36 + 0.36 * i;
                side += 0.48 * Math.Sin(stride);
                front += 0.6 * Math.Cos(stride);
                yaw = turn + Math.Atan2(0.48 * Math.Cos(stride), -0.6 * Math.Sin(stride));
            }
            if (close || room)
            {
                int j = (i + (Now?.Hour > 16 && !Now.Name.StartsWith("ash-") ? 6 : 0)) % 12;
                side = (j % 3 - 1) * 1.07 + (j < 3 ? -0.2 : 0.31);
                front = j < 3 ? 0.26 : j < 6 ? -0.65 : -15;
            }
            if (_tones)
            {
                front = i is 6 or 7 ? 0.18 : -15;
                side = i == 6 ? -0.55 : 0.55;
                yaw = turn;
            }
            _cast.Agents.Add(original with
            {
                // A named resident would also bring their individual sculpt.
                Id = !_tones && i < sim.Agents.Count ? original.Id : $"study-{i}", Appearance = _looks[i],
                LifeStage = age < 13 ? "child" : age < 18 ? "teen" : age >= 65 ? "elder" : "adult",
                X = (room ? 7 : 22) + side * Math.Cos(turn) + front * Math.Sin(turn),
                Z = (room ? 5.8 : -6) - side * Math.Sin(turn) + front * Math.Cos(turn),
                Yaw = yaw, Story = 0, Action = moving ? "go" : null, ObjectId = null, PartnerId = null,
                Clip = null, Posture = moving ? "go" : null, Stage = null, Verb = null, Attention = null, Speaking = false,
                HandsObjectId = null, HandsClip = null, Held = null, ReactKind = null, TalkLine = "",
            });
        }
        return _cast;
    }
}

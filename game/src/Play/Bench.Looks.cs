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
        new("parlor-day", new(8.45f,1.13f,10.35f), 3.34f, 0.75f, 6.4f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("seated-day", new(7.1f,1.02f,11f), 3.54f, 0.31f, 2.6f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("supper-day", new(10.22f,1.16f,10.35f), 3.92f, 0.46f, 2.95f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("beds-day", new(12.6f,1.07f,4.24f), 0.26f, 0.96f, 4.1f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("watch-day-off", new(6.58f,1.02f,8.72f), 0.24f, 0.26f, 1.9f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("side-day-off", new(6.92f,1.04f,9.85f), 1.37f, 0.45f, 3.55f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("watch-day-on", new(6.58f,1.02f,8.72f), 0.24f, 0.26f, 1.9f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("side-day-on", new(6.92f,1.04f,9.85f), 1.37f, 0.45f, 3.55f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("parlor-night", new(8.45f,1.13f,10.35f), 3.34f, 0.75f, 6.4f, 21, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("seated-night", new(7.1f,1.02f,11f), 3.54f, 0.31f, 2.6f, 21, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("supper-night", new(10.22f,1.16f,10.35f), 3.92f, 0.46f, 2.95f, 21, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("beds-night", new(12.6f,1.07f,4.24f), 0.26f, 0.96f, 4.1f, 21, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("watch-night-off", new(6.58f,1.02f,8.72f), 0.24f, 0.26f, 1.9f, 21, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("side-night-off", new(6.92f,1.04f,9.85f), 1.37f, 0.45f, 3.55f, 21, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("watch-night-on", new(6.58f,1.02f,8.72f), 0.24f, 0.26f, 1.9f, 21, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("side-night-on", new(6.92f,1.04f,9.85f), 1.37f, 0.45f, 3.55f, 21, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("group-0-near", new(0f,1.15f,0f), 0.18f, 0.44f, 5.6f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("group-0-far", new(0f,1.15f,0f), 0.18f, 0.44f, 14.1f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("group-1-near", new(0f,1.15f,0f), 0.18f, 0.44f, 5.6f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("group-1-far", new(0f,1.15f,0f), 0.18f, 0.44f, 14.1f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("group-2-near", new(0f,1.15f,0f), 0.18f, 0.44f, 3.7f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("group-2-far", new(0f,1.15f,0f), 0.18f, 0.44f, 14.1f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("group-3-near", new(0f,1.15f,0f), 0.18f, 0.44f, 3.6f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("group-3-far", new(0f,1.15f,0f), 0.18f, 0.44f, 14.1f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("group-4-near", new(0f,1.15f,0f), 0.18f, 0.44f, 2.7f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("group-4-far", new(0f,1.15f,0f), 0.18f, 0.44f, 14.1f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("group-5-near", new(0f,1.15f,0f), 0.18f, 0.44f, 4.8f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("group-5-far", new(0f,1.15f,0f), 0.18f, 0.44f, 14.1f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("group-6-near", new(0f,1.15f,0f), 0.18f, 0.56f, 5.1f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("group-6-far", new(0f,1.15f,0f), 0.18f, 0.56f, 14.1f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("group-7-near", new(0f,1.15f,0f), 0.18f, 0.56f, 3.65f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("group-7-far", new(0f,1.15f,0f), 0.18f, 0.56f, 14.1f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("group-8-near", new(0f,1.15f,0f), 0.18f, 0.44f, 3.9f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("group-8-far", new(0f,1.15f,0f), 0.18f, 0.44f, 14.1f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("group-9-near", new(0f,1.15f,0f), 0.18f, 0.44f, 3.4f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("group-9-far", new(0f,1.15f,0f), 0.18f, 0.44f, 14.1f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("group-10-near", new(0f,1.15f,0f), 0.18f, 0.44f, 2.65f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("sets-10-near-day-off", new(0f,1.18f,0f), 0.14f, 0.24f, 2.65f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("sets-10-near-day-on", new(0f,1.18f,0f), 0.14f, 0.24f, 2.65f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("sets-10-near-night-off", new(0f,1.18f,0f), 0.14f, 0.24f, 2.65f, 21, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("sets-10-near-night-on", new(0f,1.18f,0f), 0.14f, 0.24f, 2.65f, 21, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("group-10-far", new(0f,1.15f,0f), 0.18f, 0.44f, 14.1f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("sets-10-far-day-off", new(0f,1.18f,0f), 0.14f, 0.24f, 14.1f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("sets-10-far-day-on", new(0f,1.18f,0f), 0.14f, 0.24f, 14.1f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("sets-10-far-night-off", new(0f,1.18f,0f), 0.14f, 0.24f, 14.1f, 21, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("sets-10-far-night-on", new(0f,1.18f,0f), 0.14f, 0.24f, 14.1f, 21, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("group-11-near", new(0f,1.15f,0f), 0.18f, 0.44f, 4f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("sets-11-near-day-off", new(0f,1.18f,0f), 0.14f, 0.24f, 4f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("sets-11-near-day-on", new(0f,1.18f,0f), 0.14f, 0.24f, 4f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("sets-11-near-night-off", new(0f,1.18f,0f), 0.14f, 0.24f, 4f, 21, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("sets-11-near-night-on", new(0f,1.18f,0f), 0.14f, 0.24f, 4f, 21, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("group-11-far", new(0f,1.15f,0f), 0.18f, 0.44f, 14.1f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("sets-11-far-day-off", new(0f,1.18f,0f), 0.14f, 0.24f, 14.1f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("sets-11-far-day-on", new(0f,1.18f,0f), 0.14f, 0.24f, 14.1f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("sets-11-far-night-off", new(0f,1.18f,0f), 0.14f, 0.24f, 14.1f, 21, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("sets-11-far-night-on", new(0f,1.18f,0f), 0.14f, 0.24f, 14.1f, 21, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("lamp-plain", new(0.21f,1.14f,0f), -0.45f, 0.71f, 3.05f, 21, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("lamp-good", new(0.21f,1.14f,0f), -0.45f, 0.71f, 3.05f, 21, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("lamp-fine", new(0.21f,1.14f,0f), -0.45f, 0.71f, 3.05f, 21, WeatherKind.Clear, Cast.Sim, "Fittings"),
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

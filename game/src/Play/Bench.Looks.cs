using System;
using Godot;
using Hearth.Core.Sim;
using Hearth.Core.Sim.Look;
using Hearth.People;
using Hearth.View;

namespace Hearth.Play;

/// <summary>Opt-in stops only. Snapshots are staged, never written to the world.</summary>
public partial class Bench
{
    // Clear patches of the shaded west wall in the fixed 1080p noon views.
    // Use screen-space luma (0–255) so the report can be checked against the PNG.
    void CheckWallShade(string name, Image? image)
    {
        var (x0, y0, x1, y1) = name switch
        {
            "ash-play" => (390, 138, 466, 210),
            "birch-play" => (149, 143, 226, 198),
            "cedar-play" => (466, 129, 524, 213),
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
        if (luma < 45)
        {
            GD.PushError($"{name} noon wall too dark ({luma:F2} < 45)");
            _pictureFailed = true;
        }
    }

    const float PlayPitch = 50 * MathF.PI / 180;
    static readonly Stop[] LooksStops =
    [
        new("ash-play", new(11.72f, 1.39f, 4.08f), 1.09f, 0.54f, 5.8f, 12, WeatherKind.Clear, Cast.Sim, "Ash noon shade, cut walls"),
        new("birch-play", new(-10.28f, 1.39f, 4.08f), 1.09f, 0.54f, 5.8f, 12, WeatherKind.Clear, Cast.Sim, "Birch noon shade, cut walls"),
        new("cedar-play", new(-26.28f, 1.39f, 5.08f), 1.09f, 0.54f, 5.8f, 12, WeatherKind.Clear, Cast.Sim, "Cedar noon shade, cut walls"),
        new("maple-play", new(11.72f, 1.39f, -22.92f), 1.09f, 0.54f, 5.8f, 12, WeatherKind.Clear, Cast.Sim, "Maple noon shade, cut walls"),
        new("willow-play", new(-10.28f, 1.39f, -22.92f), 1.09f, 0.54f, 5.8f, 12, WeatherKind.Clear, Cast.Sim, "Willow noon shade, cut walls"),
        new("moss-play", new(-26.28f, 1.39f, -21.92f), 1.09f, 0.54f, 5.8f, 12, WeatherKind.Clear, Cast.Sim, "Moss noon shade, cut walls"),
        new("orchard-play", new(27.72f, 1.39f, -21.92f), 1.09f, 0.54f, 5.8f, 12, WeatherKind.Clear, Cast.Sim, "Orchard noon shade, cut walls"),
        new("sink-day", new(7.95f,1.14f,7.52f), 3.63f, 0.55f, 3.25f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("sink-night", new(7.95f,1.14f,7.52f), 3.63f, 0.55f, 3.25f, 21, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("couch", new(7.1f,0.99f,10.98f), 3.4f, 0.34f, 2.42f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("couch-side", new(7.1f,0.99f,10.98f), 4.39f, 0.3f, 2.72f, 21, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("phone", new(8.69f,0.97f,11.65f), 3.63f, 0.37f, 1.64f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("lounge", new(8.5f,1.12f,10.65f), 3.32f, 0.72f, 6.2f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("wide", new(8.5f,1.12f,10.65f), 3.32f, 0.72f, 14.2f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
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
    ];

    static readonly (string Hair, int Age, string Frame)[] Models =
    [
        ("waves", 31, "feminine"), ("sidepart", 36, "masculine"), ("bob", 6, "feminine"),
        ("curls", 23, "feminine"), ("crop", 72, "masculine"), ("pony", 16, "feminine"),
        ("tie", 42, "feminine"), ("buzz", 27, "masculine"), ("bald", 68, "masculine"),
        ("crop", 9, "masculine"), ("long", 26, "feminine"), ("curls", 32, "masculine"),
    ];

    readonly Appearance[] _looks = new Appearance[Models.Length];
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
                if (age < 18) look = YoungLook.Apply(look, age);
                _looks[i] = look;
            }
            double side = (i % 6 - 2.5) * 0.93 + (i < 6 ? -0.17 : 0.17);
            double front = i < 6 ? 0.86 : -0.86;
            if (close || room)
            {
                int j = (i + (Now?.Hour > 16 ? 6 : 0)) % 12;
                side = (j % 3 - 1) * 1.07 + (j < 3 ? -0.2 : 0.31);
                front = j < 3 ? 0.26 : j < 6 ? -0.65 : -15;
            }
            _cast.Agents.Add(original with
            {
                Id = i < sim.Agents.Count ? original.Id : $"study-{i}", Appearance = _looks[i],
                LifeStage = age < 13 ? "child" : age < 18 ? "teen" : age >= 65 ? "elder" : "adult",
                X = (room ? 7 : 22) + side * Math.Cos(turn) + front * Math.Sin(turn),
                Z = (room ? 5.8 : -6) - side * Math.Sin(turn) + front * Math.Cos(turn),
                Yaw = turn + (i % 2 == 0 ? 0.47 : -0.48), Story = 0, Action = null, ObjectId = null, PartnerId = null,
                Clip = null, Posture = null, Stage = null, Verb = null, Attention = null, Speaking = false,
                HandsObjectId = null, HandsClip = null, Held = null, ReactKind = null, TalkLine = "",
            });
        }
        return _cast;
    }
}

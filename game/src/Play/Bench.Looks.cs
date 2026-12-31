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
    // The clear strip of plaster between the two windows, above the sideboard.
    // Use screen-space luma (0–255) so the report can be checked against the PNG.
    void CheckMapleShade(Image? image)
    {
        if (image == null || image.IsEmpty())
        {
            GD.PushError("Maple daylight capture missing");
            _pictureFailed = true;
            return;
        }
        var h = image.GetHeight();
        int X(int x) => image.GetWidth() / 2 + (x - 960) * h / 1080;
        int Y(int y) => y * h / 1080;
        int left = X(320), right = X(440), top = Y(146), bottom = Y(222);
        if (left < 0 || right <= left || bottom <= top)
        {
            GD.PushError("Maple daylight check needs a landscape view (use 1920x1080)");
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
        Print($"Maple noon wall luma {luma:F2}/255");
        // The lit reference measured 99. With only direct light this fell to 8.
        if (luma < 45)
        {
            GD.PushError($"Maple noon wall too dark ({luma:F2} < 45)");
            _pictureFailed = true;
        }
    }

    const float PlayPitch = 50 * MathF.PI / 180;
    static readonly Stop[] LooksStops =
    [
        new("maple-play", new(11.72f, 1.39f, -22.92f), 1.09f, 0.54f, 5.8f, 12, WeatherKind.Clear, Cast.Sim, "Maple noon shade, cut walls"),
        new("fridge-near", new(8.44f,1.19f,6.32f), 3.3f, 0.35f, 2.42f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("washer-near", new(4.59f,0.85f,5.45f), 1.24f, 0.29f, 1.75f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("dryer-near", new(4.59f,0.85f,6.15f), 1.26f, 0.3f, 1.85f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("sink-day", new(7.95f,1.14f,7.52f), 3.63f, 0.55f, 3.25f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("sink-night", new(7.95f,1.14f,7.52f), 3.63f, 0.55f, 3.25f, 21, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("sink-far", new(7.95f,1.14f,7.52f), 3.63f, 0.79f, 14.5f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("basin", new(15.07f,0.9f,11.39f), -2.33f, 0.44f, 2.95f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("maple-near", new(11.72f,1.39f,-22.92f), 1.14f, 0.38f, 3.05f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("oak", new(13.2f,1.23f,-23.25f), 1.4f, 0.52f, 5.4f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("build-facade", new(-1.4f,1.28f,-3f), 3.02f, 0.24f, 5.8f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("build-flight", new(0f,1.3f,2.26f), 2.8f, 0.47f, 5.25f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("double-near", new(-2.46f,0.92f,-0.1f), 3.48f, 0.48f, 3.63f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("double-far", new(-2.46f,0.92f,-0.1f), 3.48f, 0.68f, 14.5f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("pan", new(0.12f,1.05f,-0.14f), 3.55f, 0.58f, 2.63f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("larder", new(1.48f,1.15f,-0.14f), 3.36f, 0.36f, 2.9f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("counter-back", new(2.88f,0.85f,-0.1f), 0.31f, 0.48f, 2.68f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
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

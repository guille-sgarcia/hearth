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
    const float PlayPitch = 50 * MathF.PI / 180;
    static readonly Stop[] LooksStops =
    [
        new("laundry-play", new(4.65f,1.04f,5.35f), 1.26f, 0.64f, 6.2f, 12, WeatherKind.Clear, Cast.Sim, "Ash fittings"),
        new("laundry-near", new(4.65f,1.04f,5.35f), 1.26f, 0.44f, 3.7f, 12, WeatherKind.Clear, Cast.Sim, "Ash fittings"),
        new("laundry-night", new(4.65f,1.04f,5.35f), 1.26f, 0.5f, 5.4f, 21, WeatherKind.Clear, Cast.Sim, "Ash fittings"),
        new("laundry-far", new(4.65f,1.04f,5.35f), 1.26f, 0.79f, 14.5f, 12, WeatherKind.Clear, Cast.Sim, "Ash fittings"),
        new("fridge-play", new(5.15f,1.24f,4.15f), 1.31f, 0.64f, 6.2f, 12, WeatherKind.Clear, Cast.Sim, "Ash fittings"),
        new("fridge-near", new(5.15f,1.24f,4.15f), 1.31f, 0.44f, 2.85f, 12, WeatherKind.Clear, Cast.Sim, "Ash fittings"),
        new("fridge-night", new(5.15f,1.24f,4.15f), 1.31f, 0.5f, 5.4f, 21, WeatherKind.Clear, Cast.Sim, "Ash fittings"),
        new("fridge-far", new(5.15f,1.24f,4.15f), 1.31f, 0.79f, 14.5f, 12, WeatherKind.Clear, Cast.Sim, "Ash fittings"),
        new("cook-play", new(7.95f,1.02f,3.61f), 0.26f, 0.64f, 6.2f, 12, WeatherKind.Clear, Cast.Sim, "Ash fittings"),
        new("cook-near", new(7.95f,1.02f,3.61f), 0.26f, 0.44f, 3.25f, 12, WeatherKind.Clear, Cast.Sim, "Ash fittings"),
        new("cook-night", new(7.95f,1.02f,3.61f), 0.26f, 0.5f, 5.4f, 21, WeatherKind.Clear, Cast.Sim, "Ash fittings"),
        new("cook-far", new(7.95f,1.02f,3.61f), 0.26f, 0.79f, 14.5f, 12, WeatherKind.Clear, Cast.Sim, "Ash fittings"),
        new("counter-play", new(6.83f,0.84f,7.585f), 2.83f, 0.64f, 6.2f, 12, WeatherKind.Clear, Cast.Sim, "Ash fittings"),
        new("counter-near", new(6.83f,0.84f,7.585f), 2.83f, 0.44f, 2.56f, 12, WeatherKind.Clear, Cast.Sim, "Ash fittings"),
        new("counter-night", new(6.83f,0.84f,7.585f), 2.83f, 0.5f, 5.4f, 21, WeatherKind.Clear, Cast.Sim, "Ash fittings"),
        new("counter-far", new(6.83f,0.84f,7.585f), 2.83f, 0.79f, 14.5f, 12, WeatherKind.Clear, Cast.Sim, "Ash fittings"),
        new("bath-play", new(14.73f,1.06f,10.7f), -2.11f, 0.64f, 6.2f, 12, WeatherKind.Clear, Cast.Sim, "Ash fittings"),
        new("bath-near", new(14.73f,1.06f,10.7f), -2.11f, 0.44f, 4.45f, 12, WeatherKind.Clear, Cast.Sim, "Ash fittings"),
        new("bath-night", new(14.73f,1.06f,10.7f), -2.11f, 0.5f, 5.4f, 21, WeatherKind.Clear, Cast.Sim, "Ash fittings"),
        new("bath-far", new(14.73f,1.06f,10.7f), -2.11f, 0.79f, 14.5f, 12, WeatherKind.Clear, Cast.Sim, "Ash fittings"),
        new("basin-play", new(15.07f,0.9f,11.39f), -2.33f, 0.64f, 6.2f, 12, WeatherKind.Clear, Cast.Sim, "Ash fittings"),
        new("basin-near", new(15.07f,0.9f,11.39f), -2.33f, 0.44f, 2.95f, 12, WeatherKind.Clear, Cast.Sim, "Ash fittings"),
        new("basin-night", new(15.07f,0.9f,11.39f), -2.33f, 0.5f, 5.4f, 21, WeatherKind.Clear, Cast.Sim, "Ash fittings"),
        new("basin-far", new(15.07f,0.9f,11.39f), -2.33f, 0.79f, 14.5f, 12, WeatherKind.Clear, Cast.Sim, "Ash fittings"),
        new("tub-play", new(14.15f,0.81f,8.86f), 0.46f, 0.64f, 6.2f, 12, WeatherKind.Clear, Cast.Sim, "Ash fittings"),
        new("tub-near", new(14.15f,0.81f,8.86f), 0.46f, 0.44f, 2.75f, 12, WeatherKind.Clear, Cast.Sim, "Ash fittings"),
        new("tub-night", new(14.15f,0.81f,8.86f), 0.46f, 0.5f, 5.4f, 21, WeatherKind.Clear, Cast.Sim, "Ash fittings"),
        new("tub-far", new(14.15f,0.81f,8.86f), 0.46f, 0.79f, 14.5f, 12, WeatherKind.Clear, Cast.Sim, "Ash fittings"),
        new("lane0", new(4.65f,1.04f,5.35f), 1.26f, 0.64f, 10.00f, 12, WeatherKind.Clear, Cast.Sim, "Ash transition"),
        new("lane1", new(4.65f,1.04f,5.35f), 1.26f, 0.64f, 10.25f, 12, WeatherKind.Clear, Cast.Sim, "Ash transition"),
        new("lane2", new(4.65f,1.04f,5.35f), 1.26f, 0.64f, 10.50f, 12, WeatherKind.Clear, Cast.Sim, "Ash transition"),
        new("lane3", new(4.65f,1.04f,5.35f), 1.26f, 0.64f, 10.75f, 12, WeatherKind.Clear, Cast.Sim, "Ash transition"),
        new("lane4", new(4.65f,1.04f,5.35f), 1.26f, 0.64f, 11.00f, 12, WeatherKind.Clear, Cast.Sim, "Ash transition"),
        new("lane5", new(4.65f,1.04f,5.35f), 1.26f, 0.64f, 11.25f, 12, WeatherKind.Clear, Cast.Sim, "Ash transition"),
        new("lane6", new(4.65f,1.04f,5.35f), 1.26f, 0.64f, 11.50f, 12, WeatherKind.Clear, Cast.Sim, "Ash transition"),
        new("lane7", new(4.65f,1.04f,5.35f), 1.26f, 0.64f, 11.75f, 12, WeatherKind.Clear, Cast.Sim, "Ash transition"),
        new("lane8", new(4.65f,1.04f,5.35f), 1.26f, 0.64f, 12.00f, 12, WeatherKind.Clear, Cast.Sim, "Ash transition"),
        new("lane9", new(4.65f,1.04f,5.35f), 1.26f, 0.64f, 12.25f, 12, WeatherKind.Clear, Cast.Sim, "Ash transition"),
        new("lane10", new(4.65f,1.04f,5.35f), 1.26f, 0.64f, 12.50f, 12, WeatherKind.Clear, Cast.Sim, "Ash transition"),
        new("lane11", new(4.65f,1.04f,5.35f), 1.26f, 0.64f, 12.75f, 12, WeatherKind.Clear, Cast.Sim, "Ash transition"),
        new("lane12", new(4.65f,1.04f,5.35f), 1.26f, 0.64f, 13.00f, 12, WeatherKind.Clear, Cast.Sim, "Ash transition"),
        new("lane13", new(4.65f,1.04f,5.35f), 1.26f, 0.64f, 13.25f, 12, WeatherKind.Clear, Cast.Sim, "Ash transition"),
        new("lane14", new(4.65f,1.04f,5.35f), 1.26f, 0.64f, 13.50f, 12, WeatherKind.Clear, Cast.Sim, "Ash transition"),
        new("lane15", new(4.65f,1.04f,5.35f), 1.26f, 0.64f, 13.75f, 12, WeatherKind.Clear, Cast.Sim, "Ash transition"),
        new("lane16", new(4.65f,1.04f,5.35f), 1.26f, 0.64f, 14.00f, 12, WeatherKind.Clear, Cast.Sim, "Ash transition"),
        new("adopt0", new(4.65f,1.04f,5.35f), 1.26f, 0.64f, 10.00f, 12, WeatherKind.Clear, Cast.Sim, "Ash transition"),
        new("adopt1", new(4.65f,1.04f,5.35f), 1.26f, 0.64f, 10.25f, 12, WeatherKind.Clear, Cast.Sim, "Ash transition"),
        new("adopt2", new(4.65f,1.04f,5.35f), 1.26f, 0.64f, 10.50f, 12, WeatherKind.Clear, Cast.Sim, "Ash transition"),
        new("adopt3", new(4.65f,1.04f,5.35f), 1.26f, 0.64f, 10.75f, 12, WeatherKind.Clear, Cast.Sim, "Ash transition"),
        new("adopt4", new(4.65f,1.04f,5.35f), 1.26f, 0.64f, 11.00f, 12, WeatherKind.Clear, Cast.Sim, "Ash transition"),
        new("adopt5", new(4.65f,1.04f,5.35f), 1.26f, 0.64f, 11.25f, 12, WeatherKind.Clear, Cast.Sim, "Ash transition"),
        new("adopt6", new(4.65f,1.04f,5.35f), 1.26f, 0.64f, 11.50f, 12, WeatherKind.Clear, Cast.Sim, "Ash transition"),
        new("adopt7", new(4.65f,1.04f,5.35f), 1.26f, 0.64f, 11.75f, 12, WeatherKind.Clear, Cast.Sim, "Ash transition"),
        new("adopt8", new(4.65f,1.04f,5.35f), 1.26f, 0.64f, 12.00f, 12, WeatherKind.Clear, Cast.Sim, "Ash transition"),
        new("adopt9", new(4.65f,1.04f,5.35f), 1.26f, 0.64f, 12.25f, 12, WeatherKind.Clear, Cast.Sim, "Ash transition"),
        new("adopt10", new(4.65f,1.04f,5.35f), 1.26f, 0.64f, 12.50f, 12, WeatherKind.Clear, Cast.Sim, "Ash transition"),
        new("adopt11", new(4.65f,1.04f,5.35f), 1.26f, 0.64f, 12.75f, 12, WeatherKind.Clear, Cast.Sim, "Ash transition"),
        new("adopt12", new(4.65f,1.04f,5.35f), 1.26f, 0.64f, 13.00f, 12, WeatherKind.Clear, Cast.Sim, "Ash transition"),
        new("adopt13", new(4.65f,1.04f,5.35f), 1.26f, 0.64f, 13.25f, 12, WeatherKind.Clear, Cast.Sim, "Ash transition"),
        new("adopt14", new(4.65f,1.04f,5.35f), 1.26f, 0.64f, 13.50f, 12, WeatherKind.Clear, Cast.Sim, "Ash transition"),
        new("adopt15", new(4.65f,1.04f,5.35f), 1.26f, 0.64f, 13.75f, 12, WeatherKind.Clear, Cast.Sim, "Ash transition"),
        new("adopt16", new(4.65f,1.04f,5.35f), 1.26f, 0.64f, 14.00f, 12, WeatherKind.Clear, Cast.Sim, "Ash transition"),
        new("reload0", new(4.65f,1.04f,5.35f), 1.26f, 0.64f, 10.00f, 12, WeatherKind.Clear, Cast.Sim, "Ash transition"),
        new("reload1", new(4.65f,1.04f,5.35f), 1.26f, 0.64f, 10.25f, 12, WeatherKind.Clear, Cast.Sim, "Ash transition"),
        new("reload2", new(4.65f,1.04f,5.35f), 1.26f, 0.64f, 10.50f, 12, WeatherKind.Clear, Cast.Sim, "Ash transition"),
        new("reload3", new(4.65f,1.04f,5.35f), 1.26f, 0.64f, 10.75f, 12, WeatherKind.Clear, Cast.Sim, "Ash transition"),
        new("reload4", new(4.65f,1.04f,5.35f), 1.26f, 0.64f, 11.00f, 12, WeatherKind.Clear, Cast.Sim, "Ash transition"),
        new("reload5", new(4.65f,1.04f,5.35f), 1.26f, 0.64f, 11.25f, 12, WeatherKind.Clear, Cast.Sim, "Ash transition"),
        new("reload6", new(4.65f,1.04f,5.35f), 1.26f, 0.64f, 11.50f, 12, WeatherKind.Clear, Cast.Sim, "Ash transition"),
        new("reload7", new(4.65f,1.04f,5.35f), 1.26f, 0.64f, 11.75f, 12, WeatherKind.Clear, Cast.Sim, "Ash transition"),
        new("reload8", new(4.65f,1.04f,5.35f), 1.26f, 0.64f, 12.00f, 12, WeatherKind.Clear, Cast.Sim, "Ash transition"),
        new("reload9", new(4.65f,1.04f,5.35f), 1.26f, 0.64f, 12.25f, 12, WeatherKind.Clear, Cast.Sim, "Ash transition"),
        new("reload10", new(4.65f,1.04f,5.35f), 1.26f, 0.64f, 12.50f, 12, WeatherKind.Clear, Cast.Sim, "Ash transition"),
        new("reload11", new(4.65f,1.04f,5.35f), 1.26f, 0.64f, 12.75f, 12, WeatherKind.Clear, Cast.Sim, "Ash transition"),
        new("reload12", new(4.65f,1.04f,5.35f), 1.26f, 0.64f, 13.00f, 12, WeatherKind.Clear, Cast.Sim, "Ash transition"),
        new("reload13", new(4.65f,1.04f,5.35f), 1.26f, 0.64f, 13.25f, 12, WeatherKind.Clear, Cast.Sim, "Ash transition"),
        new("reload14", new(4.65f,1.04f,5.35f), 1.26f, 0.64f, 13.50f, 12, WeatherKind.Clear, Cast.Sim, "Ash transition"),
        new("reload15", new(4.65f,1.04f,5.35f), 1.26f, 0.64f, 13.75f, 12, WeatherKind.Clear, Cast.Sim, "Ash transition"),
        new("reload16", new(4.65f,1.04f,5.35f), 1.26f, 0.64f, 14.00f, 12, WeatherKind.Clear, Cast.Sim, "Ash transition"),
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

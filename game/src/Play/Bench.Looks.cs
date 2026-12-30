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
        new("lane0", new(4.65f,1.04f,5.35f), 1.26f, .64f, 10f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("lane1", new(4.65f,1.04f,5.35f), 1.26f, .64f, 11.5f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("lane2", new(4.65f,1.04f,5.35f), 1.26f, .64f, 12f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("lane3", new(4.65f,1.04f,5.35f), 1.26f, .64f, 12.25f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("lane4", new(4.65f,1.04f,5.35f), 1.26f, .64f, 12.5f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("lane5", new(4.65f,1.04f,5.35f), 1.26f, .64f, 12.75f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("lane6", new(4.65f,1.04f,5.35f), 1.26f, .64f, 13f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("lane7", new(4.65f,1.04f,5.35f), 1.26f, .64f, 13.25f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("lane8", new(4.65f,1.04f,5.35f), 1.26f, .64f, 13.5f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("lane9", new(4.65f,1.04f,5.35f), 1.26f, .64f, 14f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("fridge0", new(5.15f,1.24f,4.15f), 1.31f, .64f, 10f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("fridge1", new(5.15f,1.24f,4.15f), 1.31f, .64f, 11.5f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("fridge2", new(5.15f,1.24f,4.15f), 1.31f, .64f, 12f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("fridge3", new(5.15f,1.24f,4.15f), 1.31f, .64f, 12.25f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("fridge4", new(5.15f,1.24f,4.15f), 1.31f, .64f, 12.5f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("fridge5", new(5.15f,1.24f,4.15f), 1.31f, .64f, 12.75f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("fridge6", new(5.15f,1.24f,4.15f), 1.31f, .64f, 13f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("fridge7", new(5.15f,1.24f,4.15f), 1.31f, .64f, 13.25f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("fridge8", new(5.15f,1.24f,4.15f), 1.31f, .64f, 13.5f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("fridge9", new(5.15f,1.24f,4.15f), 1.31f, .64f, 14f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("books0", new(5.35f,1.21f,8.6f), 0.31f, .64f, 10f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("books1", new(5.35f,1.21f,8.6f), 0.31f, .64f, 11.5f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("books2", new(5.35f,1.21f,8.6f), 0.31f, .64f, 12f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("books3", new(5.35f,1.21f,8.6f), 0.31f, .64f, 12.25f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("books4", new(5.35f,1.21f,8.6f), 0.31f, .64f, 12.5f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("books5", new(5.35f,1.21f,8.6f), 0.31f, .64f, 12.75f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("books6", new(5.35f,1.21f,8.6f), 0.31f, .64f, 13f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("books7", new(5.35f,1.21f,8.6f), 0.31f, .64f, 13.25f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("books8", new(5.35f,1.21f,8.6f), 0.31f, .64f, 13.5f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("books9", new(5.35f,1.21f,8.6f), 0.31f, .64f, 14f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("edit0", new(4.65f,1.04f,5.35f), 1.26f, .64f, 7f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("edit1", new(4.65f,1.04f,5.35f), 1.26f, .64f, 10f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("edit2", new(4.65f,1.04f,5.35f), 1.26f, .64f, 11.5f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("edit3", new(4.65f,1.04f,5.35f), 1.26f, .64f, 13f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("edit4", new(4.65f,1.04f,5.35f), 1.26f, .64f, 14f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("load0", new(4.65f,1.04f,5.35f), 1.26f, .64f, 7f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("load1", new(4.65f,1.04f,5.35f), 1.26f, .64f, 10f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("load2", new(4.65f,1.04f,5.35f), 1.26f, .64f, 11.5f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("load3", new(4.65f,1.04f,5.35f), 1.26f, .64f, 13f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
        new("load4", new(4.65f,1.04f,5.35f), 1.26f, .64f, 14f, 12, WeatherKind.Clear, Cast.Sim, "Fittings"),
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

using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.Core.Sim;
using Hearth.Core.Sim.Look;
using Hearth.People;
using Hearth.View;

namespace Hearth.Play;

/// <summary>
/// <c>--bench-stops=faces</c>: nine people, always the same, from very fair to very dark, women and men, one old, a child and a toddler, each looked at
/// from their own eye level and all from the play camera, by day, at dusk, at night and by a lamp indoors, and by day three quarters on as well (<c>faces-turned-…</c>). They are held in one pose with their eyes
/// open, so a picture from before a change can be laid beside one from after it.
/// </summary>
public partial class Bench
{
    static readonly (string Id, string Frame, string Head, double Age, string Skin, string Eye, string Hair, string HairColour, int Dressed)[] Sitters =
    [
        ("fair-woman", "feminine", "maren", 29, "#f9e2d6", "#6d9ab8", "waves", "#a8482a", 0),
        ("light-man", "masculine", "jonah", 34, "#ecc4a6", "#7f9a7a", "sidepart", "#c79a55", 5),
        ("tan-woman", "feminine", "g2", 26, "#c98f66", "#6b4a2a", "long", "#2a1c17", 10),
        ("brown-man", "masculine", "soren", 41, "#9a6240", "#4a2f1c", "curls", "#1d1512", 8),
        ("dark-woman", "feminine", "tess", 31, "#6b4029", "#3a2417", "curls", "#15100e", 3),
        ("very-dark-man", "masculine", "ren", 37, "#3b2519", "#2c1b12", "buzz", "#100c0b", 1),
        ("old-woman", "feminine", "g4", 78, "#dfb396", "#7a6a50", "bob", "#c9c4bb", 4),
        ("child", "feminine", "mira", 7, "#a86f49", "#4a2f1c", "bob", "#1f1613", 2),
        ("toddler", "masculine", "jonah", 2.4, "#efc9ad", "#6d8ea6", "crop", "#8a5a34", 9),
    ];
    static readonly (string Name, float Hour, bool Room)[] Lights = [("day", 11.5f, false), ("dusk", 18.45f, false), ("night", 23, false), ("lamp", 21.5f, true)];
    static readonly Vector3 Street = new(22, 1, -6), Room = new(6.75f, 1, 5.8f);

    static readonly Stop[] FaceStops = Lights.SelectMany(l => Sitters
        .Select(s => new Stop($"faces-{l.Name}-{s.Id}", l.Room ? Room : Street, 0.32f, 0, 0.78f, l.Hour, WeatherKind.Clear, Cast.Faces, s.Id))
        .Append(new Stop($"faces-{l.Name}-play", l.Room ? Room : Street, 0.32f, PlayPitch, l.Room ? 5.6f : 6.2f, l.Hour, WeatherKind.Clear, Cast.Faces, "all nine from the play camera")))
        .Concat(Sitters.Select(s => new Stop($"faces-turned-{s.Id}", Street, 0.32f, 0, 0.78f, 11.5f, WeatherKind.Clear, Cast.Faces, s.Id))).ToArray();

    readonly Hearth.Core.Sim.Appearance[] _sitters = new Hearth.Core.Sim.Appearance[Sitters.Length];

    SimSnapshot Sitting(SimSnapshot sim)
    {
        if (sim.Agents.Count == 0) return _cast;
        bool room = Now?.At == Room, turned = Now?.Name.StartsWith("faces-turned-", StringComparison.Ordinal) == true; float turn = Now?.Yaw ?? 0.32f;
        int alone = Now is { } now ? Array.FindIndex(Sitters, s => now.Name.EndsWith("-" + s.Id, StringComparison.Ordinal) && now.Note == s.Id) : -1;
        for (int i = 0; i < Sitters.Length; i++)
        {
            var s = Sitters[i]; var original = sim.Agents[0];
            if (_sitters[i] == null)
            {
                var look = Hearth.Core.Sim.Appearance.FromRender(original.Appearance.ToRender());
                (look.Frame, look.Hair, look.HairColor, look.Skin, look.Eye) = (s.Frame, s.Hair, s.HairColour, s.Skin, s.Eye);
                look.Set(Heads.KEY, s.Head);
                PlayWardrobe.Collection[s.Dressed].Dress(look);
                _sitters[i] = s.Age < 18 ? YoungLook.Apply(look, s.Age) : look;
            }
            double side = (i % 5 - (i < 5 ? 2 : 1.5)) * (room ? 0.56 : 0.72), front = i < 5 ? 0.45 : -0.45;
            // (Looked at from close by, they are there alone.)
            if (alone >= 0) (side, front) = i == alone ? (0, 0) : (i * 0.8 - 3, -14);
            var at = Now?.At ?? Street;
            _cast.Agents.Add(original with
            {
                Id = s.Id, Appearance = _sitters[i], LifeStage = s.Age < 13 ? "child" : s.Age >= 65 ? "elder" : "adult", DrawnStage = s.Age < 13 ? "child" : s.Age >= 65 ? $"elder:{s.Age}" : $"adult:{s.Age}",
                X = at.X + side * Math.Cos(turn) + front * Math.Sin(turn), Z = at.Z - side * Math.Sin(turn) + front * Math.Cos(turn), Yaw = turn + (i % 2 == 0 ? 0.12 : -0.12) * (turned ? 0 : 1) + (turned ? 0.62 : 0), Story = 0,
                Action = null, ObjectId = null, PartnerId = null, Clip = null, Posture = null, Stage = null, Verb = null, Attention = null, Speaking = false, HandsObjectId = null, HandsClip = null, Held = null, ReactKind = null, TalkLine = "",
            });
        }
        return _cast;
    }

    /// <summary>Stand them still where they are to be, looking ahead, and bring the camera level with the eyes of the one it is there for.</summary>
    void Pose()
    {
        if (Now is not { People: Cast.Faces } stop || _done) return;
        foreach (var agent in _cast.Agents)
        {
            if (_game.People.Of(agent.Id) is not { } person) continue;
            person.Frozen = true; person.LookTarget = null;
            person.Position = new Vector3((float)agent.X, person.Position.Y, (float)agent.Z); person.Rotation = new Vector3(0, (float)agent.Yaw, 0);
        }
        if (stop.Pitch != 0 || _game.People.FaceAt(stop.Note) is not { } face) return;
        _game.Look(new Vector3(stop.At.X, face.Y - LaneView.LifeHeight + 0.01f, stop.At.Z)); _game.Camera.Pitch = 0; _game.Camera.Snap();
    }
}

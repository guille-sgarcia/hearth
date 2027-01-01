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
/// <c>--bench-stops=lamps</c>: the same six people in Ash House at half past ten at night, from very fair in white to very dark in dark cloth, round no
/// lamp, one floor lamp, four of them, and a small one on a table; close to, from the side of the room and from the street. For each still the bench
/// says where every face, chest and the far floor are in it (<c>LAMP …</c> lines), so tools can read how brightly each is lit.
/// </summary>
public partial class Bench
{
    // Who, how far from the lamp's middle and where round it (degrees; 0 is toward the camera's right).
    static readonly (string Id, string Frame, string Head, string Skin, string Hair, string HairColour, int Dressed, float Off, float Round)[] Lit =
    [
        ("fair", "feminine", "maren", "#f9e2d6", "bob", "#a8482a", 5, 0.5f, 200), ("tan", "feminine", "g2", "#c98f66", "long", "#2a1c17", 1, 0.55f, 340), ("dark", "masculine", "ren", "#3b2519", "buzz", "#100c0b", 4, 0.55f, 270),
        ("bald", "masculine", "jonah", "#ecc4a6", "bald", "#c79a55", 5, 1.05f, 235), ("brown", "masculine", "soren", "#9a6240", "crop", "#1d1512", 8, 1.1f, 305), ("far", "feminine", "tess", "#ecc4a6", "bob", "#8a5a34", 5, 2.3f, 182),
    ];
    static readonly Vector3 LampAt = new(7.1f, 1.25f, 5.6f);
    const float LampYaw = 0.25f;
    static readonly (string Name, string Model, float Up, Vector2[] At)[] LampSets =
    [
        ("none", "", 0, []), ("one", "decor/floor-lamp", 0, [Vector2.Zero]), ("four", "decor/floor-lamp", 0, [Vector2.Zero, new(1.5f, -0.5f), new(-1.45f, -0.35f), new(0.75f, -1.7f)]), ("table", "decor/table-lamp", 0.75f, [Vector2.Zero]),
        ("plain", "home/lamp-plain", 0, [Vector2.Zero]),
    ];
    static readonly (string Name, Vector3 At, float Yaw)[] Places = [("lantern", new(20, 1.25f, 1.35f), 0.4f), ("porch", new(10, 1.25f, 1.7f), 3.0f), ("bedside", new(12.55f, 1.25f, 5.45f), -0.4f), ("ceiling", new(10f, 1.25f, 7.9f), 0.25f), ("harbor", new(53.2f, 1.25f, 6.2f), 3.0f), ("bakery", new(61.6f, 1.25f, 6.2f), 3.0f), ("market", new(95.2f, 1.25f, 6.2f), 3.0f), ("clinic", new(120.8f, 1.25f, 5.6f), 3.0f), ("cafe", new(25.5f, 1.25f, 10.2f), 0.5f)];
    static readonly Stop[] LampStops = LampSets.SelectMany(l => new[]
        {
            new Stop($"lamps-{l.Name}", LampAt + new Vector3(0, 0.25f, 0), LampYaw, 0.10f, 2.7f, 22.5f, WeatherKind.Clear, Cast.Lamps, l.Name), new Stop($"lamps-{l.Name}-room", LampAt, LampYaw + 0.6f, PlayPitch, 6.4f, 22.5f, WeatherKind.Clear, Cast.Lamps, l.Name),
        }).Append(new Stop("lamps-four-street", new Vector3(8, 1.4f, -2), -2.9f, 0.16f, 11f, 22.5f, WeatherKind.Clear, Cast.Lamps, "four"))
        // (Lights that are always there: under a street lantern, before Ash's front door, by Ash's bed, and in the workplaces.)
        .Concat(Places.SelectMany(p => new[] { new Stop($"lamps-{p.Name}", p.At + new Vector3(0, 0.25f, 0), p.Yaw, 0.10f, 2.9f, 22.5f, WeatherKind.Clear, Cast.Lamps, "none"), new Stop($"lamps-{p.Name}-room", p.At, p.Yaw + 0.3f, PlayPitch, 7f, 22.5f, WeatherKind.Clear, Cast.Lamps, "none") }))
        .Append(new Stop("lamps-one-day", LampAt + new Vector3(0, 0.25f, 0), LampYaw, 0.10f, 2.7f, 12f, WeatherKind.Clear, Cast.Lamps, "one")).Append(new Stop("lamps-four-day", LampAt + new Vector3(0, 0.25f, 0), LampYaw, 0.10f, 2.7f, 12f, WeatherKind.Clear, Cast.Lamps, "four")).ToArray();

    readonly Hearth.Core.Sim.Appearance[] _lit = new Hearth.Core.Sim.Appearance[Lit.Length];
    readonly List<Node3D> _stood = new(); string _set = "";

    SimSnapshot Lamplit(SimSnapshot sim)
    {
        if (sim.Agents.Count == 0) return _cast;
        for (int i = 0; i < Lit.Length; i++)
        {
            var s = Lit[i]; var original = sim.Agents[0];
            if (_lit[i] == null)
            {
                var look = _lit[i] = Hearth.Core.Sim.Appearance.FromRender(original.Appearance.ToRender());
                (look.Frame, look.Hair, look.HairColor, look.Skin) = (s.Frame, s.Hair, s.HairColour, s.Skin); look.Set(Heads.KEY, s.Head); PlayWardrobe.Collection[s.Dressed].Dress(look);
            }
            var here = Now?.At ?? LampAt; float yaw = Now?.Name.EndsWith("-room", StringComparison.Ordinal) == false ? Now?.Yaw ?? LampYaw : (Now?.Yaw ?? LampYaw) - (here.X == LampAt.X ? 0.6f : 0.3f); if (Now?.Name == "lamps-four-street") (here, yaw) = (LampAt, LampYaw);
            float a = Mathf.DegToRad(s.Round) + yaw; var at = here + new Vector3(MathF.Cos(a), 0, -MathF.Sin(a)) * s.Off;
            // (Half toward the lamp, half toward the camera.)
            _cast.Agents.Add(original with
            {
                Id = s.Id, Appearance = _lit[i], LifeStage = "adult", DrawnStage = "adult:30", X = at.X, Z = at.Z, Yaw = yaw + (s.Off < 2 ? 0.45 * (s.Round is > 270 or < 90 ? -1 : 1) : 0.2), Story = 0,
                Action = null, ObjectId = null, PartnerId = null, Clip = null, Posture = null, Stage = null, Verb = null, Attention = null, Speaking = false, HandsObjectId = null, HandsClip = null, Held = null, ReactKind = null, TalkLine = "",
            });
        }
        return _cast;
    }

    void StandLamps()
    {
        if (Now is not { People: Cast.Lamps } stop || _done) return;
        if (_set != stop.Note)
        {
            foreach (var was in _stood) was.QueueFree();
            _stood.Clear(); _set = stop.Note;
            var set = LampSets.First(l => l.Name == stop.Note); int n = 0;
            foreach (var at in set.At)
            {
                var node = GD.Load<PackedScene>($"res://models/props/{set.Model}.glb").Instantiate<Node3D>(); AddChild(node); _stood.Add(node);
                float floor = _game.People.Of("fair")?.Position.Y ?? 0.05f; node.GlobalPosition = new Vector3(LampAt.X + at.X, floor + set.Up, LampAt.Z + at.Y); PlacedModel.Attach(node, set.Model, $"bench-lamp-{n++}");
            }
        }
        foreach (var agent in _cast.Agents)
        {
            if (_game.People.Of(agent.Id) is not { } person) continue;
            person.Frozen = true; person.LookTarget = null; person.Mood = Hearth.Anim.FaceMap.For("content", 0.3f);
            person.Position = new Vector3((float)agent.X, person.Position.Y, (float)agent.Z); person.Rotation = new Vector3(0, (float)agent.Yaw, 0);
        }
        if (_frame != _settle) return;
        var eye = GetViewport().GetCamera3D();
        void Tell(string what, Vector3 at, float wide)
        {
            if (eye.IsPositionBehind(at)) return;
            var p = eye.UnprojectPosition(at); float r = (eye.UnprojectPosition(at + eye.GlobalBasis.X * wide) - p).Length(); Print(FormattableString.Invariant($"LAMP {stop.Name} {what} {p.X:0} {p.Y:0} {r:0.0}"));
        }
        foreach (var s in Lit) if (_game.People.FaceAt(s.Id) is { } head && _game.People.Of(s.Id) is { } person)
        {
            var front = person.GlobalBasis.Z.Normalized(); var side = person.GlobalBasis.X.Normalized();
            Tell($"{s.Id}-face", head + front * 0.09f - Vector3.Up * 0.045f, 0.045f); Tell($"{s.Id}-chest", head + front * 0.10f - Vector3.Up * 0.40f, 0.07f); Tell($"{s.Id}-crown", head + Vector3.Up * 0.11f, 0.04f);
        }
        Tell("floor-near", new Vector3(LampAt.X + 0.4f, 0.12f, LampAt.Z + 1.3f), 0.15f); Tell("floor-far", new Vector3(LampAt.X - 3.4f, 0.12f, LampAt.Z + 1.2f), 0.15f);
    }
}

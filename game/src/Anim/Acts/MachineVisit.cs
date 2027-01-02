using System;
using System.Numerics;
using Hearth.Core.Sim;

namespace Hearth.Anim;

/// <summary>
/// A visit to a piece to train on, as it is drawn: they change beside it, walk up to it, get on, train, get off and walk
/// back, whatever the sim's short way in and out is (it only has them at the piece's use point, using it). A state for each
/// visit, stepped once a frame; no Godot in it, and it decides nothing. Places are in the piece's own frame: metres to the
/// left of whoever faces it, and ahead of its middle.
/// </summary>
public sealed class MachineVisit
{
    public enum Part { Waits, Changes, Comes, GetsOn, Trains, GetsOff, Goes }

    /// <summary>Seconds: a turn on the spot into something else, over a saddle and back, and the longest they wait to have it.</summary>
    public const float Turn = 0.58f, On = 1.9f, Off = 1.7f, Patience = 4.5f;
    /// <summary>How fast the few steps there are walked (m/s).</summary>
    const float Strolls = 1.05f;
    /// <summary>Where they stand beside a saddle before they get on, from the saddle: to its left and ahead.</summary>
    public const float SideX = 0.34f, SideZ = 0.06f;

    public Part Now { get; private set; } = Part.Waits;
    /// <summary>The seconds in this part of it.</summary>
    public float In { get; private set; }
    public Vector2 At { get; private set; }
    /// <summary>The heading, from the way that faces the piece (radians).</summary>
    public float Yaw { get; private set; }
    /// <summary>How far on it is, 0..1, in the parts that have a length.</summary>
    public float Round { get; private set; }

    readonly Station _station;
    readonly Vector2 _use;
    Vector2 _from;
    float _pace = 1, _length, _turned;
    bool _begun, _straight;

    /// <param name="use">How far before the piece's middle the sim has them stand.</param>
    public MachineVisit(Station station, float use) { _station = station; _use = new Vector2(0, -use); At = _use; }

    /// <summary>It is one that is got onto from the side.</summary>
    public bool Mounts => _station.Beside;
    /// <summary>The act's own moves have the body.</summary>
    public bool Acts => Now is Part.GetsOn or Part.Trains or Part.GetsOff;
    /// <summary>What moves the body about is the clip, not its feet.</summary>
    public bool Carried => Mounts && Acts;
    /// <summary>On the way up onto a deck.</summary>
    public bool StepsUp => _station.Up > 0 && Now is Part.Comes;

    static float Smooth(float v) { v = Math.Clamp(v, 0, 1); return v * v * (3 - 2 * v); }
    /// <summary>A few steps: soon at a walk, and only slowing at the end.</summary>
    static float Walked(float u) => 0.4f * Math.Clamp(u, 0, 1) + 0.6f * Smooth(u);

    /// <summary>How far the body is from the saddle while they get on it (0 stood beside it, 1 sat): to the left, and ahead.</summary>
    public static Vector2 Over(float round) => new(SideX * (1 - Smooth((round - 0.40f) / 0.36f)), SideZ * (1 - Smooth((round - 0.50f) / 0.30f)));

    Vector2 Seat => new(_station.Aside, _station.Ahead);
    /// <summary>Where the walk up to it ends.</summary>
    Vector2 Before => Mounts ? Seat + new Vector2(SideX, SideZ) : Seat;

    /// <summary>The way from the use point: straight, or round the back corner of a piece that is got on from the side.</summary>
    Vector2 Way(float u)
    {
        if (!Mounts || _straight) return Vector2.Lerp(_from, Before, u);
        var round = new Vector2(Before.X + 0.24f, (_from.Y + Before.Y) / 2 - 0.12f);
        return Vector2.Lerp(Vector2.Lerp(_from, round, u), Vector2.Lerp(round, Before, u), u);
    }

    float Walk()
    {
        float sum = 0; var was = Way(0);
        for (int i = 1; i <= 8; i++) { var at = Way(i / 8f); sum += (at - was).Length(); was = at; }
        return MathF.Max(0.15f, sum / Strolls);
    }

    void To(Part part) { Now = part; In = 0; Round = 0; }

    /// <summary>One frame.</summary>
    /// <param name="stage">The sim's stage of the use, the seconds in it, and the seconds its hold still has.</param>
    /// <param name="ready">What they train in is there, or there is nothing to wait for.</param>
    /// <param name="changes">They have something else to put on.</param>
    /// <param name="over">The act's step over the saddle is under way (its clock waits for the body to have stopped).</param>
    public void Step(float dt, string? stage, float at, float left, bool ready, bool changes, bool over)
    {
        stage ??= "hold";
        float exit = (float)ObjectActions.EXIT_SECONDS["exercise"];
        if (!_begun)
        {
            _begun = true; _from = _use; _length = Walk();
            // (Come upon in the middle of it: on it already.)
            if (stage == "hold" && at > 1) Now = Part.Trains;
            // (Little time: all of it quicker, so that most of it is still the training.)
            _pace = left > 0 ? Math.Clamp(left / 11, 0.3f, 1) : 1;
        }
        In += dt;
        float walk = _length * _pace, off = Mounts ? Off * _pace : (_station.Turned ? 0.55f : 0.25f) * _pace;
        if (stage == "exit" && Now != Part.Goes)
        {
            // (Called away: from where they are, straight back.)
            _from = At; _straight = true; To(Part.Goes); _length = -1;
        }
        else if (stage == "hold" && left >= 0 && left < off + walk - exit)
        {
            if (Now is Part.Waits or Part.Changes) { }
            else if (Now is Part.Trains) To(Part.GetsOff);
            else if (Now is Part.GetsOn) { float had = Round; To(Part.GetsOff); In = (1 - had) * off; }
            else if (Now is Part.Comes) { float had = Round; To(Part.Goes); In = (1 - had) * walk; }
        }
        switch (Now)
        {
            case Part.Waits:
                if (ready || In > Patience * _pace) To(changes ? Part.Changes : Part.Comes);
                break;
            case Part.Changes:
                if (In >= Turn) To(Part.Comes);
                break;
            case Part.Comes:
                Round = MathF.Min(1, In / walk);
                if (Round >= 1) To(Mounts ? Part.GetsOn : Part.Trains);
                break;
            case Part.GetsOn:
                // (Waited for, but not for ever.)
                if (!over && Round <= 0 && In < 0.8f) { _turned = In; break; }
                Round = MathF.Min(1, (In - _turned) / (On * _pace));
                if (Round >= 1) To(Part.Trains);
                break;
            case Part.GetsOff:
                Round = MathF.Min(1, In / off);
                if (Round >= 1) To(Part.Goes);
                break;
            case Part.Goes:
                Round = _length < 0 ? Math.Clamp(at / exit, 0, 1) : MathF.Min(1, In / walk);
                break;
        }
        Place(stage == "exit" ? Math.Clamp(at / exit, 0, 1) : 0);
    }

    void Place(float gone)
    {
        float turned = _station.Turned ? MathF.PI : 0;
        switch (Now)
        {
            case Part.Waits or Part.Changes: (At, Yaw) = (_from, 0); break;
            case Part.Comes:
                At = Way(Walked(Round));
                Yaw = !Mounts ? Round > 0.35f ? turned : 0 : Along(Walked(Round), 1) * (1 - Smooth((Round - 0.55f) / 0.4f));
                break;
            case Part.GetsOn: (At, Yaw) = (Seat + Over(Round), 0); break;
            case Part.Trains: (At, Yaw) = (Seat, turned); break;
            case Part.GetsOff: (At, Yaw) = (Mounts ? Seat + Over(1 - Round) : Seat, turned); break;
            case Part.Goes when _length < 0: (At, Yaw) = (Vector2.Lerp(_from, _use, Smooth(gone)), gone < 0.65f ? turned : 0); break;
            case Part.Goes:
                float u = Walked(MathF.Max(Round, gone));
                At = Way(1 - u);
                // (A step or two is taken backwards; for more they turn round and walk.)
                Yaw = Mounts ? Along(1 - u, -1) : _station.Turned ? u < 0.65f ? turned : 0 : (_use - Seat).Length() > 0.8f ? MathF.PI : 0;
                break;
        }
    }

    /// <summary>The heading along the way up to it (<paramref name="sign"/> 1) or back (-1).</summary>
    float Along(float u, int sign)
    {
        var way = (Way(MathF.Min(1, u + 0.04f)) - Way(MathF.Max(0, u - 0.04f))) * sign;
        return way.LengthSquared() < 1e-8f ? 0 : MathF.Atan2(way.X, way.Y);
    }

    /// <summary>The move of the act there is to be at and how far on it is (null: it goes by itself).</summary>
    public (string Move, float Round)? Led(string going) => !Mounts ? null : Now switch
    {
        Part.GetsOn => (GetOn, Round),
        Part.GetsOff => (GetOn, 1 - Round),
        // (Until it is under way.)
        Part.Trains when going != "bike" => ("bike", -1),
        _ => null,
    };
    public const string GetOn = "bike on";
}

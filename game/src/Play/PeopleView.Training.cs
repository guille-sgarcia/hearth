using System;
using System.Collections.Generic;
using Godot;
using Hearth.Anim;
using Hearth.Core.Sim;
using Hearth.People;

namespace Hearth.Play;

/// <summary>
/// Getting onto a piece to train on it and off again: the sim has people beside it (its use point), and the view takes them
/// to where the body is at it (<see cref="Station"/>) while the use begins, in something to train in.
/// </summary>
public partial class PeopleView
{
    sealed partial class Rig
    {
        /// <summary>Where they are at the piece they train on: its middle, the way ahead from where people come to it, and the station.</summary>
        public (Vector2 At, Vector2 Ahead, Station Station)? Training;
        /// <summary>The whole of what there is to do there (sim minutes), and how fit they are (0..1).</summary>
        public double Workout;
    }

    /// <summary>The part of the way in to a chore that is walked; in the rest the hands begin.</summary>
    const float Begun = 0.5f;

    /// <summary>Before anyone is placed: whether they train, and on what.</summary>
    void Train(Rig rig, in AgentSnapshot agent)
    {
        var was = rig.Training;
        rig.Training = null;
        if (rig.Person is { Anim: { } anim })
        {
            anim.Acts.Fit = 0.1f + 0.18f * agent.Fitness;
            anim.Acts.Worn = 0;
        }
        // (On the way there: the clothes for it are cut by the time they come.)
        if (rig.Person != null && agent.Action == "go" && agent.Wearing != "active" && agent.ObjectId is { } to && _objects.TryGetValue(to, out var goal) && Station.Of(Acts.ForUse("exercise", goal.Fixture).Id) != null) Ready(rig, agent.Appearance, Costume.Sport);
        if (rig.Person == null || agent.Action != "use" || Posted.ContainsKey(agent.Id) || agent.ObjectId is not { } id || !_objects.TryGetValue(id, out var piece)) return;
        var clip = agent.Clip ?? "";
        // (Work at a piece with doors is stood at as a machine is, in whatever they have on.)
        bool chore = clip is "snack" or "wash" or "dry";
        // (A dance and a game of chess: only where they stand is the view's.)
        bool beside = clip is "dance" or "rinse" or "water" || clip == "cook" && piece.Fixture == "grill" || clip == "admire" && piece.Fixture == "chess";
        if (clip != "exercise" && !Acts.Trains(clip) && !chore && !beside) return;
        // (The same roll as the act has: which of two ways it is done.)
        if (rig.Using != id + " " + clip) { rig.Using = id + " " + clip; rig.Roll = FilmRoll ?? _random.NextDouble(); rig.Top = null; rig.Workout = agent.HoldLeft; }
        var ahead = new Vector2((float)(piece.X - piece.UseX), (float)(piece.Z - piece.UseZ));
        if (Station.Of((FilmAct ?? Acts.ForUse(clip, piece.Fixture, agent.UseLabel, rig.Roll).Id), rig.Person.Anim.Acts.Fit) is not { } station)
        {
            // (Exercise by a piece that is not for it, a bed: on the floor where they come to it, their back to it.)
            if (clip != "exercise") return;
            station = new Station(-ahead.Length(), Turned: true);
        }
        if (ahead.LengthSquared() < 1e-4f) return;
        rig.Training = (new Vector2((float)piece.X, (float)piece.Z), ahead.Normalized(), station);
        if (rig.Workout > 0) rig.Person.Anim.Acts.Worn = (float)Math.Clamp((1 - agent.HoldLeft / rig.Workout - 0.4) / 0.6, 0, 1);
        var acts = rig.Person.Anim.Acts;
        // (Beside a piece nothing on it is driven from here: the water and the smoke there are another fitting's.)
        if (!beside && (agent.Stage is null or "hold" || chore) && Beds is { } drawn)
        {
            _fittings ??= new Fittings(drawn.Drawn, this);
            if (chore)
            {
                (_fittings.Had<ChoreFitting>(id) ?? NewDoors(id))?.Drive(acts.Move, acts.Round);
                return;
            }
            (_fittings.Had<MachineFitting>(id) ?? NewMachine(id, new Vector3(ahead.X, 0, ahead.Y).Normalized()))?.Drive(acts.Move, acts.Round, acts.Belt, acts.Has && Array.IndexOf(acts.With, "barbell") >= 0);
        }
        if (chore || beside) return;
        // Something to train in: changed into in a turn on the spot before they get on, unless the sim has them in it.
        // (Out of a towel in any case, into their own things where there is nothing better.)
        bool dressed = agent.Wearing == "active";
        if (dressed && rig.Wears == Costume.Own) return;
        if (!dressed) Ready(rig, agent.Appearance, Costume.Sport);
        var into = !dressed && rig.Costumes[(int)Costume.Sport] != null ? Costume.Sport : Costume.Own;
        if (was == null && rig.Wears != into && agent.Stage == "enter") { rig.Whirl = 0; rig.Person.Anim.Gesture(ActClips.For("whirl")); }
        if (rig.Whirl < 1) rig.Whirl = MathF.Min(1, rig.Whirl + (float)_dt / 0.58f);
        // (Not ready in time: they train as they are, rather than change in the middle of it.)
        if (rig.Whirl is > 0.45f and < 1 && !Change(rig, into) && rig.Wears != Costume.Own) Change(rig, Costume.Own);
        rig.ComeOut = 0;
    }

    ChoreFitting? NewDoors(string id) => _fittings!.Of(id, static node => new ChoreFitting(node));
    MachineFitting? NewMachine(string id, Vector3 way) => _fittings!.Of(id, node => new MachineFitting(node, way));

    /// <summary>Where the piece has them this frame.</summary>
    static void AtStation(Rig rig, in AgentSnapshot agent, ref Placement place)
    {
        if (rig.Training is not { } t) return;
        float time = (float)agent.StageTime; bool chore = agent.Clip is "snack" or "wash" or "dry";
        float on = agent.Stage switch
        {
            "enter" => Mixer<int>.Smooth(time / (float)ObjectActions.ENTER_SECONDS.GetValueOrDefault(agent.Clip ?? "", 0.8) / (chore ? Begun : 1)),
            "exit" => 1 - Mixer<int>.Smooth(time / (float)ObjectActions.EXIT_SECONDS.GetValueOrDefault(agent.Clip ?? "", 0.6)),
            _ => 1,
        };
        var from = new Vector2(place.X, place.Z);
        var at = from.Lerp(t.At + t.Ahead * t.Station.Ahead + new Vector2(t.Ahead.Y, -t.Ahead.X) * t.Station.Aside, on);
        float yaw = MathF.Atan2(t.Ahead.X, t.Ahead.Y) + (t.Station.Turned && on > 0.35f ? MathF.PI : 0);
        place = new Placement { X = at.X, Z = at.Y, Yaw = yaw, Kind = PoseKind.Idle, Talking = false };
    }
}

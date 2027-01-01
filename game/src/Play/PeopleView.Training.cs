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
        /// <summary>Their visit to it, from the changing beside it to the walk back.</summary>
        public MachineVisit? Visit;
    }

    /// <summary>The world stands still, and whoever is on the way onto a machine with it.</summary>
    bool _stopped;

    /// <summary>The part of the way in to a chore that is walked; in the rest the hands begin.</summary>
    const float Begun = 0.5f;

    /// <summary>What the uses that are training are called in a queue.</summary>
    static readonly HashSet<string> WORKOUTS = Workouts();
    static HashSet<string> Workouts()
    {
        var found = new HashSet<string>();
        foreach (var (fixture, offer) in ObjectActions.EveryOffer) if (offer.Clip == "exercise" && Station.Of(Acts.ForUse("exercise", fixture).Id) != null) found.Add(offer.Label);
        return found;
    }

    /// <summary>It is chosen: they are on the way to a piece to train on, or it waits its turn.</summary>
    bool MeansToTrain(in AgentSnapshot agent)
    {
        if (agent.Action == "go" && agent.ObjectId is { } to && _objects.TryGetValue(to, out var goal) && Station.Of(Acts.ForUse("exercise", goal.Fixture).Id) != null) return true;
        foreach (var label in agent.Queue) if (WORKOUTS.Contains(label)) return true;
        return false;
    }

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
        var visit = rig.Visit;
        rig.Visit = null;
        // (As soon as it is chosen: the clothes for it are cut by the time they come.)
        if (rig.Person != null && agent.Wearing != "active" && MeansToTrain(agent)) Ready(rig, agent.Appearance, Costume.Sport);
        if (rig.Person == null || agent.Action != "use" || Posted.ContainsKey(agent.Id) || agent.ObjectId is not { } id || !_objects.TryGetValue(id, out var piece)) return;
        var clip = agent.Clip ?? "";
        // (Work at a piece with doors is stood at as a machine is, in whatever they have on.)
        bool chore = clip is "snack" or "wash" or "dry";
        // (A dance and a game of chess: only where they stand is the view's.)
        bool beside = clip is "dance" or "rinse" or "water" or "call" || clip == "cook" && piece.Fixture == "grill" || clip == "admire" && piece.Fixture == "chess" || clip == "craft" && piece.Fixture == "easel";
        if (clip != "exercise" && !Acts.Trains(clip) && !chore && !beside) return;
        // (The same roll as the act has: which of two ways it is done.)
        if (rig.Using != id + " " + clip) { rig.Using = id + " " + clip; rig.Roll = FilmRoll ?? _random.NextDouble(); rig.Top = null; rig.Away = 0; rig.Workout = agent.HoldLeft; }
        var ahead = new Vector2((float)(piece.X - piece.UseX), (float)(piece.Z - piece.UseZ));
        if (Station.Of((FilmAct ?? Acts.ForUse(clip, piece.Fixture, agent.UseLabel, rig.Roll).Id), rig.Person.Anim.Acts.Fit) is not { } station)
        {
            // (Exercise by a piece that is not for it, a bed: on the floor where they come to it, their back to it.)
            if (clip != "exercise") return;
            station = new Station(-ahead.Length(), Turned: true);
        }
        if (ahead.LengthSquared() < 1e-4f) return;
        rig.Training = (new Vector2((float)piece.X, (float)piece.Z), ahead.Normalized(), station);
        if (!chore && !beside) Visits(rig, agent, visit, was != null, station, ahead.Length());
        if (rig.Workout > 0) rig.Person.Anim.Acts.Worn = (float)Math.Clamp((1 - agent.HoldLeft / rig.Workout - 0.4) / 0.6, 0, 1);
        var acts = rig.Person.Anim.Acts;
        // (Beside a piece nothing on it is driven from here: the water and the smoke there are another fitting's.)
        if (!beside && (chore || rig.Visit is { Acts: true }) && Beds is { } drawn)
        {
            _fittings ??= new Fittings(drawn.Drawn, this);
            if (chore)
            {
                (_fittings.Had<ChoreFitting>(id) ?? NewDoors(id))?.Drive(acts.Move, acts.Round);
                return;
            }
            (_fittings.Had<MachineFitting>(id) ?? NewMachine(id, new Vector3(ahead.X, 0, ahead.Y).Normalized()))?.Drive(acts.Move, acts.Round, acts.Belt, acts.Has && Array.IndexOf(acts.With, "barbell") >= 0);
        }
    }

    /// <summary>
    /// One frame of a visit to a machine (<see cref="MachineVisit"/>). They change into something to train in beside it, in a
    /// turn on the spot, unless the sim has them in it; where it is not ready they take their time over a stretch, and after a
    /// few seconds of that train as they are, rather than change in the middle of it.
    /// </summary>
    void Visits(Rig rig, in AgentSnapshot agent, MachineVisit? visit, bool was, Station station, float use)
    {
        rig.Visit = visit = was && visit != null ? visit : new MachineVisit(station, use);
        rig.ComeOut = 0;
        // (Out of a towel in any case, into their own things where there is nothing better.)
        bool dressed = agent.Wearing == "active";
        if (!dressed) Ready(rig, agent.Appearance, Costume.Sport);
        bool cut = rig.Costumes[(int)Costume.Sport] != null;
        var into = !dressed && cut ? Costume.Sport : Costume.Own;
        var before = visit.Now;
        float left = (float)(agent.HoldLeft / _minutesASecond);
        float dt = _stopped ? 0 : (float)_dt;
        visit.Step(dt, agent.Stage, (float)agent.StageTime, left, dressed || cut || !rig.Asked[(int)Costume.Sport], rig.Wears != into, rig.Person!.Anim.Acts.Move == MachineVisit.GetOn);
        if (visit.Now == MachineVisit.Part.Waits && before == visit.Now && visit.In - dt <= 0.35f && visit.In > 0.35f) rig.Person.Anim.Gesture(ActClips.For("stretch"));
        if (visit.Now == MachineVisit.Part.Changes && before != visit.Now) rig.Person.Anim.Gesture(ActClips.For("whirl"));
        rig.Whirl = visit.Now == MachineVisit.Part.Changes ? MathF.Min(1, visit.In / MachineVisit.Turn) : 1;
        if (visit.Now == MachineVisit.Part.Changes ? rig.Whirl > 0.45f : before == MachineVisit.Part.Changes) Change(rig, into);
    }

    /// <summary>The act's own steps, once whoever else leads the body has let go of it: on and off a saddle.</summary>
    static void Mount(Rig rig)
    {
        if (rig.Visit is not { } visit || rig.Person is not { } person) return;
        person.Puppet.StepsUp = visit.StepsUp;
        if (!visit.Mounts) return;
        person.Puppet.Carried = visit.Carried;
        person.Anim.Acts.Led = visit.Led(person.Anim.Acts.Move);
    }

    ChoreFitting? NewDoors(string id) => _fittings!.Of(id, static node => new ChoreFitting(node));
    MachineFitting? NewMachine(string id, Vector3 way) => _fittings!.Of(id, node => new MachineFitting(node, way));

    /// <summary>Where the piece has them this frame.</summary>
    static void AtStation(Rig rig, in AgentSnapshot agent, ref Placement place)
    {
        if (rig.Training is not { } t) return;
        if (rig.Visit is { } visit)
        {
            var there = t.At + new Vector2(t.Ahead.Y, -t.Ahead.X) * visit.At.X + t.Ahead * visit.At.Y;
            place = new Placement { X = there.X, Z = there.Y, Yaw = MathF.Atan2(t.Ahead.X, t.Ahead.Y) + visit.Yaw, Kind = PoseKind.Idle, Talking = false };
            return;
        }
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

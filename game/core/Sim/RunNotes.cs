using Hearth.Core.Js;

namespace Hearth.Core.Sim;

/// <summary>
/// What the sim keeps about a person beside them rather than in them (whether they are out of the camera's sight, the hour
/// they were last posed for there, the ring they last shuffled onto, when a stroll was last thought better of, and the last
/// thing they did about someone in sight), as a save carries it: without it a loaded day soon went another way than the one
/// it was saved from. All optional; null where there is nothing to say.
/// </summary>
public sealed class RunNote : JsObject
{
    public bool? Away { get; set; }
    public double? PosedDay { get; set; }
    public double? PosedBand { get; set; }
    public string? PosedSky { get; set; }
    public double? Shifted { get; set; }
    public double? Pulled { get; set; }
    public string? ReactKind { get; set; }
    public string? ReactTo { get; set; }
    public double? ReactAt { get; set; }

    /// <summary>Just before a save is written: note everybody down.</summary>
    internal static void Take(World world)
    {
        foreach (var agent in world.Agents)
        {
            if (agent.Life == null) continue;
            var note = new RunNote { Shifted = Actions.ShiftOf(agent), Pulled = SimLoop.PulledAt(world, agent) };
            Sim.Away.Note(agent, note);
            if (agent.Life.React is { } react) (note.ReactKind, note.ReactTo, note.ReactAt) = (react.Kind, react.TargetId, react.At);
            var empty = note is { Away: null, PosedDay: null, Shifted: null, Pulled: null, ReactKind: null };
            agent.Life.Run = empty ? null : note;
        }
    }

    /// <summary>A world just read: put the notes back where the sim looks.</summary>
    internal static void Restore(World world)
    {
        foreach (var agent in world.Agents)
        {
            if (agent.Life?.Run is not { } note) continue;
            agent.Life.Run = null;
            static bool Good(double? value) => value is { } v && double.IsFinite(v);
            Sim.Away.Restore(agent, note.Away == true, Good(note.PosedDay) && Good(note.PosedBand) && note.PosedSky != null ? (note.PosedDay!.Value, note.PosedBand!.Value, note.PosedSky) : null);
            if (Good(note.Shifted)) Actions.SetShift(agent, note.Shifted!.Value);
            if (Good(note.Pulled)) SimLoop.SetPulled(world, agent, note.Pulled!.Value);
            if (note.ReactKind != null && note.ReactTo != null && Good(note.ReactAt)) agent.Life.React = new Reaction(note.ReactKind, note.ReactTo, note.ReactAt!.Value);
        }
    }
}

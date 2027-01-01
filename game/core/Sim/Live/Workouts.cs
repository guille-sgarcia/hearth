using System;
using System.Collections.Generic;
using System.Linq;

namespace Hearth.Core.Sim;

/// <summary>One way to train: the piece, the offer, and the id of its act (docs/swarm/CLUB.md has each piece's sizes).</summary>
public sealed record Workout(string Fixture, string OfferId, string Label, string ActId, double Hold, double Tires, double Sweat, double Teaches)
{
    public ObjectOffer Offer { get; } = new(OfferId, Label, "work", "exercise", Hold);
}

/// <summary>
/// The table of training, at the club (<see cref="Club"/>) and at home. Each row names its own act; until that act is in
/// <see cref="Acts"/> the ordinary <c>exercise</c> is drawn, so a clip needs nothing here when it arrives.
/// </summary>
public static class Workouts
{
    public static readonly IReadOnlyList<Workout> ALL = new Workout[]
    {
        new("treadmill", "tread-walk", "Walk on the treadmill", "treadmill walk", 12, 3, 4, 1.4),
        new("treadmill", "tread-run", "Run on the treadmill", "treadmill run", 12, 7, 10, 2.4),
        new("bike", "cycle", "Ride the exercise bike", "bike", 14, 6, 8, 2.2),
        new("press", "press", "Lift weights", "bench press", 12, 7, 7, 2.4),
        new("dumbbells", "dumbbells", "Train with dumbbells", "dumbbells", 10, 5, 6, 2),
        new("pullup", "pull-ups", "Do pull-ups", "pull ups", 7, 6, 6, 2.2),
        new("punchbag", "punch", "Hit the punch bag", "punch bag", 10, 7, 9, 2.2),
        new("mat", "yoga", "Do yoga", "yoga", 16, 2, 2, 1.6),
        new("mat", "stretch", "Stretch out", "stretch down", 8, 1, 1, 0.8),
    };

    static readonly Dictionary<string, Workout> BY_LABEL = ALL.ToDictionary((row) => row.Label);

    public static Workout? Of(string? label) => label != null && BY_LABEL.TryGetValue(label, out var row) ? row : null;

    static bool Expecting(Agent agent) => agent.Life?.Expecting != null;

    /// <summary>With a baby on the way: a walk, the bike at their ease, yoga, a stretch. At the club and at home alike.</summary>
    static bool Gentle(Workout set) => set.OfferId is "tread-walk" or "cycle" or "yoga" or "stretch";

    public static bool Suits(Agent agent, Workout set) => !Expecting(agent) || Gentle(set);

    /// <summary>Why this way to train is not for them now, wherever it stands, or null.</summary>
    public static string? WhyNot(Agent agent, string? label) =>
        Expecting(agent) && Of(label) is { } set && !Gentle(set) ? "Not with a baby on the way: a walk, the bike or a stretch will do" : null;

    /// <summary>What they do by themselves on a machine at home: the hardest way that suits them, or null.</summary>
    public static Workout? Own(Agent agent, string fixture) => ALL.LastOrDefault((row) => row.Fixture == fixture && Suits(agent, row));

    /// <summary>The first way to train on a machine (null: it is none, or a mat, which is for more than that).</summary>
    public static Workout? At(string? fixture) => fixture is null or "mat" ? null : ALL.FirstOrDefault((row) => row.Fixture == fixture);

    /// <summary>The offers of a piece that is only for training (a mat keeps its own and has these beside it).</summary>
    public static ObjectOffer[] For(string fixture) => ALL.Where((row) => row.Fixture == fixture).Select((row) => row.Offer).ToArray();

    /// <summary>
    /// How far along from the use point, toward the piece's middle, the body is while they train on it: metres short of
    /// the middle. Until a piece they sit or lie on has its own clip they train on their feet beside it.
    /// </summary>
    public static double? Short(string fixture) => fixture switch
    {
        "treadmill" => 0.10,
        "bike" => Acts.Has("bike") ? 0.22 : 1.05,
        "press" => Acts.Has("bench press") ? 0.18 : 1.27,
        "dumbbells" => 0.95,
        "pullup" => 0,
        "punchbag" => 0.80,
        _ => null,
    };

    /// <summary>The act drawn for it now.</summary>
    public static string ActOf(Workout row) => Acts.Has(row.ActId) ? row.ActId : "exercise";

    /// <summary>What a set does for low spirits.</summary>
    const double FUN = 10;

    /// <summary>A set is done. The day's limit on practice (<see cref="Skills.HomePractice"/>) is one, wherever they train.</summary>
    internal static void Done(World world, Agent agent, SimObject? obj, Workout row)
    {
        var amount = row.Teaches * (obj != null && !Club.Is(obj) ? HomePurse.Practice(world, obj) : 1) / (1 + 0.3 * Skills.Level(agent, "fitness"));
        Works.Note(world, "fitness:" + agent.Id);
        if (Skills.HomePractice(world, agent, "fitness", amount)) LiveOffers.LevelUp(world, agent, "fitness");
        agent.Needs.Energy = Needs.ClampNeed(agent.Needs.Energy - row.Tires);
        var side = agent.Motives ??= Needs.StartingMotives(agent.Needs);
        side.Hygiene = Needs.ClampNeed(side.Hygiene - row.Sweat);
        side.Fun = Needs.ClampNeed(side.Fun + FUN);
        Life.AddMoodlet(world, agent, "exercised", "Good and stretched", 2 + Skills.Level(agent, "fitness"), "happy", 360);
    }
}

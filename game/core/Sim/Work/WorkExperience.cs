using System;

namespace Hearth.Core.Sim;

public static partial class Careers
{
    // A full, solid shift counts as one. Learning faster still needs time in
    // the post. Leave costs no standing, but cannot substitute for experience.
    static int ExperienceNeeded(string career, double next) => career switch
    {
        Police => next switch { 1 => 5, 2 => 7, 3 => 9, 4 => 10, _ => 12 },
        "clinic" when next >= 3 => next == 3 ? 11 : 14,
        "stall-keeper" when next >= 3 => next == 3 ? 13 : 17,
        _ => 0
    };

    static void RecordExperience(Agent a, WorkBook book, string career, double rung, double share, double score)
    {
        if (ExperienceNeeded(career, rung + 1) == 0) return;
        var diligence = Needs.TraitAxis(a.Traits.Diligence, .5);
        var focus = .42 + 1.16 * diligence;
        if (book.Way == "push") focus += .18;
        if (book.Way == "easy") focus -= .12;
        var quality = Math.Clamp(.4 + score, .5, 1.12);
        book.Experience = Math.Min(20, (book.Experience ?? 0) + share * focus * quality);
    }

    // A small case seen to. It counts a little, for whoever saw to it.
    internal static void Settled(World w, string by)
    {
        if (w.Life?.Police is { } station) station.Standing = Math.Min(100, station.Standing + 2);
        if (Life.Find(w, by) is not { Life.Work: { } book }) return;
        book.Experience = Math.Clamp((book.Experience ?? 0) + .3, 0, 20);
        book.Boss = Math.Clamp(book.Boss + 1.5, -100, 100);
    }

    // Review only what the hearing established, never whether a named person
    // was really responsible. The arresting officer gets the feedback.
    internal static void ReviewArrest(World w, string by, bool upheld)
    {
        if (Life.Find(w, by) is not { Life.Work: { } book } a || !HasPoliceRank(w, a, PoliceDuty.Arrest)) return;
        book.Experience = Math.Clamp((book.Experience ?? 0) + (upheld ? .75 : -2), 0, 20);
        book.Boss = Math.Clamp(book.Boss + (upheld ? 3 : -6), -100, 100);
        Life.Remember(w, a, "work", upheld ? "The evidence held up at the hearing" : "The evidence did not hold up at the hearing", null, upheld ? .4 : -.5, 45);
    }
}

using System;
using System.Collections.Generic;
using System.Linq;

namespace Hearth.Core.Sim;

/// <summary>One thing that can be done about it: its id, what it says, and what it would do.</summary>
public sealed record WayOut(string Id, string Label, string Note);

/// <summary>What somebody of the played household has noticed or been told, and what they can do.</summary>
public sealed record DangerCard(string Target, IReadOnlyList<Sign> Signs, IReadOnlyList<WayOut> Out);

/// <summary>
/// The other side of a plan: the one it is meant for. They see it coming if there is something to see (<see cref="Sign"/>), and
/// can do something about it: lock the door, stay with others, make peace, tell the police. Residents do these things too.
/// </summary>
public static class Danger
{
    /// <summary>Signs, and minutes since the first, before anything may happen to somebody of the played household; and the least notice on the day.</summary>
    const int SIGNS = 2;
    const double WARNED = 1440, NOTICE = 75;
    static readonly string[] NOTES =
    {
        "A note under the door: “You know what you did”", "Another note under the door: “Tonight you will be sorry”", "Another note under the door: “You were lucky last night”",
        "Another note under the door: “I can wait”", "Another note under the door: “It will not be long now”",
    };

    static bool Played(World world, Agent agent) => Family.Played(world, agent.HouseholdId);

    /// <summary>They have noticed, or been told. Once a day for the same thing.</summary>
    internal static void Give(World world, Plan plan, string kind, string text, string? by)
    {
        var state = Crime.StateOf(world);
        if (Crime.Find(world, plan.Target) is not { } target) return;
        var now = Life.Now(world);
        if (state.Signs.Exists((sign) => sign.PlanId == plan.Id && sign.Kind == kind && now - sign.At < 1440)) return;
        // (What was seen names them. A note, or somebody at the door in the dark, does not.)
        state.Signs.Add(new Sign { Id = Crime.SignId(world), Target = target.Id, PlanId = plan.Id, Kind = kind, Text = text, About = kind is "note" or "door" ? null : plan.Who, By = by, At = now });
        if (state.Signs.Count > 24) state.Signs.RemoveAt(0);
        Life.AddMoodlet(world, target, "dark:sign", kind == "note" ? "Somebody means me harm" : "Looking over my shoulder", -6, "tense", 1440);
        if (Played(world, target)) Actions.Notify(world, target.Role == "player" ? text : $"{Life.First(target)}: {char.ToLowerInvariant(text[0])}{text[1..]}");
    }

    /// <summary>The signs somebody has had of a plan that still runs. They do not say so when it does not.</summary>
    public static IReadOnlyList<Sign> SignsOf(World world, string who) => world.Life?.Crime?.Signs.Where((sign) => sign.Target == who).ToList() ?? new();

    /// <summary>For the played household: whoever has cause to worry, and what can be done. Empty when nobody has noticed anything.</summary>
    public static IReadOnlyList<DangerCard> Cards(World world)
    {
        var list = new List<DangerCard>();
        if (world.Life?.Crime is not { Signs.Count: > 0 }) return list;
        foreach (var agent in world.Agents)
        {
            if (!Played(world, agent) || SignsOf(world, agent.Id) is not { Count: > 0 } signs) continue;
            var about = signs.Select((sign) => sign.About).FirstOrDefault((id) => id != null);
            var name = Family.NameOf(world, about);
            var ways = new List<WayOut> { new("lock", Locked(world, agent.HouseholdId) ? "Keep the door locked" : "Lock the door", "Nobody comes in who does not live here"), new("company", "Stay with others", "Nothing is tried where anybody could see") };
            if (about != null) ways.Add(new("peace", $"Make peace with {name}", "An apology that is meant takes the ground from under it"));
            var told = world.Life.Crime.Cases.Exists((item) => item.Kind == "threat" && item.State is "open" or "cold" && signs.Any((sign) => sign.PlanId == item.PlanId) && !Again(world, item));
            ways.Add(told ? new("police", "The police know", "They are looking into it, and will have a word with whoever it is") : new("police", world.Life.Crime.Cases.Exists((item) => item.Kind == "threat" && Again(world, item) && signs.Any((sign) => sign.PlanId == item.PlanId)) ? "Tell the police that it goes on" : "Tell the police", "They look into it, and have a word"));
            list.Add(new(agent.Id, signs.DistinctBy((sign) => sign.Text).TakeLast(5).ToList(), ways));
        }
        return list;
    }

    // ---- what can be done

    public static bool Locked(World world, string householdId) => world.Life?.Crime?.Locks.TryGetValue(householdId, out var until) == true && until > Life.Now(world);

    /// <summary>Keep the door locked for some days (0: leave it on the latch again).</summary>
    public static void Lock(World world, string householdId, double days = 4)
    {
        var state = Crime.StateOf(world);
        if (days > 0) state.Locks[householdId] = Life.Now(world) + days * 1440;
        else state.Locks.Remove(householdId);
    }

    /// <summary>There has been something new since the police had their word, or since they put it away.</summary>
    static bool Again(World world, Case item) => item.State is "closed" or "cold" || item.Worded is double word && world.Life!.Crime!.Signs.Exists((sign) => sign.PlanId == item.PlanId && sign.At > word);

    /// <summary>Tell the police that somebody means one harm. There is a case then, with whatever has truly been seen so far.</summary>
    public static Case? TellPolice(World world, Agent who)
    {
        var state = Crime.StateOf(world);
        var sign = state.Signs.FindLast((row) => row.Target == who.Id);
        if (sign == null || state.Plans.Find((plan) => plan.Id == sign.PlanId) is not { State: "planning" or "ready" } plan) return null;
        if (state.Cases.Find((item) => item.Kind == "threat" && item.PlanId == plan.Id) is { } known)
        {
            // It has begun again after the police had put it away: they take it up again, and go and see whoever it was once more.
            if (Played(world, who) && Again(world, known) && (known.State == "open" || Crime.Reopen(world, known.Id, Crime.TOWN)))
            {
                (known.Reported, known.Stirred, known.Worded) = (Life.Now(world), Life.Now(world), null);
                known.Suspects.Clear();
                known.Statements.Clear();
                world.Life!.Police?.Warnings?.RemoveAll((row) => row.StartsWith(known.Id + "|", StringComparison.Ordinal));
                Actions.Notify(world, "The police take it up again");
            }
            return known;
        }
        var item = Crime.Happened(world, "threat", who.HomeChunkId, who.X, who.Z, who.Story ?? 0, who.Id, plan.Who);
        item.PlanId = plan.Id;
        foreach (var clue in state.Clues) if (clue.PlanId == plan.Id) clue.CaseId = item.Id;
        // What they noticed themselves, they can say.
        foreach (var row in state.Signs.Where((row) => row.PlanId == plan.Id && row.About != null && row.Kind == "watched"))
            if (!state.Clues.Exists((clue) => clue.CaseId == item.Id && clue.Holder == who.Id))
                Crime.Leave(world, new Clue { CaseId = item.Id, PlanId = plan.Id, Kind = "seen", Shows = "motive", Strength = 0.5, Points = row.About, Maker = row.About, Holder = who.Id, Source = $"sign:{row.Id}", Text = row.Text, Place = who.HomeChunkId, At = row.At });
        Crime.Report(world, item.Id, who.Id);
        return item;
    }

    /// <summary>The police have had a word with somebody (the constable, or an officer): a plan that is known is half given up.</summary>
    public static bool Word(World world, string caseId, string who, string by)
    {
        if (Crime.CaseOf(world, caseId) is not { Kind: "threat" } item || !Crime.Officer(world, by) || Crime.Find(world, who) is not { } agent) return false;
        item.Worded = Life.Now(world);
        Life.AddMoodlet(world, agent, "dark:word", "The police had a word with me", -6, "tense", 1440);
        void Tell(bool over)
        {
            if (Crime.Find(world, item.Victim) is { } told && Played(world, told)) Actions.Notify(world, $"The police have had a word with {Life.First(agent)}. {(over ? "It was enough" : "Tell them if it goes on")}");
        }
        if (Plots.PlanOf(world, who) is not { State: "planning" or "ready" } plan || plan.Id != item.PlanId) { Tell(false); return false; }
        plan.Doubt = Math.Min(100, plan.Doubt + 38 + (1 - Brooding.Temper(agent, plan.Kind)) * 40);
        plan.Next = Math.Max(plan.Next, Life.Now(world) + 2 * 1440);
        if (plan.Doubt >= 100) Plots.End(world, plan, "warned");
        Tell(plan.State == "over");
        if (plan.State == "over") Crime.Close(world, item.Id, by);
        return true;
    }

    // ---- may it happen now?

    /// <summary>
    /// Somebody of the played household is never struck out of the blue: there have been signs for a day and more, there was
    /// one more this very evening, and the player is there to do something about it. Until then it waits.
    /// </summary>
    internal static bool MayStrike(World world, CrimeState state, Plan plan, Agent target, double now)
    {
        if (!Played(world, target) || Crime.Find(world, plan.Who) is { } doer && doer.Role == "player") return true;
        var me = world.Agents.Find((agent) => agent.Role == "player");
        if (me == null || SocialModel.PostureOf(me) == "sleep") return false;
        var signs = state.Signs.Where((sign) => sign.PlanId == plan.Id && sign.Target == target.Id).ToList();
        var last = signs.Count > 0 ? signs.Max((sign) => sign.At) : 0;
        if (signs.Count >= SIGNS && now - signs.Min((sign) => sign.At) >= WARNED && now - last is >= NOTICE and < 720) return true;
        if (now - last < 720) return false;
        // They want them to know: a note goes under the door, and lies there.
        var note = new Clue { CaseId = state.Cases.Find((item) => item.Kind == "threat" && item.PlanId == plan.Id)?.Id ?? "", PlanId = plan.Id, Kind = "thing", Shows = "motive", Strength = 0.5, Points = plan.Who, Maker = plan.Who, Source = "note", Lab = true, Place = target.HomeChunkId, Spot = $"{target.HomeChunkId}/way", X = target.X, Z = target.Z, Text = "A note, pushed under the door", Reading = $"It is in {Family.NameOf(world, plan.Who)}'s hand" };
        Crime.Leave(world, note);
        Give(world, plan, "note", NOTES[Math.Min(NOTES.Length - 1, signs.Count((sign) => sign.Kind == "note"))], null);
        return false;
    }

    // ---- residents look after themselves

    internal static void HalfHour(World world, CrimeState state, double now)
    {
        if (state.Signs.Count == 0) return;
        foreach (var target in world.Agents.ToList())
        {
            if (target.Life == null || Played(world, target)) continue;
            var signs = state.Signs.Where((sign) => sign.Target == target.Id && state.Plans.Exists((plan) => plan.Id == sign.PlanId && plan.State != "over")).ToList();
            if (signs.Count == 0) continue;
            var wary = Disposition.Has(target, "anxious") ? 1 : 0;
            var evening = world.Clock.Minute is >= 18 * 60 and < 18.5 * 60;
            if (!evening) continue;
            var dice = Life.Hash(world, target.Id, "wary", Math.Floor(now / 1440));
            if (!Locked(world, target.HouseholdId) && dice < 0.3 + 0.2 * (signs.Count + wary)) Lock(world, target.HouseholdId, 3);
            if (signs.Count + wary >= 2 && dice < 0.4) TellPolice(world, target);
            if (signs.Exists((sign) => sign.About != null) && Disposition.Has(target, "forgiving")) Wants.Offer(world, target, "make_up", signs.First((sign) => sign.About != null).About, $"Make it up with {Family.NameOf(world, signs.First((sign) => sign.About != null).About)}", true);
        }
    }
}

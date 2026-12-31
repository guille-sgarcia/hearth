using System;
using System.Collections.Generic;
using System.Linq;

namespace Hearth.Core.Sim;

/// <summary>
/// How a small case ends: on the spot, without a cell or a hearing. A word, a fine, or making it good; and a thing found goes
/// back to whoever lost it. It goes by what is in the file, as an arrest does, and it can fall on the wrong one.
/// </summary>
public static class Settling
{
    /// <summary>"word", "fine" or "amends".</summary>
    public static readonly string[] HOW = { "word", "fine", "amends" };
    /// <summary>Of 100: with this much against them, saying it was not them no longer helps. Under it (from <see cref="Law.ARREST"/> on) they may still deny it.</summary>
    public const double SURE = 40;

    public static double FineFor(string kind) => kind switch { "theft" => 15, "vandalism" => 20, "brawl" => 12, _ => 8 };

    /// <summary>"Have a word with Ren", "Fine Ren 12 marks", "Have Ren say sorry".</summary>
    public static string Label(World world, string caseId, string who, string how)
    {
        var item = Crime.CaseOf(world, caseId);
        var name = Family.NameOf(world, who);
        return how switch
        {
            "word" => $"Have a word with {name}",
            "fine" => FormattableString.Invariant($"Fine {name} {FineFor(item?.Kind ?? ""):0} marks"),
            _ => item?.Kind switch { "theft" => $"Have {name} give it back", "vandalism" => $"Have {name} pay for the window", _ => $"Have {name} say sorry" },
        };
    }

    /// <summary>What comes of it, before it is done.</summary>
    public static string Note(string kind, string how) => how switch
    {
        "word" => "Costs nobody anything. It may not be the last time",
        "fine" => "They will think twice, and think less of you",
        _ => kind is "brawl" or "noise" ? "It clears the air between the two of them" : "Whoever it was done to has it back",
    };

    /// <summary>May it be settled so? The reason why not, or null.</summary>
    public static string? May(World world, string caseId, string who, string how, string by)
    {
        if (Crime.CaseOf(world, caseId) is not { State: "open" } item) return "The case is not open";
        if (Crime.IsDark(item.Kind) || item.Kind == "lost") return "That is not settled with a word";
        if (Array.IndexOf(HOW, how) < 0) return "That cannot be done";
        if (!Crime.Officer(world, by) || by == who) return "They cannot do police work now";
        if (Crime.Find(world, who) is not { } agent) return "They are not here";
        if (Crime.Find(world, by) is { } officer && (officer.HouseholdId == agent.HouseholdId || Family.Relation(world, by, who) != "")) return $"{Life.First(agent)} is one of their own. Somebody else has to do that";
        if (item.Suspects.Find((row) => row.Who == who) is not { State: "named" } suspect) return $"{Life.First(agent)} is not a suspect";
        var weight = Law.Weigh(world, item, who);
        if (!weight.MayArrest) return weight.Named ? $"There is not enough against {Life.First(agent)} yet" : $"Nothing points at {Life.First(agent)} by name yet";
        if (suspect.Denied is double had && weight.Total <= had) return $"{Life.First(agent)} says it was not them. It takes something more";
        var purse = Life.PurseOf(world, agent);
        if (how == "fine" && purse < FineFor(item.Kind)) return $"There is not enough in {Life.First(agent)}'s purse for that";
        if (how == "amends" && item.Kind is "theft" or "vandalism" && purse < (item.Marks ?? 0)) return $"There is not enough in {Life.First(agent)}'s purse to make it good";
        if (how == "amends" && (Crime.Find(world, item.Victim) == null || item.Kind is "brawl" or "noise" && Law.Kept(world, item.Victim))) return "There is nobody to make it good to";
        return null;
    }

    /// <summary>What an officer might do as a rule: what puts it right where it can, a word for the first time, a fine for the second.</summary>
    internal static string Fit(World world, Case item, string who, string by)
    {
        var again = Crime.StateOf(world).Cases.Exists((other) => other != item && other.Settled != null && other.Suspects.Exists((row) => row.Who == who && row.State == "guilty"));
        foreach (var how in again ? new[] { "fine", "amends" } : item.Kind == "noise" ? new[] { "word" } : new[] { "amends", "word" }) if (May(world, item.Id, who, how, by) == null) return how;
        return "word";
    }

    /// <summary>Settle it with them. Null: done; else why not (they may say that it was not them).</summary>
    public static string? Do(World world, string caseId, string who, string how, string by)
    {
        if (May(world, caseId, who, how, by) is { } why) return why;
        var item = Crime.CaseOf(world, caseId)!;
        var (agent, officer, suspect) = (Crime.Find(world, who)!, Crime.Find(world, by), item.Suspects.Find((row) => row.Who == who)!);
        var (name, now) = (Life.First(agent), Life.Now(world));
        var weight = Law.Weigh(world, item, who).Total;
        var truly = item.Doer == who;
        // (Whoever did it denies it often enough that a denial says little.)
        if (weight < SURE && (!truly || Life.Hash(world, item.Id + who, "denies") < (Disposition.Has(agent, "hot-headed") ? 0.6 : 0.35)))
        {
            suspect.Denied = weight;
            if (!truly && officer != null) SocialModel.NudgeFrom(world, who, by, Life.Remember(world, agent, "petty_accused", $"{Life.First(officer)} came to me about something I never did", by, -0.3, 34), ("trust", -6), ("resentment", 5));
            Crime.Note(world, "denied", item, $"{name} says it was not them", who, officer?.Id);
            return $"{name} says it was not them, and there is not enough to say otherwise";
        }
        (suspect.State, item.State, item.Closed, item.Stirred, item.Settled) = ("guilty", "solved", now, now, how);
        var victim = Crime.Find(world, item.Victim);
        var sorry = item.Kind is "brawl" or "noise";
        if (how == "fine") Life.Spend(world, agent, FineFor(item.Kind));
        if (how == "amends" && !sorry && victim != null)
        {
            Life.Spend(world, agent, item.Marks ?? 0);
            Life.Spend(world, victim, -(item.Marks ?? 0));
        }
        var text = how switch
        {
            "word" => $"{name} was spoken to",
            "fine" => FormattableString.Invariant($"{name} has paid {FineFor(item.Kind):0} marks for it"),
            _ => sorry ? $"{name} has said sorry to {Family.NameOf(world, item.Victim)}" : item.Kind == "theft" ? $"{name} has given it back" : $"{name} has paid for the window",
        };
        Life.AddMoodlet(world, agent, "petty:settled", truly ? how == "amends" ? "Put right, and that is the end of it" : "The police had a word with me" : "It was not me, and nobody listens", truly ? how == "amends" ? -2 : -5 : -8, truly ? "tense" : "angry", 1080);
        var mine = Life.Remember(world, agent, truly ? "petty_caught" : "petty_accused", truly ? $"The police knew it was me. {(how == "fine" ? "It cost me" : "I had it coming")}" : $"I had to answer for something I never did", truly ? null : officer?.Id, truly ? -0.25 : -0.55, truly ? 38 : 56);
        if (officer != null && (!truly || how == "fine")) SocialModel.NudgeFrom(world, who, by, mine, ("trust", truly ? -3 : -16), ("resentment", truly ? 4 : 18));
        if (victim != null && victim != agent)
        {
            // Now they know who it was.
            if (item.Kind is "theft" or "vandalism")
            {
                var kind = item.Kind == "theft" ? "robbed" : "petty_broke";
                var known = Life.Remember(world, victim, kind, item.Kind == "theft" ? $"{name} took {item.What}" : $"{name} broke our window", who, how == "amends" ? -0.35 : -0.6, how == "amends" ? 36 : 52);
                if (how == "amends") known.Repaired = true;
                SocialModel.NudgeFrom(world, victim.Id, who, known, ("trust", how == "amends" ? -8 : -18), ("resentment", how == "amends" ? 4 : 14));
            }
            else if (how == "amends")
            {
                foreach (var memory in victim.Memory) if (memory.About == who && memory.Kind is "petty_hit" or "petty_noise") memory.Repaired = true;
                SocialModel.Nudge(world, victim.Id, who, ("resentment", -12), ("friendship", 4));
                SocialModel.Nudge(world, who, victim.Id, ("resentment", -8), ("friendship", 3));
            }
            if (officer != null && victim != officer) SocialModel.Nudge(world, victim.Id, by, ("trust", 5), ("respect", 4));
            Life.AddMoodlet(world, victim, "petty:settled", how == "amends" && !sorry ? "It has been put right" : "Somebody saw to it", 4, "content", 720);
        }
        Careers.Settled(world, by);
        Crime.Note(world, "settled", item, $"{Crime.Title(world, item)}: {text}", who, officer?.Id);
        Life.Tell(world, text, new List<string> { who }.Concat(victim != null ? new[] { victim.Id } : Array.Empty<string>()).ToList(), Family.Played(world, agent.HouseholdId) || victim != null && Family.Played(world, victim.HouseholdId) || officer?.Role == "player", "news", 38, $"{Crime.Title(world, item)}. {text}");
        return null;
    }

    // ---- a thing found

    /// <summary>May it be handed back? The reason why not, or null.</summary>
    public static string? MayReturn(World world, string caseId, string by)
    {
        if (Crime.CaseOf(world, caseId) is not { State: "open", Kind: "lost", Settled: null } item) return "There is nothing to hand back";
        if (!Crime.Officer(world, by)) return "They cannot do police work now";
        if (!Detecting.InHand(world, item).Any((clue) => clue.Kind == "thing")) return "It has not been found yet";
        return Crime.Find(world, item.Victim) == null ? "They are not here" : null;
    }

    /// <summary>Hand it back to whoever lost it, with all that was in it. Null: done; else why not.</summary>
    public static string? Return(World world, string caseId, string by)
    {
        if (MayReturn(world, caseId, by) is { } why) return why;
        var item = Crime.CaseOf(world, caseId)!;
        var (owner, officer, now) = (Crime.Find(world, item.Victim)!, Crime.Find(world, by), Life.Now(world));
        (item.State, item.Closed, item.Stirred, item.Settled) = ("solved", now, now, "returned");
        Life.Spend(world, owner, -(item.Marks ?? 0));
        owner.Life?.Moodlets.RemoveAll((moodlet) => moodlet.Id == "petty:lost");
        Life.AddMoodlet(world, owner, "petty:settled", Scrapes.Thing(item) == "purse" ? "My purse is back, with every mark in it" : $"My {Scrapes.Thing(item)}, back where {(Scrapes.Thing(item) == "keys" ? "they belong" : "it belongs")}", 8, "happy", 1080);
        if (officer != null && officer != owner)
        {
            var kind = Life.Remember(world, owner, "kind", $"{Life.First(officer)} found my {Scrapes.Thing(item)} and brought {Scrapes.It(item.What)} back", by, 0.5, 46);
            SocialModel.NudgeFrom(world, owner.Id, by, kind, ("trust", 7), ("friendship", 5));
        }
        Careers.Settled(world, by);
        var text = $"{Life.First(owner)} has the {Scrapes.Thing(item)} back";
        Crime.Note(world, "returned", item, text, owner.Id, officer?.Id);
        Life.Tell(world, text, new() { owner.Id }, Family.Played(world, owner.HouseholdId) || officer?.Role == "player", "news", 34);
        return null;
    }
}

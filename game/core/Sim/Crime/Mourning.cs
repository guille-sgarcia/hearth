using System;
using System.Collections.Generic;
using System.Linq;

namespace Hearth.Core.Sim;

/// <summary>
/// What a killing leaves on the lane besides the case: the empty place at work and the house with the shutters closed, the ones who
/// wait for somebody to answer for it, what the lane says, and how long it takes until it can be lived with.
/// </summary>
static class Mourning
{
    /// <summary>Days a house where it happened is talked about, and a parole day's worth of patience.</summary>
    const double SPOKEN_OF = 30;

    static Memory? Grief(Agent agent, string? victim) => victim == null ? null : agent.Memory.FindLast((memory) => memory.Kind == "grief" && memory.About == victim);

    /// <summary>The day they are found: who they worked with, and where it was.</summary>
    internal static void Found(World world, Case item, string? career)
    {
        var name = Family.NameOf(world, item.Victim);
        if (career != null)
            foreach (var other in world.Agents)
                if (other.Life != null && other.Id != item.Victim && Careers.JobOf(world, other.Id)?.CareerId == career)
                    Life.AddMoodlet(world, other, "dark:post", $"{name}'s place at the {Life.WorkName(career)} is empty", -5, "sad", 2880);
        if (Layout.ChunkById(item.Place) is { Kind: "house" } house) item.House = house.Id;
    }

    /// <summary>Every morning, as long as it is not lived down.</summary>
    internal static void Morning(World world, CrimeState state, Case item, double now)
    {
        if (item.Kind != "killing" || item.Found is not double found) return;
        var days = (now - found) / 1440;
        var name = Family.NameOf(world, item.Victim);
        foreach (var agent in world.Agents)
        {
            if (agent.Life == null || !Grown.Is(agent) || agent.Id == item.Doer && agent.Role == "player" || Grief(agent, item.Victim) is not { } grief || (grief.Weight ?? 0) < 24) continue;
            // Grief that has nobody to be angry at does not lighten as it should.
            if (item.State is "open" or "cold" && days is > 2 and < 24) Life.AddMoodlet(world, agent, "dark:justice", $"Nobody has answered for {name}", -4, "angry", 1500);
        }
        // A house where it happened stands empty longer than another, and whoever moves in has been told.
        if (item.House == null || days > SPOKEN_OF) return;
        foreach (var home in world.Households)
        {
            if (home.HomeChunkId != item.House) continue;
            foreach (var id in home.MemberIds)
                if (Crime.Find(world, id) is { Life: not null } lives && Grown.Is(lives) && Family.PersonOf(world, id)?.Came >= Math.Floor(found / 1440) && !lives.Memory.Exists((memory) => memory.Kind == "dark_house"))
                {
                    Life.Remember(world, lives, "dark_house", $"They told me what happened in this house. {name} lived here", null, -0.3, 50);
                    Life.AddMoodlet(world, lives, "dark:house", "Every board creaks in this house", -4, "tense", 2880);
                }
        }
    }

    /// <summary>
    /// Nobody moves into a house where somebody lies whom nobody has found yet, nor, in the first week, into one where it happened. Asked
    /// where empty houses are listed (<see cref="Lodging.EmptyHouses"/>), so whoever is looking.
    /// </summary>
    internal static bool Shunned(World world, string house) => world.Life?.Crime?.Bodies.Exists((body) => body.Place == house) == true || world.Life?.Crime?.Cases.Exists((item) => item.House == house && item.Found is double found && Life.Now(world) - found < 7 * 1440) == true;

    /// <summary>Somebody has been made to answer for it: those who mourn can begin to put it down.</summary>
    internal static void Answered(World world, Case item)
    {
        var name = Family.NameOf(world, item.Victim);
        foreach (var agent in world.Agents)
        {
            agent.Life?.Moodlets.RemoveAll((moodlet) => moodlet.Id is "dark:fear" or "dark:justice");
            if (agent.Life == null || Grief(agent, item.Victim) is not { } grief) continue;
            grief.Weight = Math.Max(20, (grief.Weight ?? 0) - 14);
            if (Grown.Is(agent)) Life.AddMoodlet(world, agent, "dark:answered", $"Somebody has answered for {name}", 4, "content", 2880);
        }
    }

    // ---- after jail

    /// <summary>Found guilty of something dark, and the lane still knows it.</summary>
    internal static bool Marked(World world, Agent agent) => world.Life?.Crime?.Cases.Exists((item) => Crime.IsDark(item.Kind) && item.State == "solved" && item.Hearing is { Guilty: true } hearing && hearing.Who == agent.Id && item.PutRight != true) == true;

    /// <summary>A place at work for somebody who has been in jail: now and then one gives it to them, and not for a good while.</summary>
    internal static bool TurnedDown(World world, Agent agent) => Marked(world, agent) && Life.Hash(world, agent.Id, "second-chance", Math.Floor(world.Clock.Day)) > 0.2;

    /// <summary>On parole, day after day without trouble: those who have not sworn never to forgive it come round a little.</summary>
    internal static void Parole(World world, Custody custody, Agent agent)
    {
        foreach (var other in world.Agents)
        {
            if (other.Id == agent.Id || other.Life == null || other.Memory.FindLast((memory) => memory.Kind == "dark_convicted" && memory.About == agent.Id) is not { } known || known.Fade == 0) continue;
            var row = SocialModel.Feelings(world, other.Id, agent.Id);
            if (row.Resentment > 12) SocialModel.Nudge(world, other.Id, agent.Id, ("resentment", -2));
            if (row.Trust < 40 && Life.Hash(world, other.Id, "round" + custody.Id, Math.Floor(world.Clock.Day)) < 0.5) SocialModel.Nudge(world, other.Id, agent.Id, ("trust", 2));
            // Somebody who forgives easily is the first at the door.
            if (Disposition.Has(other, "forgiving") && other.Role != "player") Wants.Offer(world, other, "talk", agent.Id, $"See how {Life.First(agent)} is getting on", true);
        }
        var cold = world.Agents.Count((other) => other.Memory.Exists((memory) => memory.Kind == "dark_convicted" && memory.About == agent.Id && memory.Fade == 0));
        Life.AddMoodlet(world, agent, "dark:parole", cold > 0 ? "Some of them cross the street" : "Out, and on my best behaviour", cold > 0 ? -5 : -2, cold > 0 ? "sad" : "tense", 1500);
    }

    // ---- what is told

    /// <summary>A memory of this part in somebody else's words, or null where the life layer has its own.</summary>
    internal static string? Phrase(string kind, string teller, string about) => kind switch
    {
        "dark_guess" => $"{teller} thinks {about} had a hand in it",
        "dark_convicted" => $"{teller} will not let anybody forget what {about} did",
        "dark_attack" => $"{teller} says {about} went for them",
        "dark_sworn" => $"{teller} and {about} are sworn enemies",
        "dark_saw" => $"{teller} has seen {about} hanging about",
        "dark_manner" => $"{teller} says {about} has not been right lately",
        "dark_acquitted" or "jail_acquitted" => $"{teller} holds an arrest against {about}",
        "dark_talk" or "jail_talk" => $"{teller} says there was something in it, with {about}",
        "dark_visit" or "jail_visit" => $"{teller} has been to see {about}",
        "dark_letter" or "jail_letter" => $"{teller} had a letter from {about}",
        _ => Scrapes.Phrase(kind, teller, about),
    };

    /// <summary>What is never passed on: what one was paid or trusted to keep, and what one did.</summary>
    internal static bool Private(Memory memory) => Secrets.Is(memory);
}

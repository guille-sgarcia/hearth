using System;
using System.Collections.Generic;
using System.Linq;

namespace Hearth.Core.Sim;

/// <summary>
/// A way of working a case: how sharp (0..1), how much gets done in a day, what must speak against somebody before they are
/// arrested and by how much more than against anybody else, how many people are asked and spots gone through, and whether
/// they think of looking further than the scene.
/// </summary>
public sealed record Sleuth(string Id, double Skill, int PerDay, double Bar, double Ahead, int People, int Spots, bool Further, string Manner)
{
    /// <summary>The constable from the town: thorough enough, a little slow; he charges nobody whom a hearing would let go.</summary>
    public static readonly Sleuth Town = new("town", 0.36, 4, Law.PROVED, Law.LEAD, 7, 6, false, "calm");
    /// <summary>How a player who follows every lead goes about it, and one who arrests on the first name there is (for the trial: nothing in the game uses them).</summary>
    public static readonly Sleuth Careful = new("careful", 0.7, 9, Law.PROVED, 12, 30, 8, true, "calm");
    public static readonly Sleuth Hasty = new("hasty", 0.4, 6, Law.ARREST, 0, 5, 4, false, "firm");
}

/// <summary>One thing to do next: "search" a spot, have a clue read in the "lab", "ask" somebody, "name" or "arrest" somebody.</summary>
public sealed record Lead(string Task, string Target, string Topic = "", string Way = "", string? About = null);

/// <summary>
/// What to do next on a case, from the file alone: whoever works it, the constable from the town or a trial. It goes by the
/// same calls and the same refusals as a player, and knows nothing that is not in the file.
/// </summary>
public static class Casework
{
    /// <summary>The next thing worth doing now, or null: nothing more for today.</summary>
    public static Lead? Next(World world, string caseId, Sleuth style, string by)
    {
        if (Crime.File(world, caseId) is not { State: "open" or "charged" } file) return null;
        var today = Math.Floor(world.Clock.Day);
        foreach (var clue in file.Clues) if (clue.NeedsLab) return new("lab", clue.Id);
        foreach (var clue in file.Clues)
            if (clue.Points is { } points && points != file.Victim && points != by && !file.Knows(points) && Crime.Find(world, points) is { } known && Grown.Is(known)) return new("name", points);
        foreach (var said in file.Statements)
            if (said.Topic == "confess" && !file.Knows(said.Who)) return new("name", said.Who);
        var ranked = file.Suspects.Where((row) => row.State is not "cleared" && Crime.Find(world, row.Who) != null).OrderByDescending((row) => row.Weight.Total).ThenBy((row) => row.Who, StringComparer.Ordinal).ToList();
        // (Whom a hearing has let go is not charged on as much again. They are still looked into: that is how there comes to be more.)
        var chargeable = ranked.Where((row) => !(row.Acquitted is double proof && row.Weight.Total <= proof)).ToList();
        if (file.State == "open" && chargeable.Count > 0 && chargeable[0].Weight.Total >= style.Bar && chargeable[0].Weight.Total - (chargeable.Count > 1 ? chargeable[1].Weight.Total : 0) >= style.Ahead && Law.MayArrest(world, caseId, chargeable[0].Who, by) == null)
            return new("arrest", chargeable[0].Who);
        // Somebody whose word has been borne out is no suspect.
        foreach (var row in ranked) if (file.State == "open" && row.Weight.Vouched && row.Weight.Total < 30 && Detecting.MayClear(world, caseId, row.Who, by) == null) return new("clear", row.Who);
        // The scene first, while it is fresh.
        foreach (var spot in Detecting.Spots(world, caseId).OrderBy((spot) => spot.Id.EndsWith("/ground", StringComparison.Ordinal) ? 0 : spot.Id.EndsWith("/way", StringComparison.Ordinal) ? 1 : 2).Take(style.Spots))
            if (spot.Done < 1) return new("search", spot.Id);
        Lead? Ask(string who, string topic, string? about = null, string? way = null)
        {
            way ??= style.Manner;
            if (who == by || Detecting.MayAsk(world, caseId, who, topic, way, about) != null) return null;
            return file.Statements.Any((said) => said.Who == who && said.Topic == topic && said.About == about && said.Way == way) ? null : new("ask", who, topic, way, about);
        }
        // Those it was done to, those who found them, those who lived with them, and then up and down the lane.
        var people = world.Agents.Where((agent) => Grown.Is(agent) && agent.Id != by).OrderBy((agent) => agent.Id == file.Victim ? 0 : agent.Id == file.ReportedBy ? 1 : Family.Relation(world, file.Victim ?? "", agent.Id) != "" ? 2 : agent.HomeChunkId == file.Place ? 2 : 3)
            .ThenBy((agent) => Far(agent, file)).ThenBy((agent) => agent.Id, StringComparer.Ordinal).Take(style.People).ToList();
        var asked = 0;
        foreach (var agent in people)
        {
            // (After the first handful it is time to look at what there is so far.)
            if (asked++ >= 5) break;
            if ((Ask(agent.Id, "saw") ?? Ask(agent.Id, "heard")) is { } lead) return lead;
        }
        foreach (var row in ranked.Take(3)) if (Ask(row.Who, "where") is { } lead) return lead;
        // (What they said does not hold: they may think better of it, once.)
        foreach (var row in ranked.Take(3))
            if (file.Statements.Count((said) => said.Who == row.Who && said.Topic == "where") == 1 && file.Clashes.Any((clash) => file.Statements.Any((said) => said.Id == clash.StatementId && said.Who == row.Who)) && Ask(row.Who, "where", null, "clever") is { } lead) return lead;
        if (style.Further)
        {
            // What was bought or thrown away is not at the scene.
            foreach (var place in new[] { "cinder-street", "ellison-stall" })
                if (Detecting.Spots(world, caseId, place).FirstOrDefault() is { Done: < 1 } spot && Detecting.MaySearch(world, caseId, place) == null) return new("search", spot.Id);
            foreach (var row in ranked.Take(2))
            {
                // Is it so, what they said? Those who were there, and those who live with them, would know.
                var claim = file.Statements.LastOrDefault((said) => said.Who == row.Who && said.Claims != null)?.Claims;
                var home = Crime.Find(world, row.Who)!.HomeChunkId;
                foreach (var agent in world.Agents.Where((agent) => agent.Id != row.Who && Grown.Is(agent) && (agent.HomeChunkId == claim || agent.HomeChunkId == home || file.Statements.Any((said) => said.Who == agent.Id && said.Claims == claim && claim != null))).Take(5))
                    if (Ask(agent.Id, "about", row.Who) is { } lead) return lead;
                if (Detecting.MaySearch(world, caseId, home) == null)
                    foreach (var spot in Detecting.Spots(world, caseId, home).Take(3)) if (spot.Done < 1) return new("search", spot.Id);
            }
        }
        foreach (var agent in people) if ((Ask(agent.Id, "saw") ?? Ask(agent.Id, "heard")) is { } lead) return lead;
        if (!style.Further) return null;
        // Somebody was not at ease: another day, another way.
        foreach (var said in file.Statements)
            if (said.Uneasy && Math.Floor(said.At / 1440) < today && Ask(said.Who, said.Topic, said.About, said.Way == "clever" ? "firm" : "clever") is { } lead) return lead;
        // And those who are near to whoever it points to, about them.
        foreach (var row in ranked.Take(2))
            foreach (var agent in world.Agents.Where((agent) => agent.Id != row.Who && Grown.Is(agent)).OrderByDescending((agent) => Life.BondOf(world, agent.Id, row.Who) is { } bond && bond.Stage != "stranger" ? 1 : 0).ThenBy((agent) => agent.Id, StringComparer.Ordinal).Take(style.People / 3))
                if (Ask(agent.Id, "about", row.Who) is { } lead) return lead;
        return null;
    }

    static double Far(Agent agent, CaseFile file) => Households.DoorStep(agent.HomeChunkId) is { } door ? Math.Abs(door.X - file.X) + Math.Abs(door.Z - file.Z) : 999;

    /// <summary>Do it. What it brought is in the file.</summary>
    public static void Do(World world, string caseId, Lead lead, Sleuth style, string by)
    {
        switch (lead.Task)
        {
            case "lab": Detecting.ReadInLab(world, lead.Target, by); break;
            case "search": Detecting.Search(world, caseId, lead.Target, by, 30, style.Skill); break;
            case "ask": Detecting.Ask(world, caseId, lead.Target, by, lead.Topic, lead.Way, style.Skill, lead.About); break;
            case "name": Detecting.Name(world, caseId, lead.Target, by); break;
            case "clear": Detecting.Clear(world, caseId, lead.Target, by); break;
            case "arrest": Law.Arrest(world, caseId, lead.Target, by); break;
            case "settle": Settling.Do(world, caseId, lead.Target, lead.Topic, by); break;
            case "return": Settling.Return(world, caseId, by); break;
        }
    }

    /// <summary>What takes no time of the day: a name put on the board.</summary>
    internal static bool Free(Lead lead) => lead.Task is "name" or "clear";
}

/// <summary>
/// The constable from the town (<see cref="Crime.TOWN"/>): works the cases of a lane that has nobody in the police who could,
/// or that nobody has taken up. Seen in the notices and in the file; there is no figure walking about.
/// </summary>
static class Constable
{
    /// <summary>Days a case may lie before the town sends somebody all the same; and until the lab in town has read a thing.</summary>
    const double WAITS = 3, LAB = 0.8;

    /// <summary>Somebody here can work a case: a detective or above, or the player's own person in the police.</summary>
    internal static bool Staffed(World world, Case item) => world.Agents.Exists((agent) => Careers.HasPoliceRank(world, agent, agent.Role == "player" ? Crime.LeadRank(item.Kind) : PoliceDuty.SearchScene) && Crime.MayLead(world, item.Id, agent.Id) == null);

    /// <summary>By the half hour, in working hours: about one thing in an hour and a half.</summary>
    internal static void HalfHour(World world, CrimeState state, double now)
    {
        var minute = world.Clock.Minute;
        if (minute is < 9 * 60 or >= 18 * 60) return;
        foreach (var item in state.Cases.ToList())
        {
            // One that has lain cold as long as it was worked on is gone through once more, by whoever had it last.
            if (item.State == "cold" && item.Lead == Crime.TOWN && Crime.SecondLook(item, now) && Crime.Reopen(world, item.Id, Crime.TOWN)) item.Second = true;
            if (item.State is not ("open" or "charged") || now - (item.Reported ?? now) < 60) continue;
            if (item.Lead != Crime.TOWN)
            {
                if (item.Lead != null && Crime.Find(world, item.Lead) is { } lead && Careers.HasPoliceRank(world, lead, Crime.LeadRank(item.Kind))) continue;
                if (Staffed(world, item) && now - item.Stirred < (Crime.IsDark(item.Kind) ? WAITS : 2) * 1440) continue;
                Crime.Lead(world, item.Id, Crime.TOWN);
            }
            // Spread over the day, not all at nine.
            var slots = 18.0;
            var slot = Math.Floor((minute - 540) / 30);
            if (Math.Floor(slot * Sleuth.Town.PerDay / slots) == Math.Floor((slot - 1) * Sleuth.Town.PerDay / slots) && slot > 0) continue;
            if (item.Kind == "threat") { Warn(world, state, item, now); continue; }
            if (!Crime.IsDark(item.Kind) && item.State == "open") { Small(world, item, now); continue; }
            for (var n = 0; n < 8; n++)
            {
                if (Casework.Next(world, item.Id, Sleuth.Town, Crime.TOWN) is not { } next) break;
                if (next.Task == "lab" && Crime.ClueOf(world, next.Target) is { } clue && now - (clue.FoundAt ?? now) < LAB * 1440) break;
                Casework.Do(world, item.Id, next, Sleuth.Town, Crime.TOWN);
                if (!Casework.Free(next)) break;
            }
        }
    }

    /// <summary>A small case: the next thing on it, and the names that come out of it.</summary>
    static void Small(World world, Case item, double now)
    {
        for (var n = 0; n < 6; n++)
        {
            if (Crime.File(world, item.Id) is not { } file || SmallWork.Leads(world, file, Crime.TOWN).FirstOrDefault((lead) => lead.Task != "lab" || now - (Crime.ClueOf(world, lead.Target)?.FoundAt ?? now) >= LAB * 1440) is not { } next) return;
            Casework.Do(world, item.Id, next, Sleuth.Town, Crime.TOWN);
            if (!Casework.Free(next)) return;
        }
    }

    /// <summary>Somebody feels threatened: he hears them, has a word with whoever they name, and looks in again.</summary>
    static void Warn(World world, CrimeState state, Case item, double now)
    {
        if (item.Victim is { } victim && Detecting.MayAsk(world, item.Id, victim, "saw", "calm") == null && !item.Statements.Exists((said) => said.Who == victim))
        {
            Detecting.Ask(world, item.Id, victim, Crime.TOWN, "saw", "calm", Sleuth.Town.Skill);
            return;
        }
        foreach (var clue in Detecting.InHand(world, item).ToList())
            if (clue.Points is { } who && !Detecting.Waits(clue) && !item.Suspects.Exists((row) => row.Who == who))
            {
                Detecting.Name(world, item.Id, who, Crime.TOWN);
                Danger.Word(world, item.Id, who, Crime.TOWN);
                return;
            }
        if (now - (item.Reported ?? now) > 5 * 1440 && Crime.Close(world, item.Id, Crime.TOWN) && Crime.Find(world, item.Victim) is { } told && Family.Played(world, told.HouseholdId)) Actions.Notify(world, "The police have put it away for now. If there is anything new, tell them");
    }
}

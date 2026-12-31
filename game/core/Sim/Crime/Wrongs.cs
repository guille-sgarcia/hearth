using System;
using System.Collections.Generic;
using System.Linq;

namespace Hearth.Core.Sim;

/// <summary>Something that was truly done to somebody: by whom, what sort of thing, how deep it still goes (0..1), and the record of it.</summary>
public sealed record Wrong(string By, string Kind, double Force, string Text, string? MemoryId);

/// <summary>
/// What a person has against others, read from what they themselves remember and from nothing else. <see cref="Did"/> is the
/// one place here that says who did a thing and whom it hurt; for the stories people share it asks
/// <see cref="SocialStories.Parties"/>, as the rest of the sim does.
/// </summary>
public static class Wrongs
{
    /// <summary>Below this much weight a memory no longer counts at full.</summary>
    const double FRESH = 45;

    /// <summary>Who did what this memory is about, and to whom; null when it was nobody's doing, or cannot be told.</summary>
    internal static (string Actor, string Hurt)? Did(Agent holder, Memory memory)
    {
        if (memory.Kind == null || memory.Heard != null || memory.About == null) return null;
        switch (memory.Kind)
        {
            // Who did what to whom in a direct story is settled in one place for the whole sim. Where that cannot say, nobody
            // is blamed: an old memory that names no one is no motive.
            case "insult" or "caught_lie" or "missed_meeting" or "betrayed_secret":
                return SocialStories.Unattributed(memory) ? null : SocialStories.Parties(memory);
            // Written from the side of the one it happened to.
            case "jealous" or "dark_attack" or "robbed" or "petty_hit" or "petty_broke" or "petty_noise" or "breakup" or "offended" or "argument" or "broken_promise" or "turned_away" or "snubbed" or "rift":
                return (memory.About, holder.Id);
            default:
                return null;
        }
    }

    static double Fresh(Memory memory) => Math.Clamp((memory.Weight ?? 0) / FRESH, 0, 1) * (memory.Repaired == true ? 0.15 : 1);

    /// <summary>Everything this person has against anybody that could ever go deep, one row a thing.</summary>
    public static List<Wrong> Of(World world, Agent me)
    {
        var list = new List<Wrong>();
        void Add(string? by, string kind, double force, string text, string? id)
        {
            if (by != null && by != me.Id && force > 0.02 && Crime.Find(world, by) is { } other && Grown.Is(other)) list.Add(new(by, kind, force, text, id));
        }
        foreach (var memory in me.Memory)
        {
            if (memory.Kind == "grief") { Bereaved(world, me, memory, Add); continue; }
            if (memory.Kind == "heard") { Told(world, me, memory, Add); continue; }
            if (Did(me, memory) is not { } did || did.Hurt != me.Id) continue;
            var fresh = Fresh(memory);
            switch (memory.Kind)
            {
                // A kiss is a betrayal; a flirt is not. It is held against the partner and against the other one.
                case "jealous" when memory.Text.Contains(" kissed ", StringComparison.Ordinal):
                    Add(did.Actor, "cheated", fresh, memory.Text, memory.Id);
                    Add(memory.Participants?.FirstOrDefault((id) => id != me.Id && id != did.Actor), "cheated", fresh * 0.85, memory.Text, memory.Id);
                    break;
                // Once is a flirt. The same two again, on another day, is something else.
                case "jealous" when Again(me, memory, did.Actor):
                    Add(did.Actor, "cheated", fresh * 0.85, memory.Text, memory.Id);
                    Add(memory.Participants?.FirstOrDefault((id) => id != me.Id && id != did.Actor), "cheated", fresh * 0.7, memory.Text, memory.Id);
                    break;
                case "betrayed_secret": Add(did.Actor, "betrayed", fresh, memory.Text, memory.Id); break;
                case "robbed": Add(did.Actor, "ruined", fresh * 0.6, memory.Text, memory.Id); break;
                case "petty_broke": Add(did.Actor, "ruined", fresh * 0.6, memory.Text, memory.Id); break;
                // The same two for the first time: it stings, and it is remembered if it comes again.
                case "jealous": Add(did.Actor, "cheated", fresh * 0.3, memory.Text, memory.Id); break;
                // Small things. From somebody one likes they are nothing; it is the ones one does not like who do it "every time".
                case "offended" or "argument" or "broken_promise" or "turned_away" or "snubbed" or "rift" or "petty_noise" when !SocialStories.OwnAct(memory) && (memory.Slant ?? 0) <= -0.3:
                    Add(did.Actor, "slighted", fresh * Math.Clamp(1 - SocialModel.Feelings(world, me.Id, did.Actor).Friendship / 70, 0, 1), memory.Text, memory.Id);
                    break;
                case "petty_hit": Add(did.Actor, "shamed", fresh * 0.7, memory.Text, memory.Id); break;
                // Left by somebody (whoever did the leaving remembers it as "Broke up with").
                case "breakup" when memory.Text.EndsWith(" broke up with me", StringComparison.Ordinal): Add(did.Actor, "left", fresh, memory.Text, memory.Id); break;
                case "dark_attack": Add(did.Actor, "attacked", fresh, memory.Text, memory.Id); break;
                // Left standing at one's own wedding, in front of everybody.
                case "missed_meeting" when (memory.Slant ?? 0) <= -0.9: Add(did.Actor, "shamed", fresh, memory.Text, memory.Id); break;
                case "insult" or "caught_lie" when Public(world, me, did.Actor, memory): Add(did.Actor, "shamed", fresh * 0.8, memory.Text, memory.Id); break;
            }
        }
        foreach (var bond in world.Life?.Bonds ?? new())
        {
            if (bond.Feud != "enemies" || bond.A != me.Id && bond.B != me.Id) continue;
            var other = bond.A == me.Id ? bond.B : bond.A;
            var fell = me.Memory.FindLast((memory) => memory.Kind == "feud" && memory.About == other);
            var days = (Life.Now(world) - (bond.EnemiesSince ?? (fell != null ? fell.Day * 1440 + fell.Minute : Life.Now(world)))) / 1440;
            // A feud goes deeper the longer it lasts: a week to the bottom of it.
            Add(other, "feud", Math.Clamp(0.2 + days / 8, 0, 1), FormattableString.Invariant($"{Family.NameOf(world, other)} and I have been enemies for {Math.Floor(days):0} days"), null);
        }
        return list;
    }

    /// <summary>Somebody else was there to see it: they remember the very same thing.</summary>
    static bool Public(World world, Agent me, string actor, Memory memory)
    {
        foreach (var other in world.Agents)
            if (other.Id != me.Id && other.Id != actor && other.Memory.Exists((seen) => seen.Kind == memory.Kind && (seen.Text == memory.Text || seen.StoryId != null && seen.StoryId == (memory.StoryId ?? memory.Id)))) return true;
        return false;
    }

    /// <summary>They have seen the very same two at it before, a day or more earlier.</summary>
    static bool Again(Agent me, Memory last, string actor) => me.Memory.Exists((memory) => memory != last && memory.Kind == "jealous" && memory.About == actor && last.Day * 1440 + last.Minute - memory.Day * 1440 - memory.Minute >= 1440
        && last.Participants != null && memory.Participants != null && last.Participants.TrueForAll(memory.Participants.Contains));

    /// <summary>
    /// They did not see their partner kiss somebody: they were told, by one who did. The journal has who it was (written from that
    /// very memory), so nothing is guessed. It cuts half as deep, as it did when they heard.
    /// </summary>
    static void Told(World world, Agent me, Memory heard, Action<string?, string, double, string, string?> add)
    {
        if (heard.Told != "saw_couple" || heard.Id == null || !heard.Text.Contains(" kissing", StringComparison.Ordinal) || world.Life?.Journal is not { } journal) return;
        foreach (var entry in journal.Today.Concat(journal.Days.SelectMany((day) => day.Lines)))
        {
            if (entry.Kind != "jealous" || entry.Source != heard.Id || entry.Who.Count < 3 || entry.Who[0] != me.Id) continue;
            var fresh = Math.Clamp((heard.Weight ?? 0) / (FRESH / 2), 0, 1);
            add(entry.Who[1], "cheated", fresh * 0.7, heard.Text, heard.Id);
            add(entry.Who[2], "cheated", fresh * 0.6, heard.Text, heard.Id);
            return;
        }
    }

    /// <summary>Somebody dear was killed, and a court has said by whom. (It may be wrong, and so may they.)</summary>
    static void Bereaved(World world, Agent me, Memory grief, Action<string?, string, double, string, string?> add)
    {
        if (world.Life?.Crime is not { } state) return;
        foreach (var item in state.Cases)
            if (item.Kind == "killing" && item.Victim == grief.About && item.PutRight != true && item.Hearing is { Guilty: true } hearing)
                add(hearing.Who, "bereaved", Math.Clamp((grief.Weight ?? 0) / FRESH, 0, 1), $"{Family.NameOf(world, hearing.Who)} killed {Family.NameOf(world, item.Victim)}", grief.Id);
    }
}

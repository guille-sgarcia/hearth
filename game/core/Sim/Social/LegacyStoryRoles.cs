using System;
using System.Linq;

namespace Hearth.Core.Sim;

public static partial class SocialStories
{
    // Old saves sometimes omitted the participant list. Only infer a direction
    // from a matching account or from the subject of a known sentence.
    internal static bool NamedActor(string kind, string text, Agent person)
    {
        var name = Life.First(person);
        return kind switch
        {
            "caught_lie" => text.Contains($" caught {name} lying", StringComparison.Ordinal),
            "insult" => text.StartsWith(name + " called ", StringComparison.Ordinal) ||
                text.StartsWith(name + " mocked ", StringComparison.Ordinal) ||
                text.StartsWith(name + " accused ", StringComparison.Ordinal),
            "betrayed_secret" => text.StartsWith(name + " told ", StringComparison.Ordinal),
            "missed_meeting" => text.StartsWith(name + " left ", StringComparison.Ordinal) ||
                text.StartsWith(name + " never came", StringComparison.Ordinal),
            _ => false
        };
    }

    internal static void RestoreRoles(World world)
    {
        // Keep the original evidence independent of the order agents are loaded.
        var names = world.Agents.Select(a => (a.Id, a.Name))
            .Concat((world.Life?.Family?.People ?? new()).Select(p => (p.Id, p.Name))).Distinct().ToArray();
        string? Unique(string name)
        {
            var ids = names.Where(p => name.Length > 0 && (p.Name == name || p.Name.Split(' ')[0] == name))
                .Select(p => p.Id).Distinct().Take(2).ToArray();
            return ids.Length == 1 ? ids[0] : null;
        }
        string? Owner(string text)
        {
            const string marker = " belonging to ";
            var at = text.IndexOf(marker, StringComparison.Ordinal);
            return at < 0 ? null : Unique(text[(at + marker.Length)..]);
        }
        var accounts = world.Agents.SelectMany(a => a.Memory.Where(m => m.Kind != null && ActorFirst(m.Kind))
            .Select(m => (Holder: a.Id, Fact: m, Ids: m.Participants?.ToArray()))).ToArray();
        var listeners = accounts.Where(x => x.Fact.Kind == "betrayed_secret" && x.Ids is { Length: 3 } ids &&
            x.Holder == ids[1] && x.Fact.About == ids[0]).ToArray();

        foreach (var (holder, m, ids) in accounts)
        {
            if (m.Kind == "missed_meeting" && m.Text.Contains(" missed their ", StringComparison.Ordinal))
            {
                m.Kind = "mutual_miss";
                m.Slant = -0.15;
                continue;
            }
            if (m.Kind == "betrayed_secret" && ids is { Length: 3 } && ids[0] == holder && ids[1] == m.About)
            {
                // [W,A,L] on next, [A,L,O] on later unversioned saves.
                var matches = listeners.Where(x => x.Fact.Day == m.Day && x.Fact.Minute == m.Minute);
                var owners = matches.Where(x => x.Ids![0] == ids[1] && x.Holder == ids[2])
                    .Select(x => x.Ids![2]).Distinct().ToArray();
                // A lost listener can still be matched through the two accounts
                // written by the actor at disclosure (listener and owner).
                if (owners.Length == 0)
                {
                    var paired = accounts.Where(x => x.Holder == ids[1] && x.Fact.Kind == m.Kind &&
                        x.Fact.Day == m.Day && x.Fact.Minute == m.Minute && x.Ids is { Length: 2 } pair &&
                        pair[0] == ids[1] && x.Fact.About == pair[1]).Select(x => x.Ids![1]).Distinct().ToArray();
                    if (paired.Contains(ids[2])) owners = paired.Where(id => id != ids[2]).ToArray();
                }
                var actorCopy = matches.Any(x => x.Ids!.SequenceEqual(ids));
                if (actorCopy && owners.Length == 0) continue;
                var owner = owners.Length == 1 ? owners[0] : owners.Length == 0 ? Owner(m.Text) : null;
                if (actorCopy || owner == null || owner == ids[1] || owner == ids[2])
                {
                    m.Participants = null;
                    continue;
                }
                m.Participants = new() { holder, ids[2], ids[1], owner };
                continue;
            }
            if (ids is { Length: >= 2 } || m.About is not { } other) continue;
            var copies = accounts.Where(x => x.Holder == other && x.Fact.About == holder && x.Fact.Kind == m.Kind &&
                x.Fact.Day == m.Day && (x.Fact.Minute == m.Minute || x.Fact.Text == m.Text) && x.Ids is { Length: 2 } pair &&
                pair.Contains(holder) && pair.Contains(other)).Select(x => x.Ids![0]).Distinct().ToArray();
            if (copies.Length > 1) continue;
            var actor = copies.SingleOrDefault();
            if (actor == null)
            {
                var named = world.Agents.Where(a => NamedActor(m.Kind!, m.Text, a) && Unique(Life.First(a)) == a.Id).ToArray();
                if (named.Length != 1) continue;
                actor = named[0].Id;
            }
            if (actor != holder && actor != other) continue;
            var hurt = actor == holder ? other : holder;
            if (m.Kind == "betrayed_secret")
            {
                if (Owner(m.Text) != hurt) continue;
            }
            else if (copies.Length == 0)
            {
                var target = world.Agents.Find(a => a.Id == hurt);
                if (target == null || Unique(Life.First(target)) != hurt) continue;
                var name = Life.First(target);
                if (m.Kind == "caught_lie" ? !m.Text.StartsWith(name + " caught ", StringComparison.Ordinal)
                    : !m.Text.Contains(" " + name + " ", StringComparison.Ordinal)) continue;
            }
            m.Participants = new() { actor, hurt };
        }
        // The listener's ID for this event is shared by all reports of it.
        // A report can have several subsequent tellers, each with a different ID.
        foreach (var (holder, m, _) in accounts)
        {
            if (m.Kind != "betrayed_secret" || m.Participants is not { } people) continue;
            var candidates = listeners.Where(x => x.Fact.Day == m.Day && x.Fact.Minute == m.Minute &&
                (people.Count switch
                {
                    4 => x.Ids![0] == people[2] && x.Holder == people[1] && x.Ids[2] == people[3],
                    3 => x.Ids!.SequenceEqual(people),
                    2 => x.Ids![0] == people[0] && (x.Ids[2] == people[1] || x.Holder == people[1]),
                    _ => false
                })).Take(2).ToArray();
            if (candidates.Length != 1) continue;
            var listener = candidates[0];
            m.StoryId = listener.Fact.Id;
            if (people.Count == 2 && holder == people[0] && people[1] == listener.Holder)
                m.Participants = new(listener.Ids!);
        }
        foreach (var (holder, m, _) in accounts)
            if (m.Kind == "caught_lie" && m.Participants is { Count: 2 } pair && pair[0] == holder && pair[1] == m.About)
                (m.Kind, m.About) = ("admitted_lie", null);
        foreach (var holder in world.Agents)
        foreach (var m in holder.Memory)
            if (m.Kind == "heard" && m.Told == "betrayed_secret" && m.From != null &&
                holder.Memory.Any(other => other.Kind == "betrayed_secret" && other.From == m.From))
                m.Repaired = true;
    }
}

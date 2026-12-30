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

    static Agent? UniqueResident(World world, Func<Agent, bool> matches)
    {
        var candidates = world.Agents.Where(matches).Take(2).ToArray();
        return candidates.Length == 1 ? candidates[0] : null;
    }

    internal static void RestoreRoles(World world)
    {
        foreach (var holder in world.Agents)
        foreach (var m in holder.Memory)
        {
            if (m.Kind == "heard" && m.Told == "betrayed_secret" && m.From != null &&
                holder.Memory.Any(other => other.Kind == "betrayed_secret" && other.From == m.From))
                m.Repaired = true;
            if (m.Kind == "missed_meeting" && m.Text.Contains(" missed their ", StringComparison.Ordinal))
            {
                m.Kind = "mutual_miss";
                m.Slant = -0.15;
            }
            if (m.Kind == "betrayed_secret" && m.Participants is { Count: 2 } pair && pair[0] == holder.Id &&
                world.Agents.Find(a => a.Id == pair[1])?.Memory.Find(x => x.Kind == m.Kind && x.Day == m.Day &&
                    x.Text == m.Text && x.Participants is { Count: 3 } people && people[0] == holder.Id) is { } listenerCopy)
                m.Participants = new(listenerCopy.Participants!);
            if (m.Kind == "betrayed_secret" && m.Participants is { Count: 3 } ids && ids[0] == holder.Id &&
                m.Text.StartsWith("Saw: ", StringComparison.Ordinal))
            {
                const string marker = " belonging to ";
                var index = m.Text.IndexOf(marker, StringComparison.Ordinal);
                var name = index < 0 ? "" : m.Text[(index + marker.Length)..];
                var owner = name.Length == 0 ? null : UniqueResident(world, a => Life.First(a) == name || a.Name == name);
                m.Participants = owner == null ? null : new() { holder.Id, ids[2], ids[1], owner.Id };
            }
            // A witness without a unique owner cannot be recovered as a direct victim.
            if (m.Text.StartsWith("Saw: ", StringComparison.Ordinal)) continue;
            if (!Unattributed(m) || world.Agents.Find(a => a.Id == m.About) is not { } otherPerson) continue;
            var copy = otherPerson.Memory.Find(x => x.Kind == m.Kind && x.Day == m.Day && x.About == holder.Id &&
                (x.Minute == m.Minute || x.Text == m.Text) && x.Participants is { Count: 2 });
            var actor = copy?.Participants?[0];
            // CleanMemory already converted the liar’s old copy to an admission.
            if (m.Kind == "caught_lie" && otherPerson.Memory.Exists(x => x.Kind == "admitted_lie" &&
                x.Day == m.Day && x.Participants is { Count: 2 } pairIds && pairIds[1] == holder.Id &&
                (x.Minute == m.Minute || x.Text == m.Text))) actor = otherPerson.Id;
            if (actor == null)
            {
                var named = UniqueResident(world, a => NamedActor(m.Kind!, m.Text, a));
                if (named == null || named != holder && named != otherPerson) continue;
                actor = named.Id;
            }
            m.Participants = new() { actor, actor == holder.Id ? otherPerson.Id : holder.Id };
            if (m.Kind == "caught_lie" && actor == holder.Id)
            {
                m.Kind = "admitted_lie";
                m.About = null;
            }
        }
    }
}

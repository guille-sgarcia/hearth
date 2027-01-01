using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Hearth.Core.Menu;
using Hearth.Core.Sim;
using World = Hearth.Core.Sim.World;

namespace Hearth.Core.Tests.Sim;

/// <summary>Review tool: the player's part in <see cref="LongLives"/> where there are cards. Two in three are answered, by the dice; the rest are left to lapse.</summary>
public static class ReviewCards
{
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<World, HashSet<string>> SEEN = new();
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<World, List<StoryPast>> ALL = new();

    public static World Fresh(double seed) => NewGames.Begin(new NewGame(NewGames.FRESH, seed), 0.5);

    public static void Answer(World w, Random random)
    {
        var all = ALL.GetOrCreateValue(w);
        foreach (var row in w.Life?.Story?.Past ?? new()) if (all.All((one) => one != row)) all.Add(row);
        if (Director.Waiting(w) is not { } card) return;
        if (!SEEN.GetOrCreateValue(w).Add(card.Id) && card.Kind != "goal") return;
        if (card.Kind != "goal" && random.Next(3) == 0) return;
        Director.Answer(w, card.Id, card.Choices[random.Next(card.Choices.Count)].Id);
    }

    public static void Figures(World w, StreamWriter file)
    {
        var s = w.Life!.Story!;
        var all = ALL.GetOrCreateValue(w);
        file.WriteLine($"STORY open {s.Open.Count} errands {s.Errands.Count} later {s.Later.Count} past {s.Past.Count} endings {s.Endings.Count} round {s.Round?.Count ?? 0}; so far {all.Count}: done {all.Count((r) => r.Done == true)} missed {all.Count((r) => r.Done == false)} none {all.Count((r) => r.Answer == Director.NONE)} overtaken {all.Count((r) => r.Answer == "")}; {string.Join(" ", all.GroupBy((r) => r.Kind).OrderByDescending((g) => g.Count()).Select((g) => $"{g.Key}={g.Count()}"))}");
    }
}

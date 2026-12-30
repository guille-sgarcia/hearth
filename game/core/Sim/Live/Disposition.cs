using System;
using System.Collections.Generic;
using System.Linq;

namespace Hearth.Core.Sim;

/// <summary>Named traits layer over the five axes. Each has a particular pastime, a reluctance,
/// a response to seeing a row, and a standing mood that depends on the person's circumstances.</summary>
public sealed partial record Disposition(string Id, string Fixture, string Activity, string Clip, string Likes, string Avoids,
    string Reaction, string Axis, int Delta, string Feeling, string Mood, Func<Agent, bool> When, string Line, string Aside)
{
    public string Name => char.ToUpperInvariant(Id[0]) + Id[1..];
    public ObjectOffer Offer => new("trait:" + Id, Activity, Clip is "work" or "read" or "exercise" or "rinse" or "tidy" or "dance" ? "work" : "sit", Clip, 15);

    public static readonly Disposition[] All =
    {
        new("jealous", "phone", "Call for reassurance", "call", "seek", "visit",
            "Whose side are they on?", "trust", -3, "tense", "Feeling left out", a => a.Needs.Social < 40,
            "You'd tell me if something changed, wouldn't you?", "They seemed close, those two."),
        new("hot-headed", "bench", "Run off some steam", "exercise", "fun", "comfort",
            "Ready to jump in", "resentment", 6, "angry", "Short fuse on an empty stomach", a => a.Needs.Hunger < 40,
            "I had to count to ten. Twice.", "Go on, say it straight."),
        new("romantic", "desk", "Write a love letter", "work", "seek", "tend",
            "Hates to see a rift", "closeness", -2, "happy", "Head in the clouds", a => a.Needs.Social > 75,
            "I keep every letter anyone sends me.", "There ought to be flowers on every table."),
        new("loner", "lounge", "Take the quiet corner", "recline", "comfort", "seek",
            "Glad to be out of it", "familiarity", 1, "content", "Room to breathe", a => a.Action?.Type != "talk" && a.Needs.Social < 60,
            "Sometimes I take the long way home for the quiet.", "Two's plenty for me."),
        new("ambitious", "desk", "Rehearse a promotion pitch", "work", "work", "comfort",
            "That won't impress the boss", "respect", -5, "tense", "Falling behind", a => a.Needs.Purpose < 50,
            "What do you reckon the next rung pays?", "There's a place for me at the top."),
        new("lazy", "bed", "Take a duvet break", "recline", "comfort", "work",
            "Even arguing looks tiring", "respect", -1, "happy", "A good lie-in", a => a.Needs.Energy > 90,
            "That's a job for tomorrow.", "If you need me, I'll be horizontal."),
        new("generous", "counter", "Pack a neighbour's lunch", "work", "visit", "tend",
            "Wants to help them patch things up", "friendship", 2, "happy", "Something to spare", a => a.Needs.Hunger > 80,
            "I've made enough for two.", "Borrow mine. No hurry bringing it back."),
        new("gossip", "phone", "Ring round for news", "call", "seek", "study",
            "Now that's a story", "familiarity", 6, "tense", "Out of the loop", a => a.Needs.Social < 50,
            "You didn't hear this from me.", "There's a new version going round."),
        new("bookish", "bookcase", "Read one more chapter", "read", "fun", "visit",
            "That sounded like a villain's speech", "respect", -2, "happy", "Lost in a book", a => a.Action?.Clip == "read",
            "I stayed up to finish it.", "The ending's better in the book."),
        new("outdoorsy", "bench", "Watch the birds", "admire", "event", "study",
            "Wishes they'd take a walk", "resentment", 1, "happy", "Fresh air", a => !Weathers.IsSheltered(a.X, a.Z),
            "Did you hear the blackbirds at dawn?", "Even a wet walk clears my head."),
        new("family-minded", "table", "Lay places for everyone", "tidy", "social", "tend",
            "Worried about the household", "trust", -2, "happy", "A night under our roof", Commute.AtHome,
            "There's always a place at our table.", "I still cook it just like we used to at home."),
        new("vain", "sink", "Perfect a hairstyle", "rinse", "wash", "tend",
            "What a public spectacle", "respect", -4, "tense", "Not presentable", a => Needs.MotiveLevelsOf(a).Hygiene < 55,
            "Does this colour suit me?", "Good light makes all the difference."),
        new("forgiving", "desk", "Write a peace offering", "work", "seek", "tend",
            "Everyone has bad days", "resentment", -5, "content", "Ready to start over", a => a.Memory.Any(m => m.Kind == "argument"),
            "We've all said things we regret.", "Tomorrow's a clean page."),
        new("grudge-holder", "desk", "Write down old scores", "work", "work", "seek",
            "Won't forget who started it", "trust", -6, "angry", "Still smarting", a => a.Memory.Any(m => m.Slant < -0.4),
            "I remember exactly what was said.", "Sorry doesn't put it back together."),
        new("playful", "stereo", "Make up a dance", "dance", "fun", "work",
            "Trying to break the tension", "closeness", 1, "happy", "On a roll", a => Needs.MotiveLevelsOf(a).Fun > 80,
            "Bet I can make you laugh.", "Quick, pick a number."),
        new("anxious", "sink", "Cool wrists and count breaths", "rinse", "comfort", "visit",
            "Shaken by shouting", "friendship", -4, "tense", "Too tired to stop worrying", a => a.Needs.Energy < 45,
            "I went back to check the door twice.", "What if the weather turns?")
    };

    static readonly Dictionary<string, Disposition> Index = All.ToDictionary(d => d.Id);
    public static bool Known(string id) => !string.IsNullOrEmpty(id) && Index.ContainsKey(id);
    public static List<string> Clean(IEnumerable<string> ids) => ids.Where(Known).Distinct().TakeLast(3).ToList();
    internal static List<string> Classic(string id) => id switch
    {
        "mira" => new() { "ambitious", "bookish" }, "jonah" => new() { "generous", "romantic" },
        "adele" => new() { "family-minded", "gossip" }, "ren" => new() { "playful", "hot-headed" },
        "nia" => new() { "outdoorsy", "forgiving" }, "soren" => new() { "loner", "lazy" },
        "maren" => new() { "jealous", "grudge-holder" }, "tess" => new() { "anxious", "generous" },
        "hugo" => new() { "vain", "bookish" },
        _ => All.Where(d => d.Id != "romantic").OrderBy(d => Life.StoryHash(17, id, d.Id)).Take(2).Select(d => d.Id).ToList()
    };

    public static IEnumerable<Disposition> Of(Agent a)
    {
        if (a.Life?.Traits is not { } ids) yield break;
        foreach (var id in ids.Take(3))
            if (Index.TryGetValue(id, out var d) && (d.Id != "romantic" || Grown.Is(a))) yield return d;
    }

    public double Bias(Intent i) => i.OfferId == "trait:" + Id ? 35 : i.Type == Likes ? 15 : i.Type == Avoids ? -32 : 0;

    internal static void Consider(World w, Agent a, Action<double, Intent> consider)
    {
        foreach (var d in Of(a))
        {
            if (w.Clock.Minute is >= 1020 and < 1290 && a.Needs.Hunger >= 38 && a.Needs.Energy >= 30)
                d.Evening(w, a, consider);
            if (Works.Did(w, $"trait:{d.Id}:{a.Id}")) continue;
            foreach (var obj in w.Objects)
            {
                if (ObjectActions.FixtureOf(obj) != d.Fixture || obj.Unreachable == true ||
                    (d.Fixture != "bench" && obj.ChunkId != a.HomeChunkId) ||
                    !Households.MayEnter(w, a, obj) || ObjectActions.ReservedBy(w, obj.Id, a.Id)) continue;
                var distance = Math.Abs(a.X - obj.UseX) + Math.Abs(a.Z - obj.UseZ);
                consider(32 - distance * 0.35, Intent.Use(d.Clip switch
                {
                    "work" or "tidy" => "work", "rinse" => "wash", "call" => "social", "recline" => "comfort", _ => "fun"
                }, obj.Id, d.Offer.Id));
            }
        }
    }

    internal static void Finished(World w, Agent a, string? label)
    {
        foreach (var d in Of(a))
        {
            if (d.Activity != label) continue;
            Works.Note(w, $"trait:{d.Id}:{a.Id}");
            Life.AddMoodlet(w, a, "trait:" + d.Id, $"{d.Name}: {label}", 4, "happy", 180);
            if (d.Id == "generous")
            {
                var neighbour = w.Agents.Where(p => p.HouseholdId != a.HouseholdId && Sight.Between(p, a, 6))
                    .OrderBy(p => p.Needs.Hunger).FirstOrDefault();
                if (neighbour != null)
                {
                    neighbour.Needs.Hunger = Needs.ClampNeed(neighbour.Needs.Hunger + 30);
                    SocialModel.Nudge(w, neighbour.Id, a.Id, ("friendship", 4));
                    Life.Remember(w, neighbour, "gift", $"{Life.First(a)} packed me a lunch", a.Id, 0.65, 48);
                }
            }
            if (d.Id == "family-minded")
                foreach (var other in w.Agents.Where(p => p.Id != a.Id && p.HouseholdId == a.HouseholdId && Sight.Between(p, a, 6)))
                {
                    Life.AddMoodlet(w, other, "place-set", $"{Life.First(a)} saved me a place", 4, "happy", 180);
                    SocialModel.Nudge(w, other.Id, a.Id, ("closeness", 3));
                }
            if (d.Id == "forgiving")
                foreach (var other in a.Memory.Where(m => m.Kind == "argument" && m.About != null).Select(m => m.About!).Distinct())
                    SocialModel.Nudge(w, a.Id, other, ("resentment", -5));
        }
    }

    internal static void SawRow(World w, Agent me, Agent starter)
    {
        foreach (var d in Of(me))
        {
            SocialModel.Nudge(w, me.Id, starter.Id, (d.Axis, d.Delta));
            Life.AddMoodlet(w, me, "row:" + d.Id, $"{d.Name}: {d.Reaction}", d.Id is "gossip" or "forgiving" ? 3 : -3,
                d.Id is "gossip" or "forgiving" ? "content" : d.Id is "hot-headed" or "grudge-holder" ? "angry" : "tense", 120);
        }
    }
}

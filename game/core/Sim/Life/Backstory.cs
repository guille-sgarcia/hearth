using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Js;

namespace Hearth.Core.Sim;

// A person's starting history, written in the creator's Story tab: who they are (traits), what they
// want and fear, how they know the people around them, and a memory or two. On commit it becomes
// ordinary life data (feelings, bonds, kin, memories, a want, fears), so the person arrives with a
// story already in motion and the sim carries it on like any other.

/// <summary>How this person knows someone. <c>With</c> is an agent id, or <c>member:N</c> for a person still being made in the creator.</summary>
public sealed record BackstoryTie(string With, string Kind);

/// <summary>A seeded past memory: one of the life layer's kinds, a short line, who it is about, and how long ago.</summary>
public sealed record BackstoryMemory(string Kind, string Label, string? About = null, double DaysAgo = 7);

/// <summary>The whole starting history. Every list may be empty; <c>Want</c> null leaves the wants to roll as usual.</summary>
public sealed record Backstory
{
    public IReadOnlyList<string> Traits { get; init; } = Array.Empty<string>();
    public string? Want { get; init; }
    public string? WantTarget { get; init; }
    public IReadOnlyList<string> Fears { get; init; } = Array.Empty<string>();
    public IReadOnlyList<BackstoryTie> Ties { get; init; } = Array.Empty<BackstoryTie>();
    public IReadOnlyList<BackstoryMemory> Memories { get; init; } = Array.Empty<BackstoryMemory>();

    public static readonly Backstory EMPTY = new();

    public bool IsEmpty => Traits.Count == 0 && Want == null && Fears.Count == 0 && Ties.Count == 0 && Memories.Count == 0;

    /// <summary>The tie with one person (the last one written wins), or null.</summary>
    public string? TieWith(string who) => Ties.LastOrDefault((tie) => tie.With == who)?.Kind;

    public Backstory WithTie(string who, string? kind)
    {
        var ties = Ties.Where((tie) => tie.With != who).ToList();
        if (kind != null && kind != "strangers") ties.Add(new BackstoryTie(who, kind));
        return this with { Ties = ties };
    }

    public Backstory WithTrait(string trait, bool on)
    {
        var def = Life.TraitDef(trait);
        var list = Traits.Where((t) => t != trait && (!on || def == null || Life.TraitDef(t)?.Axis != def.Axis)).ToList();
        if (on && def != null) list.Add(trait);
        while (list.Count(Disposition.Known) > 3) list.RemoveAt(list.FindIndex(Disposition.Known));
        return this with { Traits = list };
    }

    public Backstory WithFear(string fear, bool on)
    {
        var list = Fears.Where((f) => f != fear).ToList();
        if (on) list.Add(fear);
        // Two fears at most: the oldest goes.
        while (list.Count > Life.MAX_FEARS) list.RemoveAt(0);
        return this with { Fears = list };
    }
}

/// <summary>A trait word and the axis it sets (Traits.Sociability..., or the night-owl flag).</summary>
public sealed record TraitDef(string Id, string Label, string Axis, double Value);

/// <summary>
/// A kind of tie: the feelings each side holds (unset axes are left as they are), the bond's romance
/// and feud, kin, the base sim's affinity, and the memory each side keeps of it.
/// </summary>
public sealed record TieDef(
    string Id, string Label, string Group,
    IReadOnlyDictionary<string, double> Mine, IReadOnlyDictionary<string, double>? Theirs,
    string Romance = "", string Feud = "", string? Kin = null, double Affinity = 0,
    string? MemoryKind = null, string? MemoryText = null, double Slant = 0, double Weight = 0, double Years = 3);

/// <summary>A memory kind the Story tab offers, with its default feeling and the line it suggests.</summary>
public sealed record MemoryKindDef(string Id, string Label, double Slant, double Weight, bool About, string Example);

/// <summary>A starting want: its kind, the line, and whether it is about someone.</summary>
public sealed record WantDef(string Kind, string Label, bool Targeted);

/// <summary>Someone the new person might know: an agent, or a person still being made (<c>member:N</c>).</summary>
public sealed record StoryPerson(string Id, string First, string Family, string Home, double Years, bool SameHome);

public static partial class Life
{
    public const int MAX_FEARS = 2;
    public const int MAX_STORY_MEMORIES = 2;
    /// <summary>Seeded memories are formative: they fade at half the usual rate.</summary>
    public const double STORY_FADE = NOTABLE_FADE * 0.5;

    public static readonly IReadOnlyList<TraitDef> TRAITS = new[]
    {
        new TraitDef("outgoing", "Outgoing", "sociability", 0.85), new TraitDef("shy", "Shy", "sociability", 0.2),
        new TraitDef("diligent", "Hard-working", "diligence", 0.85), new TraitDef("easygoing", "Easygoing", "diligence", 0.25),
        new TraitDef("lighthearted", "Light-hearted", "playfulness", 0.85), new TraitDef("serious", "Serious", "playfulness", 0.2),
        new TraitDef("neat", "Neat", "neatness", 0.85), new TraitDef("messy", "Messy", "neatness", 0.15),
        new TraitDef("night_owl", "Night owl", "nightOwl", 1), new TraitDef("early_bird", "Early bird", "nightOwl", 0),
    }.Concat(Disposition.All.Select(d => new TraitDef(d.Id, d.Name, d.Id, 0))).ToArray();

    public static TraitDef? TraitDef(string id) => TRAITS.FirstOrDefault((t) => t.Id == id);

    public static readonly string[] FEAR_KINDS = { "alone", "rejection", "job", "mess", "dark" };

    static IReadOnlyDictionary<string, double> F(params (string, double)[] axes) => axes.ToDictionary((a) => a.Item1, (a) => a.Item2);

    public static readonly IReadOnlyList<TieDef> TIES = new[]
    {
        new TieDef("acquaintances", "Know each other a little", "friendly", F(("familiarity", 36), ("friendship", 34), ("trust", 32)), null, Affinity: 12, Years: 1),
        new TieDef("neighbours", "Neighbours for years", "friendly", F(("familiarity", 55), ("friendship", 42), ("trust", 40)), null, Affinity: 22, Years: 5),
        new TieDef("friends", "Friends", "friendly", F(("familiarity", 62), ("friendship", 56), ("trust", 52), ("closeness", 36)), null, Affinity: 40, Years: 2),
        new TieDef("old_friends", "Old friends", "friendly", F(("familiarity", 86), ("friendship", 72), ("trust", 68), ("closeness", 56), ("respect", 56)), null,
            Affinity: 62, MemoryKind: "friends", MemoryText: "Known {0} for years", Slant: 0.6, Weight: 55, Years: 12),
        new TieDef("best_friends", "Best friends", "friendly", F(("familiarity", 92), ("friendship", 88), ("trust", 82), ("closeness", 72), ("respect", 60)), null,
            Affinity: 76, MemoryKind: "friends", MemoryText: "{0} is my best friend", Slant: 0.7, Weight: 62, Years: 8),
        new TieDef("siblings", "Siblings", "family", F(("familiarity", 95), ("friendship", 62), ("trust", 60), ("closeness", 62)), null, Kin: "sibling", Affinity: 48, Years: 20),
        new TieDef("family", "Family", "family", F(("familiarity", 88), ("friendship", 60), ("trust", 62), ("closeness", 58)), null, Kin: "family", Affinity: 45, Years: 15),
        new TieDef("dating", "Dating", "romance", F(("familiarity", 66), ("friendship", 58), ("trust", 55), ("closeness", 52), ("attraction", 66)), null,
            Romance: "dating", Affinity: 55, MemoryKind: "together", MemoryText: "Started seeing {0}", Slant: 0.6, Weight: 52, Years: 0.3),
        new TieDef("partners", "Partners", "romance", F(("familiarity", 92), ("friendship", 74), ("trust", 72), ("closeness", 74), ("attraction", 72)), null,
            Romance: "partners", Affinity: 70, MemoryKind: "together", MemoryText: "Made a life with {0}", Slant: 0.7, Weight: 60, Years: 6),
        new TieDef("secret_crush", "Secretly fond of", "romance", F(("familiarity", 46), ("friendship", 50), ("attraction", 70)), F(("familiarity", 42), ("friendship", 42)),
            Romance: "attracted", Affinity: 30, MemoryKind: "crush", MemoryText: "Can't stop thinking about {0}", Slant: 0.5, Weight: 48, Years: 1),
        new TieDef("exes", "Exes", "sore", F(("familiarity", 82), ("friendship", 24), ("trust", 22), ("attraction", 20), ("resentment", 40)), null,
            Romance: "ex", Affinity: -12, MemoryKind: "breakup", MemoryText: "{0} and I broke up", Slant: -0.6, Weight: 62, Years: 2),
        new TieDef("rivals", "Rivals from school", "sore", F(("familiarity", 70), ("friendship", 22), ("respect", 46), ("resentment", 50)), null,
            Feud: "rivals", Affinity: -20, MemoryKind: "feud", MemoryText: "{0} and I were rivals at school", Slant: -0.45, Weight: 46, Years: 15),
        new TieDef("enemies", "Can't stand each other", "sore", F(("familiarity", 62), ("friendship", 8), ("trust", 8), ("resentment", 72)), null,
            Feud: "enemies", Affinity: -40, MemoryKind: "argument", MemoryText: "{0} and I had a terrible row", Slant: -0.7, Weight: 60, Years: 1),
    };

    public static TieDef? TieDef(string id) => TIES.FirstOrDefault((t) => t.Id == id);

    public static readonly IReadOnlyList<MemoryKindDef> MEMORY_KINDS = new[]
    {
        new MemoryKindDef("kind", "A kindness", 0.6, 56, true, "{0} helped me move in"),
        new MemoryKindDef("good_talk", "A long talk", 0.5, 50, true, "Talked with {0} all night"),
        new MemoryKindDef("gift", "A gift", 0.6, 52, true, "{0} gave me something lovely"),
        new MemoryKindDef("meal", "A meal together", 0.5, 46, true, "Dinner with {0}"),
        new MemoryKindDef("confided", "A secret shared", 0.6, 54, true, "{0} told me a secret"),
        new MemoryKindDef("kept_promise", "A promise kept", 0.55, 50, true, "{0} kept their word"),
        new MemoryKindDef("first_kiss", "A first kiss", 0.7, 60, true, "Kissed {0}"),
        new MemoryKindDef("argument", "An argument", -0.6, 58, true, "Had words with {0}"),
        new MemoryKindDef("broken_promise", "A broken promise", -0.7, 60, true, "{0} let me down"),
        new MemoryKindDef("turned_away", "Turned away", -0.55, 50, true, "{0} shut the door on me"),
        new MemoryKindDef("breakup", "A breakup", -0.7, 64, true, "{0} and I broke up"),
        new MemoryKindDef("moved_in", "A new home", 0.5, 50, false, "Moved to Cinder Lane"),
        new MemoryKindDef("promoted", "A big break", 0.7, 60, false, "Landed a good job"),
        new MemoryKindDef("lost_job", "Lost a job", -0.8, 66, false, "Lost my last job"),
    };

    public static MemoryKindDef? MemoryKindDef(string id) => MEMORY_KINDS.FirstOrDefault((m) => m.Id == id);

    public static readonly IReadOnlyList<WantDef> START_WANTS = new[]
    {
        new WantDef("talk", "Talk to {0}", true), new WantDef("meet_new", "Get to know {0}", true), new WantDef("date", "Flirt with {0}", true),
        new WantDef("make_up", "Make up with {0}", true), new WantDef("gift", "Bring {0} a small gift", true),
        new WantDef("cook", "Cook something good", false), new WantDef("fix_house", "Fix up the house", false), new WantDef("fun", "Have some fun", false),
        new WantDef("read", "Read something", false), new WantDef("promotion", "Get promoted", false), new WantDef("rest", "Get a proper sleep", false),
    };

    public static WantDef? WantDef(string kind) => START_WANTS.FirstOrDefault((w) => w.Kind == kind);

    /// <summary>The tie a story person can have with another, as the tab offers it: romance only where it could happen.</summary>
    public static bool TieFits(TieDef tie, double yearsA, double yearsB)
    {
        if (tie.Group != "romance" && tie.Romance == null) return true;
        return Grown.Fits(yearsA, yearsB);
    }

    /// <summary>A backstory with everything unknown dropped and the limits kept (two fears, two memories, one tie per person).</summary>
    public static Backstory CleanBackstory(Backstory story, string? self = null)
    {
        var traits = new List<string>();
        foreach (var t in story.Traits ?? Array.Empty<string>())
        {
            var def = TraitDef(t);
            if (def == null) continue;
            traits.RemoveAll((have) => TraitDef(have)!.Axis == def.Axis);
            traits.Add(t);
        }
        while (traits.Count(Disposition.Known) > 3) traits.RemoveAt(traits.FindIndex(Disposition.Known));
        var fears = (story.Fears ?? Array.Empty<string>()).Where((f) => FEAR_KINDS.Contains(f)).Distinct().ToList();
        while (fears.Count > MAX_FEARS) fears.RemoveAt(0);
        var ties = new List<BackstoryTie>();
        foreach (var tie in story.Ties ?? Array.Empty<BackstoryTie>())
        {
            if (tie == null || string.IsNullOrEmpty(tie.With) || tie.With == self || TieDef(tie.Kind) == null) continue;
            ties.RemoveAll((t) => t.With == tie.With);
            ties.Add(tie);
        }
        var memories = (story.Memories ?? Array.Empty<BackstoryMemory>())
            .Where((m) => m != null && MemoryKindDef(m.Kind) != null && m.About != self)
            .Select((m) => m with
            {
                Label = (m.Label ?? "").Trim().Length > 0 ? m.Label!.Trim() : MemoryKindDef(m.Kind)!.Label,
                About = MemoryKindDef(m.Kind)!.About ? (string.IsNullOrEmpty(m.About) ? null : m.About) : null,
                DaysAgo = double.IsFinite(m.DaysAgo) ? Math.Max(0, Math.Min(60, m.DaysAgo)) : 7,
            })
            .Take(MAX_STORY_MEMORIES).ToList();
        var want = story.Want != null && WantDef(story.Want) is { } w ? w : null;
        var target = want?.Targeted == true && !string.IsNullOrEmpty(story.WantTarget) && story.WantTarget != self ? story.WantTarget : null;
        if (want?.Targeted == true && target == null) want = null;
        return new Backstory { Traits = traits, Fears = fears, Ties = ties, Memories = memories, Want = want?.Kind, WantTarget = want == null ? null : target };
    }

    /// <summary>The same backstory with draft references (<c>member:N</c>) turned into agent ids; those that do not resolve are dropped.</summary>
    public static Backstory ResolveBackstory(Backstory story, Func<string, string?> resolve)
    {
        string? R(string? id) => id == null ? null : resolve(id);
        return story with
        {
            Ties = story.Ties.Select((t) => R(t.With) is { } id ? t with { With = id } : null).Where((t) => t != null).Select((t) => t!).ToList(),
            Memories = story.Memories.Where((m) => m.About == null || R(m.About) != null).Select((m) => m with { About = R(m.About) }).ToList(),
            WantTarget = R(story.WantTarget),
            Want = story.WantTarget != null && R(story.WantTarget) == null ? null : story.Want,
        };
    }

    static void SetAxes(DirectedFeelings row, IReadOnlyDictionary<string, double> axes)
    {
        foreach (var (axis, value) in axes) row[axis] = Math.Max(0, Math.Min(100, value));
    }

    static string StoryName(World world, string id) => NameOf(world, id);

    /// <summary>
    /// Seed a person's starting life from a backstory: traits, fears, how they know each person (both
    /// sides' feelings, the bond's stage, romance and feud, kin, affinity), the memories each tie leaves
    /// and the seeded ones, and a pinned starting want. Deterministic; safe to call on an old agent (it
    /// sets what the story names and leaves the rest). Ties to unknown people are skipped.
    /// </summary>
    public static void SeedBackstory(World world, string personId, Backstory story)
    {
        var agent = Find(world, personId);
        if (agent == null) return;
        story = CleanBackstory(story, personId);
        var now = Now(world);

        foreach (var trait in story.Traits)
        {
            var def = TraitDef(trait)!;
            switch (def.Axis)
            {
                case "sociability": agent.Traits.Sociability = def.Value; break;
                case "diligence": agent.Traits.Diligence = def.Value; break;
                case "playfulness": agent.Traits.Playfulness = def.Value; break;
                case "neatness": agent.Traits.Neatness = def.Value; break;
                case "nightOwl": agent.Traits.NightOwl = def.Value >= 0.5; break;
            }
        }

        var live = On(world);
        if (live) Ensure(world);
        SocialModel.EnsureSociety(world);
        var life = live ? agent.Life : null;
        if (life != null && story.Traits.Any(Disposition.Known)) life.Traits = Disposition.Clean(story.Traits);
        if (life != null && story.Fears.Count > 0) life.Fears = story.Fears.ToList();

        foreach (var tie in story.Ties)
        {
            var other = Find(world, tie.With);
            if (other == null) continue;
            var def = TieDef(tie.Kind)!;
            var romance = def.Romance;
            if (romance != "" && !(romance == "ex" ? Grown.Is(agent) && Grown.Is(other) : LifeStages.RomanceFits(world, agent, other)))
            {
                // Romance that could not be (kin, a child, too far apart in years) is told as an old friendship.
                def = TieDef("old_friends")!;
                romance = "";
            }
            if (romance is "dating" or "partners" && (Taken(world, agent.Id, other.Id) || Taken(world, other.Id, agent.Id)))
            {
                def = TieDef("old_friends")!;
                romance = "";
            }
            if (romance == "partners" && other.HouseholdId == agent.HouseholdId) romance = "living";
            if (def.Kin != null && !SocialModel.IsKin(world, agent.Id, other.Id)) world.Society.Kin.Add(new KinLink { A = agent.Id, B = other.Id, Kind = def.Kin });
            var mine = SocialModel.Feelings(world, agent.Id, other.Id);
            var theirs = SocialModel.Feelings(world, other.Id, agent.Id);
            var oldMine = (DirectedFeelings)mine.ShallowCopy();
            var oldTheirs = (DirectedFeelings)theirs.ShallowCopy();
            var affinity = Relationships.AffinityBetween(world, agent.Id, other.Id);
            SetAxes(mine, def.Mine);
            SetAxes(theirs, def.Theirs ?? def.Mine);
            Relationships.ShiftAffinity(world, agent.Id, other.Id, def.Affinity - Relationships.AffinityBetween(world, agent.Id, other.Id));
            if (world.Life != null)
            {
                var bond = BondOf(world, agent.Id, other.Id);
                if (bond == null)
                {
                    var (lo, hi) = Pair(agent.Id, other.Id);
                    bond = new PairBond { A = lo, B = hi };
                    world.Life.Bonds.Add(bond);
                }
                bond.Stage = RawStage((mine.Friendship + theirs.Friendship) / 2, (mine.Familiarity + theirs.Familiarity) / 2, 0);
                bond.Since = now - def.Years * 1440 * 7;
                bond.Romance = romance;
                bond.RomanceSince = romance == "" ? bond.RomanceSince : now - Math.Max(1, def.Years) * 1440;
                bond.Feud = def.Feud;
            }
            if (def.MemoryKind != null && def.MemoryText != null)
            {
                var memory = Seeded(world, agent, def.MemoryKind, string.Format(def.MemoryText, StoryName(world, other.Id)), other.Id, def.Slant, def.Weight, 14);
                BondLedger.Seed(world, mine, oldMine, memory, def.Affinity - affinity);
                // The other side remembers it too, unless it is a secret.
                if (def.Theirs == null) BondLedger.Seed(world, theirs, oldTheirs, Seeded(world, other, def.MemoryKind, string.Format(def.MemoryText, StoryName(world, agent.Id)), agent.Id, def.Slant, def.Weight * 0.85, 14), 0);
            }
        }

        foreach (var memory in story.Memories)
        {
            var def = MemoryKindDef(memory.Kind)!;
            if (memory.About != null && Find(world, memory.About) == null) continue;
            // Older memories weigh a little less.
            var weight = def.Weight * (1 - 0.3 * Math.Min(1, memory.DaysAgo / 30));
            Seeded(world, agent, def.Id, memory.Label, memory.About, def.Slant, weight, memory.DaysAgo);
        }

        if (life != null && story.Want != null)
        {
            var def = WantDef(story.Want)!;
            if (!def.Targeted || Find(world, story.WantTarget) != null)
            {
                var label = def.Targeted ? string.Format(def.Label, StoryName(world, story.WantTarget!)) : def.Label;
                var id = story.WantTarget != null ? $"{def.Kind}:{story.WantTarget}" : def.Kind;
                life.Wants.RemoveAll((w) => w.Id == id);
                while (life.Wants.Count >= Wants.SLOTS) life.Wants.RemoveAt(0);
                life.Wants.Add(new Want { Id = id, Kind = def.Kind, Target = story.WantTarget, Label = label, Since = now, Pinned = true });
            }
        }

        if (life != null) Moods.Refresh(world, agent);
        foreach (var tie in story.Ties)
        {
            if (Find(world, tie.With) is { Life: not null } other) Moods.Refresh(world, other);
        }
    }

    /// <summary>Keep a seeded memory, dated <paramref name="daysAgo"/> back; the same line twice is kept once.</summary>
    static Memory? Seeded(World world, Agent agent, string kind, string text, string? about, double slant, double weight, double daysAgo)
    {
        if (agent.Memory.Any((m) => m.Kind == kind && m.Text == text && m.About == about)) return null;
        var state = world.Life;
        string? id = null;
        if (state != null)
        {
            id = $"m{JsNumber.Format(state.NextId)}";
            state.NextId += 1;
        }
        var at = Math.Max(0, Now(world) - daysAgo * 1440);
        var seeded = new Memory
        {
            Day = Math.Floor(at / 1440),
            Minute = at - Math.Floor(at / 1440) * 1440,
            Text = text,
            Participants = about != null ? new List<string> { agent.Id, about } : new List<string> { agent.Id },
            Place = agent.HomeChunkId,
            Weight = Memories.ClampWeight(weight),
            Slant = Memories.ClampSlant(slant),
            Id = id,
            Kind = kind,
            About = about,
            Fade = STORY_FADE,
        };
        Memories.Keep(agent, seeded);
        return seeded;
    }

    // ---- suggestions

    /// <summary>A number in [0, 1) from a seed and some words (the Story tab's dice: no world needed).</summary>
    public static double StoryHash(double seed, string a, string b = "")
    {
        var h = JsInt.ToUint32(seed) ^ 2166136261u;
        foreach (var c in a) h = unchecked((h ^ c) * 16777619u);
        h = unchecked((h ^ '|') * 16777619u);
        foreach (var c in b) h = unchecked((h ^ c) * 16777619u);
        h ^= h >> 13;
        h = unchecked(h * 0x5bd1e995u);
        h ^= h >> 15;
        return h / 4294967296.0;
    }

    static string FirstOf(StoryPerson p) => p.First.Length > 0 ? p.First : "them";

    /// <summary>
    /// A plausible starting history, the same every time for the same people and seed: two traits (or
    /// those already chosen), ties to the household by age and name, one or two neighbours known for
    /// good or ill, a fear from the traits, a want that follows from the ties, and a memory or two.
    /// </summary>
    public static Backstory SuggestBackstory(StoryPerson self, IReadOnlyList<StoryPerson> others, double seed, IReadOnlyList<string>? traits = null)
    {
        double Dice(string what, string about = "") => StoryHash(seed, self.Id + "/" + self.First + "/" + what, about);
        var story = Backstory.EMPTY;
        if (traits is { Count: > 0 }) story = story with { Traits = traits.ToList() };
        else
        {
            var axes = new[] { "sociability", "diligence", "playfulness", "neatness", "nightOwl" };
            var order = axes.OrderBy((axis) => Dice("axis", axis)).Take(1);
            foreach (var axis in order)
            {
                var pair = TRAITS.Where((t) => t.Axis == axis).ToList();
                story = story.WithTrait(pair[Dice("side", axis) < 0.5 ? 0 : 1].Id, true);
            }
            var named = Disposition.All.Where(d => d.Id != "romantic" || Grown.Is(self.Years)).OrderBy(d => Dice("nature", d.Id)).First();
            story = story.WithTrait(named.Id, true);
        }
        bool Has(string trait) => story.Traits.Contains(trait);

        var selfYears = self.Years;
        var partnered = false;
        string? warm = null, sore = null, crush = null;
        foreach (var other in others.Where((o) => o.SameHome && o.Id != self.Id))
        {
            var gap = Math.Abs(other.Years - selfYears);
            var kin = other.Family.Length > 0 && other.Family == self.Family;
            string kind;
            if (kin && gap <= 12) kind = "siblings";
            else if (kin && (LifeStages.Young(LifeStages.Of(other.Years)) || LifeStages.Young(LifeStages.Of(selfYears)))) kind = "family";
            else if (!partnered && TieFits(TieDef("partners")!, selfYears, other.Years) && Dice("partner", other.Id) < 0.55)
            {
                kind = "partners";
                partnered = true;
            }
            else kind = gap <= 12 ? "old_friends" : "family";
            story = story.WithTie(other.Id, kind);
            warm ??= other.Id;
        }
        var neighbours = others.Where((o) => !o.SameHome && o.Id != self.Id).OrderBy((o) => Dice("near", o.Id)).Take(3).ToList();
        for (var i = 0; i < neighbours.Count; i++)
        {
            var other = neighbours[i];
            var roll = Dice("tie", other.Id);
            string? kind;
            if (i == 0) kind = roll < 0.5 ? "old_friends" : roll < 0.8 ? "friends" : "neighbours";
            else if (i == 1 && roll < 0.45) kind = Has("playful") || Has("outgoing") || !TieFits(TieDef("exes")!, selfYears, other.Years) ? "rivals" : "exes";
            else if (!partnered && roll > 0.7 && TieFits(TieDef("secret_crush")!, selfYears, other.Years)) kind = "secret_crush";
            else kind = roll < 0.6 ? "acquaintances" : null;
            if (kind == null) continue;
            story = story.WithTie(other.Id, kind);
            if (kind is "old_friends" or "friends") warm ??= other.Id;
            if (kind is "exes" or "rivals") sore ??= other.Id;
            if (kind == "secret_crush") crush = other.Id;
        }

        // A fear from who they are.
        var fear = Has("outgoing") ? "alone" : Has("shy") ? "rejection" : Has("diligent") ? "job" : Has("neat") ? "mess" : Dice("fear") < 0.5 ? "dark" : "alone";
        story = story.WithFear(fear, true);

        // A want that follows from the ties.
        if (crush != null) story = story with { Want = "date", WantTarget = crush };
        else if (sore != null && Dice("mend") < 0.5) story = story with { Want = "make_up", WantTarget = sore };
        else if (warm != null && Dice("talk") < 0.5) story = story with { Want = "talk", WantTarget = warm };
        else story = story with { Want = Has("diligent") ? "promotion" : Has("neat") ? "fix_house" : Has("playful") ? "fun" : "cook" };

        // A memory or two.
        var memories = new List<BackstoryMemory>();
        var byId = others.ToDictionary((o) => o.Id);
        if (warm != null && byId.TryGetValue(warm, out var w))
        {
            var kinds = new[] { "kind", "good_talk", "meal", "confided" };
            var kind = kinds[(int)Math.Floor(Dice("warm") * kinds.Length)];
            memories.Add(new BackstoryMemory(kind, string.Format(MemoryKindDef(kind)!.Example, FirstOf(w)), warm, Math.Round(2 + Dice("ago1") * 20)));
        }
        if (sore != null && byId.TryGetValue(sore, out var s))
        {
            var kind = story.TieWith(sore) == "exes" ? "breakup" : "argument";
            memories.Add(new BackstoryMemory(kind, string.Format(MemoryKindDef(kind)!.Example, FirstOf(s)), sore, Math.Round(5 + Dice("ago2") * 25)));
        }
        if (memories.Count == 0) memories.Add(new BackstoryMemory("moved_in", MemoryKindDef("moved_in")!.Example, null, 3));
        return story with { Memories = memories.Take(MAX_STORY_MEMORIES).ToList() };
    }
}

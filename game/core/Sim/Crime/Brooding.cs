using System;
using System.Collections.Generic;
using System.Linq;

namespace Hearth.Core.Sim;

/// <summary>
/// Motive: what a real wrong does to somebody over days. It has a level it is drawn toward (how deep the wrongs go, and what
/// sort of person this is) and gets there slowly, four times a day; time, an apology, a talk with a friend and a new
/// happiness bring it down. Most people never come near the end of it. Kind and calm ones cannot.
/// </summary>
public static class Brooding
{
    /// <summary>From here it shows ("Can't stop thinking about it"); from here one can think dark thoughts; from here a resident may.</summary>
    public const double SHOWS = 30, DARK = 38, RESOLVED = 41;
    /// <summary>Days as enemies until two people may become sworn ones, and quiet days until even that wears off.</summary>
    public const double SWORN_AFTER = 3, SWORN_QUIET = 9;
    /// <summary>Sim minutes between looks: four a day.</summary>
    public const double EVERY = 360;

    /// <summary>How deep each sort of wrong can go.</summary>
    static double Depth(string kind) => kind switch { "bereaved" => 0.92, "cheated" => 0.94, "attacked" => 0.9, "left" => 0.88, "betrayed" => 0.8, "shamed" => 0.88, "ruined" => 0.86, "feud" => 0.74, "slighted" => 0.84, _ => 0 };

    /// <summary>What there is in somebody's nature for it to catch on, 0 (nothing: it never will) to 1.</summary>
    public static double Temper(Agent agent, string kind)
    {
        if (!Grown.Is(agent) || Disposition.Has(agent, "forgiving")) return 0;
        var temper = 0.5;
        if (Disposition.Has(agent, "hot-headed")) temper += 0.32;
        if (Disposition.Has(agent, "grudge-holder")) temper += 0.36;
        if (Disposition.Has(agent, "loner")) temper += 0.12;
        if (Disposition.Has(agent, "ambitious")) temper += kind is "ruined" or "shamed" ? 0.22 : 0.1;
        if (Disposition.Has(agent, "vain")) temper += kind is "shamed" or "cheated" or "left" ? 0.25 : 0.08;
        if (Disposition.Has(agent, "jealous")) temper += kind is "cheated" or "left" ? 0.3 : 0.05;
        if (Disposition.Has(agent, "romantic")) temper += kind is "cheated" or "left" ? 0.12 : -0.05;
        if (Disposition.Has(agent, "family-minded")) temper += kind == "bereaved" ? 0.2 : -0.2;
        if (Disposition.Has(agent, "generous")) temper -= 0.4;
        if (Disposition.Has(agent, "playful")) temper -= 0.12;
        if (Disposition.Has(agent, "anxious")) temper -= 0.12;
        if (Disposition.Has(agent, "lazy")) temper -= 0.1;
        // (Cold: few people, and little warmth for them.)
        temper += (0.5 - Needs.TraitAxis(agent.Traits.Sociability, 0.5)) * 0.3;
        return Math.Clamp(temper, 0, 1);
    }

    /// <summary>Days until half of it has healed by itself.</summary>
    static double Heals(string kind) => kind switch { "bereaved" => 90, "attacked" => 70, "cheated" or "left" or "betrayed" => 70, "shamed" => 58, "ruined" => 52, "slighted" => 30, _ => 7 };

    /// <summary>How far one such thing opens it: a kiss, a killing, a wedding with nobody at the altar are enough by themselves; a flirt, a lie or a theft have to come again.</summary>
    static double Cuts(Wrong wrong) => wrong.Kind switch
    {
        // (The first time it is a flirt, and stings; the same two again is something else.)
        "cheated" => wrong.Text.Contains("kiss", StringComparison.Ordinal) ? 0.85 : wrong.Force < 0.5 ? 0.22 : 0.48,
        "left" => 0.85, "bereaved" or "attacked" => 1, "betrayed" => 0.7, "ruined" => 0.5, "shamed" => wrong.Text.Contains(" lying ", StringComparison.Ordinal) ? 0.45 : 0.7,
        // One hard word is nothing. The same mouth, week after week, is how people come to hate each other.
        "slighted" => 0.24, _ => 0,
    };

    /// <summary>What there is now, beside what is still fresh in mind: the wounds healed a little more, the new ones opened.</summary>
    static void Hurt(World world, Agent me, Grudge grudge, List<Wrong> wrongs, double days)
    {
        // Said sorry to, or somebody new to love: it closes much faster.
        var sorry = Sorry(me, grudge.Target, grudge.Eased);
        var loved = Life.PartnerOf(world, me.Id) is { } partner && partner != grudge.Target;
        foreach (var wound in grudge.Wounds)
        {
            wound.Force *= Math.Pow(0.5, days / (Heals(wound.Kind) * (loved && wound.Kind is "cheated" or "left" ? 0.35 : 1)));
            if (sorry) wound.Force *= 0.45;
            // (Paid back, or put right in so many words.)
            if (wound.Counted.Exists((id) => me.Memory.Exists((memory) => memory.Id == id && memory.Repaired == true))) wound.Force *= 0.8;
        }
        foreach (var wrong in wrongs)
        {
            if (wrong.By != grudge.Target || wrong.MemoryId is not { } id || Cuts(wrong) is var cut && cut <= 0) continue;
            var wound = grudge.Wounds.Find((row) => row.Kind == wrong.Kind);
            if (wound == null) grudge.Wounds.Add(wound = new Wound { Kind = wrong.Kind, Text = wrong.Text });
            if (wound.Counted.Contains(id)) continue;
            wound.Counted.Add(id);
            if (wound.Counted.Count > 24) wound.Counted.RemoveAt(0);
            if (cut >= wound.Worst) (wound.Worst, wound.Text) = (cut, wrong.Text);
            wound.Force = 1 - (1 - wound.Force) * (1 - (wrong.Kind == "slighted" ? cut * wrong.Force : cut));
        }
        grudge.Wounds.RemoveAll((wound) => wound.Force < 0.04 && !wound.Counted.Exists((id) => me.Memory.Exists((memory) => memory.Id == id)));
    }

    /// <summary>Where it is drawn to, 0..100, and the wrong that goes deepest. Reads only.</summary>
    public static (double Level, Wrong? Why) Level(World world, Agent me, string other) => Level(world, me, other, Wrongs.Of(world, me));

    static (double Level, Wrong? Why) Level(World world, Agent me, string other, List<Wrong> wrongs)
    {
        // Each sort of wrong counts once, as deep as it goes: what is fresh in mind, or what is left of the wound.
        var deep = new Dictionary<string, Wrong>();
        void Take(Wrong wrong) { if (!deep.TryGetValue(wrong.Kind, out var had) || wrong.Force > had.Force) deep[wrong.Kind] = wrong; }
        var wounds = GrudgeOf(world, me.Id, other)?.Wounds;
        foreach (var wrong in wrongs) if (wrong.By == other) Take(wrong with { Force = wrong.Kind == "feud" ? wrong.Force : wrong.Force * Cuts(wrong) });
        foreach (var wound in wounds ?? new()) Take(new(other, wound.Kind, wound.Force, wound.Text, wound.Counted.Count > 0 ? wound.Counted[^1] : null));
        // (Being enemies is a wrong of its own only where there is no other: else it would feed on what it came of.)
        if (wounds?.Exists((wound) => wound.Force >= 0.2) == true) deep.Remove("feud");
        double left = 1, most = 0;
        Wrong? why = null;
        foreach (var wrong in deep.Values.OrderBy((row) => row.Kind, StringComparer.Ordinal))
        {
            var depth = Depth(wrong.Kind) * wrong.Force * Temper(me, wrong.Kind);
            left *= 1 - depth;
            if (depth > most) (most, why) = (depth, wrong);
        }
        if (why == null) return (0, null);
        // What one no longer resents one broods on less; but a wound goes by its own healing (<see cref="Hurt"/>), not by the mood of the day.
        var sore = Math.Clamp(SocialModel.Feelings(world, me.Id, other).Resentment / 45, wounds?.Exists((wound) => wound.Force >= 0.1) == true ? 1 : 0.3, 1);
        return (100 * (1 - left) * sore * (Sworn(world, me.Id, other) != null ? 1.12 : 1), why);
    }

    public static Grudge? GrudgeOf(World world, string who, string target) => world.Life?.Crime?.Grudges.Find((row) => row.Who == who && row.Target == target);

    /// <summary>How far it has got with them, 0..100. With "only if I start it" nothing is kept until they do: then it is what it would come to.</summary>
    public static double HeatOf(World world, Agent me, string other) => Math.Max(GrudgeOf(world, me.Id, other)?.Heat ?? 0, Crime.DarkOf(world) == "mine" && me.Role == "player" ? Math.Min(100, Level(world, me, other).Level) : 0);

    /// <summary>May it live in this one here? Everyone; or only somebody the player plays, who has already begun.</summary>
    static bool Followed(World world, CrimeState state, Agent agent) => Crime.DarkOf(world) == "everyone" || Crime.DarkOf(world) == "mine" && agent.Role == "player" || state.Plans.Exists((plan) => plan.Who == agent.Id && plan.State != "over");

    // ---- four times a day

    internal static void Step(World world, CrimeState state)
    {
        var now = Life.Now(world);
        if (Crime.DarkOf(world) == "everyone" || state.Plans.Exists((plan) => plan.State != "over"))
            foreach (var bond in world.Life!.Bonds) bond.EnemiesSince = bond.Feud == "enemies" ? bond.EnemiesSince ?? now : null;
        foreach (var me in world.Agents)
        {
            if (me.Life == null || !Grown.Is(me)) continue;
            var mine = state.Grudges.Where((row) => row.Who == me.Id).ToList();
            var followed = Followed(world, state, me);
            if (!followed && mine.Count == 0) continue;
            var wrongs = followed ? Wrongs.Of(world, me) : new();
            var days = Math.Clamp((now - state.Brooded) / 1440, 0, 2);
            foreach (var other in wrongs.Select((wrong) => wrong.By).Concat(mine.Select((row) => row.Target)).Distinct().ToList())
            {
                var grudge = mine.Find((row) => row.Target == other);
                if (grudge == null)
                {
                    // (Somebody it cannot catch on at all keeps no wound.)
                    if (!wrongs.Exists((wrong) => wrong.By == other && Temper(me, wrong.Kind) > 0.2 && (wrong.Kind == "feud" || Cuts(wrong) > 0))) continue;
                    state.Grudges.Add(grudge = new Grudge { Who = me.Id, Target = other, Since = now, Eased = now });
                }
                // (Dark stories only if the player starts one: what residents had against each other is let go of.)
                if (!followed) grudge.Wounds.Clear();
                Hurt(world, me, grudge, wrongs, days);
                var (level, why) = Level(world, me, other, wrongs);
                // (A plan feeds what it came of: with one, it wears off more slowly.)
                if (why != null) (grudge.Kind, grudge.Text, grudge.MemoryId) = (why.Kind, why.Text, why.MemoryId);
                grudge.Heat += (level - grudge.Heat) * (level > grudge.Heat ? 0.2 : state.Plans.Exists((plan) => plan.Who == me.Id && plan.Target == other && plan.State != "over") ? 0.03 : 0.06) - grudge.Heat * Relief(world, me, other, grudge, now);
                grudge.Heat = Math.Clamp(grudge.Heat, 0, 100);
                grudge.Hot = grudge.Heat >= DARK ? grudge.Hot ?? now : null;
                if (grudge.Heat < 4 && level < 6 && grudge.Wounds.Count == 0) { state.Grudges.Remove(grudge); continue; }
                // (With "only if I start it" nothing of it is said until there is a plan.)
                if (Crime.DarkOf(world) == "everyone" || state.Plans.Exists((plan) => plan.Who == me.Id && plan.State != "over")) Show(world, me, grudge);
            }
        }
        state.Brooded = now;
        state.Grudges.RemoveAll((row) => Crime.Find(world, row.Target) == null || Crime.Find(world, row.Who) == null);
        if (Crime.DarkOf(world) == "everyone" || state.Plans.Exists((plan) => plan.State != "over") || world.Life!.Bonds.Exists((bond) => bond.Sworn != null)) SwearAll(world, state, now);
    }

    /// <summary>
    /// A talk with somebody who cares, since the last look, takes the edge off: a share of it (0..0.09), not a piece. Small talk with half the
    /// lane does nothing, and talking to the very one it is about is what an apology is for.
    /// </summary>
    static double Relief(World world, Agent me, string other, Grudge grudge, double now)
    {
        double relief = 0;
        foreach (var memory in me.Memory)
        {
            if (memory.Heard != null || memory.Day * 1440 + memory.Minute <= grudge.Eased || memory.About == null || memory.About == other) continue;
            relief += memory.Kind switch { "comforted" => 0.06, "confided" => 0.045, "good_talk" or "kind" when SocialModel.Feelings(world, me.Id, memory.About).Friendship >= 55 => 0.012, _ => 0 };
        }
        grudge.Eased = now;
        return Math.Min(0.09, relief);
    }

    static void Show(World world, Agent me, Grudge grudge)
    {
        if (grudge.Heat < SHOWS) return;
        var name = Family.NameOf(world, grudge.Target);
        var label = grudge.Kind switch
        {
            "cheated" => "Can't stop thinking about it: the two of them",
            "bereaved" => $"Can't stop thinking about what {name} did",
            "betrayed" => $"Can't stop thinking about it: {name} told",
            "left" => $"Can't stop thinking about {name}, who left",
            "shamed" => $"Can't stop thinking about it: {name}, in front of everybody",
            "slighted" => $"Can't stop thinking about it: {name}, every single time",
            _ => $"Can't stop thinking about {name}",
        };
        Life.AddMoodlet(world, me, "dark:grudge", label, -Math.Round(3 + grudge.Heat / 20), grudge.Heat >= DARK ? "angry" : "tense", EVERY + 30);
    }

    // ---- sworn enemies

    /// <summary>The bond, if these two are sworn enemies.</summary>
    public static PairBond? Sworn(World world, string a, string b) => Life.BondOf(world, a, b) is { Sworn: not null } bond ? bond : null;

    /// <summary>One of the two has said sorry to the other since then.</summary>
    internal static bool Sorry(Agent agent, string other, double since) =>
        agent.Memory.Exists((memory) => memory.About == other && memory.Heard == null && memory.Day * 1440 + memory.Minute > since
            && (memory.Kind is "apologized" or "apology_for" || memory.Kind == "kind" && memory.Text.EndsWith(" apologized", StringComparison.Ordinal)));

    static void SwearAll(World world, CrimeState state, double now)
    {
        foreach (var bond in world.Life!.Bonds)
        {
            var (mine, theirs) = (GrudgeOf(world, bond.A, bond.B), GrudgeOf(world, bond.B, bond.A));
            var worst = (mine?.Heat ?? 0) >= (theirs?.Heat ?? 0) ? mine : theirs;
            if (bond.Feud != "enemies" && bond.Sworn == null && (worst?.Heat ?? 0) < DARK) continue;
            var (a, b) = (Crime.Find(world, bond.A), Crime.Find(world, bond.B));
            if (a?.Life == null || b?.Life == null || !Grown.Is(a) || !Grown.Is(b)) continue;
            if (bond.Sworn is not { } since)
            {
                // Open enemies for days, or one of them unable to let go of what was done to them for as long: either way it is as bad as it gets.
                // (And only if the player starts it, nobody comes to this but with the player's person.)
                if (Crime.DarkOf(world) != "everyone" && a.Role != "player" && b.Role != "player") continue;
                if (worst == null || worst.Heat < DARK || Math.Max(now - (bond.EnemiesSince ?? now), now - (worst.Hot ?? now)) < SWORN_AFTER * 1440) continue;
                bond.Sworn = now;
                bond.SwornOver = worst.Text;
                var (sore, with) = worst.Who == a.Id ? (a, b) : (b, a);
                foreach (var (me, them) in new[] { (a, b), (b, a) })
                {
                    Life.Remember(world, me, "dark_sworn", $"{Life.First(them)} and I are sworn enemies", them.Id, -0.7, 62);
                    // (Whatever it was between them until now, it is this from here on, on both sides.)
                    var row = SocialModel.Feelings(world, me.Id, them.Id);
                    SocialModel.Nudge(world, me.Id, them.Id, ("resentment", Math.Max(10, 68 - row.Resentment)), ("friendship", Math.Min(-10, 18 - row.Friendship)), ("trust", Math.Min(-10, 15 - row.Trust)));
                }
                (bond.Feud, bond.EnemiesSince) = ("enemies", bond.EnemiesSince ?? now);
                Crime.Say(world, $"{Life.First(sore)} and {Life.First(with)} are sworn enemies now", new() { sore.Id, with.Id }, 82, $"{Life.First(sore)} and {Life.First(with)} are sworn enemies. {Life.First(sore)} will not let go of it: “{worst.Text}”");
                continue;
            }
            // The way back: one of them says sorry, or nothing new comes between them for long enough.
            var last = Math.Max(since, Hurts(a, b.Id, b, a.Id));
            var sorry = Sorry(a, b.Id, last) || Sorry(b, a.Id, last);
            // (Nothing has gone quiet while one of them is at something, or after they have gone for the other.)
            var grave = state.Plans.Exists((plan) => plan.State != "over" && (plan.Who == a.Id && plan.Target == b.Id || plan.Who == b.Id && plan.Target == a.Id))
                || a.Memory.Exists((memory) => memory.Kind == "dark_attack" && memory.About == b.Id && memory.Repaired != true) || b.Memory.Exists((memory) => memory.Kind == "dark_attack" && memory.About == a.Id && memory.Repaired != true);
            if (!sorry && (grave || now - last < SWORN_QUIET * 1440 || (worst?.Heat ?? 0) >= SHOWS && worst!.Wounds.Exists((wound) => wound.Force >= 0.2)) && bond.Feud != "")
            {
                // Time alone does little until it has been quiet a good while: it is held where it was.
                foreach (var (me, them) in new[] { (a, b), (b, a) })
                    if (SocialModel.Feelings(world, me.Id, them.Id).Resentment < 66) SocialModel.Nudge(world, me.Id, them.Id, ("resentment", 1));
                continue;
            }
            // (What there was before is behind them: enemies still, perhaps, but it takes a good while before that alone weighs anything again.)
            (bond.Sworn, bond.SwornOver, bond.EnemiesSince) = (null, null, bond.Feud == "enemies" ? now + 14 * 1440 : null);
            foreach (var (me, them) in new[] { (a, b), (b, a) })
            {
                SocialModel.Nudge(world, me.Id, them.Id, ("resentment", sorry ? -22 : -14));
                if (GrudgeOf(world, me.Id, them.Id) is { } grudge) (grudge.Heat, grudge.Hot) = (grudge.Heat * (sorry ? 0.45 : 0.7), null);
            }
            Crime.Say(world, sorry ? $"{Life.First(a)} and {Life.First(b)} have put the worst of it behind them" : $"It has gone quiet between {Life.First(a)} and {Life.First(b)}", new() { a.Id, b.Id }, 64);
        }
    }

    /// <summary>The last time either did the other a wrong.</summary>
    static double Hurts(Agent a, string b, Agent other, string me)
    {
        double last = 0;
        foreach (var (who, by) in new[] { (a, b), (other, me) })
            foreach (var memory in who.Memory)
                if (memory.About == by && memory.Heard == null && (memory.Slant ?? 0) < -0.3 && memory.Repaired != true && memory.Kind is not ("dark_sworn" or "feud" or "dark_guess"))
                    last = Math.Max(last, memory.Day * 1440 + memory.Minute);
        return last;
    }
}

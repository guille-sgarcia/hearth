using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Js;

namespace Hearth.Core.Sim;

/// <summary>
/// What a person just did about someone they saw, for the view: "nod", "wave", "warm" (a partner or a
/// close friend), "away" (looks the other way), "comfort", "hurt" (jealous), "sting" (someone they like is
/// with someone else), "stare" (at a row) or "smile" (at a couple).
/// </summary>
public sealed record Reaction(string Kind, string TargetId, double At);

/// <summary>Something done in the open, for a few minutes: whoever sees it is a witness, once.</summary>
public sealed class Scene : JsObject
{
    /// <summary>"row", "breakup", "flirt" or "kiss".</summary>
    public string Kind { get; set; } = "";
    /// <summary>Who did it (started the row, did the flirting), and to whom.</summary>
    public string A { get; set; } = "";
    public string B { get; set; } = "";
    /// <summary>The absolute sim minute it began.</summary>
    public double At { get; set; }
    /// <summary>B went along with it (a flirt that landed; always true of a kiss).</summary>
    public bool Welcome { get; set; }
    public List<string> Seen { get; set; } = new();
}

/// <summary>
/// People react to what they see. Every couple of sim minutes, for people who can see each other
/// (<see cref="Sight"/>): a wave or a nod, a word with a friend, a look away from someone they resent, a
/// kind word for someone low. And whatever is done in the open (<see cref="Stage"/>: a row, a flirt, a
/// kiss) has witnesses: each comes away with a memory of their own, which the gossip system can pass on
/// like any other, and a partner who sees it is jealous.
///
/// Every reaction has a cooldown per pair (<see cref="LifeState.Glances"/>), and sleep, shifts, rides,
/// pressing needs and the autonomy setting all come first. The played person sees and remembers, waves
/// back if left to themselves, but is never moved.
/// </summary>
public static class Reactions
{
    /// <summary>Sim minutes between looks round.</summary>
    public const double EVERY = 2;
    /// <summary>How long a scene can be walked in on.</summary>
    public const double SCENE_MINUTES = 7;
    /// <summary>Cooldowns per pair, in sim minutes.</summary>
    public const double GREET_AGAIN = 300, WORD_AGAIN = 1200, AWAY_AGAIN = 5 * 1440, COMFORT_AGAIN = 480, SNUB_AGAIN = 1440, SMILE_AGAIN = 240;
    /// <summary>Resentment from which a person looks away, and sadness that shows.</summary>
    public const double SORE = 40, LOW = 0.35;
    /// <summary>A couple this long together (minutes) is no news when seen.</summary>
    public const double OLD_NEWS = 4320;
    const int KEEP_SCENES = 12;

    static Agent? Find(World world, string? id) => id == null ? null : world.Agents.FirstOrDefault((agent) => agent.Id == id);

    // ---- cooldowns

    static bool Ready(LifeState state, string key, double now) => state.Glances == null || !state.Glances.TryGetValue(key, out var until) || until <= now;

    static void Wait(LifeState state, string key, double until) => (state.Glances ??= new OrderedMap<double>())[key] = until;

    static string Both(string kind, string a, string b) => string.CompareOrdinal(a, b) < 0 ? $"{kind}|{a}|{b}" : $"{kind}|{b}|{a}";

    static void Prune(LifeState state, double now)
    {
        if (state.Glances == null) return;
        var kept = new OrderedMap<double>();
        foreach (var (key, until) in state.Glances) if (until > now) kept[key] = until;
        state.Glances = kept.Count > 0 ? kept : null;
    }

    // ---- what is done in the open

    /// <summary>Something others may see: whoever is in sight over the next few minutes is a witness.</summary>
    public static void Stage(World world, string kind, Agent a, Agent b, bool welcome = true)
    {
        if (!Life.On(world) || world.Life == null) return;
        var now = Life.Now(world);
        var scenes = world.Life.Scenes ??= new List<Scene>();
        // The same thing between the same two goes on: one scene, not one a line.
        if (scenes.Any((s) => s.Kind == kind && ((s.A == a.Id && s.B == b.Id) || (s.A == b.Id && s.B == a.Id)))) return;
        scenes.Add(new Scene { Kind = kind, A = a.Id, B = b.Id, At = now, Welcome = welcome });
        if (scenes.Count > KEEP_SCENES) scenes.RemoveAt(0);
    }

    // ---- the minute

    public static void Tick(World world)
    {
        var state = world.Life;
        if (state == null || world.Society == null) return;
        var now = Life.Now(world);
        Witnesses(world, state, now);
        Comforting(world, state, now);
        if (Math.Floor(now) % EVERY != 0) return;
        if (Math.Floor(now) % 60 == 0) Prune(state, now);
        var agents = world.Agents;
        for (var i = 0; i < agents.Count; i++)
        {
            for (var j = i + 1; j < agents.Count; j++)
            {
                var a = agents[i];
                var b = agents[j];
                if (a.Life == null || b.Life == null) continue;
                // The cheap checks first: most pairs are nowhere near each other.
                if (Math.Abs(a.X - b.X) > Sight.RANGE || Math.Abs(a.Z - b.Z) > Sight.RANGE) continue;
                if (!Awake(a) && !Awake(b)) continue;
                if (!Sight.Between(a, b)) continue;
                Pass(world, state, a, b, now);
            }
        }
    }

    static bool Awake(Agent agent) => agent.Life != null && SocialModel.PostureOf(agent) is not ("sleep" or "wash") && !Busy(agent);

    /// <summary>On a shift or a ride: work keeps its eyes on the work.</summary>
    static bool Busy(Agent agent)
    {
        foreach (var action in Channels.RunningActivities(agent)) if (action.Type is "shift" or "ride") return true;
        return false;
    }

    /// <summary>A need that will not wait: no stopping for anyone.</summary>
    static bool Pressed(Agent agent) => agent.Needs.Hunger < 24 || agent.Needs.Energy < 20 || Needs.MotiveLevelsOf(agent).Hygiene < 12;

    /// <summary>Nothing on, or only strolling: free to stop, turn aside or walk over.</summary>
    static bool AtLeisure(World world, Agent agent)
    {
        if (agent.Role == "player" || !Autonomy.Full(agent) || !Consent.Yields(agent, Consent.Breaks.Wish) || (agent.Queue?.Count ?? 0) > 0 || SocialModel.GroupOf(world, agent.Id) != null) return false;
        var running = Channels.RunningActivities(agent);
        return running.Count == 0 || (running.Count == 1 && running[0].Type == "go" && running[0].Next?.Type == "idle" && running[0].Next!.Label == null);
    }

    /// <summary>Only sitting about, with nothing waiting to be done after.</summary>
    static bool Seated(World world, Agent agent) => agent.Role != "player" && Autonomy.Full(agent) && Consent.Yields(agent, Consent.Breaks.Wish) && (agent.Queue?.Count ?? 0) == 0
        && SocialModel.GroupOf(world, agent.Id) == null && SocialModel.PostureOf(agent) == "sit";

    static ReactionRecord? Show(World world, Agent agent, string kind, Agent target, Memory? trigger = null)
    {
        var record = ReactionHistory.Record(world, agent, target, kind, kind switch { "away" => -1, "warm" or "wave" or "comfort" => 1, _ => 0 }, trigger: trigger);
        agent.Life!.React = new Reaction(kind, target.Id, Life.Now(world));
        if (agent.Action == null && kind != "away") agent.Yaw = JsTrig.Atan2(target.X - agent.X, target.Z - agent.Z);
        return record;
    }

    /// <summary>Someone's gesture is theirs to make: autonomy off means the player makes them.</summary>
    static bool Gestures(Agent agent) => Awake(agent) && Autonomy.Acts(agent);

    static bool Down(Agent agent) => agent.Life?.Feeling is { Name: "sad" } feeling && feeling.Strength >= LOW;

    static bool Cares(World world, Agent agent, Agent other)
    {
        var row = SocialModel.Feelings(world, agent.Id, other.Id);
        if (row.Resentment >= SORE) return false;
        return row.Friendship >= 45 || SocialModel.IsKin(world, agent.Id, other.Id) || Life.Together(world, agent.Id, other.Id);
    }

    static bool Sore(World world, Agent agent, Agent other)
    {
        var row = SocialModel.Feelings(world, agent.Id, other.Id);
        return row.Resentment >= SORE && row.Friendship < 50 && !Life.Together(world, agent.Id, other.Id);
    }

    /// <summary>Two people within sight of each other.</summary>
    static void Pass(World world, LifeState state, Agent a, Agent b, double now)
    {
        if (SocialModel.SharedGroup(world, a.Id, b.Id) != null) return;
        var seesB = Awake(a) && Sight.Facing(a, b);
        var seesA = Awake(b) && Sight.Facing(b, a);
        if (!seesB && !seesA) return;
        var soreA = seesB && Sore(world, a, b);
        var soreB = seesA && Sore(world, b, a);
        if (soreA) LookAway(world, state, a, b, seesA, now);
        if (soreB) LookAway(world, state, b, a, seesB, now);
        if (soreA || soreB) return;
        if (seesB && GoTo(world, state, a, b, now)) return;
        if (seesA && GoTo(world, state, b, a, now)) return;
        if (seesA && seesB) Greet(world, state, a, b, now);
    }

    // ---- looking away

    static void LookAway(World world, LifeState state, Agent me, Agent them, bool seen, double now)
    {
        var key = $"away|{me.Id}|{them.Id}";
        // (What has just hit them shows first; they look away once it has sunk in.)
        if (!Ready(state, key, now) || !Gestures(me) || (me.Life!.React is { Kind: "hurt" or "sting" or "stare" } last && now - last.At < 3)) return;
        Wait(state, key, now + AWAY_AGAIN);
        Show(world, me, "away", them);
        // The one passed over notices, if they thought the two of them were all right.
        var snub = $"snub|{them.Id}|{me.Id}";
        if (seen && Sight.Gap(me, them) < 7 && Ready(state, snub, now) && !Sore(world, them, me) && SocialModel.Feelings(world, them.Id, me.Id).Familiarity >= 30)
        {
            Wait(state, snub, now + SNUB_AGAIN);
            var memory = Life.Remember(world, them, "snubbed", $"{Life.First(me)} looked straight through me", me.Id, -0.3, 30);
            ReactionHistory.Result(world, me, them, "away", memory);
            SocialModel.NudgeFrom(world, them.Id, me.Id, memory, ("friendship", -1));
        }
        if (AtLeisure(world, me) && !Pressed(me) && Sight.Gap(me, them) < 8) TurnAside(world, me, them);
    }

    static readonly double[] TURNS = { 0, 0.7, -0.7, 1.3, -1.3 };

    /// <summary>Another way: a few steps off, away from them.</summary>
    static void TurnAside(World world, Agent me, Agent them)
    {
        var story = me.Story ?? 0;
        var away = JsTrig.Atan2(me.X - them.X, me.Z - them.Z);
        foreach (var turn in TURNS)
        {
            var x = me.X + JsTrig.Sin(away + turn) * 6;
            var z = me.Z + JsTrig.Cos(away + turn) * 6;
            if (Grid.BodyBlocked(x, z, 0.3, story) || Sight.Blocked(me.X, me.Z, x, z, story)) continue;
            Actions.StopAction(world, me);
            if (Actions.QueueWalk(world, me, x, z, story) == Outcome.Done) return;
        }
    }

    // ---- going over: a word with a friend, comfort for someone low

    static bool GoTo(World world, LifeState state, Agent me, Agent them, double now)
    {
        if (SocialStories.NeedsSpace(world, me, them) || SocialStories.ReservedHour(world, me) || SocialStories.ReservedHour(world, them)) return false;
        // (Sitting with a book or the television is no reason to leave a friend in tears; for a chat, it is.)
        var need = Down(them) && !Down(me) && Cares(world, me, them);
        if (!(AtLeisure(world, me) || (need && Seated(world, me))) || Pressed(me) || me.SocialCooldown > 0 || Live.TalkedOut(me)) return false;
        if (SocialModel.PostureOf(them) is "sleep" or "wash" || Busy(them) || SocialModel.GroupOf(world, them.Id) != null) return false;
        if (them.Role == "player" && !Live.MayApproachPlayer(world, them)) return false;
        if (need)
        {
            var key = $"go|{me.Id}|{them.Id}";
            if (!Ready(state, key, now) || !Ready(state, $"go|{them.Id}", now)) return false;
            Wait(state, key, now + COMFORT_AGAIN);
            // One friend at a time comes over.
            Wait(state, $"go|{them.Id}", now + 45);
            if (me.Action != null) Actions.StopAction(world, me);
            Over(world, me, them, "kind");
            return true;
        }
        var row = SocialModel.Feelings(world, me.Id, them.Id);
        var word = Both("word", me.Id, them.Id);
        if (row.Friendship < 45 || me.Needs.Social >= 78 || Relationships.IsBusy(them) || Live.TalkedOut(them) || Sight.Gap(me, them) > 7 || !Ready(state, word, now)) return false;
        Wait(state, word, now + WORD_AGAIN);
        if (Life.Hash(world, me.Id, them.Id + "word", Math.Floor(now)) > 0.15 + Needs.TraitAxis(me.Traits.Sociability, 0.5) * 0.4) return false;
        Show(world, me, "wave", them);
        Wait(state, Both("greet", me.Id, them.Id), now + GREET_AGAIN);
        Over(world, me, them, null);
        return true;
    }

    /// <summary>Speak to them if they are in reach, else walk over (the walk follows them: <see cref="Live"/>).</summary>
    static void Over(World world, Agent me, Agent them, string? offer)
    {
        if (Sight.Gap(me, them) > 2.4)
        {
            Actions.BeginIntent(world, me, new Intent { Type = "seek", PartnerId = them.Id });
            return;
        }
        var id = offer != null && SocialOffers.SocialMenuOf(world, me, them).Offers.Any((item) => item.Id == offer) ? offer : Life.OfferFor(world, me, them);
        Actions.OfferSocial(world, me, them.Id, id);
    }

    /// <summary>In a talk with someone low: a hand on the arm, and it helps.</summary>
    static void Comforting(World world, LifeState state, double now)
    {
        foreach (var group in world.Society.Groups)
        {
            if (group.Tone is not ("kind" or "confide" or "chat" or "sit") || group.MemberIds.Count > 3) continue;
            foreach (var lowId in group.MemberIds)
            {
                var low = Find(world, lowId);
                if (low == null || !Down(low)) continue;
                foreach (var id in group.MemberIds)
                {
                    var me = id == lowId ? null : Find(world, id);
                    if (me?.Life == null || Down(me) || Sight.Gap(me, low) > 2.2 || !Gestures(me) || !Cares(world, me, low)) continue;
                    var key = $"comfort|{me.Id}|{low.Id}";
                    if (!Ready(state, key, now)) continue;
                    Wait(state, key, now + COMFORT_AGAIN);
                    Show(world, me, "comfort", low);
                    var memory = Life.Remember(world, low, "comforted", $"{Life.First(me)} saw I was down and stayed with me", me.Id, 0.7, 52);
                    ReactionHistory.Result(world, me, low, "comfort", memory);
                    Life.AddMoodlet(world, low, $"comfort-{me.Id}", $"Comforted by {Life.First(me)}", 7, "happy", 300);
                    SocialModel.NudgeFrom(world, low.Id, me.Id, memory, ("closeness", 4), ("trust", 3), ("friendship", 2));
                    SocialModel.Nudge(world, me.Id, low.Id, ("closeness", 3));
                }
            }
        }
    }

    // ---- greetings

    static void Greet(World world, LifeState state, Agent a, Agent b, double now)
    {
        var ab = SocialModel.Feelings(world, a.Id, b.Id);
        var ba = SocialModel.Feelings(world, b.Id, a.Id);
        var known = (ab.Familiarity + ba.Familiarity) / 2;
        // Housemates in their own kitchen don't wave across it.
        if (known < 16 || (a.HouseholdId == b.HouseholdId && Layout.ChunkContaining(a.X, a.Z)?.Id == a.HomeChunkId)) return;
        var key = Both("greet", a.Id, b.Id);
        if (!Ready(state, key, now)) return;
        if (!Gestures(a) && !Gestures(b)) return;
        // Whoever has just been hurt, or is taking in a row, has no hello to spare.
        if (Stung(a, now) || Stung(b, now)) return;
        Wait(state, key, now + GREET_AGAIN);
        foreach (var (me, them, row) in new[] { (a, b, ab), (b, a, ba) })
        {
            if (!Gestures(me)) continue;
            Show(world, me, Warmth(world, me, them, row), them);
        }
        SocialModel.Nudge(world, a.Id, b.Id, ("familiarity", 1));
        SocialModel.Nudge(world, b.Id, a.Id, ("familiarity", 1));
    }

    static bool Stung(Agent agent, double now) => agent.Life?.React is { } last
        && now - last.At < (last.Kind is "hurt" or "sting" ? 60 : last.Kind is "stare" or "comfort" ? 3 : 0);

    /// <summary>How they say hello: a nod to someone they know, a wave to a friend, and a good deal more to a partner.</summary>
    public static string Warmth(World world, Agent me, Agent them, DirectedFeelings row)
    {
        if (Life.Together(world, me.Id, them.Id) || row.Friendship >= 72) return "warm";
        // (Someone holding something, or at a table, nods.)
        var hands = me.Channels?.Hands != null || SocialModel.PostureOf(me) is "eat" or "work" || Live.Held(world, me) != null;
        return row.Friendship >= 30 && !hands ? "wave" : "nod";
    }

    // ---- witnesses

    static void Witnesses(World world, LifeState state, double now)
    {
        var scenes = state.Scenes;
        if (scenes == null) return;
        scenes.RemoveAll((scene) => now - scene.At > SCENE_MINUTES || now < scene.At);
        foreach (var scene in scenes.ToList())
        {
            var a = Find(world, scene.A);
            var b = Find(world, scene.B);
            if (a == null || b == null) continue;
            // Nothing to see until they stand together (the one who spoke may still be walking over), or once they part.
            if (Sight.Gap(a, b) > 3 || Math.Abs((a.Story ?? 0) - (b.Story ?? 0)) > 0.4) continue;
            foreach (var witness in world.Agents)
            {
                if (witness.Life == null || witness.Id == a.Id || witness.Id == b.Id || scene.Seen.Contains(witness.Id)) continue;
                if (SocialModel.PostureOf(witness) is "sleep" or "wash") continue;
                // A row is heard: heads turn. Anything quieter has to be in front of them.
                var loud = scene.Kind is "row" or "breakup";
                if (!(loud ? Sight.Between(witness, a) || Sight.Between(witness, b) : Sight.Sees(witness, a) || Sight.Sees(witness, b))) continue;
                scene.Seen.Add(witness.Id);
                Witness(world, witness, scene, a, b);
            }
        }
        if (scenes.Count == 0) state.Scenes = null;
    }

    static void Witness(World world, Agent me, Scene scene, Agent a, Agent b)
    {
        if (SocialStories.Known(scene.Kind))
        {
            SocialStories.Witness(world, me, a, b, scene.Kind);
            return;
        }
        var (first, second) = (Life.First(a), Life.First(b));
        switch (scene.Kind)
        {
            case "row":
            case "breakup":
            {
                var row = scene.Kind == "row";
                var text = row ? $"Saw {first} have a row with {second}" : $"Saw {first} break up with {second}";
                // Whose side they are on colours it.
                var theirs = SocialModel.Feelings(world, me.Id, b.Id).Friendship;
                var starters = SocialModel.Feelings(world, me.Id, a.Id).Friendship;
                var slant = theirs >= 50 && theirs > starters + 8 ? -0.55 : starters >= 50 ? -0.2 : -0.4;
                var trigger = Keep(world, me, row ? "saw_row" : "saw_breakup", text, a, b, slant, 46);
                Disposition.SawRow(world, me, a);
                if (slant <= -0.5) SocialModel.NudgeFrom(world, me.Id, a.Id, trigger, ("friendship", -2), ("trust", -3), ("resentment", 4));
                Gesture(world, me, "stare", a, trigger);
                Journal.Saw(world, me, row ? "row" : "breakup", a.Id, b.Id);
                break;
            }
            default:
                Couple(world, me, scene, a, b);
                break;
        }
    }

    static void Couple(World world, Agent me, Scene scene, Agent a, Agent b)
    {
        var kiss = scene.Kind == "kiss";
        // Their own partner, with someone else: only someone they are really with can be betrayed.
        foreach (var (partner, other) in new[] { (a, b), (b, a) })
        {
            if (!Life.Together(world, me.Id, partner.Id)) continue;
            Jealous(world, me, partner, other, kiss, partner.Id == a.Id || kiss || scene.Welcome, null);
            return;
        }
        // A couple of some days' standing is no news to anyone.
        var old = Life.Together(world, a.Id, b.Id) && Life.Now(world) - (Life.BondOf(world, a.Id, b.Id)?.RomanceSince ?? 0) > OLD_NEWS;
        if (old || Knows(me, a.Id, b.Id))
        {
            Smile(world, me, a, b);
            return;
        }
        // One of them is with someone else: that is worth telling.
        // (Being flirted at and not liking it is nobody's fault but the flirter's.)
        var scandal = Life.Taken(world, a.Id, b.Id) || (scene.Welcome && Life.Taken(world, b.Id, a.Id));
        var what = kiss ? $"Saw {Life.First(a)} and {Life.First(b)} kissing" : scene.Welcome ? $"Saw {Life.First(a)} and {Life.First(b)} flirting" : $"Saw {Life.First(a)} flirting with {Life.First(b)}";
        foreach (var (liked, other) in new[] { (a, b), (b, a) })
        {
            if (SocialModel.Feelings(world, me.Id, liked.Id).Attraction < Life.CRUSH_HIGH || !LifeStages.RomanceFits(world, me, liked) || Life.PartnerOf(world, me.Id) != null) continue;
            var trigger = Keep(world, me, "heartache", what, other, liked, -0.45, 48);
            Life.AddMoodlet(world, me, "sting", $"{Life.First(liked)} likes someone else", -7, "sad", 480);
            SocialModel.NudgeFrom(world, me.Id, liked.Id, trigger, ("attraction", -4));
            Gesture(world, me, "sting", liked, trigger);
            Journal.Note(world, "sting", 50, $"{Life.First(me)} saw {Life.First(liked)} {(kiss ? "kiss" : "flirting with")} {Life.First(other)}, and it stung.", me.Id, liked.Id, other.Id);
            return;
        }
        var fond = Math.Max(SocialModel.Feelings(world, me.Id, a.Id).Friendship, SocialModel.Feelings(world, me.Id, b.Id).Friendship) >= 45;
        // About the one who did it; a scandal is held against the one who was not free.
        var (about, with) = scandal && !Life.Taken(world, a.Id, b.Id) ? (b, a) : (a, b);
        var sight = Keep(world, me, "saw_couple", what, about, with, scandal ? -0.5 : fond ? 0.4 : 0.25, scandal ? 52 : 40);
        Smile(world, me, a, b, scandal, sight);
        if (!Life.Together(world, a.Id, b.Id)) Journal.Note(world, "seen", scandal ? 54 : 30, $"{Life.First(me)} {char.ToLowerInvariant(what[0])}{what[1..]}", a.Id, b.Id, me.Id);
    }

    /// <summary>Already seen the two of them together lately: no news.</summary>
    static bool Knows(Agent me, string a, string b) =>
        me.Memory.Any((m) => m.Kind is "saw_couple" or "heartache" && m.Participants != null && m.Participants.Contains(a) && m.Participants.Contains(b));

    static void Smile(World world, Agent me, Agent a, Agent b, bool scandal = false, Memory? sight = null)
    {
        var key = $"smile|{me.Id}|{a.Id}";
        if (!Ready(world.Life!, key, Life.Now(world))) return;
        Wait(world.Life!, key, Life.Now(world) + SMILE_AGAIN);
        Gesture(world, me, scandal ? "stare" : "smile", a, sight);
    }

    static void Gesture(World world, Agent me, string kind, Agent target, Memory? trigger = null)
    {
        if (Gestures(me)) Show(world, me, kind, target, trigger);
    }

    static Memory Keep(World world, Agent me, string kind, string text, Agent about, Agent other, double slant, double weight)
    {
        var memory = Life.Remember(world, me, kind, text, about.Id, slant, weight);
        memory.Participants = new List<string> { me.Id, about.Id, other.Id };
        return memory;
    }

    /// <summary>
    /// A partner with someone else. Seen, it is held against the partner if they had a part in it, else
    /// against the other; <paramref name="teller"/> is set when it was only heard of, and then it cuts half as deep.
    /// </summary>
    public static void Jealous(World world, Agent me, Agent partner, Agent other, bool kiss, bool partnerToo, Agent? teller, string? sourceId = null)
    {
        var (m, p, o) = (Life.First(me), Life.First(partner), Life.First(other));
        var share = teller != null ? 0.5 : 1.0;
        if (Disposition.Has(me, "jealous"))
        {
            share *= 1.6;
            Life.AddMoodlet(world, me, "jealous-trait", $"Jealous · afraid of losing {p}", -8, "tense", 720);
        }
        double R(double value) => Math.Round(value * share);
        Memory? cause = teller == null ? null : me.Memory.LastOrDefault(m => m.Heard == teller.Id && m.From == sourceId);
        if (partnerToo)
        {
            if (teller == null) cause = Keep(world, me, "jealous", kiss ? $"{p} kissed {o} in front of me" : $"{p} flirted with {o} in front of me", partner, other, kiss ? -0.9 : -0.65, kiss ? 78 : 58);
            SocialModel.NudgeFrom(world, me.Id, partner.Id, cause, ("resentment", R(kiss ? 24 : 12)), ("trust", -R(kiss ? 20 : 9)), ("closeness", -R(kiss ? 8 : 3)));
            SocialModel.NudgeFrom(world, me.Id, other.Id, cause, ("resentment", R(kiss ? 16 : 8)), ("friendship", -R(kiss ? 8 : 4)));
        }
        else
        {
            if (teller == null) cause = Keep(world, me, "jealous", $"{o} flirted with {p} in front of me", other, partner, -0.55, 52);
            SocialModel.NudgeFrom(world, me.Id, other.Id, cause, ("resentment", R(10)), ("friendship", -R(5)));
        }
        var subject = partnerToo ? $"{p} {(kiss ? "kissing" : "flirting with")} {o}" : $"{o} flirting with {p}";
        Life.AddMoodlet(world, me, "jealous", teller != null ? $"Heard about {subject}" : $"Saw {subject}", kiss ? -12 : -7, "angry", kiss ? 720 : 360);
        Gesture(world, me, "hurt", partnerToo ? partner : other, cause);
        // Nor a warm hello for whoever did it, for the rest of the day.
        Wait(world.Life!, Both("greet", me.Id, partnerToo ? partner.Id : other.Id), Life.Now(world) + 720);
        if (me.Role != "player") me.ThinkAt = Math.Min(me.ThinkAt, Life.Now(world));
        var story = teller != null ? $"{m} heard from {Life.First(teller)} about {subject}, and was jealous." : $"{m} caught {subject}, and was jealous.";
        Life.Tell(world, teller != null ? $"{m} heard about {subject}" : $"{m} saw {subject}", new List<string> { me.Id, partner.Id, other.Id }, kiss, "jealous", kiss ? 88 : 72, story, cause?.Id);
        if (kiss && partnerToo && teller == null && cause != null) SocialStories.NewBetrayal(world, me, partner, cause);
    }

    // ---- what is told

    /// <summary>A reaction memory as someone else passes it on, or null for the kinds the life layer words itself.</summary>
    public static string? Retell(World world, Agent teller, Memory memory)
    {
        var t = SocialStories.StoryName(world, teller);
        if (memory.Kind == "insult" && memory.Participants is { Count: 2 } people && people[0] == teller.Id)
            return $"{t} admitted insulting {Life.NameOf(world, people[1])}.";
        if (memory.Kind == "kept_secret" && memory.Participants is { Count: 2 } kept && kept[0] == teller.Id)
            return $"{t} told me they kept {Life.NameOf(world, kept[1])}'s secret.";
        if (SocialStories.Known(memory.Kind))
        {
            var story = memory.Text.Replace("Saw: ", "", StringComparison.Ordinal);
            var subject = story.StartsWith(teller.Name + " ", StringComparison.Ordinal) ? teller.Name : t;
            if (!memory.Text.StartsWith("Saw: ", StringComparison.Ordinal) &&
                story.StartsWith(subject + " ", StringComparison.Ordinal) &&
                !world.Agents.Any(a => a.Id != teller.Id && (a.Name == subject || Life.First(a) == subject)))
                story = "they" + story[subject.Length..];
            return $"{t} told me {story}.";
        }
        var about = Life.NameOf(world, memory.About);
        return memory.Kind switch
        {
            "saw_row" or "saw_breakup" or "saw_couple" or "heartache" when memory.Text.StartsWith("Saw ", StringComparison.Ordinal) => $"{t} s{memory.Text[1..]}",
            "jealous" => $"{t} says {memory.Text.Replace(" in front of me", "", StringComparison.Ordinal)}",
            "snubbed" => $"{t} felt ignored by {about}",
            "comforted" => $"{t} remembers getting comfort from {about}",
            _ => null,
        };
    }

    /// <summary>The others in a memory, besides its holder: a tale is not told to someone who is in it.</summary>
    public static bool In(Memory memory, string id) =>
        !(memory.Kind == "betrayed_secret" && memory.Participants is { Count: >= 3 } people && people[^1] == id) &&
        (SocialStories.Known(memory.Kind) || memory.Kind is "saw_row" or "saw_breakup" or "saw_couple" or "heartache" or "jealous")
        && memory.Participants?.Contains(id) == true;

    /// <summary>Someone was told: if it was about their own partner, it stings second-hand.</summary>
    public static void OnHeard(World world, Agent listener, Agent teller, Memory told)
    {
        if (SocialStories.PersonalReport(world, listener, teller, told)) return;
        if (told.Kind != "saw_couple" || told.Participants == null) return;
        foreach (var id in told.Participants)
        {
            if (id == teller.Id || id == listener.Id || !Life.Together(world, listener.Id, id)) continue;
            var other = Find(world, told.Participants.FirstOrDefault((item) => item != teller.Id && item != id));
            var partner = Find(world, id);
            if (partner == null || other == null || other.Id == listener.Id) continue;
            Jealous(world, listener, partner, other, told.Text.EndsWith(" kissing", StringComparison.Ordinal),
                told.About == id || !told.Text.Contains(" flirting with ", StringComparison.Ordinal), teller, told.Id);
            return;
        }
    }
}

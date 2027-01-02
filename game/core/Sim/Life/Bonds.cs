using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Js;

namespace Hearth.Core.Sim;

public static partial class Life
{
    static readonly string[] STAGES = { "stranger", "acquaintance", "friend", "good_friend", "close_friend" };

    public static string StageLabel(string stage) => stage switch
    {
        "stranger" => "Stranger",
        "acquaintance" => "Acquaintance",
        "friend" => "Friend",
        "good_friend" => "Good friend",
        "close_friend" => "Close friend",
        _ => stage,
    };

    public static string RomanceLabel(string romance) => romance switch
    {
        "attracted" => "Crush",
        "flirting" => "Flirting",
        "dating" => "Dating",
        "partners" => "Partners",
        "living" => "Living together",
        "ex" => "Ex",
        _ => "",
    };

    public static string FeudLabel(string feud) => feud switch { "rivals" => "Rivals", "enemies" => "Enemies", _ => "" };

    /// <summary>The words for a pair in the bonds list: romance first, then a feud, then the friendship stage.</summary>
    public static string PairLabel(World world, string a, string b)
    {
        var bond = BondOf(world, a, b);
        if (bond == null) return "";
        if (bond.Union is "engaged" or "married") return bond.Union == "married" ? "Married" : "Engaged";
        var romance = bond.Romance == "attracted" ? "" : RomanceLabel(bond.Romance);
        if (romance.Length > 0 && bond.Romance != "ex") return romance;
        var feud = bond.Sworn != null ? "Sworn enemies" : FeudLabel(bond.Feud);
        if (feud.Length > 0) return feud;
        var stage = StageLabel(bond.Stage);
        return bond.Romance == "ex" ? $"Ex · {stage}" : stage;
    }

    static (string Lo, string Hi) Pair(string a, string b) => string.CompareOrdinal(a, b) < 0 ? (a, b) : (b, a);

    public static PairBond? BondOf(World world, string a, string b)
    {
        if (world.Life == null) return null;
        var (lo, hi) = Pair(a, b);
        foreach (var bond in world.Life.Bonds) if (bond.A == lo && bond.B == hi) return bond;
        return null;
    }

    public static string RomanceOf(World world, string a, string b) => BondOf(world, a, b)?.Romance ?? "";

    public static string FeudOf(World world, string a, string b) => BondOf(world, a, b)?.Feud ?? "";

    /// <summary>Dating, partners or living together: really with each other.</summary>
    public static bool Together(World world, string a, string b) => Committed(RomanceOf(world, a, b));

    static bool Committed(string romance) => romance is "dating" or "partners" or "living";

    /// <summary>The person is dating or living with someone other than <paramref name="except"/>.</summary>
    public static bool Taken(World world, string id, string except)
    {
        if (world.Life == null) return false;
        foreach (var bond in world.Life.Bonds)
        {
            if (!Committed(bond.Romance)) continue;
            if ((bond.A == id && bond.B != except) || (bond.B == id && bond.A != except)) return true;
        }
        return false;
    }

    /// <summary>The partner a person is dating or living with, if any.</summary>
    public static string? PartnerOf(World world, string id)
    {
        if (world.Life == null) return null;
        foreach (var bond in world.Life.Bonds)
        {
            if (!Committed(bond.Romance)) continue;
            if (bond.A == id) return bond.B;
            if (bond.B == id) return bond.A;
        }
        return null;
    }

    static int Rank(string stage) => Array.IndexOf(STAGES, stage);

    static string RawStage(double friendship, double familiarity, double drop)
    {
        if (familiarity < 22 - drop) return "stranger";
        if (friendship >= 82 - drop) return "close_friend";
        if (friendship >= 66 - drop) return "good_friend";
        if (friendship >= 48 - drop) return "friend";
        return "acquaintance";
    }

    /// <summary>A crush starts when one of a pair is this drawn and the other at least <see cref="CRUSH_LOW"/>.</summary>
    public const double CRUSH_HIGH = 46;
    public const double CRUSH_LOW = 26;
    /// <summary>How long a romance sits at each stage before the pair want the next one on their own (minutes); the player can still ask sooner.</summary>
    public const double FLIRT_BEFORE_KISS = 720, DATING_BEFORE_PARTNERS = 5760, PARTNERS_BEFORE_MOVEIN = 10080;

    static double Chemistry(World world, string a, string b)
    {
        var (lo, hi) = Pair(a, b);
        return SocialStories.Warming(world, lo, hi);
    }

    /// <summary>Every half hour: friendship stages, feuds, crushes and the end of what has soured.</summary>
    static void EvaluateBonds(World world)
    {
        var state = world.Life!;
        var rows = new Dictionary<(string, string), DirectedFeelings>();
        foreach (var row in world.Society.Feelings) rows.TryAdd((row.From, row.To), row);
        var now = Now(world);
        var agents = world.Agents;
        for (var i = 0; i < agents.Count; i++)
        {
            for (var j = i + 1; j < agents.Count; j++)
            {
                var (a, b) = string.CompareOrdinal(agents[i].Id, agents[j].Id) < 0 ? (agents[i], agents[j]) : (agents[j], agents[i]);
                if (!rows.TryGetValue((a.Id, b.Id), out var ab) || !rows.TryGetValue((b.Id, a.Id), out var ba)) continue;
                var friendship = (ab.Friendship + ba.Friendship) / 2;
                var familiarity = (ab.Familiarity + ba.Familiarity) / 2;
                var resentment = (ab.Resentment + ba.Resentment) / 2;
                var bond = BondOf(world, a.Id, b.Id);
                if (bond == null)
                {
                    bond = new PairBond { A = a.Id, B = b.Id, Stage = RawStage(friendship, familiarity, 0), Since = now };
                    state.Bonds.Add(bond);
                    continue;
                }
                // Friendship stage, with a margin before it falls back.
                var up = RawStage(friendship, familiarity, 0);
                var down = RawStage(friendship, familiarity, 6);
                var next = Rank(up) > Rank(bond.Stage) ? up : Rank(down) < Rank(bond.Stage) ? down : bond.Stage;
                if (next != bond.Stage)
                {
                    var rose = Rank(next) > Rank(bond.Stage);
                    bond.Stage = next;
                    bond.Since = now;
                    if (rose && Rank(next) >= Rank("friend"))
                    {
                        var (text, slant) = next switch
                        {
                            "close_friend" => ("{0} is one of my closest friends", 0.7),
                            "good_friend" => ("Good friends with {0} now", 0.6),
                            _ => ("Became friends with {0}", 0.5),
                        };
                        Remember(world, a, "friends", string.Format(text, First(b)), b.Id, slant, 50);
                        Remember(world, b, "friends", string.Format(text, First(a)), a.Id, slant, 50);
                        Tell(world, $"{First(a)} and {First(b)} are {StageLabel(next).ToLowerInvariant()}s now", new List<string> { a.Id, b.Id }, next != "friend",
                            "friends", next switch { "close_friend" => 56, "good_friend" => 48, _ => 42 },
                            next switch { "close_friend" => $"{First(a)} and {First(b)} have become the closest of friends{Journal.Thanks(world, a, b, 82)}", "good_friend" => $"{First(a)} and {First(b)} are good friends now{Journal.Thanks(world, a, b, 66)}", _ => $"{First(a)} and {First(b)} became friends{Journal.Thanks(world, a, b)}" });
                    }
                    else if (!rose && Rank(next) < Rank("friend") && Rank(next) >= 0)
                    {
                        Remember(world, a, "drifted", $"Drifted apart from {First(b)}", b.Id, -0.3, 35);
                        Remember(world, b, "drifted", $"Drifted apart from {First(a)}", a.Id, -0.3, 35);
                        Journal.Note(world, "drift", 34, $"{First(a)} and {First(b)} have drifted apart{Journal.Drifted(world, a, b)}", a.Id, b.Id);
                    }
                }
                // Rivals and enemies.
                var feud = resentment >= 62 && friendship < 24 ? "enemies" : resentment >= 44 && friendship < 38 ? "rivals" : bond.Feud;
                if (bond.Feud != "" && resentment < 28) feud = "";
                if (bond.Feud == "" && now - bond.PeaceAt < 5 * 1440) feud = "";
                if (feud != bond.Feud)
                {
                    var worse = feud == "enemies" || (feud == "rivals" && bond.Feud == "");
                    if (bond.Feud == "") ab.TimeRelief = ba.TimeRelief = null;
                    bond.Feud = feud;
                    if (worse)
                    {
                        var word = feud == "enemies" ? "enemies" : "rivals";
                        var result = Remember(world, a, "feud", $"{First(b)} and I are {word} now", b.Id, -0.55, 55);
                        Remember(world, b, "feud", $"{First(a)} and I are {word} now", a.Id, -0.55, 55);
                        // The new memories can evict the very hurt that crossed the threshold.
                        // Quote only surviving evidence. Feud memories cannot explain themselves.
                        var reaction = BondLedger.Feud(world, a, b, ab, ba, feud);
                        ReactionHistory.Result(world, a, b, "feud", result);
                        var cause = Journal.Because(world, a, b, pairOnly: true);
                        var sore = cause?.Holder ?? a;
                        var with = sore.Id == a.Id ? b : a;
                        var story = feud == "enemies"
                            ? $"{First(sore)} and {First(with)} can't stand each other now{(cause != null ? ", " + cause.Value.Clause : "")}"
                            : $"{First(sore)} fell out with {First(with)}{(cause != null ? " " + cause.Value.Clause : "")}";
                        SocialStories.FeudChanged(world, bond, a, b, story, cause != null, reaction);
                    }
                    else SocialStories.FeudChanged(world, bond, a, b, "", false, BondLedger.Feud(world, a, b, ab, ba, feud, true));
                }
                // Romance: a crush starts and fades by itself; the rest moves on what people say.
                var fits = LifeStages.RomanceFits(world, a, b) && !Taken(world, a.Id, b.Id) && !Taken(world, b.Id, a.Id);
                var high = Math.Max(ab.Attraction, ba.Attraction);
                var low = Math.Min(ab.Attraction, ba.Attraction);
                if (fits && (bond.Romance == "" || (bond.Romance == "ex" && now - bond.RomanceSince > 21 * 1440 && friendship > 60)) && high >= CRUSH_HIGH && low >= CRUSH_LOW)
                {
                    bond.Romance = "attracted";
                    bond.RomanceSince = now;
                    var (fond, other) = ab.Attraction >= ba.Attraction ? (a, b) : (b, a);
                    Remember(world, fond, "crush", $"Can't stop thinking about {First(other)}", other.Id, 0.5, 45);
                    Tell(world, $"{First(fond)} has a soft spot for {First(other)}", new List<string> { fond.Id, other.Id }, false, "crush", 40);
                }
                else if (bond.Romance is "attracted" or "flirting" && high < 36)
                {
                    bond.Romance = "";
                    bond.RomanceSince = now;
                }
                else if (Committed(bond.Romance) && bond.Partnership?.SecondChanceAt == null && (resentment >= 64 || friendship < 16))
                {
                    var initiator = ab.Resentment >= ba.Resentment ? a : b;
                    if (a.Role != "player" && b.Role != "player" && Autonomy.Full(initiator))
                        Breakup(world, initiator, initiator == a ? b : a, automatic: true);
                }
            }
        }
    }

    // ---- promises

    static void KeepPromises(World world)
    {
        var state = world.Life!;
        var now = Now(world);
        foreach (var promise in state.Promises.Where((item) => item.Due <= now).ToList())
        {
            state.Promises.Remove(promise);
            var to = Find(world, promise.To);
            var from = Find(world, promise.From);
            if (to == null || from == null) continue;
            var missed = Remember(world, to, "broken_promise", $"{First(from)} never came by like they said", from.Id, -0.6, 55);
            if (BondOf(world, to.Id, from.Id) is { } bond)
                (bond.BrokenPromiseAt, bond.BrokenPromiseId) = (now, missed.Id);
            SocialModel.NudgeFrom(world, to.Id, from.Id, missed, ("trust", -6), ("resentment", 5));
        }
    }

    // ---- what people say

    static string Phrase(string kind, double slant, string teller, string about) => kind switch
    {
        "argument" => $"{teller} says {about} picked a fight",
        "hosted" => $"{teller} says {about} throws a good evening",
        "good_talk" or "confided" or "meal" => $"{teller} says {about} is good company",
        "gift" => $"{teller} says {about} is generous",
        "kind" => $"{teller} remembers a kindness from {about}",
        "turned_away" => $"{teller} got the cold shoulder from {about}",
        "broken_promise" => $"{teller} says {about} breaks promises",
        "first_kiss" or "flirt" or "together" or "crush" => $"{teller} is sweet on {about}",
        "breakup" => $"{teller} and {about} broke up",
        "feud" => $"{teller} can't stand {about}",
        "offended" => $"{teller} felt slighted by {about}",
        "cooked" => slant >= 0 ? $"{teller} says {about} loved the meal" : $"{teller} says {about} turned up their nose at dinner",
        "visited" => $"{teller} felt welcome at {about}’s place",
        _ when Mourning.Phrase(kind, teller, about) is { } said => said,
        _ => slant >= 0 ? $"{teller} speaks well of {about}" : $"{teller} has a grudge against {about}",
    };

    // A closing group can still include someone who has walked away.
    internal static bool CanHear(Agent listener, Agent speaker) =>
        SocialModel.PostureOf(listener) is not ("sleep" or "wash") &&
        SocialModel.PostureOf(speaker) is not ("sleep" or "wash") && Sight.Between(listener, speaker);

    internal static string HeardSubject(World w, Agent listener, Memory fact, ref double slant)
    {
        if (fact.Kind == "kept_secret" && fact.Participants is { Count: >= 2 } kept) return kept[^2];
        if (SocialStories.Parties(fact) is not { } parties) return fact.About!;
        var (speaker, victim) = parties;
        if (fact.Kind != "insult") return speaker;
        if (listener.Id == speaker) return fact.About!;
        var loyalty = SocialModel.Feelings(w, listener.Id, victim).Closeness -
            SocialModel.Feelings(w, listener.Id, speaker).Closeness;
        slant = -Math.Abs(slant) * Math.Clamp(0.8 + loyalty / 200, 0.3, 1);
        return speaker;
    }

    static void Gossip(World world, List<string> memberIds)
    {
        foreach (var speakerId in memberIds)
        {
            var speaker = Find(world, speakerId);
            if (speaker == null) continue;
            Memory? told = null;
            double strongest = 19;
            foreach (var memory in speaker.Memory)
            {
                if (memory.Kind == null || memory.Repaired == true || memory.Heard != null || memory.About == null || memory.Id == null) continue;
                if (memberIds.Contains(memory.About) || Find(world, memory.About) == null) continue;
                // A thing seen is not told in front of the people it was about.
                if (memberIds.Any((id) => id != speaker.Id && Reactions.In(memory, id))) continue;
                if (memory.Kind is "want" or "news" or "drifted" || SocialStories.PrivateMemory(memory)) continue;
                var force = Math.Abs((memory.Slant ?? 0) * (memory.Weight ?? 0));
                if (force <= strongest) continue;
                // Not everything is shared: the more open the teller, the more they say.
                if (!Disposition.Has(speaker, "gossip") && Hash(world, speaker.Id, memory.Id, Now(world)) > 0.35 + Needs.TraitAxis(speaker.Traits.Sociability, 0.5) * 0.5) continue;
                strongest = force;
                told = memory;
            }
            if (told == null) continue;
            var aboutName = NameOf(world, told.About);
            foreach (var listenerId in memberIds)
            {
                if (listenerId == speaker.Id) continue;
                var listener = Find(world, listenerId);
                if (listener?.Life == null || !CanHear(listener, speaker)) continue;
                if (listener.Memory.Any((item) => item.From == told.Id)) continue;
                var trust = SocialModel.Feelings(world, listener.Id, speaker.Id).Trust;
                if (trust < 28 || SocialStories.PersonalReport(world, listener, speaker, told)) continue;
                var belief = 0.45 + Math.Min(0.35, (trust - 28) / 100);
                var slant = (told.Slant ?? 0) * belief;
                var subject = HeardSubject(world, listener, told, ref slant);
                var heard = Remember(world, listener, "heard", Reactions.Retell(world, speaker, told) ?? Phrase(told.Kind!, told.Slant ?? 0, First(speaker), aboutName), subject, slant, (told.Weight ?? 0) * 0.5, null, speaker.Id, told.Id);
                heard.Told = Repute.ToldAs(told);
                Reactions.OnHeard(world, listener, speaker, told);
                if (slant >= 0) SocialModel.NudgeFrom(world, listener.Id, subject, heard, ("friendship", Math.Round(slant * 6)), ("trust", Math.Round(slant * 4)));
                else SocialModel.NudgeFrom(world, listener.Id, subject, heard, ("friendship", Math.Round(slant * 5)), ("trust", Math.Round(slant * 6)), ("resentment", Math.Round(-slant * 6)));
            }
        }
    }

    /// <summary>A conversation ended: what each person takes from it, the gossip, promises, crushes.</summary>
    public static void OnGroupClosed(World world, GroupClose closed)
    {
        if (!On(world) || world.Life == null) return;
        var tone = closed.Tone;
        var pleasant = tone is not ("fight" or "apology" or "opening" or "breakup");
        var now = Now(world);
        if (pleasant) Expect.OnTalk(world, closed.MemberIds);
        foreach (var id in closed.MemberIds)
        {
            var me = Find(world, id);
            if (me?.Life == null) continue;
            foreach (var otherId in closed.MemberIds)
            {
                if (otherId == id) continue;
                var other = Find(world, otherId);
                if (other == null) continue;
                var name = First(other);
                var starter = closed.StartedBy == id;
                Memory? eventMemory = null;
                switch (tone)
                {
                    case "fight":
                        // An ordered argument was already remembered when the row began.
                        eventMemory = me.Memory.LastOrDefault(m => m.Kind == "argument" && m.About == otherId &&
                            now - (m.Day * 1440 + m.Minute) <= 5);
                        eventMemory ??= Remember(world, me, "argument", starter ? $"Had it out with {name}" : $"{name} picked a fight with me",
                            otherId, starter ? -0.6 : -0.75, starter ? 60 : 66);
                        break;
                    case "apology":
                        if (starter) eventMemory = Remember(world, me, "apologized", $"Said sorry to {name}", otherId, 0.2, 30);
                        else
                        {
                            eventMemory = Remember(world, me, "kind", $"{name} apologized", otherId, 0.45, 45);
                            foreach (var memory in me.Memory)
                            {
                                if (memory.About == otherId && memory.Kind is "argument" or "broken_promise" or "turned_away") memory.Slant = (memory.Slant ?? 0) * 0.5;
                            }
                        }
                        Wants.Fulfil(world, me, (want) => want.Kind == "make_up" && want.Target == otherId);
                        break;
                    case "breakup":
                        break;
                    case "meal":
                        eventMemory = Remember(world, me, "meal", $"Shared a meal with {name}", otherId, 0.5, 44);
                        break;
                    case "confide":
                        eventMemory = Remember(world, me, "confided", $"Talked properly with {name}", otherId, 0.6, 52);
                        break;
                    case "joke":
                        eventMemory = Remember(world, me, "good_talk", $"Laughed with {name}", otherId, 0.5, 40);
                        break;
                    case "fond":
                        eventMemory = Remember(world, me, "flirt", $"Sweet time with {name}", otherId, 0.6, 46);
                        break;
                    case "kind":
                        if (closed.FocusId == id) eventMemory = Remember(world, me, "kind", $"{name} said something kind", otherId, 0.6, 46);
                        break;
                    case "opening":
                        break;
                    default:
                        var warm = SocialModel.Feelings(world, id, otherId).Friendship;
                        eventMemory = Remember(world, me, "good_talk", warm >= 40 ? $"Good talk with {name}" : $"Chatted with {name}", otherId, warm >= 40 ? 0.4 : 0.2, 26 + Needs.TraitAxis(me.Traits.Sociability, 0.5) * 14);
                        break;
                }
                BondLedger.Commit(world, id, otherId, eventMemory, closed.Changes);
                if (pleasant)
                {
                    Repute.FirstMeeting(world, me, other);
                    Wants.Fulfil(world, me, (want) => want.Target == otherId && want.Kind is "talk" or "meet_new");
                    if (tone is "confide" or "kind") Wants.Fulfil(world, me, (want) => want.Kind == "make_up" && want.Target == otherId);
                    // Chemistry: pleasant time pulls attraction up between people who click, and down between those who don't.
                    if (LifeStages.RomanceFits(world, me, other) && !Taken(world, id, otherId))
                    {
                        var pace = tone switch { "fond" => 10, "joke" or "walk" or "meal" => 7, "confide" => 6, _ => 5 };
                        var playful = Needs.TraitAxis(me.Traits.Playfulness, 0.5) * 0.15;
                        // (Pairs who click warm up noticeably over a few good evenings; those who don't, cool.)
                        var delta = Math.Round((Chemistry(world, id, otherId) + playful - 0.38) * pace * 1.5);
                        if (delta != 0) SocialModel.NudgeFrom(world, id, otherId, eventMemory, ("attraction", delta));
                    }
                    // A promise kept.
                    var promise = world.Life.Promises.FirstOrDefault((item) => item.From == otherId && item.To == id);
                    if (promise != null)
                    {
                        world.Life.Promises.Remove(promise);
                        var kept = Remember(world, me, "kept_promise", $"{name} kept their word", otherId, 0.45, 44);
                        SocialModel.NudgeFrom(world, id, otherId, kept, ("trust", 5));
                        SocialStories.KeptWord(world, me, other, kept);
                    }
                }
            }
        }
        // A heart-to-heart ends with "I'll come by".
        if (tone == "confide" && closed.MemberIds.Count == 2 && closed.StartedBy.Length > 0)
        {
            var to = closed.MemberIds.FirstOrDefault((item) => item != closed.StartedBy);
            var from = Find(world, closed.StartedBy);
            var listener = Find(world, to);
            if (from != null && listener != null && from.HouseholdId != listener.HouseholdId && !world.Life.Promises.Any((item) => item.From == from.Id && item.To == listener.Id))
            {
                world.Life.Promises.Add(new Promise { From = from.Id, To = listener.Id, Due = now + 2880 });
                Wants.Offer(world, from, "talk", listener.Id, $"Keep my word to {First(listener)}", true);
            }
        }
        if (pleasant && closed.MemberIds.Count >= 2) Gossip(world, closed.MemberIds);
    }

    // ---- offers: what a resident says, and what a yes or a no does

    /// <summary>The social offer a resident makes when they walk up to someone, from their wants, mood and history.</summary>
    public static string OfferFor(World world, Agent actor, Agent target)
    {
        if (!On(world) || actor.Life == null || actor.Role == "player" && !Autonomy.PlayingSelf(actor)) return "chat";
        var menu = SocialOffers.SocialMenuOf(world, actor, target);
        if (!menu.Offers.Any((offer) => offer.Id == "chat")) return "chat";
        var mine = SocialModel.Feelings(world, actor.Id, target.Id);
        var toward = SocialModel.Feelings(world, target.Id, actor.Id);
        var feeling = actor.Life.Feeling?.Name ?? "content";
        var theirs = target.Life?.Feeling?.Name ?? "content";
        var playful = Needs.TraitAxis(actor.Traits.Playfulness, 0.5);
        bool Wants(string kind) => actor.Life.Wants.Any((want) => want.Kind == kind && want.Target == target.Id);
        var feud = FeudOf(world, actor.Id, target.Id);
        var about = FeelingAbout(actor, target.Id);
        var best = "chat";
        var bestScore = double.NegativeInfinity;
        var traits = Disposition.Of(actor).ToArray();
        foreach (var offer in menu.Offers)
        {
            var id = offer.Id;
            if (!SocialStories.Interested(world, actor, target, id)) continue;
            if ((actor.Role == "player" || target.Role == "player" || !Autonomy.Full(actor) || !Autonomy.Acts(target)) &&
                (SocialStories.Commitment(id) || id is "child" or "adopt" or "fond")) continue;
            if (actor.Role == "player" && id is "gift" or "present") continue;
            double score = id switch
            {
                "chat" => 10,
                "joke" => 6 + playful * 8 + (feeling is "happy" or "cheerful" ? 4 : 0),
                "kind" => 4 + (theirs == "sad" ? 10 : 0) + mine.Closeness * 0.05,
                "confide" => 2 + mine.Closeness * 0.1 + (feeling == "sad" ? 10 : 0),
                "walk" => 3,
                "sit" => 6,
                "meal" => 9,
                "apology" => Wants("make_up") ? 30 : toward.Resentment >= 35 ? 10 + Needs.TraitAxis(actor.Traits.Diligence, 0.5) * 5 : 0,
                "argue" => feeling == "angry" && mine.Resentment >= 40 ? 26 : feud == "enemies" ? 16 + mine.Resentment * 0.2 : double.NegativeInfinity,
                "fond" => Wants("date") ? 30 : mine.Attraction >= 55 ? 10 + (feeling == "flirty" ? 8 : 0) : 0,
                "kiss" => Wants("kiss") ? 34 : RomanceOf(world, actor.Id, target.Id) is "dating" or "partners" or "living" ? 8 : 0,
                "partner" => Wants("partner") ? 34 : 0,
                "movein" => Wants("movein") ? 34 : 0,
                "gift" => Wants("gift") ? 30 : 0,
                "child" or "adopt" => Expect.OfferScore(world, actor, target, id, Wants("child")),
                "play" => 8 + playful * 10 + (actor.Motives is { } motives ? (100 - motives.Fun) * 0.12 : 0) + (LifeStages.StageOf(actor) == "child" ? 8 : 0),
                "breakup" => mine.Resentment >= 55 || about <= -45 ? 40 : double.NegativeInfinity,
                _ when id.StartsWith("opening:", StringComparison.Ordinal) => 12,
                _ => SocialStories.Score(world, actor, target, id, mine, toward),
            };
            if (!double.IsFinite(score)) continue;
            foreach (var d in traits) score += d.SocialBias(world, actor, target, id);
            if (Wants("make_up") && id is "kind" or "gift") score += 12;
            score += Hash(world, actor.Id, target.Id + id, Now(world)) * 3;
            if (score > bestScore)
            {
                bestScore = score;
                best = id;
            }
        }
        if (SocialStories.Command(best))
            SocialStories.Explain(world, actor, target, menu.Offers.First(o => o.Id == best));
        else if (traits.FirstOrDefault(d => d.SocialBias(world, actor, target, best) > 0) is { } trait)
            actor.Life.Why = $"{trait.Name} · {trait.Motive}";
        return best;
    }

    /// <summary>The life layer's say in an answer: the target's emotion, and the romance and gift offers. Null leaves it to the base rules.</summary>
    public static SocialReply? Answer(World world, Agent actor, Agent target, string b)
    {
        if (!On(world) || target.Life == null) return null;
        if (SocialStories.Answer(world, actor, target, b) is { } story) return story;
        var name = First(target);
        var toward = SocialModel.Feelings(world, target.Id, actor.Id);
        var feeling = target.Life.Feeling;
        var emotion = feeling != null && feeling.Strength >= 0.35 ? feeling.Name : "content";
        var romance = RomanceOf(world, actor.Id, target.Id);
        switch (b)
        {
            case "breakup":
                return SocialReply.Accept($"{name} takes it hard.");
            case "child" or "adopt":
                return Expect.Answer(world, actor, target, b, emotion);
            case "play":
                return emotion is "angry" or "sad" || target.Needs.Energy < 15 ? SocialReply.Refuse($"{name} doesn't feel like playing.") with { FromMood = target.Needs.Energy >= 15, Busy = target.Needs.Energy < 15, ReasonKind = target.Needs.Energy < 15 ? "need" : "mood", Note = target.Needs.Energy < 15 ? "Too tired to play." : null } : SocialReply.Accept($"{name} is up for it.");
            case "gift" or "present":
                return emotion == "angry" ? SocialReply.Refuse($"{name} won't take it.") with { FromMood = true } : SocialReply.Accept($"{name} is touched.");
            case "fond" when !LifeStages.RomanceFits(world, actor, target) || Taken(world, target.Id, actor.Id):
                return SocialReply.Change("kind", $"{name} smiles: \"Let's keep it friendly.\"");
            case "fond" when emotion == "flirty" && toward.Attraction >= 30:
                return SocialReply.Accept($"{name} blushes.");
            case "kiss":
                if (Taken(world, target.Id, actor.Id)) return SocialReply.Refuse($"{name} is spoken for.");
                if (emotion is "angry" or "sad") return SocialReply.Refuse($"{name} isn't in the mood.") with { FromMood = true };
                if (toward.Attraction >= 50 && toward.Friendship >= 35) return SocialReply.Accept($"{name} kisses you back.");
                return SocialReply.Refuse($"{name} pulls back: \"Not yet.\"", true) with { FromBond = true, Note = toward.Attraction < 50 ? "They don’t feel enough attraction yet." : "They aren’t close enough yet." };
            case "partner":
                if (romance == "dating" && toward.Closeness >= 42 && toward.Attraction >= 45) return SocialReply.Accept($"{name} says yes.");
                return SocialReply.Refuse($"{name} wants to take it slow.", true) with { FromBond = romance == "dating", Note = romance != "dating" ? "They aren’t dating yet." : toward.Closeness < 42 ? "They aren’t close enough yet." : "They don’t feel enough attraction yet." };
            case "movein":
                if (romance == "partners" && toward.Closeness >= 50 && !LifeStages.Young(LifeStages.StageOf(target))) return SocialReply.Accept($"{name} says yes: \"Let's share a home.\"");
                return SocialReply.Refuse($"{name} isn't ready to share a home.") with { FromBond = romance == "partners" && !LifeStages.Young(LifeStages.StageOf(target)),
                    Note = romance != "partners" ? "They aren’t partners yet." : LifeStages.Young(LifeStages.StageOf(target)) ? "They’re too young to move in together." : "They aren’t close enough yet." };
        }
        if (emotion == "angry")
        {
            if (b == "apology") return SocialReply.Accept($"{name} hears you out, still cross.");
            if (b is "chat" or "joke" or "kind" or "fond" or "walk" or "sit" or "meal" or "confide") return SocialReply.Refuse($"{name} snaps: \"Not now.\"", b is "fond" or "joke") with { FromMood = true };
        }
        if (emotion == "sad")
        {
            if (b == "joke") return SocialReply.Change("kind", $"{name} isn't up for jokes: \"Just talk to me.\"");
            if (b == "confide" && toward.Trust >= 30) return SocialReply.Accept($"{name} needed this.");
        }
        if (emotion == "tense" && b is "walk" or "joke") return SocialReply.Change("chat", $"{name} is on edge: \"Just a quick word.\"");
        return null;
    }

    /// <summary>More willing to stop and talk in a good mood.</summary>
    public static bool Glad(Agent target) => target.Life?.Feeling?.Name is "happy" or "cheerful" or "flirty" && target.Needs.Social < 88;

    /// <summary>Offers that only a life brings: romance steps, gifts, breaking up.</summary>
    public static void MoreOffers(World world, Agent actor, Agent target, List<SocialOffer> offers, string pose)
    {
        if (!On(world) || actor.Life == null || target.Life == null) return;
        var mine = SocialModel.Feelings(world, actor.Id, target.Id);
        var romance = RomanceOf(world, actor.Id, target.Id);
        var fits = LifeStages.RomanceFits(world, actor, target);
        if (!fits || Taken(world, actor.Id, target.Id)) offers.RemoveAll((offer) => offer.Id == "fond");
        // Nobody has it out with a child, and a child is never anybody's enemy.
        if (Grown.Is(actor) != Grown.Is(target)) offers.RemoveAll((offer) => offer.Id == "argue");
        if (pose == "work") return;
        offers.AddRange(SocialStories.Offers(world, actor, target));
        if (Family.On(world) && (LifeStages.StageOf(actor) == "child" || LifeStages.StageOf(target) == "child") && mine.Friendship >= 12) offers.Add(new("play", "Play together"));
        Expect.Offers(world, actor, target, offers);
        if (fits && (romance == "flirting" && mine.Attraction >= 50 || Committed(romance))) offers.Add(new("kiss", "Kiss"));
        if (romance == "dating" && Now(world) - (BondOf(world, actor.Id, target.Id)?.RomanceSince ?? 0) >= 1440) offers.Add(new("partner", "Ask to be partners"));
        if (romance == "partners" && actor.HouseholdId != target.HouseholdId && !LifeStages.Young(actor.Life.Stage)) offers.Add(new("movein", "Ask to move in together"));
        if (Committed(romance)) offers.Add(new("breakup", "Break up"));
        if (mine.Friendship >= 30 && PurseOf(world, actor) >= 3) offers.Add(new("gift", "Bring a small gift"));
        if (actor.Role == "player" && mine.Friendship >= 20 && !offers.Exists((offer) => offer.Id == "present") && PurseOf(world, actor) >= HomePurse.PRESENT)
            offers.Add(new("present", $"Give a real present · {JsNumber.Format(HomePurse.PRESENT)} marks"));
    }

    internal static double PurseOf(World world, Agent agent) =>
        world.Economy?.Households.FirstOrDefault((home) => home.Id == agent.HouseholdId)?.Marks ?? agent.Money;

    internal static void Spend(World world, Agent agent, double marks)
    {
        if (world.Economy == null) return;
        var homes = world.Economy.Households.ToList();
        var index = homes.FindIndex((home) => home.Id == agent.HouseholdId);
        if (index < 0) return;
        // A gift comes out of the leisure envelope first, then the rest as rent would be drawn.
        var home = homes[index];
        var fromLeisure = Math.Min(Math.Floor(home.Envelopes.Leisure), marks);
        home = home with { Envelopes = home.Envelopes with { Leisure = home.Envelopes.Leisure - fromLeisure }, Marks = home.Marks - fromLeisure };
        if (marks - fromLeisure > 0) home = Economy.Money.DrawMarks(home, marks - fromLeisure).Household;
        homes[index] = home;
        world.Economy = world.Economy with { Households = homes };
        // (On everybody's own figure at once, not at the next wage.)
        Link.MirrorPurse(world);
    }

    /// <summary>The target said yes (or changed it to this).</summary>
    public static void OnAccepted(World world, Agent actor, Agent target, string b)
    {
        if (!On(world) || actor.Life == null || target.Life == null) return;
        Ensure(world);
        var now = Now(world);
        var bond = BondOf(world, actor.Id, target.Id);
        if (bond == null)
        {
            var (lo, hi) = Pair(actor.Id, target.Id);
            bond = new PairBond { A = lo, B = hi, Stage = "acquaintance", Since = now };
            world.Life!.Bonds.Add(bond);
        }
        var a = First(actor);
        var t = First(target);
        SocialStories.Accepted(world, actor, target, bond, b);
        switch (b)
        {
            case "fond":
                SocialModel.Nudge(world, actor.Id, target.Id, ("attraction", 5));
                SocialModel.Nudge(world, target.Id, actor.Id, ("attraction", 4));
                if (bond.Romance is "" or "attracted" or "ex")
                {
                    bond.Romance = "flirting";
                    bond.RomanceSince = now;
                    Tell(world, $"{a} and {t} are flirting", new List<string> { actor.Id, target.Id }, false, "flirting", 46, $"{a} and {t} have started flirting");
                }
                Wants.Fulfil(world, actor, (want) => want.Kind == "date" && want.Target == target.Id);
                Reactions.Stage(world, "flirt", actor, target);
                AddMoodlet(world, target, $"flirt-{actor.Id}", $"{a} flirted with me", 5, "flirty", 240);
                break;
            case "argue":
                var rowSource = ReactionHistory.Record(world, actor, target, "argue", -1)?.EventSource;
                Journal.Note(world, "row", 58, $"{a} had it out with {t}{Journal.Why(world, actor, target)}", new[] { actor.Id, target.Id }, rowSource);
                Reactions.Stage(world, "row", actor, target);
                break;
            case "kiss":
                if (!Sight.Between(actor, target, 1.8)) return;
                Reactions.Stage(world, "kiss", actor, target);
                if (!Committed(bond.Romance))
                {
                    var first = bond.Romance != "ex";
                    bond.Romance = "dating";
                    bond.RomanceSince = now;
                    Remember(world, actor, "first_kiss", first ? $"First kiss with {t}" : $"Kissed {t} again", target.Id, 0.9, 85);
                    Remember(world, target, "first_kiss", first ? $"First kiss with {a}" : $"Kissed {a} again", actor.Id, 0.9, 85);
                    AddMoodlet(world, actor, "kiss", $"Kissed {t}", 10, "flirty", 720);
                    AddMoodlet(world, target, "kiss", $"Kissed {a}", 10, "flirty", 720);
                    Tell(world, $"{a} and {t} are dating", new List<string> { actor.Id, target.Id }, true, "dating", 80,
                        first ? $"{a} and {t} had their first kiss, and are dating now" : $"{a} and {t} are giving it another go");
                }
                else AddMoodlet(world, target, "kiss", $"Kissed {a}", 5, "flirty", 240);
                Wants.Fulfil(world, actor, (want) => want.Kind is "kiss" or "date" && want.Target == target.Id);
                break;
            case "partner":
                bond.Romance = "partners";
                bond.PartnersSince = now;
                bond.RomanceSince = now;
                Remember(world, actor, "together", $"{t} and I are together now", target.Id, 0.8, 75);
                Remember(world, target, "together", $"{a} and I are together now", actor.Id, 0.8, 75);
                Tell(world, $"{a} and {t} are partners now", new List<string> { actor.Id, target.Id }, true, "partners", 82, $"{a} asked {t} to be partners, and {t} said yes");
                Wants.Fulfil(world, actor, (want) => want.Kind == "partner" && want.Target == target.Id);
                break;
            case "movein":
                MoveIn(world, actor, target, bond);
                Wants.Fulfil(world, actor, (want) => want.Kind == "movein" && want.Target == target.Id);
                Wants.Fulfil(world, target, (want) => want.Kind == "movein" && want.Target == actor.Id);
                break;
            case "gift":
                Works.Note(world, "gift:" + actor.Id);
                // A child draws a picture; a grown-up buys something small.
                var drawn = Family.On(world) && LifeStages.StageOf(actor) == "child";
                if (!drawn)
                {
                    Spend(world, actor, 2);
                    Feedback.Money(world, actor.Id, -2, "A small gift");
                }
                var gift = Remember(world, target, "gift", drawn ? $"{a} drew me a picture" : $"{a} brought me a gift", actor.Id, 0.7, 56);
                SocialModel.NudgeFrom(world, target.Id, actor.Id, gift, ("friendship", 5), ("closeness", 3));
                Wants.Fulfil(world, actor, (want) => want.Kind is "gift" or "make_up" && want.Target == target.Id);
                break;
            case "present":
                if (!Link.SpendPurse(world, actor, HomePurse.PRESENT, actor.HomeChunkId, "present")) break;
                var present = Remember(world, target, "gift", $"{a} gave me something I had wanted for years", actor.Id, 0.9, 72);
                AddMoodlet(world, target, $"present-{actor.Id}", $"A present from {a}", 8, "happy", 1440);
                SocialModel.NudgeFrom(world, target.Id, actor.Id, present, ("friendship", 10), ("closeness", 6), ("resentment", -8));
                SocialModel.Nudge(world, actor.Id, target.Id, ("friendship", 3), ("closeness", 2));
                Wants.Fulfil(world, actor, (want) => want.Kind is "gift" or "make_up" && want.Target == target.Id);
                break;
            case "apology":
                Wants.Fulfil(world, actor, (want) => want.Kind == "make_up" && want.Target == target.Id);
                break;
            case "child" or "adopt":
                Expect.Accepted(world, actor, target, b);
                break;
            case "play":
                Upbringing.Played(world, actor, target);
                break;
            case "breakup":
                Breakup(world, actor, target);
                break;
        }
    }

    /// <summary>The target said no. A snub stings, the more so for someone who fears being turned away.</summary>
    public static void OnRefused(World world, Agent actor, Agent target, string b, bool snub, List<BondChange>? pending = null)
    {
        if (!On(world) || actor.Life == null) return;
        if (b is "child" or "adopt")
        {
            Expect.Refused(world, actor, target);
            return;
        }
        var romantic = b is "fond" or "kiss" or "partner" or "movein";
        if (!snub && !romantic) return;
        var t = First(target);
        var line = b switch
        {
            "kiss" => $"{t} pulled away from a kiss",
            "partner" or "movein" => $"{t} wasn't ready",
            "fond" => $"{t} didn't feel the same",
            _ => $"{t} turned me away",
        };
        var memory = Remember(world, actor, "turned_away", line, target.Id, romantic ? -0.55 : -0.45, romantic ? 52 : 42);
        ReactionHistory.Result(world, target, actor, "refuse", memory);
        BondLedger.Commit(world, actor.Id, target.Id, memory, pending);
        if (romantic) SocialModel.NudgeFrom(world, actor.Id, target.Id, memory, ("attraction", -6));
        var fear = actor.Life.Fears.Contains("rejection");
        AddMoodlet(world, actor, $"stung-{target.Id}", $"Stung by {t}", fear ? -10 : -5, "sad", fear ? 360 : 180, fear ? "fear" : "event");
    }

    /// <summary>
    /// A visit's door stayed shut. It is a snub only from someone who is in: an empty house is just bad luck
    /// (a passing moodlet and a small memory about nobody, so no grudge). The grudge is held against the one at home, not the household's first name.
    /// </summary>
    public static void OnTurnedAway(World world, Agent guest, Household home)
    {
        if (!On(world) || guest.Life == null) return;
        var host = home.MemberIds.Select((id) => Find(world, id)).FirstOrDefault((member) => member != null && Layout.ChunkContaining(member.X, member.Z)?.Id == home.HomeChunkId);
        if (host == null)
        {
            AddMoodlet(world, guest, "nobody-home", $"Nobody home at {home.Name}", -1, "content", 60);
            // Remembered, but about nobody: it feeds no grudge.
            Remember(world, guest, "no_answer", $"Knocked at {home.Name}; nobody was in", null, -0.1, 14);
            return;
        }
        // From someone who barely knows you it stings less than from someone who does.
        var known = SocialModel.Feelings(world, host.Id, guest.Id).Familiarity >= 30;
        var decider = BondLedger.Door(world, guest, home, host);
        ReactionHistory.Result(world, decider, guest, "door", Remember(world, guest, "turned_away", $"{First(host)} didn't ask me in", host.Id, known ? -0.35 : -0.2, known ? 34 : 20));
        if (guest.Life.Fears.Contains("rejection")) AddMoodlet(world, guest, "stung-door", "Turned away at the door", -8, "sad", 240, "fear");
    }

    public static void OnVisited(World world, Agent guest, Household home)
    {
        if (!On(world) || guest.Life == null) return;
        Wants.Fulfil(world, guest, (want) => want.Kind == "visit" && want.Target == home.Id);
        // Being asked in is a small good memory of whoever opened the door (a counterweight to the turned-away one).
        var host = home.MemberIds.Select((id) => Find(world, id)).FirstOrDefault((member) => member != null && member.Id != guest.Id && Layout.ChunkContaining(member.X, member.Z)?.Id == home.HomeChunkId);
        if (host != null) Remember(world, guest, "visited", $"{First(host)} asked me in at {home.Name}", host.Id, 0.3, 24);
    }

    // ---- breaking up and moving in

    internal static void Breakup(World world, Agent initiator, Agent other, Memory? hurt = null, bool automatic = false, ReactionRecord? decision = null)
    {
        var bond = BondOf(world, initiator.Id, other.Id);
        if (bond == null || !Committed(bond.Romance)) return;
        var living = bond.Romance == "living";
        bond.Romance = "ex";
        bond.PartnersSince = bond.KeptDates = null;
        bond.Partnership = null;
        if (Happenings.EventById(world, bond.MeetingId) is { } meeting) meeting.State = "off";
        bond.Union = bond.MeetingId = null;
        bond.RomanceSince = Now(world);
        var i = First(initiator);
        var o = First(other);
        var breakup = decision ?? ReactionHistory.Record(world, initiator, other, "breakup", -1);
        if (automatic) BondLedger.Split(world, initiator, other, breakup);
        Moments.Start(world, initiator, other, "breakup");
        var story = $"{i} broke up with {o}{Journal.Why(world, initiator, other)}";
        var loss = Remember(world, initiator, "breakup", $"Broke up with {o}", other.Id, -0.5, 70);
        if (breakup != null) breakup.ResultId = loss.Id;
        var heartache = Remember(world, other, "breakup", $"{i} broke up with me", initiator.Id, -0.85, 85);
        SocialModel.NudgeFrom(world, other.Id, initiator.Id, heartache, ("resentment", 15), ("closeness", -10), ("attraction", -10));
        SocialModel.NudgeFrom(world, initiator.Id, other.Id, loss, ("attraction", -15), ("closeness", -6));
        AddMoodlet(world, other, "breakup", "Heartbroken", -12, "sad", 2880);
        AddMoodlet(world, initiator, "breakup", "Broke it off", -5, "sad", 1440);
        Tell(world, hurt == null ? $"{i} and {o} broke up" : story, new List<string> { initiator.Id, other.Id }, true, "breakup", 90, story, loss.Id);
        Reactions.Stage(world, "breakup", initiator, other);
        world.Life!.Promises.RemoveAll((item) => (item.From == initiator.Id && item.To == other.Id) || (item.From == other.Id && item.To == initiator.Id));
        if (living && bond.Mover != null && bond.LeftHome != null && Households.HouseholdById(world, bond.LeftHome) != null)
        {
            var mover = Find(world, bond.Mover);
            // (Somebody of the played household goes nowhere until the player has said so: the way back stays open, and "own_place" asks.)
            if (mover != null && LifeGoals.Played(world, mover)) return;
            if (mover != null) Relocate(world, mover, bond.LeftHome);
        }
        bond.Mover = null;
        bond.LeftHome = null;
    }

    /// <summary>Two people who come to the lane together: their bond as it stands.</summary>
    public static void Couple(World world, Agent a, Agent b, string romance)
    {
        var bond = BondOf(world, a.Id, b.Id);
        if (bond == null)
        {
            var (lo, hi) = Pair(a.Id, b.Id);
            bond = new PairBond { A = lo, B = hi };
            world.Life!.Bonds.Add(bond);
        }
        (bond.Stage, bond.Romance, bond.Since, bond.RomanceSince) = ("close_friend", romance, Now(world) - 14 * 1440, Now(world) - 14 * 1440);
    }

    static void MoveIn(World world, Agent actor, Agent target, PairBond bond)
    {
        if (actor.HouseholdId == target.HouseholdId)
        {
            bond.Romance = "living";
            return;
        }
        int Size(Agent agent) => Households.HouseholdById(world, agent.HouseholdId)?.MemberIds.Count ?? 1;
        // Whoever asks moves, unless that would leave a home empty and the other's going would not.
        var mover = actor;
        var host = target;
        if (Size(actor) <= 1 && Size(target) > 1) (mover, host) = (target, actor);
        if (Size(mover) <= 1 && mover.HouseholdId == "ash") (mover, host) = (host, mover);
        // (Out of the played household nobody goes of their own accord: the other one comes, or it has to wait for the player.)
        if (LifeGoals.Played(world, mover) && actor.Role != "player" && target.Role != "player")
        {
            (mover, host) = (host, mover);
            if (Lodging.BedRoom(world, host.HomeChunkId) < 1) return;
        }
        var left = mover.HouseholdId;
        bond.PartnersSince ??= bond.RomanceSince;
        bond.Romance = "living";
        bond.RomanceSince = Now(world);
        bond.Mover = mover.Id;
        Relocate(world, mover, host.HouseholdId, host.Id);
        bond.LeftHome = Households.HouseholdById(world, left) != null ? left : null;
        var home = Households.HouseholdById(world, host.HouseholdId);
        Remember(world, mover, "moved_in", $"Moved in with {First(host)}", host.Id, 0.8, 75);
        Remember(world, host, "moved_in", $"{First(mover)} moved in with me", mover.Id, 0.8, 75);
        Tell(world, $"{First(mover)} moved in with {First(host)} at {home?.Name ?? "home"}", new List<string> { mover.Id, host.Id }, true, "movein", 88);
    }

    /// <summary>
    /// Move a person into another household: the sim's households, the economy's members and jobs, and
    /// the bond city. A home left empty is let go (its purse goes with the person).
    /// </summary>
    public static void Relocate(World world, Agent agent, string householdId, string? quiet = null)
    {
        var from = Households.HouseholdById(world, agent.HouseholdId);
        var to = Households.HouseholdById(world, householdId);
        if (to == null || from?.Id == to.Id) return;
        if (from != null) from.MemberIds.Remove(agent.Id);
        if (!to.MemberIds.Contains(agent.Id)) to.MemberIds.Add(agent.Id);
        var fromId = agent.HouseholdId;
        agent.HouseholdId = to.Id;
        agent.HomeChunkId = to.HomeChunkId;
        world.Visits.RemoveAll((visit) => visit.GuestId == agent.Id);
        if (from != null) HomePlots.Release(world, from);
        var emptied = from != null && from.MemberIds.Count == 0 && from.Id != "ash";
        if (world.Economy != null)
        {
            var homes = world.Economy.Households.ToList();
            var si = homes.FindIndex((home) => home.MemberIds.Contains(agent.Id));
            var ti = homes.FindIndex((home) => home.Id == to.Id);
            if (si >= 0 && ti >= 0 && si != ti)
            {
                var src = homes[si];
                var dst = homes[ti];
                var jobs = src.Employments.Where((job) => job.CharacterId == agent.Id).ToList();
                src = src with
                {
                    MemberIds = src.MemberIds.Where((id) => id != agent.Id).ToList(),
                    Employments = src.Employments.Where((job) => job.CharacterId != agent.Id).ToList(),
                };
                dst = dst with { MemberIds = dst.MemberIds.Append(agent.Id).ToList(), Employments = dst.Employments.Concat(jobs).ToList() };
                homes[si] = src;
                homes[ti] = dst;
                var leases = world.Economy.Leases;
                if (emptied && src.MemberIds.Count == 0)
                {
                    homes[ti] = dst with { Marks = dst.Marks + src.Marks, Envelopes = Economy.Money.AddEnvelopes(dst.Envelopes, src.Envelopes) };
                    homes.RemoveAt(si);
                    leases = leases.Select((lease) => lease.OccupantHouseholdId == src.Id ? lease with { OccupantHouseholdId = null } : lease).ToList();
                }
                world.Economy = world.Economy with { Households = homes, Leases = leases };
                // (Two purses put together show on everybody's own figure at once.)
                if (Rhythm.On(world)) Link.MirrorPurse(world);
            }
        }
        foreach (var person in world.BondCity?.People ?? new List<Hearth.Core.Relationships.Person>())
        {
            if (person.Id == agent.Id) person.HouseholdId = to.Id;
        }
        if (emptied)
        {
            world.Households.Remove(from!);
            world.Visits.RemoveAll((visit) => visit.HostHouseholdId == from!.Id);
            world.Life?.Tidy.Remove(from!.Id);
            LifeSave.LetGo(world);
            world.Life?.Works?.Table.Remove(fromId);
            if (world.Life?.Meals is { } meals && meals.RemoveAll((meal) => meal.HouseholdId == from!.Id) > 0 && meals.Count == 0) world.Life.Meals = null;
            foreach (var key in world.Life?.Purse?.Had.Keys.Where((k) => k.StartsWith(from!.Id + ":", StringComparison.Ordinal)).ToList() ?? new()) world.Life!.Purse!.Had.Remove(key);
            LifeSave.LetGo(world);
        }
        if (from != null && !emptied) NoteDeparture(world, agent, fromId);
        NoteArrival(world, agent, to.Id, quiet);
        Furnish.Settle(world, to.Id);
        Family.OnMoved(world, agent, fromId);
    }
}

public static partial class Life
{
    /// <summary>How the life layer leans a resident's choice: wants, memories of the person sought, bonds, fears, stage.</summary>
    public static double IntentBias(World world, Agent agent, Intent intent)
    {
        if (agent.Life == null) return 0;
        var total = Wants.Bias(world, agent, intent);
        if (intent.Type == "seek" && intent.PartnerId != null) total += SeekBias(world, agent, intent.PartnerId);
        var stage = agent.Life.Stage;
        if (stage == "elder" && intent.Type == "sleep" && Time.PhaseOf(world.Clock.Minute) == "afternoon") total += 5;
        if (stage == "child" && intent.Type == "work") total -= 8;
        total += LiveOffers.IntentBias(world, agent, intent);
        return total;
    }

    /// <summary>Who a person goes to find: those they remember well, their partner, not their enemies.</summary>
    public static double SeekBias(World world, Agent agent, string otherId)
    {
        if (agent.Life == null) return 0;
        var total = Math.Max(-18, Math.Min(18, FeelingAbout(agent, otherId) * 0.12)) + SocialStories.Pull(agent, otherId);
        var bond = BondOf(world, agent.Id, otherId);
        if (bond != null)
        {
            total += bond.Feud switch { "enemies" => -24, "rivals" => -10, _ => 0 };
            total += bond.Romance switch
            {
                "dating" or "partners" or "living" => 10,
                "flirting" or "attracted" => 6 + (agent.Life.Feeling?.Name == "flirty" ? 6 : 0),
                "ex" => -6,
                _ => 0,
            };
        }
        if (agent.Life.Fears.Contains("rejection") && SocialModel.Feelings(world, agent.Id, otherId).Friendship < 35) total -= 6;
        if (agent.Life.Fears.Contains("alone")) total += 3;
        return total;
    }
}

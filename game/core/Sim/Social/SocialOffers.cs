using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Js;

namespace Hearth.Core.Sim;

public sealed record SocialOffer(string Id, string Label);

public sealed record SocialMenu(string Name, string Note, List<SocialOffer> Offers);

/// <summary>Kind is "accept", "refuse" or "change".</summary>
public sealed record SocialReply(string Kind, string Line, bool Snub = false, string? OfferId = null)
{
    public bool Busy { get; init; }
    public string? Note { get; init; }
    public string? ReasonKind { get; init; }
    internal List<BondChange>? ChatHurt { get; init; }
    internal bool PreviousRefusal { get; init; }
    internal int? QuietLine { get; init; }
    public bool FromMood { get; init; }
    public bool FromBond { get; init; }
    /// <summary>About the two of them, though no memory explains it (no attraction): asking again today is pointless.</summary>
    public bool Personal { get; init; }
    public static SocialReply Accept(string line) => new("accept", line);
    public static SocialReply Refuse(string line, bool snub = false) => new("refuse", line, snub);
    public static SocialReply Change(string offerId, string line) => new("change", line, false, offerId);
}

/// <summary>Kind is "talk" or "go".</summary>
public sealed record SocialMove(string AgentId, string Kind, double X, double Z, double Story, string PartnerId, double Minutes);

public sealed record SocialResult(string Line, bool Tell, bool Refused, List<string> ReleaseIds, List<SocialMove> Moves);

/// <summary>social/offers.ts: the paper card, the answer, and what follows.</summary>
public static class SocialOffers
{
    public const string PERSON_TARGET = "person:";

    static string First(Agent agent)
    {
        var first = agent.Name.Split(' ')[0];
        return first.Length > 0 ? first : agent.Name;
    }

    static bool AtHome(Agent agent) => Layout.ChunkContaining(agent.X, agent.Z)?.Kind == "house";

    static string Doing(Agent agent) => SocialModel.PostureOf(agent) switch
    {
        "sleep" => "Asleep",
        "wash" => "Busy",
        "eat" => "Eating",
        "sit" => "Sitting",
        "walk" => "Walking",
        "work" => "At the desk",
        "talk" => "Talking",
        _ => "Free",
    };

    static bool Steering(World world) => world.Control != null && Math.Abs(world.Control.WishX) + Math.Abs(world.Control.WishZ) > 0.2;

    internal static bool Willing(World world, Agent actor, Agent target, DirectedFeelings? trial = null)
    {
        if (target.Role == "player" && Steering(world)) return false;
        if (target.Needs.Energy < 18 || target.Needs.Hunger < 16) return false;
        if (Life.Glad(target)) return true;
        var friendship = (trial ?? SocialModel.Feelings(world, target.Id, actor.Id)).Friendship;
        if (friendship >= 48) return true;
        if (target.Needs.Social < 48) return true;
        // In a world with lives, a neighbour who barely knows you is less quick to wave you off.
        if (!world.LifeOff ? friendship < 8 && target.Needs.Social > 62 : friendship < 12 && target.Needs.Social > 55) return false;
        return target.Needs.Social < 70;
    }

    static string BaseOf(string offerId) => offerId.StartsWith("opening:", StringComparison.Ordinal) ? "opening" : offerId;

    public static SocialReply AnswerOffer(World world, Agent actor, Agent target, string offerId)
    {
        var name = First(target);
        var toward = SocialModel.Feelings(world, target.Id, actor.Id);
        var pose = SocialModel.PostureOf(target);
        var mood = Needs.MoodLabel(target);
        var b = BaseOf(offerId);
        if (b == "kiss" && !Sight.Between(actor, target, 1.8)) return SocialReply.Refuse($"Come closer to {name} first.") with { Busy = true };
        if ((world.LifeOff || actor.Life == null || target.Life == null) && SocialStories.Command(b))
            return SocialReply.Refuse("Give them a moment to settle in.");
        if (!world.LifeOff && target.Role == "player" && !Autonomy.Acts(target) && actor.Role != "player")
            return SocialReply.Refuse($"{name} is keeping to themselves.");
        if (!world.LifeOff && target.Role == "player" && actor.Role != "player" && SocialStories.Commitment(b))
            return SocialReply.Refuse($"{name} wants to decide that in person.");
        if (pose == "sleep") return SocialReply.Refuse($"{name} is asleep.") with { Busy = true };
        if (pose == "wash") return SocialReply.Refuse($"{name} is not free.") with { Busy = true, Note = "They’re washing." };
        if (SocialDay.RefusedYesterdayOffer(world, actor.Id, target.Id, b))
        {
            if (b is "chat" or "leave" or "join" or "apology") return SocialReply.Refuse($"{name} still wants some space.") with { PreviousRefusal = true, ReasonKind = "time", Note = "They said no yesterday and still want space." };
            return SocialReply.Change("chat", $"{name} remembers yesterday: \"Not that again. A short word.\"");
        }
        if (target.Role == "player" && Steering(world)) return SocialReply.Refuse($"{name} is on the way somewhere.") with { Busy = true };
        if (Life.Answer(world, actor, target, b) is { } felt) return felt;
        if (b == Club.ASK) return Club.Answer(world, target);
        if (mood == "Worn out" && b != "chat" && b != "apology")
        {
            return b is "walk" or "meal" or "sit"
                ? SocialReply.Change("chat", $"{name} is worn out: \"Just a short word.\"")
                : SocialReply.Refuse($"{name}: “I can barely keep my eyes open.”") with { Busy = true, ReasonKind = "need" };
        }
        if (pose == "work" && b != "chat" && b != "opening") return SocialReply.Change("chat", $"{name} is at the desk: \"Only a quick word.\"");
        if ((b == "walk" || b == "sit") && pose == "eat") return SocialReply.Change("meal", $"{name} is eating: \"Stay and talk.\"");
        if (b == "chat" && pose == "eat") return SocialReply.Change("meal", $"{name} is eating: \"Pull up and talk.\"");
        if (b == "walk" && pose == "sit") return SocialReply.Change("sit", $"{name} stays seated: \"Sit with me instead.\"");
        if (b == "sit" && pose == "walk") return SocialReply.Change("walk", $"{name} keeps walking: \"Come with me.\"");
        if (b == "chat" && pose == "walk")
        {
            var coming = target.Action?.Type == "go" && target.Action.Next!.Type == "talk";
            if (coming) return SocialReply.Accept($"{name}: \"Yes, all right.\"");
            return SocialReply.Change("walk", $"{name} keeps walking: \"Walk with me.\"");
        }
        if (b == "walk" && mood == "Hungry" && pose != "eat") return SocialReply.Change("meal", $"{name} is hungry: \"Not a walk. I'd rather eat.\"");
        if (b == "confide" && toward.Trust < 42)
        {
            return toward.Friendship > 48
                ? SocialReply.Change("chat", $"{name} would rather keep it light.")
                : SocialReply.Refuse($"{name} doesn't know {First(actor)} well enough for that.", true) with { FromBond = true };
        }
        if (b == "confide" && !AtHome(target) && toward.Closeness < 70) return SocialReply.Change("chat", $"{name} glances around: \"Not out here.\"");
        if (b == "fond" && toward.Attraction < 42)
        {
            return toward.Friendship > 36
                ? SocialReply.Change("joke", $"{name} smiles it off: \"A joke would land better.\"")
                : SocialReply.Refuse($"{name} lets that pass.", true) with { FromBond = true, Note = "They don’t feel that attraction." };
        }
        if (b == "argue")
        {
            if (toward.Resentment < 22 && toward.Closeness > 55) return SocialReply.Change("confide", $"{name} would rather talk than fight.");
            if (mood == "Content" && toward.Resentment < 36) return SocialReply.Refuse($"{name} has nothing to fight about.", true) with { FromBond = true };
            return SocialReply.Accept($"{name} squares up.");
        }
        if (b == "opening")
        {
            if (toward.Trust < 32 && !SocialModel.IsKin(world, actor.Id, target.Id)) return SocialReply.Refuse($"{name} would rather hear that from someone closer.", true) with { FromBond = true };
            if (pose == "eat") return SocialReply.Change(offerId, $"{name} listens between bites.");
            return SocialReply.Accept($"{name} listens.");
        }
        if (b == "apology")
        {
            return toward.Resentment > 18
                ? SocialReply.Accept($"{name} hears you out.")
                : SocialReply.Change("chat", $"{name} shrugs: \"There's nothing to apologize for.\"");
        }
        if (b == "joke" && target.Traits.Sociability < 0.4 && toward.Friendship < 50) return SocialReply.Refuse($"{name} is not in the mood.", true) with { FromBond = true, ReasonKind = "trait", Note = $"{name} prefers joking with close friends." };
        if (b is "chat" or "joke" or "meal" or "sit" or "walk" or "kind" && !Willing(world, actor, target))
        {
            if (pose == "walk") return SocialReply.Change("walk", $"{name} doesn't stop, but you can walk along.");
            // (With lives: a near stranger saying "not now" is no snub; from someone who knows you, or holds a grudge, it is.)
            var snub = world.LifeOff || (target.Life == null || target.Needs.Social < 70) && (toward.Familiarity >= 40 || toward.Resentment >= 30);
            var hurt = SocialStories.ChatHurt(world, target, actor);
            int? quiet = hurt == null && target.Needs.Social >= 70 && target.Needs.Energy >= 18 && target.Needs.Hunger >= 16
                ? SocialStories.QuietLine(world, target, actor, toward) : null;
            var line = SocialStories.NotNow(world, target, actor, quiet, hurt);
            return SocialReply.Refuse(line, snub) with
            {
                ChatHurt = hurt,
                QuietLine = quiet,
                ReasonKind = hurt == null && (target.Needs.Energy < 18 || target.Needs.Hunger < 16 || target.Needs.Social >= 70) ? "need" : "bond",
                FromBond = target.Needs.Social < 70,
                Busy = target.Needs.Energy < 18 || target.Needs.Hunger < 16,
                Note = target.Needs.Energy < 18 ? "Too tired to talk." : target.Needs.Hunger < 16 ? "Too hungry to talk." :
                    line
            };
        }
        if (b == "meal" && pose != "eat" && mood != "Hungry") return SocialReply.Change("chat", $"{name} isn't eating. \"We can just talk.\"");
        return SocialReply.Accept($"{name}: \"Yes, all right.\"");
    }

    public static SocialMenu SocialMenuOf(World world, Agent actor, Agent target)
    {
        var name = First(target);
        var mine = SocialModel.Feelings(world, actor.Id, target.Id);
        var toward = SocialModel.Feelings(world, target.Id, actor.Id);
        var pose = SocialModel.PostureOf(target);
        var mood = Needs.MoodLabel(target);
        var home = AtHome(target);
        var word = mine.Friendship >= 58 ? "Warm" : mine.Resentment >= 48 ? "Sore" : mine.Familiarity < 20 ? "New" : "Known";
        var note = $"{word} · {mood} · {Doing(target)}{(home ? "" : " · Out")}";
        if (pose == "sleep" || pose == "wash")
        {
            return new SocialMenu(name, pose == "sleep" ? $"{name} is asleep." : $"{name} is not free.", new List<SocialOffer>());
        }
        var offers = new List<SocialOffer>();
        var together = SocialModel.SharedGroup(world, actor.Id, target.Id);
        var theirs = SocialModel.GroupOf(world, target.Id);
        if (together != null) offers.Add(new("leave", "Step away"));
        if (theirs != null && together == null) offers.Add(new("join", "Join in"));
        var quiet = pose == "work";
        if (theirs == null || together != null) offers.Add(new("chat", pose == "work" ? "A quick word" : "Talk"));
        if (!quiet && mine.Friendship >= 36 && actor.Traits.Sociability >= 0.4 && target.Traits.Sociability >= 0.35) offers.Add(new("joke", "Share a joke"));
        if (!quiet && mine.Friendship >= 34 && mine.Respect >= 30) offers.Add(new("kind", "Say something kind"));
        if (!quiet && toward.Trust >= 42 && (home || mine.Closeness >= 70)) offers.Add(new("confide", "Talk properly"));
        if (pose != "work") offers.Add(new("walk", "Walk together"));
        if (Club.MayAsk(world, actor, target)) offers.Add(new(Club.ASK, "Train together at the Bellows"));
        if (pose == "sit") offers.Add(new("sit", "Sit together"));
        if (pose == "eat" || (home && (mood == "Hungry" || Needs.MoodLabel(actor) == "Hungry"))) offers.Add(new("meal", "Share the table"));
        if (toward.Resentment > 22) offers.Add(new("apology", "Apologize"));
        if ((mine.Resentment >= 40 || toward.Resentment >= 40) && pose != "work") offers.Add(new("argue", "Have it out"));
        if (mine.Attraction >= 48 && Grown.Is(actor) && Grown.Is(target) && actor.Traits.Sociability >= 0.45 && mood != "Grubby" && pose != "work") offers.Add(new("fond", "Say you're fond of them"));
        foreach (var opening in SocialModel.OpeningsFor(world, actor.Id, target.Id))
        {
            if (mine.Friendship >= 40 || SocialModel.IsKin(world, actor.Id, target.Id)) offers.Add(new($"opening:{opening.Id}", $"Mention {opening.Place}"));
        }
        Life.MoreOffers(world, actor, target, offers, pose);
        var revised = new List<SocialOffer>();
        var seen = new HashSet<string>();
        foreach (var offer in offers)
        {
            var next = SocialDay.LaterOffer(world, actor.Id, target.Id, new SocialDay.OfferLabel(offer.Id, offer.Label));
            if (next == null || seen.Contains(next.Id)) continue;
            seen.Add(next.Id);
            revised.Add(new SocialOffer(next.Id, next.Label));
        }
        return new SocialMenu(name, note, revised);
    }

    static Spot SlotFor(Conversation group, string id, Agent fallback)
    {
        var slot = group.Slots.FirstOrDefault((item) => item.Id == id);
        return slot != null ? new Spot(slot.X, slot.Z) : new Spot(fallback.X, fallback.Z);
    }

    static SocialMove MoveFor(Agent agent, Spot spot, double story, string partnerId, double minutes)
    {
        var kind = JsMath.Hypot(agent.X - spot.X, agent.Z - spot.Z) < 0.55 ? "talk" : "go";
        return new SocialMove(agent.Id, kind, spot.X, spot.Z, story, partnerId, minutes);
    }

    static readonly double[] TURNS = { 0.4, -0.4, 1.2, -1.2, 2, -2, 2.8 };
    static readonly double[] REACHES = { 4.5, 3.2 };

    static Spot Stroll(Agent agent)
    {
        var story = agent.Story ?? 0;
        foreach (var turn in TURNS)
        {
            foreach (var reach in REACHES)
            {
                var x = agent.X + JsTrig.Sin(agent.Yaw + turn) * reach;
                var z = agent.Z + JsTrig.Cos(agent.Yaw + turn) * reach;
                if (!Grid.BodyBlocked(x, z, 0.2, story)) return new Spot(x, z);
            }
        }
        return new Spot(agent.X + 1.4, agent.Z);
    }

    static SocialResult Enact(World world, Agent actor, Agent target, string offerId, string line, bool ordered = false)
    {
        var b = BaseOf(offerId);
        var pose = SocialModel.PostureOf(target);
        var mode = "stand";
        var tone = "chat";
        double minutes = 12;
        var releaseIds = new List<string>();
        if (b == "meal")
        {
            mode = pose == "eat" || SocialModel.PostureOf(actor) == "eat" ? "eat" : "stand";
            tone = "meal";
        }
        else if (b == "sit")
        {
            mode = pose == "sit" ? "sit" : "stand";
            tone = "sit";
        }
        else if (b == "walk")
        {
            mode = "walk";
            tone = "walk";
            minutes = 10;
        }
        else if (b is "fight" or "argue" or "insult")
        {
            tone = "fight";
            minutes = 4;
            mode = pose == "sit" || pose == "eat" ? pose : "stand";
        }
        else if (b == "confide")
        {
            tone = "confide";
            minutes = 14;
            mode = pose == "sit" || pose == "eat" ? pose : "stand";
        }
        else if (b == "joke")
        {
            tone = "joke";
            mode = pose == "sit" || pose == "eat" || pose == "walk" ? (pose == "walk" ? "walk" : pose) : "stand";
        }
        else if (b == "kind")
        {
            tone = "kind";
            mode = pose == "sit" || pose == "eat" ? pose : "stand";
        }
        else if (b == "apology")
        {
            tone = "apology";
            minutes = 6;
            mode = pose == "sit" || pose == "eat" ? pose : "stand";
        }
        else if (b is "fond" or "kiss")
        {
            tone = "fond";
            minutes = b == "kiss" ? 8 : 10;
            mode = pose == "sit" || pose == "eat" ? pose : "stand";
        }
        else if (b is "gift" or "present")
        {
            tone = "kind";
            minutes = 8;
            mode = pose == "sit" || pose == "eat" ? pose : "stand";
        }
        else if (b is "partner" or "movein" or "child" or "adopt")
        {
            tone = "confide";
            minutes = 12;
            mode = pose == "sit" || pose == "eat" ? pose : "stand";
        }
        else if (b == "breakup")
        {
            tone = "breakup";
            minutes = 5;
            mode = pose == "sit" || pose == "eat" ? pose : "stand";
        }
        else if (b == "opening")
        {
            tone = "opening";
            minutes = 8;
            mode = pose == "sit" || pose == "eat" ? pose : pose == "walk" ? "walk" : "stand";
        }
        else if (pose == "sit" || pose == "eat")
        {
            mode = pose;
        }
        else if (pose == "walk" && !(target.Action?.Type == "go" && target.Action.Next!.Type == "talk"))
        {
            mode = "walk";
        }

        var pending = new List<BondChange>();
        if (b == "argue")
        {
            BondLedger.Pending(world, pending, target.Id, actor.Id, ("resentment", 14), ("friendship", -10), ("trust", -8), ("closeness", -6));
            BondLedger.Pending(world, pending, actor.Id, target.Id, ("resentment", 6), ("friendship", -6), ("trust", -3));
            BondLedger.PendingAffinity(world, pending, actor.Id, target.Id, -8);
            if (!world.LifeOff && actor.Life != null && target.Life != null)
            {
                // A feud can start before the conversation closes.
                var first = Life.Remember(world, actor, "argument", $"Had it out with {First(target)}", target.Id, -0.6, 60);
                var second = Life.Remember(world, target, "argument", $"{First(actor)} picked a fight with me", actor.Id, -0.75, 66);
                BondLedger.Commit(world, actor.Id, target.Id, first, pending);
                BondLedger.Commit(world, target.Id, actor.Id, second, pending);
                BondLedger.LinkAccounts(world, actor, target, first, second);
                pending.Clear();
            }
            var place = Layout.ChunkContaining(actor.X, actor.Z)?.Name ?? "the lane";
            SocialModel.SpreadNews(world, new NewsInput
            {
                Kind = "fight",
                Text = $"{First(actor)} and {First(target)} had it out at {place}.",
                About = new List<string> { actor.Id, target.Id },
                FromId = actor.Id,
            });
            Link.NoteMeeting(world, actor.Id, target.Id, "argument");
        }
        else if (b == "apology")
        {
            BondLedger.Pending(world, pending, target.Id, actor.Id, ("resentment", -22), ("trust", 10), ("closeness", 6));
            BondLedger.Pending(world, pending, actor.Id, target.Id, ("resentment", -8), ("closeness", 4), ("friendship", 3));
            BondLedger.PendingAffinity(world, pending, actor.Id, target.Id, 3);
            Link.NoteMeeting(world, actor.Id, target.Id, "apologize");
        }
        else if (b == "opening")
        {
            var openingId = offerId["opening:".Length..];
            SocialModel.LearnOpening(world, target.Id, openingId);
            var opening = world.Society.Openings.FirstOrDefault((item) => item.Id == openingId);
            SocialModel.Nudge(world, target.Id, actor.Id, ("trust", 8), ("familiarity", 4), ("respect", 3));
            SocialModel.Nudge(world, actor.Id, target.Id, ("familiarity", 3), ("friendship", 2));
            var place = opening?.Place ?? "a workplace";
            SocialModel.SpreadNews(world, new NewsInput
            {
                Kind = "opening",
                Text = $"{First(actor)} mentioned an opening at {place}.",
                About = new List<string> { actor.Id, target.Id },
                FromId = actor.Id,
                OpeningId = openingId,
            });
            Link.NoteMeeting(world, actor.Id, target.Id, "help");
            SocialModel.Recall(world, target, $"Heard about an opening at {place}");
        }
        else if (b == "kind")
        {
            SocialModel.Nudge(world, target.Id, actor.Id, ("respect", 6), ("friendship", 3));
            SocialModel.Nudge(world, actor.Id, target.Id, ("friendship", 2));
        }

        var group = SocialModel.SharedGroup(world, actor.Id, target.Id);
        if (group == null)
        {
            // Out of the talk they were in first: nobody is in two. (The parity world keeps the base sim's ways.)
            if (Rhythm.On(world))
            {
                SocialModel.DropMember(world, actor.Id);
                if (mode == "walk") SocialModel.DropMember(world, target.Id);
            }
            var existing = SocialModel.GroupOf(world, target.Id);
            if (existing != null && mode != "walk")
            {
                if (!existing.MemberIds.Contains(actor.Id)) existing.MemberIds.Add(actor.Id);
                existing.Mode = mode == "stand" ? existing.Mode : mode;
                existing.Tone = tone;
                existing.Remaining = Math.Max(existing.Remaining, minutes);
                existing.FocusId = target.Id;
                SocialModel.PlaceGroup(world, existing);
                group = existing;
            }
            else
            {
                group = SocialModel.FormGroup(world, new List<string> { actor.Id, target.Id }, mode, tone, actor.Id, target.Id, minutes);
            }
        }
        else
        {
            group.Mode = mode;
            group.Tone = tone;
            group.Remaining = Math.Max(4, minutes);
            group.FocusId = target.Id;
        }

        if (pending.Count > 0) group.PendingFeelings = pending;
        if (mode == "walk")
        {
            Spot dest;
            if (pose == "walk" && target.Action?.Type == "go")
            {
                var points = target.Action.Waypoints!;
                dest = points.Count > 0 ? new Spot(points[^1].X, points[^1].Z) : new Spot(target.X, target.Z);
            }
            else dest = Stroll(target);
            group.LeadId = target.Id;
            group.Mode = "walk";
            var spots = SocialModel.RingSlots(new Point2(dest.X, dest.Z), group.MemberIds);
            group.Center = new Point2(dest.X, dest.Z);
            group.Slots = spots;
            group.Revision += 1;
            group.Story = target.Story ?? 0;
            var walkMoves = new List<SocialMove>();
            foreach (var id in group.MemberIds)
            {
                var person = world.Agents.FirstOrDefault((agent) => agent.Id == id);
                if (person == null) continue;
                if (id == target.Id && target.Action?.Type == "go") continue;
                var slot = spots.FirstOrDefault((item) => item.Id == id);
                var spot = slot != null ? new Spot(slot.X, slot.Z) : dest;
                if (id == target.Id && (SocialModel.PostureOf(person) == "sit" || SocialModel.PostureOf(person) == "eat")) releaseIds.Add(id);
                walkMoves.Add(MoveFor(person, spot, group.Story, id == actor.Id ? target.Id : actor.Id, minutes));
            }
            return new SocialResult(line, actor.Role == "player", false, releaseIds, walkMoves);
        }

        var g = group;
        if ((Rhythm.On(world) || ordered && actor.Role == "player") && TouchPause.Begin(world, g, actor, target))
            return new SocialResult(line, actor.Role == "player", false, releaseIds, new());
        if (g.MemberIds.Any((id) => !g.Slots.Any((slot) => slot.Id == id))) SocialModel.PlaceGroup(world, g);
        var moves = new List<SocialMove>();
        foreach (var id in g.MemberIds)
        {
            var person = world.Agents.FirstOrDefault((agent) => agent.Id == id);
            if (person == null) continue;
            var personPose = SocialModel.PostureOf(person);
            if (personPose is "sit" or "eat" or "work" or "sleep" or "wash") continue;
            var partnerId = g.MemberIds.FirstOrDefault((item) => item != id) ?? id;
            var partner = world.Agents.FirstOrDefault((agent) => agent.Id == partnerId);
            var spot = SlotFor(g, id, person);
            if (partner != null && JsMath.Hypot(person.X - partner.X, person.Z - partner.Z) < 1.7)
            {
                moves.Add(new SocialMove(id, "talk", person.X, person.Z, g.Story, partnerId, g.Remaining));
                continue;
            }
            moves.Add(MoveFor(person, spot, g.Story, partnerId, g.Remaining));
        }
        return new SocialResult(line, actor.Role == "player", false, releaseIds, moves);
    }

    static SocialResult JoinIn(World world, Agent actor, Agent target)
    {
        var existing = SocialModel.GroupOf(world, target.Id);
        if (existing == null) return Enact(world, actor, target, "chat", $"{First(target)}: \"Yes, all right.\"");
        if (!existing.MemberIds.Contains(actor.Id))
        {
            if (Rhythm.On(world)) SocialModel.DropMember(world, actor.Id);
            existing.MemberIds.Add(actor.Id);
        }
        SocialModel.PlaceGroup(world, existing);
        var spot = SlotFor(existing, actor.Id, actor);
        var partnerId = existing.MemberIds.FirstOrDefault((id) => id != actor.Id) ?? target.Id;
        var move = MoveFor(actor, spot, existing.Story, partnerId, existing.Remaining);
        var seated = SocialModel.PostureOf(actor) == "sit" || SocialModel.PostureOf(actor) == "eat";
        return new SocialResult($"You join {First(target)}.", actor.Role == "player", false, new List<string>(), seated ? new List<SocialMove>() : new List<SocialMove> { move });
    }

    /// <summary>Ask, and let the other person accept, refuse, or change it.</summary>
    public static SocialResult PerformSocial(World world, Agent actor, Agent target, string offerId, bool ordered = false)
    {
        if (offerId == "leave")
        {
            Actions.LeaveTalk(world, actor);
            return new SocialResult($"You step away from {First(target)}.", actor.Role == "player", false, new List<string>(), new List<SocialMove>());
        }
        if (Law.Kept(world, actor.Id) != Law.Kept(world, target.Id))
            return new SocialResult($"{First(Law.Kept(world, actor.Id) ? actor : target)} is locked in", actor.Role == "player", true, new List<string>(), new List<SocialMove>());
        if (offerId == "join")
        {
            if (ordered) Autonomy.Ordered(world, actor);
            return JoinIn(world, actor, target);
        }
        if (!Grown.Allows(actor, target, BaseOf(offerId))) return new SocialResult($"{First(target)} and you are friends, and that is all.", actor.Role == "player", true, new List<string>(), new List<SocialMove>());
        if (Chatter.IsTopic(offerId)) return Chatter.Raise(world, actor, target, offerId);
        var reply = AnswerOffer(world, actor, target, offerId);
        if (reply.Kind == "refuse")
        {
            var refusal = ReactionHistory.Record(world, target, actor, "refuse", reply.FromBond ? -1 : 0, reply.Line, fromMood: reply.FromMood, busy: reply.Busy, triggers: RefusalEvidence.Causes(world, actor, target, offerId, reply));
            if (reply.ChatHurt != null) BondLedger.Attach(world, refusal, reply.ChatHurt, reply.Line);
            else if (reply.QuietLine == null) BondLedger.Refusal(world, actor, target, offerId, refusal);
            if (offerId == "propose" && reply.Busy) RefusalEvidence.Promise(world, actor, target, refusal);
            if (reply.QuietLine is int spoken && target.Life != null)
            {
                target.Life.LastQuietLine = spoken;
                if (refusal != null) refusal.QuietLine = spoken;
            }
            SocialStories.Response(world, actor, target, reply);
            if (refusal != null && refusal.Causes.Count == 0)
            {
                refusal.ReasonKind = reply.ReasonKind ?? (reply.FromMood ? "mood" : reply.FromBond || reply.Personal ? "bond" : "rule");
                refusal.Note = reply.Note ?? (reply.FromMood && target.Life?.Feeling is { } mood
                    ? $"{First(target)} felt {mood.Name}." : reply.Line);
            }
            if (SocialStories.Command(offerId))
            {
                SocialStories.Refused(world, actor, target, offerId, reply);
                return new SocialResult(reply.Line, actor.Role == "player", true, new(), new());
            }
            var rejected = new List<BondChange>();
            if (reply.Snub && !reply.Busy)
            {
                BondLedger.Pending(world, rejected, target.Id, actor.Id, ("friendship", -8), ("closeness", -6), ("resentment", 10), ("familiarity", 2));
                BondLedger.Pending(world, rejected, actor.Id, target.Id, ("friendship", -3), ("resentment", 4), ("familiarity", 1));
                BondLedger.PendingAffinity(world, rejected, target.Id, actor.Id, -4);
                SocialDay.RecordOffer(world, actor.Id, target.Id, offerId, "refused");
                if (!world.LifeOff && target.Life != null)
                {
                    var decision = Life.Remember(world, target, "said_no", $"Asked {First(actor)} for space", actor.Id, 0, 32);
                    world.Society.Marks[^1].MemoryId = decision.Id;
                }
            }
            else
            {
                SocialModel.Nudge(world, actor.Id, target.Id, ("familiarity", 1));
                SocialModel.Nudge(world, target.Id, actor.Id, ("familiarity", 1));
            }
            SocialModel.Recall(world, actor, $"{First(target)} kept their distance");
            Life.OnRefused(world, actor, target, BaseOf(offerId), reply.Snub && !reply.Busy, rejected);
            Headway.TakeNo(world, actor, target.Id, reply.Busy);
            return new SocialResult(reply.Line, actor.Role == "player", true, new List<string>(), new List<SocialMove>());
        }
        SocialStories.Response(world, actor, target, reply);
        var chosen = reply.Kind == "change" ? reply.OfferId! : offerId;
        // Release the previous embrace first. Its walk belongs to the person,
        // not the old conversation; only an actual new touch can pause it again.
        if (ordered && TouchPause.Active(actor)) Actions.LeaveTalk(world, actor);
        var keep = ordered && TouchPause.KeepWalk(actor, target, chosen);
        if (ordered && !keep) Autonomy.Ordered(world, actor);
        SocialDay.RecordOffer(world, actor.Id, target.Id, offerId, reply.Kind == "change" ? "changed" : "accepted", reply.Kind == "change" ? chosen : null);
        if (chosen == "join") return JoinIn(world, actor, target);
        if (chosen == Club.ASK) return Club.SetOut(world, actor, target, reply.Line);
        Life.OnAccepted(world, actor, target, BaseOf(chosen));
        var result = Enact(world, actor, target, chosen, reply.Line, ordered);
        if (keep && !TouchPause.Active(actor) && Autonomy.PlayingSelf(actor))
            Actions.CancelAction(world, actor);
        if (SocialStories.Command(chosen)) SocialStories.Speak(world, actor, target, chosen, reply.Line);
        return result;
    }
}

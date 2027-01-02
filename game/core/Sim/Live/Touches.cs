using System;
using System.Collections.Generic;
using System.Linq;

namespace Hearth.Core.Sim;

/// <summary>Two people touching: what they do, who does it, and when it began (a new stamp is a new one).</summary>
public sealed record Touching(string Kind, string With, bool Leads, double Stamp);

/// <summary>
/// Which touch goes with what two people are at: read out of the sim (the tone of their talk, a kiss just had, how a joke
/// landed, how they feel about each other) and drawn by the view (<c>src/Anim/Pairs</c>). It decides nothing for the sim.
/// Anything romantic asks <see cref="Grown"/> here as well, whatever the sim let through; no grown person
/// shoves a child; and nobody hugs someone they can hardly stand.
/// </summary>
public static class Touches
{
    public const string HUG = "hug", LONG_HUG = "long hug", KISS = "kiss", COMFORT = "comfort", HOLD_HANDS = "hold hands", CUDDLE = "cuddle", HIGH_FIVE = "high five", PICK_UP = "pick up", SHOVE = "shove", CUFF = "cuff", DANCE = "dance";

    public static readonly string[] ALL = { HUG, LONG_HUG, KISS, COMFORT, HOLD_HANDS, CUDDLE, HIGH_FIVE, PICK_UP, SHOVE, DANCE, CUFF };
    /// <summary>Between two grown people who may be more than friends, or not at all.</summary>
    static readonly HashSet<string> ROMANTIC = new() { KISS, HOLD_HANDS, CUDDLE, DANCE };

    public static bool IsRomantic(string kind) => ROMANTIC.Contains(kind);

    /// <summary>
    /// The rule nothing gets round, for whoever puts two at a touch, the sim, a play script or a tool: a romantic one is between two grown
    /// people (<see cref="Grown.Is(Agent)"/>), no grown person shoves a child, and only a child is picked up, by someone grown.
    /// A kind there is no touch for is none.
    /// </summary>
    public static bool AgesAllow(string kind, bool leadGrown, bool otherGrown) =>
        IsRomantic(kind) ? leadGrown && otherGrown : kind switch { SHOVE => leadGrown == otherGrown, PICK_UP => leadGrown && !otherGrown, CUFF => leadGrown && otherGrown, _ => System.Array.IndexOf(ALL, kind) >= 0 };

    /// <summary>May these two do this at all?</summary>
    public static bool Allows(World world, Agent a, Agent b, string kind)
    {
        if (!AgesAllow(kind, Grown.Is(a), Grown.Is(b))) return false;
        if (IsRomantic(kind)) return LifeStages.RomanceFits(world, a, b);
        if (kind == PICK_UP) return Aging.YearsOf(b) < 8;
        return true;
    }

    /// <summary>A number from 0 to 1 that is the same for the same two at the same moment, whoever asks.</summary>
    static double Roll(string a, string b, double at)
    {
        uint h = 2166136261;
        foreach (var c in string.CompareOrdinal(a, b) < 0 ? a + b : b + a) h = (h ^ c) * 16777619;
        h = (h ^ (uint)(long)Math.Floor(at)) * 16777619;
        h ^= h >> 15; h *= 0x2c1b3c6d; h ^= h >> 13;
        return h / 4294967296.0;
    }

    /// <summary>The touch someone is in, or null.</summary>
    public static Touching? Of(World world, Agent agent)
    {
        if (world.LifeOff || agent.Life == null) return null;
        if (SocialModel.GroupOf(world, agent.Id) is not { MemberIds.Count: 2 } group) return AtTheirWedding(world, agent);
        var otherId = group.MemberIds[0] == agent.Id ? group.MemberIds[1] : group.MemberIds[0];
        var other = world.Agents.FirstOrDefault((one) => one.Id == otherId);
        if (other?.Life == null) return null;
        // (The one who came over leads.)
        var (lead, follow) = group.StartedBy == other.Id || group.StartedBy != agent.Id && group.MemberIds[0] == other.Id ? (other, agent) : (agent, other);
        if (Between(world, group, lead, follow) is not { } found) return null;
        if (found.Leader is { } leader) lead = leader;
        return Allows(world, lead, lead == agent ? other : agent, found.Kind) ? new Touching(found.Kind, otherId, lead == agent, found.Stamp) : null;
    }

    /// <summary>
    /// Two at their own wedding, stood together with everyone round them: hand in hand until they are married, then a kiss, and
    /// after it they dance. Nobody else's touch, however many stand there.
    /// </summary>
    static Touching? AtTheirWedding(World world, Agent agent)
    {
        if (agent.Action is not { Type: "linger", EventId: { } id } || Happenings.EventById(world, id) is not { Kind: "wedding" } party || Life.PartnerOf(world, agent.Id) is not { } withId) return null;
        if (world.Agents.FirstOrDefault((one) => one.Id == withId) is not { Life: not null, Action: { Type: "linger" } there } other || there.EventId != id) return null;
        // (A husband and wife among the guests are not at their own.)
        if (party.HostId is not { } host || host != agent.Id && host != withId) return null;
        if (Math.Abs(agent.X - other.X) + Math.Abs(agent.Z - other.Z) > 2.4 || SocialModel.GroupOf(world, withId) != null) return null;
        if (Life.BondOf(world, agent.Id, withId) is not { Union: "engaged" or "married" } bond || bond.MeetingId != id && bond.Union == "engaged") return null;
        var vows = world.Life?.Scenes?.LastOrDefault((s) => s.Kind == "married" && (s.A == agent.Id && s.B == withId || s.A == withId && s.B == agent.Id));
        var (kind, stamp) = bond.Union == "engaged" ? (HOLD_HANDS, party.StartsAt) : vows != null ? (KISS, vows.At) : (DANCE, party.StartsAt + 1);
        return Allows(world, agent, other, kind) ? new Touching(kind, withId, string.CompareOrdinal(agent.Id, withId) < 0, stamp) : null;
    }

    static (string Kind, double Stamp, Agent? Leader)? Between(World world, Conversation group, Agent a, Agent b)
    {
        // A fast clock can age the originating scene out before the bodies part.
        if (Channels.LiveTalk(a) is { Stage: "touch", StageTime: double at, Label: { } kind, PartnerId: var id } && id == b.Id)
            return (kind, at, null);
        var tone = group.Tone;
        var now = Life.Now(world);
        // A kiss just had (both the first and the later ones are staged as a scene). It is theirs as long as this talk lasts:
        // whoever offered it from across the room has still to get there.
        var scene = world.Life?.Scenes?.LastOrDefault((s) => s.Kind is "kiss" or "row" or "breakup" && (s.A == a.Id && s.B == b.Id || s.A == b.Id && s.B == a.Id) && now - s.At < (s.Kind == "kiss" ? 45 : 12));
        if (scene is { Kind: "kiss" } && tone is not ("fight" or "breakup")) return (KISS, scene.At, scene.A == a.Id ? a : b);
        var fond = Math.Min(Feels(world, a, b)?.Friendship ?? 0, Feels(world, b, a)?.Friendship ?? 0);
        var kin = SocialModel.IsKin(world, a.Id, b.Id);
        var couple = Life.PartnerOf(world, a.Id) == b.Id;
        // On the bed or the sofa they asked them over to.
        foreach (var one in new[] { a, b })
            if (one.Action is { Type: "use", Stage: "hold", Label: { } label } && label.StartsWith("Cuddle with ", StringComparison.Ordinal)) return (CUDDLE, Math.Floor(Roll(group.Id, "cuddle", 0) * 1e9), one);
        // (One touch a talk, on a stamp of its own: the talk is the same one while its two and its tone are.)
        var stamp = Math.Floor(Roll(group.Id, tone, 0) * 1e9);
        switch (tone)
        {
            case "fond":
                return couple && Roll(a.Id, b.Id, stamp) < 0.5 ? (LONG_HUG, stamp, null) : (HOLD_HANDS, stamp, null);
            case "confide" when couple: return (LONG_HUG, stamp, null);
            case "confide" when fond >= 20 || kin: return (COMFORT, stamp, Lower(a, b) == a ? b : a);
            case "kind":
                if (Grown.Is(a) != Grown.Is(b) && Aging.YearsOf(Grown.Is(a) ? b : a) < 8 && kin) return (PICK_UP, stamp, Grown.Is(a) ? a : b);
                if (Low(b) && (fond >= 10 || kin)) return (fond >= 45 || kin || couple ? LONG_HUG : COMFORT, stamp, null);
                return fond >= 30 || kin ? (HUG, stamp, null) : null;
            case "apology": return fond >= 25 || kin || couple ? (HUG, stamp, null) : null;
            case "fight":
                // (Most rows are words. Where there is a real grudge, now and then it is more.)
                var grudge = Math.Max(Feels(world, a, b)?.Resentment ?? 0, Feels(world, b, a)?.Resentment ?? 0);
                return scene is { Kind: "row" } && Roll(a.Id, b.Id, scene.At) < (grudge >= 45 ? 0.6 : 0.2) ? (SHOVE, scene.At, scene.A == a.Id ? a : b) : null;
        }
        // Two friends and a line that landed.
        var said = Chatter.ViewOf(world, a) is { Speaker: true } mine ? (mine, Chatter.ViewOf(world, b)) : (Chatter.ViewOf(world, b), Chatter.ViewOf(world, a));
        if (said is ({ Topic: "joke" or "event" or "hobby" } line, { Reaction: "lands" }) && (fond >= 35 || kin) && Roll(a.Id, b.Id, line.Stamp) < 0.35) return (HIGH_FIVE, line.Stamp, null);
        return null;
    }

    /// <summary>What the one feels for the other, where there is anything yet (asking the model for it would write a row).</summary>
    static DirectedFeelings? Feels(World world, Agent from, Agent to)
    {
        foreach (var row in world.Society.Feelings) if (row.From == from.Id && row.To == to.Id) return row;
        return null;
    }

    static bool Low(Agent agent) => agent.Emotion is { Name: "sad" or "lonely" };
    static Agent Lower(Agent a, Agent b) => Low(a) && !Low(b) ? a : b;
}

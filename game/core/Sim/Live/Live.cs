using System;
using System.Linq;

namespace Hearth.Core.Sim;

/// <summary>
/// Live mode's minute: conversations' beats, interruptions, meals going cold, sofa chats and cuddles,
/// and what people carry. Runs from <see cref="Life.Tick"/> once per sim minute crossed, so only in a
/// world with lives; the parity sim (<see cref="World.LifeOff"/>) never sees it.
/// </summary>
public static class Live
{
    public static void Tick(World world)
    {
        Chatter.Tick(world);
        SocialStories.Meetings(world);
        SocialStories.RelationshipsTick(world);
        SocialStories.Questions(world);
        Reactions.Tick(world);
        Moments.Tick(world);
        Stamina(world);
        Autonomy.Interrupts(world);
        Hunger.Tick(world);
        Consent.Tick(world);
        Headway.Tick(world);
        LiveOffers.Tidy(world);
        Plants.Tick(world);
        LiveOffers.SofaChats(world);
        Cuddles(world);
        Carrying(world);
        Follow(world);
    }

    /// <summary>After this many minutes of talk lately, a resident takes their leave of a conversation.</summary>
    public const double TALKED_OUT = 150;
    /// <summary>Until talk ebbs below this, they turn away new chats.</summary>
    public const double TALKED_REST = 90;

    /// <summary>
    /// Talk tires: minutes in a conversation add up and ebb away after, so the popular do not stand
    /// holding court in one spot all evening. Once a minute.
    /// </summary>
    public static void Stamina(World world)
    {
        foreach (var agent in world.Agents)
        {
            var life = agent.Life;
            if (life == null) continue;
            var group = SocialModel.GroupOf(world, agent.Id);
            var talked = life.Talked ?? 0;
            var talking = group != null || Channels.LiveTalk(agent) != null;
            talked = talking ? talked + 1 : Math.Max(0, talked - 1.5);
            life.Talked = talked > 0 ? talked : null;
            if (!talking || talked < TALKED_OUT || agent.Role == "player" || life.Leaving != null || !Autonomy.Acts(agent)) continue;
            if (group == null)
            {
                Actions.LeaveTalk(world, agent);
                agent.SocialCooldown = Math.Max(agent.SocialCooldown, 10);
                agent.ThinkAt = Life.Now(world);
            }
            else if (group.Tone is not ("fight" or "breakup" or "apology" or "confide")) life.Leaving = "Talked out";
        }
    }

    /// <summary>A resident who has talked enough lately turns away a new chat for a while.</summary>
    public static bool TalkedOut(Agent agent) => agent.Role != "player" && (agent.Life?.Talked ?? 0) >= TALKED_REST;

    /// <summary>
    /// Someone walking over to talk keeps after the one they want: if that person has moved on, the walk
    /// turns toward where they are now (the base sim gave up on arrival). Residents only, a few tries,
    /// counted in <see cref="AgentLife.Chased"/> so a save and load mid-chase does not start the count again.
    /// </summary>
    public const double CHASE_TRIES = 6;

    static void Follow(World world)
    {
        foreach (var agent in world.Agents)
        {
            var life = agent.Life;
            var going = (agent.Channels?.Posture ?? agent.Action)?.Next?.Type == "talk";
            if (!going && life?.Chased != null) life.Chased = null;
            if (life == null || agent.Role == "player" || !Autonomy.Acts(agent)) continue;
            var walk = agent.Channels?.Posture ?? agent.Action;
            if (walk?.Type != "go" || walk.Next?.Type != "talk" || walk.Waypoints is not { Count: > 0 } points) continue;
            if (SocialModel.GroupOf(world, agent.Id) != null) continue;
            var partner = world.Agents.FirstOrDefault((a) => a.Id == walk.Next.PartnerId);
            if (partner == null || Math.Abs((partner.Story ?? 0) - (agent.Story ?? 0)) > 0.1) continue;
            var end = points[^1];
            var drift = Math.Sqrt((end.X - partner.X) * (end.X - partner.X) + (end.Z - partner.Z) * (end.Z - partner.Z));
            if (drift < 2.5) continue;
            var away = Math.Sqrt((agent.X - partner.X) * (agent.X - partner.X) + (agent.Z - partner.Z) * (agent.Z - partner.Z));
            if (away > 30) continue;
            var tries = life.Chased ?? 0;
            if (tries >= CHASE_TRIES) continue;
            Actions.BeginIntent(world, agent, new Intent { Type = "seek", PartnerId = partner.Id });
            // (A fresh seek is a new walk, so set the count after it, not before.)
            life.Chased = tries + 1;
        }
    }

    /// <summary>
    /// In a life world a resident may walk up to the played person and start talking, when the player is
    /// standing idle (nothing running, nothing queued, not steering): the played person is drawn into the
    /// talk but never moved or given an action.
    /// </summary>
    public static bool MayApproachPlayer(World world, Agent player) =>
        !world.LifeOff && player.Life != null && Autonomy.Acts(player) && player.Action == null && (player.Queue?.Count ?? 0) == 0 && player.SocialCooldown <= 0
        && !(world.Control != null && Math.Abs(world.Control.WishX) + Math.Abs(world.Control.WishZ) > 0.2)
        && SocialModel.GroupOf(world, player.Id) == null;

    /// <summary>In a life world, someone cooking, tidying or at a desk at home will talk while they do it.</summary>
    public static bool TalksWhileBusy(World world, Agent partner) =>
        !world.LifeOff && partner.Life != null && partner.Action?.Type == "use" && SocialModel.PostureOf(partner) == "work" && Autonomy.Acts(partner);

    static void Cuddles(World world)
    {
        foreach (var agent in world.Agents)
        {
            var use = agent.Action;
            if (use?.Type != "use" || use.Stage != "hold" || use.Label == null || !use.Label.StartsWith("Cuddle with ", StringComparison.Ordinal)) continue;
            if (SocialModel.GroupOf(world, agent.Id) != null) continue;
            var bed = world.Objects.FirstOrDefault((o) => o.Id == use.ObjectId);
            if (bed == null || !LiveOffers.Cuddle(world, agent, bed)) use.Label = LiveOffers.RELAX;
        }
    }

    /// <summary>At the market a person picks up groceries and carries them home.</summary>
    static void Carrying(World world)
    {
        var now = Life.Now(world);
        foreach (var agent in world.Agents)
        {
            var life = agent.Life;
            if (life == null) continue;
            var linger = agent.Channels?.Posture;
            if (linger?.Type == "linger" && Happenings.EventById(world, linger.EventId)?.Kind == "market")
            {
                life.Carry = "groceries";
                life.CarryUntil = now + 45;
            }
            else if (life.Carry != null && (life.CarryUntil ?? 0) <= now)
            {
                life.Carry = null;
                life.CarryUntil = null;
            }
        }
    }

    /// <summary>
    /// What a person has in hand, for the view: "groceries", "plate", "book", "umbrella", or null.
    /// Derived each snapshot from what they do; only groceries are kept (<see cref="AgentLife.Carry"/>).
    /// </summary>
    public static string? Held(World world, Agent agent)
    {
        if ((TouchPause.Active(agent) || WeddingReception.WithPartner(world, agent)) && !Care.InArms(world, agent))
            return null;
        if (agent.Channels?.Hands is { Verb: "eat", From.Kind: "food" }) return "plate";
        var action = agent.Action;
        // (Lying on the floor asleep, the plate they had carried is put aside.)
        if (action is { Type: "linger", Verb: "sleep" }) return null;
        if (action?.Type == "use")
        {
            if (action.Clip == "read") return "book";
            if (action.Clip is "eat" or "dish") return "plate";
        }
        if (agent.Carried?.Kind == "food" && action?.Type != "shift" && !Commute.WorkTrip(action)) return "plate";
        // (An empty one they have put down where they ate: it is in their hands again on the way to where it is washed.)
        if (agent.Carried?.Kind == "dish" && (action is { Type: "use", Clip: "rinse" } || action is { Type: "go", Next.Clip: "rinse" })) return "plate";
        if (agent.Life?.Carry is { } carry && (agent.Life.CarryUntil ?? 0) > Life.Now(world) && (carry != "baby" || Care.InArms(world, agent))) return carry;
        // (Up while standing or talking in the rain too, so it doesn't vanish at every stop; never in a seat.)
        var onFoot = agent.Channels?.Posture?.Type is null or "go" or "idle" or "talk" && action?.Type is null or "go" or "idle" or "linger" or "talk";
        if (onFoot && (agent.Story ?? 0) == 0 && Weathers.WeatherOf(world).Kind is "rain" or "storm" && !Weathers.IsSheltered(agent.X, agent.Z)) return "umbrella";
        return null;
    }

    /// <summary>Move a waiting use one place up the list (the HUD's queue pills). Out of range does nothing.</summary>
    public static void RaiseQueued(Agent agent, int index)
    {
        var queue = agent.Queue;
        if (queue == null || index <= 0 || index >= queue.Count) return;
        (queue[index - 1], queue[index]) = (queue[index], queue[index - 1]);
    }
}

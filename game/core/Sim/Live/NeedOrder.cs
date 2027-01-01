using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Js;

namespace Hearth.Core.Sim;

/// <summary>
/// "See to this need": the player presses a need, and the person goes for whatever gives most of it back for the time it
/// takes, the walk counted. Only what they may use and nobody holds; for company, someone they know before the telephone.
/// It is an order like any other: it goes on their list and can be dropped. It never breaks off what would be lost by it, a shift
/// above all (<see cref="Bound"/>): then it waits on the list, unless the player says "now".
/// </summary>
public static class NeedOrder
{
    /// <summary>Full enough: nobody is sent to eat at this.</summary>
    public const double FULL = 92;
    /// <summary>So low that leaving at once may be offered.</summary>
    public const double CRITICAL = 20;
    /// <summary>How far off someone may be to be sent to for company (metres).</summary>
    const double COMPANY = 45;
    /// <summary>What a talk gives back a minute, and about how long one is.</summary>
    const double TALK_GAIN = 3.4, TALK_MINUTES = 12;
    /// <summary>A flight of stairs, in metres of walking.</summary>
    const double STAIRS = 9;

    /// <summary>A date, a wedding: whoever leaves it half way has missed it.</summary>
    internal static bool Kept(string kind) => kind is "wedding" or "plan_date" or "invite";

    /// <summary>
    /// What they are at that must not be broken off for a need: "work" (the way there too), "school", "event", "this" (something of
    /// a few minutes they began themselves, which is only done when it is finished), or empty.
    /// </summary>
    public static string Bound(World world, Agent agent)
    {
        if (Upbringing.InClass(world, agent) != null) return "school";
        foreach (var action in Channels.ActivitiesOf(agent))
        {
            if (action.Type == "shift" || action.Type == "go" && action.Next?.Type == "shift") return "work";
            if (Commute.WorkTrip(action)) return Grown.Is(agent) ? "work" : "school";
            if (action.Type == "linger" && Happenings.EventById(world, action.EventId) is { State: "planned" or "on" } item && Kept(item.Kind)) return "event";
        }
        return Autonomy.PlayingSelf(agent) && Channels.ActivitiesOf(agent).Any((a) => a.Type == "use" && (a.Verb is "work" or "eat") && a.Stage != "exit") ? "this" : "";
    }

    /// <summary>What it is lasts, so an order for afterwards waits for its end.</summary>
    internal static bool Keeps(string bound) => bound is "work" or "school" or "event";

    /// <summary>One way to see to a need. <see cref="Rate"/>: points a minute, all told. <see cref="Waits"/>: the bathroom is somebody's for now.</summary>
    public sealed record Way(string TargetId, string OfferId, string Label, double Rate, bool Person = false, bool Waits = false);

    /// <summary>What a use gives of a need, a minute. (Food out of the fridge is eaten at the table: Needs counts it there.)</summary>
    static double Gain(string? verb, string? clip, string need) =>
        need == "hunger" && clip == "snack" ? 8.4 : Needs.UseGain(verb ?? "", clip ?? verb ?? "").Of(need);

    static double Walk(Agent agent, double x, double z, double? story) =>
        (JsMath.Hypot(agent.X - x, agent.Z - z) + ((agent.Story ?? 0) == (story ?? 0) ? 0 : STAIRS)) / Actions.WALK_SPEED;

    static double Rate(double lacks, double gain, double minutes, double walk)
    {
        var got = Math.Min(lacks, gain * minutes);
        return got / (walk + Math.Min(minutes, lacks / gain) + 1);
    }

    /// <summary>Every way there is now, the best first.</summary>
    public static List<Way> Ways(World world, Agent agent, string need)
    {
        var lacks = Math.Max(1, 100 - Needs.ShownNeedValue(agent, need));
        var found = new List<Way>();
        foreach (var obj in world.Objects)
        {
            if (obj.Unreachable == true || obj.Servings is <= 0 || !Households.MayEnter(world, agent, obj)) continue;
            Way? best = null;
            foreach (var offer in ObjectActions.OffersFor(obj))
            {
                if (offer.Light != null) continue;
                var gain = Gain(offer.Verb, offer.Clip, need);
                // (Half a point a minute is what comes along with something else.)
                if (gain < 0.6) continue;
                var rate = Rate(lacks, gain, offer.UntilRested == true ? 600 : offer.Hold, Walk(agent, obj.UseX, obj.UseZ, obj.Story) + (offer.Clip == "snack" ? 3 : 0));
                if (best == null || rate > best.Rate) best = new Way(obj.Id, offer.Id, offer.Label, rate);
            }
            if (best == null || ObjectActions.PieceTaken(world, obj.Id, agent.Id)) continue;
            // (A free piece of a bathroom somebody washes in is waited for outside, as when it is chosen by hand: Washroom. What is free at once comes first.)
            found.Add(ObjectActions.ReservedBy(world, obj.Id, agent.Id) ? best with { Waits = true } : best);
        }
        if (need == "social")
            foreach (var other in world.Agents)
            {
                if (other.Id == agent.Id || Relationships.IsBusy(other) || SocialModel.PostureOf(other) is "sleep" or "wash") continue;
                var far = JsMath.Hypot(agent.X - other.X, agent.Z - other.Z);
                if (far > COMPANY) continue;
                var liked = Relationships.AffinityBetween(world, agent.Id, other.Id);
                if (liked < 8 && other.HouseholdId != agent.HouseholdId) continue;
                found.Add(new Way(other.Id, "chat", $"Talk with {Life.First(other)}", Rate(lacks, TALK_GAIN * (1 + liked / 200), TALK_MINUTES, Walk(agent, other.X, other.Z, other.Story)), true));
            }
        return found.OrderBy((way) => way.Waits).ThenByDescending((way) => way.Rate).ThenBy((way) => way.TargetId, StringComparer.Ordinal).ToList();
    }

    /// <summary>Whether it is seen to already: "now", "listed", or empty.</summary>
    public static string Seen(Agent agent, string need)
    {
        if (need == "social" && Channels.LiveTalk(agent) != null) return "now";
        foreach (var action in Channels.ActivitiesOf(agent))
        {
            if (action.Type == "use" && Gain(action.Verb, action.Clip, need) >= 0.6) return "now";
            if (action.Type == "go" && action.Next is { } next && (next.Type == "use" && Gain(next.Verb, next.Clip, need) >= 0.6 || next.Type == "talk" && need == "social")) return "now";
        }
        return agent.Queue?.Any((item) => Gain(item.Verb, item.Clip, need) >= 0.6) == true ? "listed" : "";
    }

    static bool Accepts(World world, Agent agent, string id) =>
        world.Agents.FirstOrDefault((a) => a.Id == id) is { } other && SocialOffers.SocialMenuOf(world, agent, other) is var menu
        && menu.Offers.Any((offer) => offer.Id == "chat") && new OfferPreview(world, agent, other, menu).Refusal("chat") == null;

    /// <summary>
    /// Send them. The line says why not, or is empty: what they do then stands on their list. Where they are bound it waits there;
    /// <paramref name="now"/> has them leave at once, and only when the need is <see cref="CRITICAL"/>.
    /// </summary>
    public static Outcome Send(World world, Agent agent, string need, bool now = false)
    {
        var name = Life.First(agent);
        var value = Needs.ShownNeedValue(agent, need);
        if (value >= FULL) return Outcome.Fail($"{name} has enough of that for now");
        var bound = Bound(world, agent);
        now &= bound.Length > 0 && value <= CRITICAL;
        if (!now && Seen(agent, need) is { Length: > 0 } seen) return Outcome.Fail(seen == "now" ? $"{name} is seeing to that already" : $"{name} has that on the list already");
        var ways = Ways(world, agent, need);
        if (now)
        {
            // (Nothing is given up for nothing.)
            if (!ways.Any((way) => !way.Person || Accepts(world, agent, way.TargetId))) return Outcome.Fail(None(need));
            Actions.CancelAction(world, agent);
        }
        else if (bound.Length > 0)
        {
            foreach (var way in ways)
                if (!way.Person && Actions.ListUse(world, agent, way.TargetId, way.OfferId, Keeps(bound) ? bound : null).Ok) return Outcome.Done;
            return Outcome.Fail(None(need));
        }
        // (The nearest may turn out to have no way to it: the next, a few times over.)
        var tries = 0;
        foreach (var way in ways)
        {
            if (way.Person)
            {
                if (!Accepts(world, agent, way.TargetId)) continue;
                Actions.OfferSocial(world, agent, way.TargetId, way.OfferId);
                return Outcome.Done;
            }
            if (Actions.QueueUse(world, agent, way.TargetId, way.OfferId).Ok) return Outcome.Done;
            if (++tries >= 4) break;
        }
        return Outcome.Fail(None(need));
    }

    static string None(string need) => need switch
    {
        "hunger" => "Nothing to eat that is free just now",
        "energy" => "No bed is free just now",
        "hygiene" => "Nowhere free to wash just now",
        "social" => "Nobody to talk to just now",
        _ => "Nothing for that is free just now",
    };
}

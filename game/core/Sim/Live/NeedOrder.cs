using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Js;

namespace Hearth.Core.Sim;

/// <summary>
/// "See to this need": the player presses a need, and the person goes for whatever gives most of it back for the time it
/// takes, the walk counted. Only what they may use and nobody holds; for company, someone they know before the telephone.
/// It is an order like any other: it goes on their list and can be dropped.
/// </summary>
public static class NeedOrder
{
    /// <summary>Full enough: nobody is sent to eat at this.</summary>
    public const double FULL = 92;
    /// <summary>How far off someone may be to be sent to for company (metres).</summary>
    const double COMPANY = 45;
    /// <summary>What a talk gives back a minute, and about how long one is.</summary>
    const double TALK_GAIN = 3.4, TALK_MINUTES = 12;
    /// <summary>A flight of stairs, in metres of walking.</summary>
    const double STAIRS = 9;

    /// <summary>One way to see to a need. <see cref="Rate"/>: points a minute, all told.</summary>
    public sealed record Way(string TargetId, string OfferId, string Label, double Rate, bool Person = false);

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
            if (best != null && !ObjectActions.ReservedBy(world, obj.Id, agent.Id)) found.Add(best);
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
        return found.OrderByDescending((way) => way.Rate).ThenBy((way) => way.TargetId, StringComparer.Ordinal).ToList();
    }

    /// <summary>What they do now, or have waiting, already sees to it.</summary>
    static bool Underway(Agent agent, string need)
    {
        if (need == "social" && Channels.LiveTalk(agent) != null) return true;
        foreach (var action in Channels.ActivitiesOf(agent))
        {
            if (action.Type == "use" && Gain(action.Verb, action.Clip, need) >= 0.6) return true;
            if (action.Type == "go" && action.Next is { } next && (next.Type == "use" && Gain(next.Verb, next.Clip, need) >= 0.6 || next.Type == "talk" && need == "social")) return true;
        }
        return agent.Queue?.Any((item) => Gain(item.Verb, item.Clip, need) >= 0.6) == true;
    }

    static bool Accepts(World world, Agent agent, string id) =>
        world.Agents.FirstOrDefault((a) => a.Id == id) is { } other && SocialOffers.SocialMenuOf(world, agent, other) is var menu
        && menu.Offers.Any((offer) => offer.Id == "chat") && new OfferPreview(world, agent, other, menu).Refusal("chat") == null;

    /// <summary>Send them. The line says why not, or is empty: what they do then stands on their list.</summary>
    public static Outcome Send(World world, Agent agent, string need)
    {
        var name = Life.First(agent);
        if (Needs.ShownNeedValue(agent, need) >= FULL) return Outcome.Fail($"{name} has enough of that for now");
        if (Underway(agent, need)) return Outcome.Fail($"{name} is seeing to that already");
        // (The nearest may turn out to have no way to it: the next, a few times over.)
        var tries = 0;
        foreach (var way in Ways(world, agent, need))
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
        return Outcome.Fail(need switch
        {
            "hunger" => "Nothing to eat that is free just now",
            "energy" => "No bed is free just now",
            "hygiene" => "Nowhere free to wash just now",
            "social" => "Nobody to talk to just now",
            _ => "Nothing for that is free just now",
        });
    }
}

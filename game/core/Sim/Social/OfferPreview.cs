using System.Linq;

namespace Hearth.Core.Sim;

/// <summary>One snapshot per open menu. AnswerOffer can repair society, fill motives and post a family question.</summary>
public sealed class OfferPreview
{
    readonly World world;
    readonly Agent actor;
    readonly Agent target;

    public OfferPreview(World source, Agent actor, Agent target)
    {
        world = (World)source.ShallowCopy();
        // EnsureSociety rewrites these rows and lists even on a read. Leave news and marks shared.
        if (source.Society is { } society)
        {
            world.Society = (Society)society.ShallowCopy();
            world.Society.Feelings = society.Feelings.Select(row => (DirectedFeelings)row.ShallowCopy()).ToList();
            world.Society.Kin = society.Kin.ToList();
            world.Society.Openings = society.Openings.Select(o => (SocialOpening)o.ShallowCopy()).ToList();
            world.Society.Groups = society.Groups.Select(g => (Conversation)g.ShallowCopy()).ToList();
        }
        if (source.Life != null)
        {
            world.Life = (LifeState)source.Life.ShallowCopy();
            if (source.Life.Family != null) world.Life.Family = (FamilyState)source.Life.Family.ShallowCopy();
        }
        this.actor = actor;
        this.target = (Agent)target.ShallowCopy();
        world.Agents = source.Agents.Select(p => p == target ? this.target : p).ToList();
        this.target.Motives = (Motives?)target.Motives?.ShallowCopy();
    }

    /// <summary>Null for acceptance or a counteroffer. The live answer is evaluated again on arrival.</summary>
    public string? Refusal(string offerId)
    {
        if (offerId is "leave" or "join") return null;
        if (!Grown.Allows(actor, target, offerId))
            return $"{Life.First(target)} and you are friends, and that is all.";
        if (Chatter.IsTopic(offerId))
        {
            if (SocialModel.SharedGroup(world, actor.Id, target.Id) != null) return null;
            offerId = "chat";
        }
        // A pending question belongs only to this hypothetical answer.
        var previous = world.Life?.Family?.Ask;
        var answer = SocialOffers.AnswerOffer(world, actor, target, offerId);
        if (world.Life?.Family != null) world.Life.Family.Ask = previous;
        return answer.Kind == "refuse" ? answer.Line : null;
    }
}

using System.Linq;

namespace Hearth.Core.Sim;

/// <summary>One snapshot per open menu. AnswerOffer can repair society, fill motives and post a family question.</summary>
public sealed class OfferPreview
{
    readonly World world;
    readonly Agent actor;
    readonly Agent target;

    public OfferPreview(World source, Agent actor, Agent target, SocialMenu? menu = null)
    {
        world = (World)source.ShallowCopy();
        // Share the relationship table. A preview never normalises it or inserts a row.
        world.PreviewingOffer = true;
        world.PreviewMenu = menu;
        if (source.Life != null)
        {
            world.Life = (LifeState)source.Life.ShallowCopy();
            if (source.Life.Family != null) world.Life.Family = (FamilyState)source.Life.Family.ShallowCopy();
        }
        this.actor = actor;
        this.target = (Agent)target.ShallowCopy();
        world.Agents = source.Agents.Select(p => p.Id == target.Id ? this.target : p).ToList();
        this.target.Motives = (Motives?)target.Motives?.ShallowCopy();
    }

    internal string? WithFeelings(string offer, DirectedFeelings row)
    {
        world.PreviewFeelings = row;
        return Refusal(offer);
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

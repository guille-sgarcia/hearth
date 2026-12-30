using Hearth.Core.Js;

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
        world.Society = JsJson.Clone(source.Society);
        if (source.Life != null)
        {
            world.Life = (LifeState)source.Life.ShallowCopy();
            if (source.Life.Family != null) world.Life.Family = JsJson.Clone(source.Life.Family);
        }
        this.actor = actor;
        this.target = (Agent)target.ShallowCopy();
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
        var answer = SocialOffers.AnswerOffer(world, actor, target, offerId);
        return answer.Kind == "refuse" ? answer.Line : null;
    }
}

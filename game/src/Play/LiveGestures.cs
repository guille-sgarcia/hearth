using Hearth.Anim;
using Hearth.People;

namespace Hearth.Play;

/// <summary>
/// Live mode's conversation beats in the body (core/Sim/Live/Chatter): the speaker's gesture follows
/// the topic (a point for gossip, a hand on the heart for deep talk or flirting, an open hand for a
/// story), and each listener's face and shoulders follow how the line landed.
/// </summary>
public static class LiveGestures
{
    public static void Beat(Person person, bool speaker, string? topic, string reaction)
    {
        if (person.Anim is null || person.Kind is PoseKind.Sleep or PoseKind.Lie) return;
        if (speaker)
        {
            var clip = topic switch
            {
                "gossip" or "tease" => Clips.Point,
                "deep" or "flirt" or "memory" => Clips.Heart,
                "complain" => Clips.Shrug,
                "joke" => Clips.Beat,
                _ => Clips.Open,
            };
            person.Anim.Gesture(clip, 0.85f);
            return;
        }
        switch (reaction)
        {
            case "lands":
                person.React(topic is "joke" or "tease" ? 0.6f : 0.35f);
                if (topic is not ("joke" or "tease")) person.Anim.Gesture(Clips.Nod, 0.8f);
                break;
            case "flat":
                person.Anim.Gesture(Clips.Tilt, 0.6f);
                break;
            case "awkward":
                person.React(-0.15f);
                person.Anim.Gesture(Clips.RubNeck, 0.85f);
                break;
            case "offends":
                person.React(-0.6f);
                break;
        }
    }
}

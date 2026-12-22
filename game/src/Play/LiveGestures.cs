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
    /// <summary>How long someone keeps their eyes on what they reacted to (seconds).</summary>
    public const float LookFor = 2.8f;

    /// <summary>
    /// A reaction to someone in sight (core/Sim/Live/Reactions): a wave, a nod, a face turned away, a hand
    /// held out, or a face that falls. Returns true when they look at the one they react to.
    /// </summary>
    public static bool React(Person person, string kind)
    {
        if (person.Anim is null || person.Kind is PoseKind.Sleep or PoseKind.Lie) return false;
        switch (kind)
        {
            case "nod":
                person.Anim.Gesture(Clips.Nod, 0.9f);
                break;
            case "wave":
                person.React(0.2f);
                person.Anim.Gesture(Clips.Wave);
                break;
            case "warm":
                person.React(0.25f);
                person.Anim.Gesture(Clips.Wave, 0.9f);
                break;
            case "smile":
                person.React(0.2f);
                break;
            case "comfort":
                person.Anim.Gesture(Clips.Comfort);
                break;
            case "away":
                person.React(-0.2f);
                person.Anim.Gesture(Clips.LookAway);
                return false;
            case "hurt":
                person.React(-0.8f);
                break;
            case "sting":
                person.React(-0.4f);
                break;
            case "stare":
                person.Anim.Gesture(Clips.Tilt, 0.7f);
                break;
            default:
                return false;
        }
        return true;
    }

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

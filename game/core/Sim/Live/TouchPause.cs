using System;

namespace Hearth.Core.Sim;

/// <summary>While a pair stops on the way somewhere, the talk occupies the posture
/// channel too. Channels keeps the actual walk, including its route and followup.</summary>
internal static class TouchPause
{
    internal static bool Active(Agent a) => Channels.LiveTalk(a)?.Stage == "touch";

    // Two people already coming to talk to one another have arrived. Replaying
    // that approach afterwards would ask for the same conversation again.
    static bool Passing(Agent who, Agent other) => who.Action is { Type: "go", Next: { } next } &&
        !(next.Type == "talk" && next.PartnerId == other.Id);

    internal static bool KeepWalk(Agent actor, Agent target, string offer) =>
        Passing(actor, target) && offer is "kiss" or "fond" or "kind" or "confide" or "apology" &&
        Sight.Between(actor, target, 1.85);

    internal static bool Begin(World w, Conversation group, Agent a, Agent b)
    {
        if (w.LifeOff || group.MemberIds.Count != 2 || group.Mode != "stand" ||
            !Passing(a, b) && !Passing(b, a) ||
            SocialModel.HeldPose(a) || SocialModel.HeldPose(b) ||
            a.Action?.Type == "ride" || b.Action?.Type == "ride" ||
            !Sight.Between(a, b, 1.85) || Touches.Of(w, a) is not { } touch) return false;

        // PairActs runs in real seconds: step in, hold, step back and a little
        // time for the view to settle from a walk before the paired clip starts.
        var seconds = touch.Kind switch
        {
            Touches.KISS => 5, Touches.HUG => 4, Touches.LONG_HUG => 7,
            Touches.HOLD_HANDS => 7.5, Touches.COMFORT => 6, _ => 0
        };
        if (seconds <= 0 || Care.InArms(w, a) || Care.InArms(w, b)) return false;
        void Stop(Agent who, Agent other)
        {
            var channels = Channels.EnsureChannels(who);
            if (channels.Posture?.Type == "go" && !Passing(who, other)) channels.Posture = null;
            var talk = channels.Attention ?? new Action { Type = "talk" };
            talk.PartnerId = other.Id;
            talk.Stage = "touch";
            talk.StageTime = touch.Stamp;
            talk.Label = touch.Kind;
            talk.Remaining = seconds;
            Channels.Place(channels, talk);
            Channels.Mirror(who);
            // Give them time to get on their way before another greeting.
            who.SocialCooldown = Math.Max(who.SocialCooldown, seconds * w.Clock.TimeScale + 30);
            who.Yaw = Math.Atan2(other.X - who.X, other.Z - who.Z);
        }
        Stop(a, b);
        Stop(b, a);
        return true;
    }
}

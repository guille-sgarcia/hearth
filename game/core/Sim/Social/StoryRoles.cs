using System.Collections.Generic;
using System.Linq;

namespace Hearth.Core.Sim;

public static partial class SocialStories
{
    // Direct stories have a shared participant order. Other memories are written
    // from the holder's perspective. A witness's About already names the actor.
    internal enum Roles { Shared, ActorFirst, AboutDidIt, Outcome }
    internal sealed record Story(Roles Roles, string? Apology = null, bool Rift = false, bool Social = true, bool Remorse = false);
    internal static readonly IReadOnlyDictionary<string, Story> Stories = new Dictionary<string, Story>
    {
        ["insult"] = new(Roles.ActorFirst, "the insult", true, Remorse: true),
        ["caught_lie"] = new(Roles.ActorFirst, "lying", true),
        ["betrayed_secret"] = new(Roles.ActorFirst, "telling the secret", true),
        ["mutual_miss"] = new(Roles.Outcome),
        ["missed_meeting"] = new(Roles.ActorFirst, Rift: true),
        ["argument"] = new(Roles.Shared, "the row", true, false),
        ["broken_promise"] = new(Roles.AboutDidIt, "breaking a promise", true, false),
        ["offended"] = new(Roles.AboutDidIt, "what I said", Social: false),
        ["proposal_refused"] = new(Roles.AboutDidIt),
        ["date_refused"] = new(Roles.AboutDidIt),
        ["favour_refused"] = new(Roles.AboutDidIt),
        ["secret_refused"] = new(Roles.AboutDidIt),
        ["plan_date"] = new(Roles.Shared),
        ["date_kept"] = new(Roles.Shared),
        ["propose"] = new(Roles.Shared),
        ["wedding"] = new(Roles.Shared),
        ["married"] = new(Roles.Shared),
        ["favour"] = new(Roles.Shared),
        ["tell_secret"] = new(Roles.Shared),
        ["trusted_with_secret"] = new(Roles.Shared),
        ["kept_secret"] = new(Roles.Shared),
        ["lie"] = new(Roles.Shared),
        ["believed_lie"] = new(Roles.Shared),
        ["apology_for"] = new(Roles.Shared),
        ["warn"] = new(Roles.Shared),
        ["introduce"] = new(Roles.Shared),
        ["no_guests"] = new(Roles.Shared),
        ["wedding_rebooked"] = new(Roles.Shared),
        ["wedding_off"] = new(Roles.Shared),
        ["invite"] = new(Roles.Shared),
        ["walk_kept"] = new(Roles.Shared),
        ["feud"] = new(Roles.Outcome, Social: false),
        ["friends"] = new(Roles.Outcome, Social: false),
        ["drifted"] = new(Roles.Outcome, Social: false),
        ["snubbed"] = new(Roles.Outcome, Social: false),
        ["admitted_lie"] = new(Roles.Outcome, Social: false)
    };

    static readonly Dictionary<string, string> Reasons = Stories.Where(p => p.Value.Apology != null)
        .ToDictionary(p => p.Key, p => p.Value.Apology!);
    static readonly string[] Repairable = Reasons.Keys.Append("apology_for").ToArray();

    public static bool Known(string? kind) => kind != null && Stories.TryGetValue(kind, out var story) && story.Social;

    internal static bool ActorFirst(string kind) =>
        Stories.TryGetValue(kind, out var story) && story.Roles == Roles.ActorFirst;

    internal static (string Actor, string Hurt)? Parties(Memory m)
    {
        if (m.Kind == null || m.Participants is not { Count: >= 2 } ids || !Stories.TryGetValue(m.Kind, out var story)) return null;
        if (story.Roles == Roles.AboutDidIt && m.About is { } actor)
            return (actor, ids.Count > 2 ? ids[^1] : ids[0] == actor ? ids[1] : ids[0]);
        if (story.Roles != Roles.ActorFirst) return null;
        // Both parties record [teller, listener, owner]. A bystander
        // adds their own id first and keeps the actor and victim last.
        if (ids.Count == 3 && m.Kind == "betrayed_secret")
            return Unattributed(m) ? null : (ids[0], ids[2]);
        return (ids[^2], ids[^1]);
    }

    internal static bool OwnAct(Memory m) => Parties(m) is { } pair && pair.Actor != m.About;

    internal static bool Unattributed(Memory m) =>
        m.Kind != null && ActorFirst(m.Kind) && (m.Participants is not { Count: >= 2 } ||
            m.Kind == "betrayed_secret" && m.Participants is { Count: 3 } ids &&
            m.About == ids[1] && m.StoryId == null);

    internal static bool Settles(Memory m) => m.Kind != null && m.Repaired != true && !Unattributed(m) &&
        (!Stories.TryGetValue(m.Kind, out var story) || story.Roles != Roles.Outcome) && !OwnAct(m) &&
        !(m.Participants is { Count: >= 3 } && m.Kind is "plan_date" or "propose" or "wedding" or "married");
}

using System;
using System.Collections.Generic;

namespace Hearth.Core.Sim;

/// <summary>The couple stand together inside the guests' ring. Keep the actual
/// linger actions (the view uses these for hands, kiss and dance), not a new chat.</summary>
internal static class WeddingReception
{
    internal static Spot? Place(World w, TownEvent item, Agent person)
    {
        if (item.Kind != "wedding" || item.HostId == null) return null;
        var partner = Life.PartnerOf(w, item.HostId);
        if (partner == null || person.Id != item.HostId && person.Id != partner) return null;
        var side = person.Id == item.HostId ? -0.55 : 0.55;
        return new Spot(item.X + side, item.Z);
    }

    internal static bool Here(World w, Agent a) =>
        a.Action is { Type: "linger", EventId: { } id } && Happenings.EventById(w, id)?.Kind == "wedding";

    internal static bool WithPartner(World w, Agent a) =>
        Here(w, a) && Happenings.EventById(w, a.Action!.EventId)?.HostId is { } host &&
        (a.Id == host || Life.PartnerOf(w, a.Id) == host);

    internal static bool Urgent(Agent a) => Autonomy.Urgent(a) != null || Needs.MotiveLevelsOf(a).Hygiene < 10;

    internal static bool Approaching(Agent p, TownEvent item) =>
        p.Action is { Type: "go" } walk && walk.EventId == item.Id;

    internal static void Begin(World w, TownEvent item, Agent a, Agent b, List<Agent> guests)
    {
        void Stay(Agent p, double minutes)
        {
            if (Urgent(p) || p.Queue is { Count: > 0 } || p.Action is not { Type: "linger" } stay || stay.EventId != item.Id) return;
            stay.Remaining = minutes;
            p.SocialCooldown = Math.Max(p.SocialCooldown, minutes);
        }
        Stay(a, 52);
        Stay(b, 52);
        foreach (var guest in guests)
            Stay(guest, 15 + Math.Floor(36 * Life.Hash(w, guest.Id, item.Id, item.Day)));
    }
}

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
        // Older saves can contain two bookings for the same lawn. Give
        // each couple its own row, even when both invite the whole lane.
        double z = item.Z;
        foreach (var other in w.Town!.Events)
        {
            if (other == item) break;
            if (other.Kind == "wedding" && other.Day == item.Day && other.State is "planned" or "on" &&
                other.Start < item.End && item.Start < other.End) z += 1.25;
        }
        return new Spot(item.X + side, z);
    }

    internal static bool Here(World w, Agent a) =>
        a.Action is { Type: "linger", EventId: { } id } && Happenings.EventById(w, id)?.Kind == "wedding";

    internal static bool WithPartner(World w, Agent a) =>
        Here(w, a) && Happenings.EventById(w, a.Action!.EventId)?.HostId is { } host &&
        (a.Id == host || Life.PartnerOf(w, a.Id) == host);

    internal static bool Urgent(Agent a) => Autonomy.Urgent(a) != null || Needs.MotiveLevelsOf(a).Hygiene < 10;

    internal static bool Approaching(Agent p, TownEvent item) =>
        p.Action is { Type: "go" } walk && walk.EventId == item.Id;

    internal static TownEvent? WalkedIn(World w, Agent p) => WeddingAt(w, p, p.X, p.Z, p.Story ?? 0);

    internal static TownEvent? WeddingAt(World w, Agent p, double x, double z, double story)
    {
        if (p.Role != "player" || w.Life == null || p.Queue is { Count: > 0 } || story != 0) return null;
        foreach (var pair in w.Life.Bonds)
            if ((pair.A == p.Id || pair.B == p.Id) && pair.MeetingId is { } id &&
                Happenings.EventById(w, id) is { Kind: "wedding", State: "planned" or "on" } e &&
                e.StartsAt - Life.Now(w) <= 90 && double.Hypot(x - e.X, z - e.Z) <= e.Radius) return e;
        return null;
    }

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

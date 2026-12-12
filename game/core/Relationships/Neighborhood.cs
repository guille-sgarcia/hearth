using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Hearth.Core.Js;

namespace Hearth.Core.Relationships;

public sealed record NeighborhoodPlace(string Id, string Name, string Kind, double X, double Z);

/// <summary>Neighbors differ by 1 in Index. Ends of a longer bench are not neighbors.</summary>
public sealed record SeatSpot(string Id, string PlaceId, string ClusterId, double Index);

public sealed record NeighborhoodHome(string PersonId, string PlaceId);

public sealed record GatheringPlan(string HostId, string PlaceId);

public sealed class NeighborhoodMap
{
    public List<NeighborhoodPlace> Places = new();
    public List<NeighborhoodHome> Homes = new();
    public List<SeatSpot> Seats = new();
    /// <summary>When set, one hosted gathering replaces visits for the host and the invited guests.</summary>
    public GatheringPlan? Gathering;
}

/// <summary>Posture: "home" | "hosting" | "visiting" | "gathered" | "apart".</summary>
public sealed record Presence(string PersonId, string PlaceId, string Posture);
public sealed record Visit(string GuestId, string HostId, string PlaceId, List<string> Reasons);
public sealed record Avoidance(string PersonId, string OtherId, List<string> Reasons);
public sealed record Seating(string PersonId, string SeatId, string PlaceId, string ClusterId, List<string> Beside);
public sealed record SittingTogether(string A, string B, string PlaceId, string ClusterId, List<string> Reasons);
public sealed record RomancePair(string A, string B, string PlaceId, List<string> Reasons);
public sealed record Parting(string ActorId, string OtherId, double Resentment);
public sealed record GatheringGuest(string PersonId, List<string> Reasons);
public sealed record GatheringExclusion(string PersonId, List<string> Reasons);
public sealed record HostedGathering(string HostId, string PlaceId, List<GatheringGuest> Guests, List<GatheringExclusion> Excluded);
public sealed record SharedHome(string A, string B, string PlaceId);
public sealed record Jealousy(string PersonId, string OtherId);

public sealed class NeighborhoodScene
{
    public List<Visit> Visits = new();
    public List<Avoidance> Avoidances = new();
    public List<RomancePair> Romances = new();
    public List<Parting> Partings = new();
    public List<SharedHome> SharedHomes = new();
    public List<Jealousy> Jealousies = new();
    public HostedGathering? Gathering;
    public List<Presence> Presence = new();
    public List<Seating> Seats = new();
    public List<SittingTogether> Together = new();
    public List<string> Lines = new();
}

/// <summary>relationships/src/neighborhood.ts: everyone placed in the neighborhood from the relationship graph.</summary>
public static class Neighborhood
{
    /// <summary>Home visits need warmth. Sitting can also come from respect. Avoiding overrides both.</summary>
    public static class NEIGHBORHOOD
    {
        public const double visitAffection = 55, visitTrust = 45, visitResentment = 20, welcomeAffection = 40, welcomeResentment = 25, sitMin = 40,
            inviteAffection = 40, inviteTrust = 35, inviteRespect = 55, inviteFamiliarity = 20, inviteRespectAffection = 25,
            introducedAffection = 30, introducedTrust = 30;
    }

    sealed record SitRead(double Score, string Reason);

    static int Lc(string a, string b) => JsMath.LocaleCompare(a, b);

    static List<string> SortedOrdinal(IEnumerable<string> items)
    {
        var list = items.ToList();
        list.Sort(string.CompareOrdinal);
        return list;
    }

    static List<string> Unique(IEnumerable<string> items)
    {
        var seen = new HashSet<string>();
        return items.Where(seen.Add).ToList();
    }

    static void Sort<T>(List<T> list, Func<T, T, double> compare) => JsMath.StableSort(list, compare);

    static double Then(double first, Func<double> next) => first != 0 ? first : next();

    /// <summary>
    /// Place everyone in the neighborhood. One person is in one place: visiting a home, sitting
    /// with someone in public, or staying apart from a person they avoid.
    /// </summary>
    public static NeighborhoodScene ArrangeNeighborhood(CityRelationships city, NeighborhoodMap map)
    {
        var people = ValidateMap(city, map);
        var homes = new Dictionary<string, string>();
        foreach (var personId in people)
        {
            var listed = map.Homes.FirstOrDefault((h) => h.PersonId == personId)?.PlaceId
                ?? throw new CityRelationshipError("invalid-place", $"{personId} has no home");
            homes[personId] = HomePlace(city, map, personId, listed);
        }
        var avoidances = people.SelectMany((personId) => people
            .Where((otherId) => otherId != personId && Bonds.InfluenceOn(city, personId, otherId).Avoid)
            .Select((otherId) => new Avoidance(personId, otherId, AvoidReasons(city, personId, otherId)))).ToList();
        bool Avoids(string p, string o) => avoidances.Any((row) => row.PersonId == p && row.OtherId == o);

        var gathering = map.Gathering != null ? PlanGathering(city, map.Gathering.HostId, map.Gathering.PlaceId, people, map) : null;
        var hostedIds = new List<string>();
        if (gathering != null)
        {
            hostedIds.Add(gathering.HostId);
            foreach (var guest in gathering.Guests) if (!hostedIds.Contains(guest.PersonId)) hostedIds.Add(guest.PersonId);
        }
        var visits = ChooseVisits(city, people.Where((p) => !hostedIds.Contains(p)).ToList(), homes, Avoids);
        var presence = new OrderedMap<Presence>();
        foreach (var personId in people) presence[personId] = new Presence(personId, homes[personId], "home");
        foreach (var visit in visits)
        {
            presence[visit.HostId] = new Presence(visit.HostId, visit.PlaceId, "hosting");
            presence[visit.GuestId] = new Presence(visit.GuestId, visit.PlaceId, "visiting");
        }
        var busy = new HashSet<string>(hostedIds.Concat(visits.SelectMany((v) => new[] { v.GuestId, v.HostId })));
        var gatherings = ChooseGatherings(city, people.Where((p) => !busy.Contains(p)).ToList(), map, Avoids);
        foreach (var (placeId, personIds) in gatherings)
        {
            foreach (var personId in personIds) presence[personId] = new Presence(personId, placeId, "gathered");
        }
        if (gathering != null)
        {
            foreach (var personId in hostedIds) presence[personId] = new Presence(personId, gathering.PlaceId, "gathered");
        }

        var seats = new List<Seating>();
        var together = new List<SittingTogether>();
        foreach (var place in map.Places)
        {
            var here = people.Where((p) => presence.Get(p)?.PlaceId == place.Id).ToList();
            var placed = SeatPeople(here, map.Seats.Where((s) => s.PlaceId == place.Id).ToList(),
                (a, b) => ReadSit(city, a, b), (a, b) => Avoids(a, b) || Bonds.JealousOf(city, a, b));
            seats.AddRange(placed.Seats);
            together.AddRange(placed.Together);
            foreach (var personId in placed.Apart)
            {
                var current = presence.Get(personId);
                if (current != null && here.Count > 1) presence[personId] = current with { Posture = "apart" };
            }
        }

        Sort(visits, ByGuest);
        Sort(avoidances, (a, b) => Then(Lc(a.PersonId, b.PersonId), () => Lc(a.OtherId, b.OtherId)));
        var presenceList = presence.Values.ToList();
        Sort(presenceList, (a, b) => Lc(a.PersonId, b.PersonId));
        Sort(seats, (a, b) => Then(Lc(a.PlaceId, b.PlaceId), () => Lc(a.SeatId, b.SeatId)));
        Sort(together, (a, b) => Then(Lc(a.A, b.A), () => Lc(a.B, b.B)));
        var scene = new NeighborhoodScene
        {
            Visits = visits,
            Avoidances = avoidances,
            Romances = CollectRomances(city, people, presence),
            Partings = CollectPartings(city, people),
            SharedHomes = CollectSharedHomes(city, people, presence),
            Jealousies = CollectJealousies(city, people),
            Gathering = gathering,
            Presence = presenceList,
            Seats = seats,
            Together = together,
        };
        scene.Lines = DescribeScene(scene, map);
        return scene;
    }

    public static List<string> DescribeScene(NeighborhoodScene scene, NeighborhoodMap map)
    {
        var names = new Dictionary<string, string>();
        foreach (var place in map.Places) names[place.Id] = place.Name;
        string Name(string id) => names.TryGetValue(id, out var n) ? n : id;
        var lines = new List<string>();
        foreach (var v in scene.Visits) lines.Add($"{v.GuestId} visits {v.HostId} at {Name(v.PlaceId)}");
        foreach (var a in scene.Avoidances) lines.Add($"{a.PersonId} avoids {a.OtherId}");
        foreach (var p in scene.Together) lines.Add($"{p.A} sits with {p.B} at {Name(p.PlaceId)}");
        foreach (var r in scene.Romances) lines.Add($"{r.A} is romantic with {r.B} at {Name(r.PlaceId)}");
        foreach (var p in scene.Partings) lines.Add($"{p.ActorId} ended the romance with {p.OtherId}");
        foreach (var h in scene.SharedHomes) lines.Add($"{h.A} lives with {h.B} at {Name(h.PlaceId)}");
        foreach (var j in scene.Jealousies) lines.Add($"{j.PersonId} is jealous of {j.OtherId}");
        if (scene.Gathering is { Guests.Count: > 0 } g)
        {
            var ids = g.Guests.Select((x) => x.PersonId).ToList();
            var list = ids.Count == 1 ? ids[0] : $"{string.Join(", ", ids.Take(ids.Count - 1))} and {ids[^1]}";
            lines.Add($"{g.HostId} gathers {list} at {Name(g.PlaceId)}");
        }
        return SortedOrdinal(lines);
    }

    static string F1(double v)
    {
        var s = v.ToString("F1", CultureInfo.InvariantCulture);
        return s == "-0.0" ? "0.0" : s;
    }

    static string N(double v) => JsNumber.Format(v);

    public static string RenderNeighborhoodSvg(NeighborhoodScene scene, NeighborhoodMap map, string title)
    {
        const double width = 640;
        const double height = 420;
        var minX = map.Places.Min((p) => p.X) - 40;
        var maxX = map.Places.Max((p) => p.X) + 40;
        var minZ = map.Places.Min((p) => p.Z) - 40;
        var maxZ = map.Places.Max((p) => p.Z) + 40;
        double Sx(double x) => ((x - minX) / Math.Max(1, maxX - minX)) * (width - 48) + 24;
        double Sz(double z) => ((z - minZ) / Math.Max(1, maxZ - minZ)) * (height - 78) + 46;
        var seatById = new Dictionary<string, SeatSpot>();
        foreach (var seat in map.Seats) seatById[seat.Id] = seat;

        var parts = new List<string>
        {
            $"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"{N(width)}\" height=\"{N(height)}\" viewBox=\"0 0 {N(width)} {N(height)}\" role=\"img\">",
            $"<title>{Esc(title)}</title>",
            "<rect width=\"100%\" height=\"100%\" fill=\"#f4efe6\"/>",
            $"<text x=\"24\" y=\"28\" font-family=\"Georgia, serif\" font-size=\"18\" fill=\"#2c241c\">{Esc(title)}</text>",
        };
        foreach (var place in map.Places)
        {
            var x = Sx(place.X);
            var y = Sz(place.Z);
            parts.Add($"<g data-place=\"{Esc(place.Id)}\"><circle cx=\"{F1(x)}\" cy=\"{F1(y)}\" r=\"46\" fill=\"{PlaceFill(place.Kind)}\" stroke=\"#8a7560\" stroke-width=\"1.5\"/><text x=\"{F1(x)}\" y=\"{F1(y - 28)}\" text-anchor=\"middle\" font-family=\"Georgia, serif\" font-size=\"11\" fill=\"#3c3128\">{Esc(place.Name)}</text></g>");
        }
        foreach (var visit in scene.Visits)
        {
            var home = map.Homes.FirstOrDefault((h) => h.PersonId == visit.GuestId);
            var from = home != null ? map.Places.FirstOrDefault((p) => p.Id == home.PlaceId) : null;
            var to = map.Places.FirstOrDefault((p) => p.Id == visit.PlaceId);
            if (from == null || to == null) continue;
            parts.Add($"<path data-visit=\"{Esc(visit.GuestId)} {Esc(visit.HostId)}\" d=\"M {F1(Sx(from.X))} {F1(Sz(from.Z))} L {F1(Sx(to.X))} {F1(Sz(to.Z))}\" fill=\"none\" stroke=\"#2f6f62\" stroke-width=\"2\" stroke-dasharray=\"5 4\"/>");
        }
        foreach (var row in scene.Seats)
        {
            var place = map.Places.FirstOrDefault((p) => p.Id == row.PlaceId);
            if (place == null || !seatById.TryGetValue(row.SeatId, out var spot)) continue;
            var x = Sx(place.X) + (spot.Index - 0.5) * 16;
            var y = Sz(place.Z) + 8;
            var posture = scene.Presence.FirstOrDefault((p) => p.PersonId == row.PersonId)?.Posture ?? "home";
            parts.Add($"<g data-person=\"{Esc(row.PersonId)}\" data-posture=\"{posture}\" data-beside=\"{Esc(string.Join(" ", row.Beside))}\"><circle cx=\"{F1(x)}\" cy=\"{F1(y)}\" r=\"9\" fill=\"{PersonFill(posture)}\" stroke=\"#2c241c\" stroke-width=\"1\"/><text x=\"{F1(x)}\" y=\"{F1(y + 22)}\" text-anchor=\"middle\" font-family=\"Georgia, serif\" font-size=\"10\" fill=\"#2c241c\">{Esc(row.PersonId)}</text></g>");
        }
        var seated = new HashSet<string>(scene.Seats.Select((s) => s.PersonId));
        foreach (var row in scene.Presence)
        {
            if (seated.Contains(row.PersonId)) continue;
            var place = map.Places.FirstOrDefault((p) => p.Id == row.PlaceId);
            if (place == null) continue;
            var x = Sx(place.X);
            var y = Sz(place.Z) + (row.Posture == "apart" ? 24 : 6);
            parts.Add($"<g data-person=\"{Esc(row.PersonId)}\" data-posture=\"{row.Posture}\"><circle cx=\"{F1(x)}\" cy=\"{F1(y)}\" r=\"9\" fill=\"{PersonFill(row.Posture)}\" stroke=\"#2c241c\" stroke-width=\"1\"/><text x=\"{F1(x)}\" y=\"{F1(y + 22)}\" text-anchor=\"middle\" font-family=\"Georgia, serif\" font-size=\"10\" fill=\"#2c241c\">{Esc(row.PersonId)}</text></g>");
        }
        for (var i = 0; i < scene.Avoidances.Count; i++)
        {
            var a = scene.Avoidances[i];
            parts.Add($"<text data-avoid=\"{Esc(a.PersonId)} {Esc(a.OtherId)}\" x=\"24\" y=\"{N(height - 16 - i * 14)}\" font-family=\"Georgia, serif\" font-size=\"11\" fill=\"#8a3d32\">{Esc(a.PersonId)} avoids {Esc(a.OtherId)}</text>");
        }
        for (var i = 0; i < scene.Romances.Count; i++)
        {
            var r = scene.Romances[i];
            parts.Add($"<text data-romance=\"{Esc(r.A)} {Esc(r.B)}\" x=\"24\" y=\"{N(46 + i * 14)}\" font-family=\"Georgia, serif\" font-size=\"11\" fill=\"#8a3d55\">{Esc(r.A)} is romantic with {Esc(r.B)}</text>");
        }
        for (var i = 0; i < scene.SharedHomes.Count; i++)
        {
            var h = scene.SharedHomes[i];
            parts.Add($"<text data-lives=\"{Esc(h.A)} {Esc(h.B)}\" x=\"24\" y=\"{N(64 + i * 14)}\" font-family=\"Georgia, serif\" font-size=\"11\" fill=\"#6a4a2a\">{Esc(h.A)} lives with {Esc(h.B)}</text>");
        }
        for (var i = 0; i < scene.Jealousies.Count; i++)
        {
            var j = scene.Jealousies[i];
            parts.Add($"<text data-jealous=\"{Esc(j.PersonId)} {Esc(j.OtherId)}\" x=\"220\" y=\"{N(64 + i * 14)}\" font-family=\"Georgia, serif\" font-size=\"11\" fill=\"#8a3d32\">{Esc(j.PersonId)} is jealous of {Esc(j.OtherId)}</text>");
        }
        for (var i = 0; i < scene.Partings.Count; i++)
        {
            var p = scene.Partings[i];
            parts.Add($"<text data-parting=\"{Esc(p.ActorId)} {Esc(p.OtherId)}\" x=\"24\" y=\"{N(height - 32 - i * 14)}\" font-family=\"Georgia, serif\" font-size=\"11\" fill=\"#8a3d32\">{Esc(p.ActorId)} ended the romance with {Esc(p.OtherId)}</text>");
        }
        if (scene.Gathering is { Guests.Count: > 0 } g)
        {
            var ids = SortedOrdinal(new[] { g.HostId }.Concat(g.Guests.Select((x) => x.PersonId)));
            parts.Add($"<text data-gather=\"{Esc(string.Join(" ", ids))}\" x=\"24\" y=\"{N(height - 16)}\" font-family=\"Georgia, serif\" font-size=\"11\" fill=\"#3d6f8a\">{Esc(g.HostId)} gathers {Esc(string.Join(", ", g.Guests.Select((x) => x.PersonId)))}</text>");
        }
        parts.Add("</svg>");
        return string.Concat(parts);
    }

    static List<Visit> ChooseVisits(CityRelationships city, List<string> people, Dictionary<string, string> homes, Func<string, string, bool> avoids)
    {
        var candidates = new List<(Visit Visit, double Score)>();
        foreach (var guestId in people)
        {
            foreach (var hostId in people)
            {
                if (guestId == hostId) continue;
                if (LivingTogether(city, guestId, hostId)) continue;
                if (Bonds.Snubbed(city, guestId, hostId) || Bonds.TakingSpace(city, guestId, hostId)) continue;
                if (avoids(guestId, hostId) || avoids(hostId, guestId)) continue;
                var guestBond = Bonds.FindBond(city, guestId, hostId);
                var hostBond = Bonds.FindBond(city, hostId, guestId);
                var hostView = Bonds.InfluenceOn(city, hostId, guestId);
                if (guestBond == null || hostBond == null || !hostView.AcceptSocial) continue;
                if (guestBond.Affection < NEIGHBORHOOD.visitAffection || guestBond.Trust < NEIGHBORHOOD.visitTrust || guestBond.Resentment >= NEIGHBORHOOD.visitResentment) continue;
                if (hostBond.Affection < NEIGHBORHOOD.welcomeAffection || hostBond.Resentment >= NEIGHBORHOOD.welcomeResentment) continue;
                if (!homes.TryGetValue(hostId, out var placeId)) continue;
                var reasons = Unique(new[] { SitReason(guestBond), SitReason(hostBond) });
                if (Bonds.RomanticWith(city, guestId, hostId)) reasons.Add("attraction");
                reasons.Sort(string.CompareOrdinal);
                candidates.Add((new Visit(guestId, hostId, placeId, reasons), Bonds.Round2(guestBond.Affection + hostBond.Affection + guestBond.Trust * 0.25)));
            }
        }
        Sort(candidates, (a, b) => Then(b.Score - a.Score, () => Then(Lc(a.Visit.GuestId, b.Visit.GuestId), () => Lc(a.Visit.HostId, b.Visit.HostId))));
        var role = new HashSet<string>();
        var chosen = new List<Visit>();
        foreach (var (visit, _) in candidates)
        {
            if (role.Contains(visit.GuestId) || role.Contains(visit.HostId)) continue;
            role.Add(visit.GuestId);
            role.Add(visit.HostId);
            chosen.Add(visit);
        }
        return chosen;
    }

    /// <summary>One gathering: the guest list is whoever the host's bonds actually welcome.</summary>
    public static HostedGathering PlanGathering(CityRelationships city, string hostId, string placeId, IReadOnlyList<string> people, NeighborhoodMap? map = null)
    {
        Bonds.RequirePerson(city, hostId);
        Bonds.RequirePlace(city, placeId);
        if (!people.Contains(hostId)) throw new CityRelationshipError("invalid-place", $"{hostId} is not in this neighborhood");
        if (map != null)
        {
            var place = map.Places.FirstOrDefault((p) => p.Id == placeId) ?? throw new CityRelationshipError("unknown-place", $"No place {placeId}");
            if (place.Kind == "residence")
            {
                var home = map.Homes.FirstOrDefault((h) => h.PersonId == hostId);
                if (home?.PlaceId != placeId) throw new CityRelationshipError("invalid-place", $"{hostId} cannot host a gathering at {placeId}");
            }
        }
        var guests = new List<GatheringGuest>();
        var excluded = new List<GatheringExclusion>();
        foreach (var personId in SortedOrdinal(people))
        {
            if (personId == hostId) continue;
            var (invited, reasons) = InviteRead(city, hostId, personId);
            if (invited) guests.Add(new GatheringGuest(personId, reasons));
            else excluded.Add(new GatheringExclusion(personId, reasons));
        }
        return new HostedGathering(hostId, placeId, guests, excluded);
    }

    static (bool Invited, List<string> Reasons) InviteRead(CityRelationships city, string hostId, string guestId)
    {
        var hostView = Bonds.InfluenceOn(city, hostId, guestId);
        var guestView = Bonds.InfluenceOn(city, guestId, hostId);
        if (!hostView.Met || !guestView.Met) return (false, new List<string> { "never-met" });
        var hostBond = Bonds.FindBond(city, hostId, guestId);
        var guestBond = Bonds.FindBond(city, guestId, hostId);
        var blocked = new List<string>();
        if (hostView.Avoid || guestView.Avoid) blocked.Add("avoid");
        if (Bonds.Snubbed(city, hostId, guestId)) blocked.Add("snub");
        if ((hostBond?.Resentment ?? 0) >= NEIGHBORHOOD.welcomeResentment || (guestBond?.Resentment ?? 0) >= NEIGHBORHOOD.welcomeResentment) blocked.Add("resentment");
        if (blocked.Count > 0 || hostBond == null) return (false, SortedOrdinal(blocked));
        var reasons = new List<string>();
        if (Bonds.RomanticWith(city, hostId, guestId)) reasons.Add("attraction");
        if (hostBond.Affection >= NEIGHBORHOOD.inviteAffection && hostBond.Trust >= NEIGHBORHOOD.inviteTrust && hostBond.Resentment < NEIGHBORHOOD.visitResentment) reasons.Add("affection");
        if (Bonds.Introduced(city, hostId, guestId) && hostBond.Affection >= NEIGHBORHOOD.introducedAffection && hostBond.Trust >= NEIGHBORHOOD.introducedTrust
            && hostBond.Resentment < NEIGHBORHOOD.visitResentment) reasons.Add("introduced");
        if (hostBond.Respect >= NEIGHBORHOOD.inviteRespect && hostBond.Familiarity >= NEIGHBORHOOD.inviteFamiliarity
            && hostBond.Affection >= NEIGHBORHOOD.inviteRespectAffection && hostBond.Resentment < NEIGHBORHOOD.visitResentment) reasons.Add("respect");
        if (reasons.Count == 0) return (false, new List<string> { "not-close" });
        return (true, SortedOrdinal(Unique(reasons)));
    }

    static IEnumerable<(string A, string B)> Pairs(List<string> people)
    {
        for (var i = 0; i < people.Count; i++)
        {
            for (var j = i + 1; j < people.Count; j++) yield return (people[i], people[j]);
        }
    }

    static List<RomancePair> CollectRomances(CityRelationships city, List<string> people, OrderedMap<Presence> presence)
    {
        var rows = new List<RomancePair>();
        foreach (var (a, b) in Pairs(people))
        {
            if (!Bonds.RomanticWith(city, a, b)) continue;
            var left = presence.Get(a);
            var right = presence.Get(b);
            if (left == null || right == null || left.PlaceId != right.PlaceId) continue;
            var bond = Bonds.FindBond(city, a, b);
            var reasons = new List<string> { "attraction" };
            if (bond != null && bond.Affection >= NEIGHBORHOOD.welcomeAffection) reasons.Add("affection");
            if (bond != null && bond.Trust >= NEIGHBORHOOD.visitTrust) reasons.Add("trust");
            rows.Add(new RomancePair(a, b, left.PlaceId, SortedOrdinal(reasons)));
        }
        Sort(rows, (l, r) => Then(Lc(l.A, r.A), () => Lc(l.B, r.B)));
        return rows;
    }

    static bool LivingTogether(CityRelationships city, string a, string b)
    {
        if (!Bonds.MarriedWith(city, a, b)) return false;
        var left = Bonds.FindPerson(city, a);
        var right = Bonds.FindPerson(city, b);
        return left != null && right != null && left.HouseholdId == right.HouseholdId;
    }

    /// <summary>A married couple uses the residence of the household they moved into.</summary>
    static string HomePlace(CityRelationships city, NeighborhoodMap map, string personId, string listed)
    {
        var person = Bonds.RequirePerson(city, personId);
        var spouse = map.Homes.Any((h) => h.PersonId != personId && LivingTogether(city, personId, h.PersonId));
        if (!spouse) return listed;
        var residence = city.Places.FirstOrDefault((p) => p.Kind == "residence" && p.HouseholdId == person.HouseholdId && map.Places.Any((m) => m.Id == p.Id));
        return residence?.Id ?? listed;
    }

    static List<SharedHome> CollectSharedHomes(CityRelationships city, List<string> people, OrderedMap<Presence> presence)
    {
        var rows = new List<SharedHome>();
        foreach (var (a, b) in Pairs(people))
        {
            if (!LivingTogether(city, a, b)) continue;
            var left = presence.Get(a);
            var right = presence.Get(b);
            if (left == null || right == null || left.PlaceId != right.PlaceId) continue;
            if (left.Posture == "visiting" || right.Posture == "visiting") continue;
            rows.Add(new SharedHome(a, b, left.PlaceId));
        }
        Sort(rows, (l, r) => Then(Lc(l.A, r.A), () => Lc(l.B, r.B)));
        return rows;
    }

    static List<Jealousy> CollectJealousies(CityRelationships city, List<string> people)
    {
        var rows = new List<Jealousy>();
        foreach (var (a, b) in Pairs(people))
        {
            if (!Bonds.JealousOf(city, a, b)) continue;
            var list = city.Memories.Where((m) => m.Kind == "jealousy"
                && ((m.ParticipantA == a && m.ParticipantB == b) || (m.ParticipantA == b && m.ParticipantB == a))).ToList();
            Sort(list, (l, r) => Then(r.SimSeconds - l.SimSeconds, () => Lc(r.Id, l.Id)));
            if (list.Count == 0) continue;
            var memory = list[0];
            rows.Add(new Jealousy(memory.ActorId, memory.ActorId == a ? b : a));
        }
        Sort(rows, (l, r) => Then(Lc(l.PersonId, r.PersonId), () => Lc(l.OtherId, r.OtherId)));
        return rows;
    }

    static List<Parting> CollectPartings(CityRelationships city, List<string> people)
    {
        var rows = new List<Parting>();
        foreach (var (a, b) in Pairs(people))
        {
            var latest = Bonds.LatestRomanceMemory(city, a, b);
            if (latest == null || latest.Kind != "breakup") continue;
            var otherId = latest.ActorId == a ? b : a;
            rows.Add(new Parting(latest.ActorId, otherId, Bonds.FindBond(city, otherId, latest.ActorId)?.Resentment ?? 0));
        }
        Sort(rows, (l, r) => Then(Lc(l.ActorId, r.ActorId), () => Lc(l.OtherId, r.OtherId)));
        return rows;
    }

    static List<(string PlaceId, List<string> PersonIds)> ChooseGatherings(CityRelationships city, List<string> free, NeighborhoodMap map, Func<string, string, bool> avoids)
    {
        var pairs = new List<(string A, string B, string PlaceId, double Score)>();
        foreach (var (a, b) in Pairs(free))
        {
            if (avoids(a, b) || avoids(b, a) || Bonds.JealousOf(city, a, b) || LivingTogether(city, a, b)) continue;
            var score = Math.Min(ReadSit(city, a, b).Score, ReadSit(city, b, a).Score);
            if (score < NEIGHBORHOOD.sitMin) continue;
            var placeId = GatherPlace(city, a, b, map);
            if (placeId == null) continue;
            pairs.Add((a, b, placeId, score));
        }
        Sort(pairs, (x, y) => Then(y.Score - x.Score, () => Then(Lc(x.A, y.A), () => Lc(x.B, y.B))));
        var assigned = new OrderedMap<string>();
        foreach (var pair in pairs)
        {
            var left = assigned.Get(pair.A);
            var right = assigned.Get(pair.B);
            if (left != null && right != null) continue;
            if (left != null && left != pair.PlaceId) continue;
            if (right != null && right != pair.PlaceId) continue;
            var crowd = assigned.Where((kv) => kv.Value == pair.PlaceId).Select((kv) => kv.Key).ToList();
            if (crowd.Any((p) => avoids(pair.A, p) || avoids(p, pair.A) || avoids(pair.B, p) || avoids(p, pair.B))) continue;
            assigned[pair.A] = pair.PlaceId;
            assigned[pair.B] = pair.PlaceId;
        }
        var groups = new OrderedMap<List<string>>();
        foreach (var (personId, placeId) in assigned)
        {
            var list = groups.Get(placeId);
            if (list == null) groups[placeId] = list = new List<string>();
            list.Add(personId);
        }
        var output = groups.Select((kv) => (kv.Key, SortedOrdinal(kv.Value))).ToList();
        Sort(output, (x, y) => Lc(x.Key, y.Key));
        return output;
    }

    static string? GatherPlace(CityRelationships city, string a, string b, NeighborhoodMap map)
    {
        var bond = Bonds.FindBond(city, a, b);
        if (bond == null) return null;
        var last = map.Places.FirstOrDefault((p) => p.Id == bond.LastMetPlaceId);
        if (last != null && Bonds.IsSharedPlaceKind(last.Kind) && map.Seats.Any((s) => s.PlaceId == last.Id)) return last.Id;
        return map.Places.FirstOrDefault((p) => p.Kind == "park" && map.Seats.Any((s) => s.PlaceId == p.Id))?.Id;
    }

    sealed record Placed(List<Seating> Seats, List<SittingTogether> Together, List<string> Apart);

    static Placed SeatPeople(List<string> people, List<SeatSpot> seats, Func<string, string, SitRead> read, Func<string, string, bool> avoids)
    {
        var sortedSeats = seats.ToList();
        Sort(sortedSeats, (a, b) => Then(Lc(a.ClusterId, b.ClusterId), () => a.Index - b.Index));
        var clusters = new OrderedMap<List<SeatSpot>>();
        foreach (var seat in sortedSeats)
        {
            var list = clusters.Get(seat.ClusterId);
            if (list == null) clusters[seat.ClusterId] = list = new List<SeatSpot>();
            list.Add(seat);
        }
        var occupied = new HashSet<string>();
        var seatOf = new OrderedMap<SeatSpot>();
        var unseated = SortedOrdinal(people);

        var pairs = new List<(string A, string B, double Score, string Reason, bool Avoid)>();
        foreach (var (a, b) in Pairs(unseated.ToList()))
        {
            var left = read(a, b);
            var right = read(b, a);
            pairs.Add((a, b, Math.Min(left.Score, right.Score), left.Score <= right.Score ? left.Reason : right.Reason, avoids(a, b) || avoids(b, a)));
        }
        Sort(pairs, (x, y) => Then(y.Score - x.Score, () => Then(Lc(x.A, y.A), () => Lc(x.B, y.B))));

        foreach (var pair in pairs)
        {
            if (pair.Avoid || pair.Score < NEIGHBORHOOD.sitMin) continue;
            if (!unseated.Contains(pair.A) || !unseated.Contains(pair.B)) continue;
            var spot = FreeAdjacent(clusters, occupied);
            if (spot == null) continue;
            occupied.Add(spot.Value.Left.Id);
            occupied.Add(spot.Value.Right.Id);
            seatOf[pair.A] = spot.Value.Left;
            seatOf[pair.B] = spot.Value.Right;
            unseated.Remove(pair.A);
            unseated.Remove(pair.B);
        }
        foreach (var personId in unseated.ToList())
        {
            var seat = FreeSeatAwayFrom(personId, clusters, occupied, seatOf, avoids);
            if (seat == null) continue;
            occupied.Add(seat.Id);
            seatOf[personId] = seat;
            unseated.Remove(personId);
        }

        var seating = new List<Seating>();
        foreach (var (personId, seat) in seatOf)
        {
            var beside = SortedOrdinal(seatOf.Where((kv) => kv.Key != personId && kv.Value.ClusterId == seat.ClusterId && Math.Abs(kv.Value.Index - seat.Index) == 1).Select((kv) => kv.Key));
            seating.Add(new Seating(personId, seat.Id, seat.PlaceId, seat.ClusterId, beside));
        }
        var together = new List<SittingTogether>();
        var seen = new HashSet<string>();
        foreach (var row in seating)
        {
            foreach (var otherId in row.Beside)
            {
                var (a, b) = string.CompareOrdinal(row.PersonId, otherId) < 0 ? (row.PersonId, otherId) : (otherId, row.PersonId);
                if (!seen.Add($"{a}\0{b}")) continue;
                together.Add(new SittingTogether(a, b, row.PlaceId, row.ClusterId, SortedOrdinal(Unique(new[] { read(a, b).Reason, read(b, a).Reason }))));
            }
        }
        return new Placed(seating, together, SortedOrdinal(unseated));
    }

    static (SeatSpot Left, SeatSpot Right)? FreeAdjacent(OrderedMap<List<SeatSpot>> clusters, HashSet<string> occupied)
    {
        var groups = clusters.ToList();
        Sort(groups, (a, b) => Lc(a.Key, b.Key));
        foreach (var (_, seats) in groups)
        {
            for (var i = 0; i < seats.Count - 1; i++)
            {
                var left = seats[i];
                var right = seats[i + 1];
                if (right.Index != left.Index + 1) continue;
                if (occupied.Contains(left.Id) || occupied.Contains(right.Id)) continue;
                return (left, right);
            }
        }
        return null;
    }

    static SeatSpot? FreeSeatAwayFrom(string personId, OrderedMap<List<SeatSpot>> clusters, HashSet<string> occupied, OrderedMap<SeatSpot> seatOf, Func<string, string, bool> avoids)
    {
        var avoided = new HashSet<string>();
        foreach (var (otherId, seat) in seatOf)
        {
            if (avoids(personId, otherId) || avoids(otherId, personId)) avoided.Add(seat.ClusterId);
        }
        var seats = clusters.Values.SelectMany((s) => s).Where((s) => !occupied.Contains(s.Id)).ToList();
        Sort(seats, (a, b) => Then(Lc(a.ClusterId, b.ClusterId), () => a.Index - b.Index));
        return seats.FirstOrDefault((s) => !avoided.Contains(s.ClusterId)) ?? seats.FirstOrDefault((s) => !AdjacentToAvoid(personId, s, seatOf, avoids));
    }

    static bool AdjacentToAvoid(string personId, SeatSpot seat, OrderedMap<SeatSpot> seatOf, Func<string, string, bool> avoids)
    {
        foreach (var (otherId, other) in seatOf)
        {
            if (other.ClusterId != seat.ClusterId || Math.Abs(other.Index - seat.Index) != 1) continue;
            if (avoids(personId, otherId) || avoids(otherId, personId)) return true;
        }
        return false;
    }

    static SitRead ReadSit(CityRelationships city, string personId, string otherId)
    {
        var view = Bonds.InfluenceOn(city, personId, otherId);
        var bond = Bonds.FindBond(city, personId, otherId);
        if (Bonds.JealousOf(city, personId, otherId)) return new SitRead(-1, "jealousy");
        if (!view.Met || view.Avoid || bond == null) return new SitRead(-1, view.Avoid ? "avoid" : "unmet");
        var weighted = new List<(string Key, double Value)>
        {
            ("affection", bond.Affection * 0.34), ("trust", bond.Trust * 0.2), ("respect", bond.Respect * 0.22),
            ("familiarity", bond.Familiarity * 0.1), ("attraction", bond.Attraction * 0.08), ("compatibility", bond.Compatibility * 0.06),
        };
        var sum = 0.0;
        foreach (var (_, v) in weighted) sum += v;
        var score = Bonds.Round2(sum - bond.Resentment * 0.55);
        var ranked = weighted.ToList();
        Sort(ranked, (a, b) => b.Value - a.Value);
        return new SitRead(score, bond.Resentment >= 35 ? "resentment" : ranked[0].Key);
    }

    static string SitReason(Bond bond)
    {
        var ranked = new List<(string Key, double Value)> { ("affection", bond.Affection), ("trust", bond.Trust), ("respect", bond.Respect), ("familiarity", bond.Familiarity) };
        Sort(ranked, (a, b) => b.Value - a.Value);
        return ranked[0].Key;
    }

    static List<string> AvoidReasons(CityRelationships city, string personId, string otherId)
    {
        var view = Bonds.InfluenceOn(city, personId, otherId);
        var reasons = view.Reasons.Where((r) => r == "betrayal-scar" || r == "resentment" || r.StartsWith("memory:", StringComparison.Ordinal)).ToList();
        if (reasons.Count == 0) reasons.Add("avoid");
        return SortedOrdinal(Unique(reasons));
    }

    static List<string> ValidateMap(CityRelationships city, NeighborhoodMap map)
    {
        if (map == null || map.Places == null || map.Homes == null || map.Seats == null)
            throw new CityRelationshipError("invalid-place", "A neighborhood map needs places, homes, and seats");
        var placeIds = new HashSet<string>();
        foreach (var place in map.Places)
        {
            if (!placeIds.Add(place.Id)) throw new CityRelationshipError("duplicate", $"Duplicate place {place.Id}");
            if (!double.IsFinite(place.X) || !double.IsFinite(place.Z)) throw new CityRelationshipError("invalid-place", $"{place.Id} needs a position on the city plane");
        }
        var people = new List<string>();
        foreach (var home in map.Homes)
        {
            if (people.Contains(home.PersonId)) throw new CityRelationshipError("duplicate", $"Duplicate home for {home.PersonId}");
            Bonds.RequirePerson(city, home.PersonId);
            if (!placeIds.Contains(home.PlaceId)) throw new CityRelationshipError("unknown-place", $"No place {home.PlaceId}");
            var place = map.Places.FirstOrDefault((p) => p.Id == home.PlaceId);
            if (place?.Kind != "residence") throw new CityRelationshipError("invalid-place", $"{home.PersonId} lives at {home.PlaceId}, which is not a residence");
            people.Add(home.PersonId);
        }
        var seatIds = new HashSet<string>();
        foreach (var seat in map.Seats)
        {
            if (!seatIds.Add(seat.Id)) throw new CityRelationshipError("duplicate", $"Duplicate seat {seat.Id}");
            if (!placeIds.Contains(seat.PlaceId)) throw new CityRelationshipError("unknown-place", $"No place {seat.PlaceId}");
            if (!JsMath.IsInteger(seat.Index) || seat.Index < 0) throw new CityRelationshipError("invalid-place", $"Seat {seat.Id} needs a non-negative index");
        }
        return SortedOrdinal(people);
    }

    static double ByGuest(Visit a, Visit b) => Then(Lc(a.GuestId, b.GuestId), () => Lc(a.HostId, b.HostId));

    static string PlaceFill(string kind) => kind switch
    {
        "residence" => "#f3e2c8",
        "workplace" => "#d5e2ea",
        "shop" => "#ead9bf",
        _ => "#d7e6d4",
    };

    static string PersonFill(string posture) => posture switch
    {
        "visiting" => "#2f6f62",
        "hosting" => "#e0a15a",
        "gathered" => "#3d6f8a",
        "apart" => "#8a3d32",
        _ => "#c4b39a",
    };

    static string Esc(string value) => value.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;");
}

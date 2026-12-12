using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Js;

namespace Hearth.Core.Relationships;

// The rest of relationships/src/city.ts, num.ts, constants.ts, romance.ts and interactions.ts
// (advanceCity): what the sim's bond graph did not need, ported for the package's own API and tests.
public static partial class Bonds
{
    public const double RELATIONSHIP_SCHEMA_VERSION = 1;
    public static readonly string[] SHARED_PLACE_KINDS = { "workplace", "shop", "park" };

    /// <summary>Feelings that still count as a romance, once a welcome memory exists.</summary>
    public static class ROMANCE
    {
        public const double affection = 40;
        public const double attraction = 35;
        public const double resentment = 20;
    }

    public static double MoveToward(double current, double target, double step)
    {
        if (step <= 0 || current == target) return Round2(current);
        if (current < target) return Round2(Math.Min(target, current + step));
        return Round2(Math.Max(target, current - step));
    }

    static int Ordinal(string a, string b) => string.CompareOrdinal(a, b);

    public static CityRelationships SetHomeHousehold(CityRelationships city, string personId, string householdId)
    {
        AssertId(personId, "Person id");
        AssertId(householdId, "Household id");
        RequirePerson(city, personId);
        var next = Clone(city);
        RequirePerson(next, personId).HouseholdId = householdId;
        return next;
    }

    public static List<Person> ListPeople(CityRelationships city) => city.People.Select((p) => p.Copy()).ToList();

    public static List<Place> ListPlaces(CityRelationships city) => city.Places.Select((p) => p.Copy()).ToList();

    public static List<Bond> ListBonds(CityRelationships city) => city.Bonds.Select((b) => b.Copy()).ToList();

    public static Person? GetPerson(CityRelationships city, string personId) => FindPerson(city, personId)?.Copy();

    public static Place? GetPlace(CityRelationships city, string placeId) => FindPlace(city, placeId)?.Copy();

    public static Bond? GetBond(CityRelationships city, string fromId, string toId) => FindBond(city, fromId, toId)?.Copy();

    public static List<Person> PeopleInHousehold(CityRelationships city, string householdId)
    {
        AssertId(householdId, "Household id");
        var list = ListPeople(city).Where((p) => p.HouseholdId == householdId).ToList();
        JsMath.StableSort(list, (a, b) => JsMath.LocaleCompare(a.Id, b.Id));
        return list;
    }

    public static List<string> CoPresent(CityRelationships city, string placeId)
    {
        RequirePlace(city, placeId);
        var ids = city.People.Where((p) => p.PlaceId == placeId).Select((p) => p.Id).ToList();
        ids.Sort(Ordinal);
        return ids;
    }

    public static string? AreCoPresent(CityRelationships city, string a, string b)
    {
        var left = RequirePerson(city, a);
        var right = RequirePerson(city, b);
        return left.PlaceId != null && left.PlaceId == right.PlaceId ? left.PlaceId : null;
    }

    public static List<Bond> BondsCrossingHouseholds(CityRelationships city) =>
        ListBonds(city).Where((bond) => RequirePerson(city, bond.FromId).HouseholdId != RequirePerson(city, bond.ToId).HouseholdId).ToList();

    /// <summary>They were introduced, so a gathering can include them before real friendship.</summary>
    public static bool Introduced(CityRelationships city, string a, string b) =>
        MemoriesBetween(city, a, b).Any((m) => m.Kind == "introduce" && m.Valence > 0 && m.Intensity >= 15);

    /// <summary>A snub blocks a visit and a guest list spot while the memory is still sharp.</summary>
    public static bool Snubbed(CityRelationships city, string a, string b) =>
        MemoriesBetween(city, a, b).Any((m) => m.Kind == "snub" && m.Intensity >= 20);

    public static SharedMemory? LatestRomanceMemory(CityRelationships city, string a, string b) => LatestOf(city, a, b, "romance", "breakup");

    /// <summary>interactions.ts advanceCity: resentment fades, affection drifts toward compatibility, memories fade.</summary>
    public static CityRelationships AdvanceCity(CityRelationships city, double simSeconds)
    {
        AssertMinute(simSeconds, "Elapsed sim seconds");
        if (simSeconds == 0) return Clone(city);
        var hours = simSeconds / 3600;
        var next = Clone(city);
        foreach (var bond in next.Bonds)
        {
            bond.Resentment = Nudge(bond.Resentment, -hours * RESENTMENT_DECAY_PER_HOUR);
            if (bond.Familiarity >= BEHAVIOR_THRESHOLDS.driftFamiliarity)
            {
                var target = bond.Compatibility * 0.65 + 15;
                var step = hours * AFFECTION_DRIFT_PER_HOUR;
                if (bond.Affection < target) bond.Affection = Round2(Math.Min(target, bond.Affection + step));
                else if (bond.Affection > target) bond.Affection = Round2(Math.Max(target, bond.Affection - step));
            }
        }
        next.Memories = next.Memories.Select((m) =>
        {
            var copy = m.Copy();
            copy.Intensity = Round2(m.Intensity - hours * MEMORY_FADE_PER_HOUR);
            return copy;
        }).Where((m) => m.Intensity >= 1).ToList();
        return next;
    }
}

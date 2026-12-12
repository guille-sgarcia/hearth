using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Hearth.Core.Js;
using Hearth.Core.Relationships;
using Xunit;
using static Hearth.Core.Relationships.Bonds;

namespace Hearth.Core.Tests.Relationships;

/// <summary>relationships/test/helpers.ts, plus comparison helpers for toEqual.</summary>
internal static class R
{
    public static CityRelationships BlankCity()
    {
        var city = CreateCity("cinder-reach");
        city = AddPerson(city, "ada", "north-walk", null);
        city = AddPerson(city, "beck", "cinder-court", null);
        city = AddPlace(city, "kiln-market", "Kiln market", "shop");
        city = AddPlace(city, "ada-home", "North Walk house", "residence", "north-walk");
        city = AddPlace(city, "beck-home", "Cinder Court house", "residence", "cinder-court");
        return city;
    }

    public static CityRelationships At(CityRelationships city, string placeId, IEnumerable<string> people, double simSeconds) =>
        people.Aggregate(city, (current, personId) => Arrive(current, personId, placeId, simSeconds));

    public static InteractionResult Interact(CityRelationships city, string placeId, string actorId, string targetId, string kind, double simSeconds) =>
        ApplyInteraction(city, new Interaction(placeId, actorId, targetId, kind, simSeconds));

    public static CityRelationships Person(CityRelationships city, string id, string household, double? sociability = null)
    {
        OrderedMap<double>? traits = null;
        if (sociability is double s) { traits = new OrderedMap<double>(); traits["sociability"] = s; }
        return AddPerson(city, id, household, traits);
    }

    public static BehaviorContext Ctx(string? situation = null, string? placeId = null) => new() { Situation = situation, PlaceId = placeId };

    static readonly JsonSerializerOptions Options = new() { IncludeFields = true };
    public static string J(object? value) => value == null ? "null" : JsonSerializer.Serialize(value, value.GetType(), Options);

    public static void Same(object? expected, object? actual) => Assert.Equal(J(expected), J(actual));

    public static Exception Throws(Action action, string pattern)
    {
        var error = Assert.ThrowsAny<Exception>(action);
        Assert.Matches(pattern, error.Message);
        return error;
    }
}

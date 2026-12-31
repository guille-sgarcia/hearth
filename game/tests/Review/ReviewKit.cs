using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Hearth.Core.Sim;

namespace Hearth.Core.Tests.Review;

/// <summary>What the lanes of this review share: a player at the duty board, a lane at the boil, and what is said about whom.</summary>
static class Kit
{
    public static void Out(string text) => Console.WriteLine("OUT " + text.Replace('\n', ' '));

    public static Agent P(World world, string id) => world.Agents.First((agent) => agent.Id == id);

    /// <summary>The played person becomes a detective of the lane, as a player who has worked their way up.</summary>
    public static void Detective(World world, Agent officer, bool played = true, double practice = 450)
    {
        world.Town!.Costs = true;
        PoliceDay.Register(world);
        if (played) foreach (var agent in world.Agents) agent.Role = agent == officer ? "player" : "resident";
        Careers.TakeOn(world, officer, Careers.Police);
        while (Life.JobStep(world, officer.Id) < 3 && Life.Promote(world, officer, false)) { }
        Skills.Practice(officer, "logic", practice);
        Skills.Practice(officer, "charisma", practice);
    }

    /// <summary>One pair of the lane is brought to the boil whenever nothing is going on; the rest is the game's. By the world alone, so that a loaded copy does the same.</summary>
    public static void Boil(World world, double every = 6)
    {
        if (world.Life?.Crime is not { } state || Crime.DarkOf(world) != "everyone") return;
        var now = Life.Now(world);
        foreach (var plan in state.Plans)
        {
            if (plan.State == "over" || Crime.Find(world, plan.Who) is { Role: "player" }) continue;
            plan.Doubt = Math.Min(plan.Doubt, 30);
            if (Brooding.GrudgeOf(world, plan.Who, plan.Target) is { } hot) hot.Heat = 95;
        }
        if (world.Clock.Day < 4 || world.Clock.Minute is < 600 or >= 602 || Math.Floor(world.Clock.Day) % every != 0 || Plots.Active(state) || state.Bodies.Count > 0) return;
        state.Calm = 0;
        var grown = world.Agents.Where((agent) => Grown.Is(agent) && !Law.Kept(world, agent.Id)).OrderBy((agent) => Life.Hash(world, agent.Id, "review", Math.Floor(world.Clock.Day))).ToList();
        if (grown.Count < 7) return;
        var doer = grown.FirstOrDefault((agent) => agent.Role != "player" && Autonomy.Full(agent));
        var target = grown.FirstOrDefault((agent) => agent != doer && !Plots.OnlyCarer(world, agent));
        if (doer == null || target == null) return;
        doer.Life!.Traits = new() { Life.Hash(world, doer.Id, "nature", now) < 0.5 ? "hot-headed" : "ambitious", "grudge-holder" };
        Hearth.Core.Tests.Sim.CrimeMotiveTests.Feud(world, doer.Id, target.Id, 20);
        state.Grudges.RemoveAll((row) => row.Who == doer.Id && row.Target == target.Id);
        state.Grudges.Add(new Grudge { Who = doer.Id, Target = target.Id, Kind = "feud", Text = "a long feud", Heat = 95, Since = now, Eased = now });
        Plots.Begin(world, doer, target);
    }

    // ---- everything with words in it

    static readonly Dictionary<Type, PropertyInfo[]> PROPS = new();

    /// <summary>Every string of a card, a panel or a list, with where it stands.</summary>
    public static IEnumerable<(string Where, string Text)> Words(object? thing, string at = "", int deep = 0)
    {
        if (thing == null || deep > 8) yield break;
        if (thing is string text) { if (text.Length > 0) yield return (at, text); yield break; }
        var type = thing.GetType();
        if (type.IsPrimitive || type.IsEnum || type == typeof(decimal) || typeof(Delegate).IsAssignableFrom(type)) yield break;
        if (thing is IDictionary map) { foreach (DictionaryEntry pair in map) foreach (var one in Words(pair.Value, at, deep + 1)) yield return one; yield break; }
        if (thing is IEnumerable list) { foreach (var item in list) foreach (var one in Words(item, at, deep + 1)) yield return one; yield break; }
        if (type.Namespace?.StartsWith("Hearth", StringComparison.Ordinal) != true) yield break;
        if (!PROPS.TryGetValue(type, out var props)) PROPS[type] = props = type.GetProperties(BindingFlags.Public | BindingFlags.Instance).Where((p) => p.GetIndexParameters().Length == 0 && p.Name is not ("EqualityContract" or "Look" or "Extra")).ToArray();
        foreach (var prop in props)
        {
            object? value;
            try { value = prop.GetValue(thing); } catch { continue; }
            foreach (var one in Words(value, at.Length > 0 ? $"{at}.{prop.Name}" : prop.Name, deep + 1)) yield return one;
        }
    }

    /// <summary>The same sentence whoever it is about: them, others, hours and numbers taken out.</summary>
    public static string Shape(World world, IReadOnlyDictionary<string, string> names, string text, string about, string? victim)
    {
        foreach (var (id, name) in names.OrderByDescending((row) => row.Value.Length))
            text = System.Text.RegularExpressions.Regex.Replace(text, $@"\b{System.Text.RegularExpressions.Regex.Escape(name)}\b", id == about ? "<X>" : id == victim ? "<V>" : "<o>");
        text = System.Text.RegularExpressions.Regex.Replace(text, @"(Ash|Birch|Cedar|Maple|Willow|Moss|Orchard|Alder|Hazel|Rowan|Elm)( House)?", "<house>");
        return System.Text.RegularExpressions.Regex.Replace(text, @"\d+([:.]\d+)?", "#");
    }
}

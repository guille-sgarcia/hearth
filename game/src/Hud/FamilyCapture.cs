using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Sim;

namespace Hearth.Hud;

/// <summary>A baby or toddler of the household: how they are, and what would help (a use of the cot; empty when away).</summary>
public sealed record HudLittle(string Id, string Name, string Age, string How, bool Crying, string CotId, string Need, string NeedLabel);

/// <summary>Someone young at home: how school goes, and whether they could be sent off now.</summary>
public sealed record HudPupil(string Id, string Name, string Line, bool CanSend);

/// <summary>Someone in the tree, with everyone around them (<see cref="FamilyTree"/>).</summary>
public sealed record HudKin(string Id, string Name, IReadOnlyList<List<TreeCell>> Rows);

/// <summary>What a partner asked and waits to hear.</summary>
public sealed record HudAsk(string From, string To, bool Adoption, string Text, bool Room);

/// <summary>The family panel's part of the state.</summary>
public sealed record HudFamily
{
    public string Home { get; init; } = "";
    /// <summary>"4 people, 3 beds".</summary>
    public string Beds { get; init; } = "";
    public List<string> Coming { get; init; } = new();
    public List<HudLittle> Little { get; init; } = new();
    public List<HudPupil> Pupils { get; init; } = new();
    public HudAsk? Ask { get; init; }
    public string Span { get; init; } = "normal";
    /// <summary>Everyone in the tree, by id. Built again when anyone in it changes.</summary>
    public IReadOnlyDictionary<string, HudKin> Kin { get; init; } = new Dictionary<string, HudKin>();
}

/// <summary>Families read off the world for the HUD (on the sim's thread).</summary>
public static class FamilyCapture
{
    static (FamilyState Of, string Key, IReadOnlyDictionary<string, HudKin> Kin)? kept;

    public static HudFamily? Of(World world, Agent player)
    {
        if (world.LifeOff || !Family.On(world) || world.Life?.Family is not { } state) return null;
        var home = Households.HouseholdById(world, player.HouseholdId);
        var little = Family.InfantsAt(world, player.HouseholdId).ToList();
        var beds = home == null ? 0 : world.Objects.Count((obj) => obj.ChunkId == home.HomeChunkId && obj.Unreachable != true && ObjectActions.FixtureOf(obj) == "bed");
        var heads = home?.MemberIds.Count ?? 0;
        var bed = little.Count == 0 ? null : Care.CotOf(world, player.HouseholdId);
        var cot = bed?.Id ?? "";
        var first = bed == null ? null : Care.Neediest(world, player.HouseholdId);
        var carer = bed == null ? null : world.Agents.Find(a => a.Action?.ObjectId == cot || a.Action?.Next?.ObjectId == cot);
        return new HudFamily
        {
            Home = home?.Name ?? "",
            Beds = $"{heads} {(heads == 1 ? "person" : "people")}{(little.Count > 0 ? $" and {little.Count} little {(little.Count == 1 ? "one" : "ones")}" : "")}, {beds} {(beds == 1 ? "bed" : "beds")}"
                + (home != null && Lodging.BedRoom(world, home.HomeChunkId) <= 0 ? ", no room for another" : ""),
            Coming = state.Expecting.Where((row) => new[] { row.A, row.B }.Any((id) => world.Agents.Any((agent) => agent.Id == id && agent.HouseholdId == player.HouseholdId))).Select((row) => Coming(world, row)).ToList(),
            Little = little.Select((infant) =>
            {
                var away = Care.Away(world, infant);
                var name = infant.Name.Split(' ')[0];
                var need = away || infant.Asleep || carer != null || infant.Held is { } by && by != player.Id ||
                    bed?.OccupantId is { } at && at != player.Id || first != infant ? "" : Care.NeedOf(infant);
                string how = Care.Word(infant);
                if (away) how = infant.StaysWith == Care.MINDER ? "With the childminder" : $"{(infant.Day == true ? "With" : "Staying with")} {Family.NameOf(world, infant.StaysWith)}";
                else if (carer?.Action is { } use && (infant.Held == carer.Id ||
                    infant.Held == null && infant == first && !little.Any(other => other.Held == carer.Id)))
                {
                    var verb = use.Type == "go" ? "on the way to" : use.Stage != "hold" ? "with" : use.Label switch
                    {
                        Care.FEED => "feeding", Care.CHANGE => "changing", Care.PLAY => "playing with",
                        Care.BED => "settling", Care.COMFORT => "comforting", _ => "with"
                    };
                    how += $"\n{Life.First(carer)} is {verb} {name}";
                }
                else if (infant.Held != null) how += $"\nWith {Family.NameOf(world, infant.Held)}";
                else if (need == "" && !infant.Asleep)
                    how += bed == null ? "\nA cot is needed at home" :
                        first != null && first != infant ? $"\n{first.Name.Split(' ')[0]} needs the cot first" : "\nThe cot is in use";
                return new HudLittle(infant.Id, name, infant.Years < 1 ? "baby" : $"{Math.Floor(infant.Years):0} years old",
                    how, !away && infant.Crying != null, cot, need, Care.LabelOf(need));
            }).ToList(),
            Pupils = world.Agents.Where((agent) => agent.HouseholdId == player.HouseholdId && !Grown.Is(agent)).Select((agent) =>
                new HudPupil(agent.Id, Life.First(agent), Upbringing.Report(world, agent), Upbringing.CanSend(world, agent))).ToList(),
            Ask = state.Ask is { } ask ? new HudAsk(Family.NameOf(world, ask.From), Family.NameOf(world, ask.To), ask.Kind == "adoption",
                $"{Family.NameOf(world, ask.From)} would like {(ask.Kind == "adoption" ? "to adopt a child" : "to have a baby")} with {Family.NameOf(world, ask.To)}.", home == null || Lodging.BedRoom(world, home.HomeChunkId) > 0) : null,
            Span = Lifespan.Of(world),
            Kin = KinOf(world, state),
        };
    }

    static string Coming(World world, Expecting row)
    {
        var days = Math.Max(0, row.Due - Life.Now(world)) / 1440;
        var when = days < 0.5 ? "any hour now" : days < 1.5 ? "in about a day" : $"in {Math.Ceiling(days):0} days";
        return row.Kind == "adoption" ? $"{Family.NameOf(world, row.A)} and {Family.NameOf(world, row.B)} are adopting: a child comes home {when}" : $"{Family.NameOf(world, row.A)} and {Family.NameOf(world, row.B)} are expecting a baby {when}";
    }

    static IReadOnlyDictionary<string, HudKin> KinOf(World world, FamilyState state)
    {
        var couples = world.Life!.Bonds.Where((bond) => bond.Romance is "partners" or "living").Select((bond) => bond.A + bond.B + bond.Romance);
        var key = $"{state.People.Count}|{state.Infants.Count}|{world.Agents.Count}|{world.Life!.Crime?.Bodies.Count}|{Math.Floor(Life.Now(world) / 720)}|{string.Join(",", couples)}|{string.Join(",", state.Infants.Select((infant) => infant.Name))}";
        if (kept is { } last && ReferenceEquals(last.Of, state) && last.Key == key) return last.Kin;
        var kin = state.People.ToDictionary((person) => person.Id, (person) => new HudKin(person.Id, person.Name, FamilyTree.Around(world, person.Id)));
        kept = (state, key, kin);
        return kin;
    }
}

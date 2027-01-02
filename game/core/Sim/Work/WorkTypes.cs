using System.Collections.Generic;
using Hearth.Core.Js;

namespace Hearth.Core.Sim;

/// <summary>How one day at work went: 0..1, and the word for it.</summary>
public sealed class ShiftNote : JsObject
{
    public double Day { get; set; }
    public string Career { get; set; } = "";
    public double Score { get; set; }
}

/// <summary>
/// One person's working life: how today's shift is going, what the boss and the crew think of them, the
/// warnings they are under and the places they have worked. Null until they first hold a job in a game that
/// has the day's costs (<see cref="Careers.On"/>), so older saves and the parity world never carry one.
/// </summary>
public sealed class WorkBook : JsObject
{
    /// <summary>The first day this was kept: a new hand is given a couple of days before a day off counts.</summary>
    public double Since { get; set; }
    /// <summary>The career of the shift being worked, or null between shifts; its day, minutes, and the effort summed over them.</summary>
    public string? At { get; set; }
    public double Day { get; set; }
    public double Minutes { get; set; }
    public double Effort { get; set; }
    /// <summary>The last work day that was settled: worked, taken off or stayed away from.</summary>
    public double Closed { get; set; } = -1;
    /// <summary>What the boss and the crew think, -100..100.</summary>
    public double Boss { get; set; }
    public double Crew { get; set; }
    /// <summary>Rungs above the last one the catalogue has for this career (<see cref="Careers.StepAt"/>).</summary>
    public double Above { get; set; }
    public double? Experience { get; set; }
    /// <summary>0, 1 (warned) or 2 (a last warning).</summary>
    public double Warned { get; set; }
    /// <summary>How they go about it: null (steady), "push", "easy", "help" or "learn".</summary>
    public string? Way { get; set; }
    /// <summary>The day they last asked for a raise, a day off or another job.</summary>
    public double? Asked { get; set; }
    public double? DayOff { get; set; }
    public double? Applied { get; set; }
    /// <summary>How well they are working this minute (<see cref="Careers.EffortNow"/>), taken once a minute.</summary>
    public double? Pace { get; set; }
    /// <summary>What has come up at work and waits for the player (<see cref="WorkMoments"/>), until which sim minute; the day of the last, and what it was.</summary>
    public string? Ask { get; set; }
    public double? AskUntil { get; set; }
    public double? AskDay { get; set; }
    /// <summary>The day the player last had a card about this one's work (optional: older saves have none).</summary>
    public double? Carded { get; set; }
    public string? LastAsk { get; set; }
    /// <summary>The last few that came up, oldest first, so none comes again soon. Null until one has.</summary>
    public List<string>? Asks { get; set; }
    /// <summary>The last days at work, oldest first.</summary>
    public List<ShiftNote> Shifts { get; set; } = new();
    /// <summary>Career → the highest rung held there.</summary>
    public OrderedMap<double> Been { get; set; } = new();
    /// <summary>Marks made outside a job (things sold, repairs), all told.</summary>
    public double? Side { get; set; }
}

/// <summary>Something somebody made and has not sold yet.</summary>
public sealed class Made : JsObject
{
    public string Id { get; set; } = "";
    /// <summary>"painting", "basket", "preserve", "carving" or "story".</summary>
    public string Kind { get; set; } = "";
    public string Label { get; set; } = "";
    public string By { get; set; } = "";
    /// <summary>0..1, from skill, mood and a little luck.</summary>
    public double Quality { get; set; }
    /// <summary>The day it was made; what is picked does not keep.</summary>
    public double Day { get; set; }
}

/// <summary>Something of a neighbour's that wants mending, and what they will pay for it.</summary>
public sealed class Repair : JsObject
{
    public string Id { get; set; } = "";
    public string HomeId { get; set; } = "";
    public string For { get; set; } = "";
    /// <summary>The broken piece itself, where there is one.</summary>
    public string? ObjectId { get; set; }
    public string Label { get; set; } = "";
    public double Marks { get; set; }
    /// <summary>Taken by this person, or null while it is only asked.</summary>
    public string? TakenBy { get; set; }
    public double Until { get; set; }
}

/// <summary>What wears out, what is made and what is asked for on the lane. Null until there is something in it.</summary>
public sealed class WorksState : JsObject
{
    /// <summary>Object id → how worn it is, 0..100.</summary>
    public OrderedMap<double> Worn { get; set; } = new();
    /// <summary>Object id → the day it broke.</summary>
    public OrderedMap<double> Broken { get; set; } = new();
    /// <summary>Household id → "well" or "fine"; plain when it is not here.</summary>
    public OrderedMap<string> Table { get; set; } = new();
    public List<Made> Made { get; set; } = new();
    public List<Repair> Repairs { get; set; } = new();
    /// <summary>Agent id → sittings put into the picture on the go, and how well they went, summed.</summary>
    public OrderedMap<double> Sittings { get; set; } = new();
    public OrderedMap<double> SittingsWent { get; set; } = new();
    /// <summary>"kind" → how much of it the lane has bought lately (it pays less for more); ebbs by the day.</summary>
    public OrderedMap<double> Sold { get; set; } = new();
    /// <summary>"what:who" → the last day it was done (a lesson, the accounts, playing on the green, a basket picked).</summary>
    public OrderedMap<double> Did { get; set; } = new();
    /// <summary>The last day the morning's round was made.</summary>
    public double Day { get; set; } = -1;
    public double Serial { get; set; } = 1;
}

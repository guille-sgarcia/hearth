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
    /// <summary>0, 1 (warned) or 2 (a last warning).</summary>
    public double Warned { get; set; }
    /// <summary>How they go about it: null (steady), "push", "easy", "help" or "learn".</summary>
    public string? Way { get; set; }
    /// <summary>The day they last asked for a raise, a day off or another job.</summary>
    public double? Asked { get; set; }
    public double? DayOff { get; set; }
    public double? Applied { get; set; }
    /// <summary>The last days at work, oldest first.</summary>
    public List<ShiftNote> Shifts { get; set; } = new();
    /// <summary>Career → the highest rung held there.</summary>
    public OrderedMap<double> Been { get; set; } = new();
    /// <summary>Marks made outside a job (things sold, repairs), all told.</summary>
    public double? Side { get; set; }
}

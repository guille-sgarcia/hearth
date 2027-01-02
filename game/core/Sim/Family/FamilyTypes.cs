using System.Collections.Generic;
using Hearth.Core.Js;
using Hearth.Core.Sim.Look;

namespace Hearth.Core.Sim;

// What families add to a save, all of it optional: a world without it gets it on its first life tick.

/// <summary>Someone in the family tree, kept after they are gone.</summary>
public sealed class TreePerson : JsObject
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>Their look's frame ("feminine", "masculine"): the words for them ("daughter", "uncle").</summary>
    public string Frame { get; set; } = "";
    /// <summary>The day they were born on the lane, or null: elsewhere, or before the lane kept count.</summary>
    public double? Born { get; set; }
    /// <summary>The day they turned eighteen here, and the day they came to the lane already grown.</summary>
    public double? Grew { get; set; }
    public double? Came { get; set; }
    /// <summary>The day they died, and how old they were.</summary>
    public double? Died { get; set; }
    public double? Aged { get; set; }
    /// <summary>The age they will live to, where that is not the one their name gives (<see cref="Lifespan.LastYear"/>): somebody who came to the lane old.</summary>
    public double? Until { get; set; }
    /// <summary>The day they left the lane for good, alive.</summary>
    public double? Left { get; set; }
    public List<string> Parents { get; set; } = new();
    public bool? Adopted { get; set; }
    /// <summary>Brothers and sisters whose parents nobody here ever met, and other family (a cousin, somebody's aunt): both ways.</summary>
    public List<string>? Siblings { get; set; }
    public List<string>? Kin { get; set; }
    /// <summary>Whoever they made a home or had a child with, newest last.</summary>
    public List<string>? Partners { get; set; }
}

/// <summary>A child on the way: who for, how, and who has been told.</summary>
public sealed class Expecting : JsObject
{
    /// <summary>The one carrying the baby, or who asked to adopt.</summary>
    public string A { get; set; } = "";
    public string B { get; set; } = "";
    /// <summary>"pregnancy" or "adoption".</summary>
    public string Kind { get; set; } = "pregnancy";
    /// <summary>Absolute sim minutes.</summary>
    public double Since { get; set; }
    public double Due { get; set; }
    public List<string> Told { get; set; } = new();
    /// <summary>The whole lane has heard.</summary>
    public bool? Known { get; set; }
}

/// <summary>A baby or a toddler: cared for, not yet a resident. Becomes one, with the same id, at five.</summary>
public sealed class Infant : JsObject
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string HouseholdId { get; set; } = "";
    public double Years { get; set; }
    /// <summary>0..100, high is good, as the grown-ups' needs are.</summary>
    public double Fed { get; set; } = 80;
    public double Comfort { get; set; } = 80;
    public double Clean { get; set; } = 80;
    public double Rest { get; set; } = 80;
    public bool Asleep { get; set; }
    /// <summary>The sim minute the crying began; null while content.</summary>
    public double? Crying { get; set; }
    /// <summary>Since when one of their needs has been low, asleep or awake; null while none is.</summary>
    public double? Low { get; set; }
    /// <summary>Who saw to them last, and when.</summary>
    public string? Carer { get; set; }
    public double CaredAt { get; set; }
    /// <summary>Who has them in arms now (<see cref="AgentLife.Carry"/> is "baby"), or null: in the cot.</summary>
    public string? Held { get; set; }
    /// <summary>How often lately someone from outside had to step in. Fades.</summary>
    public double Missed { get; set; }
    /// <summary>That was while the player was playing another house.</summary>
    public bool? Elsewhere { get; set; }
    /// <summary>With a relative or a friend for a day, and until when.</summary>
    public string? StaysWith { get; set; }
    public double? StaysUntil { get; set; }
    /// <summary>That is only while everybody at home is at work (<see cref="Minding"/>): they are back as soon as somebody is.</summary>
    public bool? Day { get; set; }
    public Traits Traits { get; set; } = new();
    public LookV2? Look { get; set; }
    /// <summary>What each carer has come to mean to them: it becomes how they feel about them.</summary>
    public OrderedMap<double> Dear { get; set; } = new();
}

/// <summary>"Shall we have a child?", waiting for the player to answer for someone in the household.</summary>
public sealed class ChildAsk : JsObject
{
    public string From { get; set; } = "";
    public string To { get; set; } = "";
    public double Since { get; set; }
    /// <summary>"pregnancy" or "adoption": what was asked for (the player may choose the other).</summary>
    public string Kind { get; set; } = "pregnancy";
}

/// <summary>Something of someone gone, in the hands of someone who loved them.</summary>
public sealed class Keepsake : JsObject
{
    public string From { get; set; } = "";
    public string Holder { get; set; } = "";
    /// <summary>"reading glasses".</summary>
    public string What { get; set; } = "";
    public double Day { get; set; }
}

/// <summary>A gathering held for someone: a birthday or a farewell, by the happening's id.</summary>
public sealed class Occasion : JsObject
{
    public string EventId { get; set; } = "";
    /// <summary>"birthday" or "farewell".</summary>
    public string Kind { get; set; } = "";
    public string About { get; set; } = "";
    public string Name { get; set; } = "";
}

public sealed class FamilyState : JsObject
{
    public List<TreePerson> People { get; set; } = new();
    public List<Expecting> Expecting { get; set; } = new();
    public List<Infant> Infants { get; set; } = new();
    public ChildAsk? Ask { get; set; }
    /// <summary>"a|b" → the sim minute the pair may talk about a child again.</summary>
    public OrderedMap<double> Wait { get; set; } = new();
    /// <summary>"short", "long" or "off"; null is normal (<see cref="Lifespan"/>).</summary>
    public string? Span { get; set; }
    public List<Keepsake> Keepsakes { get; set; } = new();
    public List<Occasion> Occasions { get; set; } = new();
    /// <summary>Household → who is with its little ones on a working day; the last day that was seen to; and who has been told that one was left alone.</summary>
    public Dictionary<string, Minding>? Minding { get; set; }
    public double? MindedDay { get; set; }
    public Dictionary<string, Neglect>? Neglect { get; set; }
    /// <summary>House id → the day it was seen to stand empty.</summary>
    public OrderedMap<double> Empty { get; set; } = new();
    /// <summary>Counts for the tree panel and the tests: born, adopted, died, came, founded.</summary>
    public OrderedMap<double> Counts { get; set; } = new();
}

/// <summary>What growing up has been like so far, kept from five to eighteen and then spent on who they become.</summary>
public sealed class Youth : JsObject
{
    /// <summary>How school is going, 0..100.</summary>
    public double Grade { get; set; } = 50;
    public double SchoolDays { get; set; }
    /// <summary>The day school was last counted, and the day the homework was last done.</summary>
    public double Schooled { get; set; } = -1;
    public double Homework { get; set; } = -1;
    public double HomeworkDays { get; set; }
    /// <summary>The day the lunch from home was last eaten.</summary>
    public double Lunch { get; set; } = -1;
    /// <summary>Homework done with a grown-up beside them.</summary>
    public double Helped { get; set; }
    /// <summary>Good things at home (talks, meals together, help) and hard ones (rows seen, partings).</summary>
    public double Warm { get; set; }
    public double Hard { get; set; }
    public double Played { get; set; }
    /// <summary>What a grown-up taught by doing it beside them: skill → times.</summary>
    public OrderedMap<double> Beside { get; set; } = new();
}

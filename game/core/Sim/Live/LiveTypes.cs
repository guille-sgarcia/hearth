using System.Collections.Generic;
using Hearth.Core.Js;

namespace Hearth.Core.Sim;

// Live mode's saved state (core/Sim/Live). Everything is optional in a save: a conversation without
// a Chat starts one on its next beat, a life without Meals has none on the table.

/// <summary>How one listener took a line: "lands", "flat", "awkward" or "offends".</summary>
public sealed class ChatReaction : JsObject
{
    public string Id { get; set; } = "";
    public string Kind { get; set; } = "flat";
    /// <summary>What they say back, for the bubble ("Ha! Stop it!"); null on old saves (the view words the kind).</summary>
    public string? Say { get; set; }
}

/// <summary>
/// What a conversation is about right now: one beat. Every couple of sim minutes someone in the group
/// raises a topic (<see cref="Topic"/>, said as <see cref="Line"/>) and each of the others reacts.
/// </summary>
public sealed class ChatState : JsObject
{
    /// <summary>"small_talk", "work", "hobby", "weather", "event", "gossip", "memory", "flirt", "deep", "complain", "joke" or "tease".</summary>
    public string Topic { get; set; } = "";
    public string SpeakerId { get; set; } = "";
    /// <summary>Who the line is mostly for (the rest of a group overhear it).</summary>
    public string ToId { get; set; } = "";
    /// <summary>The line as the bubble shows it: "Did you hear about Hugo?"</summary>
    public string Line { get; set; } = "";
    /// <summary>A third person the line is about (gossip), or a memory's id (shared memories).</summary>
    public string? About { get; set; }
    /// <summary>The speaker's own memory the line draws on (gossip, shared memories): always one they hold.</summary>
    public string? MemoryId { get; set; }
    public List<ChatReaction> Reactions { get; set; } = new();
    /// <summary>The absolute sim minute (day * 1440 + minute) this beat was said, and when the next one comes.</summary>
    public double At { get; set; }
    public double Next { get; set; }
    /// <summary>Beats said so far.</summary>
    public double Beats { get; set; }
    /// <summary>Topics raised so far in this conversation, oldest first (the last few are not raised again).</summary>
    public List<string> Used { get; set; } = new();
    /// <summary>A topic the player picked for the played person to raise next, and who asked.</summary>
    public string? Asked { get; set; }
    public string? AskedBy { get; set; }
    public string? AskedTo { get; set; }
    /// <summary>Beats in a row that fell flat or worse: a dull talk breaks up sooner.</summary>
    public double Dull { get; set; }
}

/// <summary>A meal cooked for a household, waiting to be eaten: who cooked it, how well, how much is left.</summary>
public sealed class SharedMeal : JsObject
{
    public string HouseholdId { get; set; } = "";
    public string CookId { get; set; } = "";
    /// <summary>"Stew", "Roast vegetables"...</summary>
    public string Dish { get; set; } = "";
    /// <summary>0..1: burnt below 0.25, decent, good from 0.55, superb from 0.82.</summary>
    public double Quality { get; set; }
    public double Servings { get; set; }
    /// <summary>The absolute sim minute it goes cold and is cleared.</summary>
    public double Until { get; set; }
    /// <summary>Who has eaten from it.</summary>
    public List<string> Ate { get; set; } = new();
    /// <summary>Gone cold and put away in the larder: still the cook's meal for whoever eats it later (null: still warm).</summary>
    public bool? Leftover { get; set; }
}

using System;
using System.Linq;

namespace Hearth.Core.Sim;

/// <summary>
/// How somebody speaks when a story quotes them: by their age first and then by their nature. A child asks and overdoes
/// it, somebody of fifteen gives nothing away, the old and curt leave words out, the keen have a plan, the shy begin
/// again. Whoever is none of these speaks plainly.
/// </summary>
public static class Voice
{
    public static string Of(Agent agent)
    {
        double Axis(double? trait) => Needs.TraitAxis(trait, 0.5);
        var years = Aging.YearsOf(agent);
        if (years < 13) return "child";
        if (years < 18) return "teen";
        var (soc, dil, fun) = (Axis(agent.Traits.Sociability), Axis(agent.Traits.Diligence), Axis(agent.Traits.Playfulness));
        // (What they are known for comes before what can be worked out.)
        bool Is(string id) => agent.Life?.Traits?.Contains(id) == true;
        if (years < 58 && Is("anxious")) return "shy";
        if (years < 58 && Is("ambitious")) return "keen";
        if (years >= 58) return soc < 0.5 || Is("hot-headed") || Is("loner") ? "gruff" : "old";
        if (soc < 0.32) return "shy";
        if (fun > 0.68) return "wag";
        return dil > 0.64 && years < 46 ? "keen" : "plain";
    }

    /// <summary>What they say: the line for their voice, or the nearest there is to it, or the plain one.</summary>
    public static string Say(Agent? agent, string plain, params (string Voice, string Line)[] lines)
    {
        if (agent == null) return plain;
        var voice = Of(agent);
        foreach (var one in voice switch { "teen" => new[] { "teen", "child" }, "gruff" => new[] { "gruff", "old" }, "old" => new[] { "old", "gruff" }, _ => new[] { voice } })
            if (lines.FirstOrDefault((row) => row.Voice == one).Line is { } line) return line;
        return plain;
    }
}

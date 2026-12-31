using System.Collections.Generic;
using System.Text.Json;
using Hearth.Core.Sim;
using CoreLook = Hearth.Core.Sim.Appearance;
using DrawnLook = Hearth.People.LookData.Appearance;

namespace Hearth.People;

/// <summary>
/// The look a resident's figure is cut for, and so the name it is kept under (<see cref="FigureCache"/>): what they wear and how they are made, whose
/// face it is, and the stage and years they are drawn at (<see cref="LifeStages.Drawn"/>, "adult:28", not "adult"). There is this one way to it: the
/// view asks it with what the sim tells it of someone, and whoever cuts the first residents ahead of time with the resident.
/// </summary>
public static class ResidentLook
{
    public static DrawnLook Of(Agent agent) => Of(agent.Appearance, agent.Id, LifeStages.Drawn(agent));

    public static DrawnLook Of(CoreLook look, string? id, string? drawnStage)
    {
        var render = look.ToRender();
        var flat = new Dictionary<string, object>();
        foreach (var key in render.Keys) flat[key] = render[key];
        return Individual.Known(DrawnLook.FromJson(JsonSerializer.Serialize(flat)), id, drawnStage);
    }
}

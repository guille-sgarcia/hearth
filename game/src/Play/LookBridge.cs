using System.Collections.Generic;
using System.Text.Json;
using CoreLook = Hearth.Core.Sim.Appearance;
using DrawnLook = Hearth.People.LookData.Appearance;

namespace Hearth.Play;

/// <summary>
/// The sim's look (<c>Hearth.Core.Sim.Appearance</c>, the flat render look) as the figure reads it
/// (<c>People.LookData.Appearance</c>). Both carry the TypeScript names, so the render map goes across
/// key for key: the v1 fields land on the properties, the render extras on <c>Extra</c>.
/// </summary>
public static class LookBridge
{
    /// <summary>The life stage each resident was last drawn at, so the creator shows them at it too.</summary>
    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> Stages = new();

    /// <param name="id">Whose look it is: the town's first residents have faces of their own (<see cref="Hearth.People.Individual.Known"/>).</param>
    /// <param name="stage">Their life stage, when it is known: skin and flesh show an adult's and an elder's years.</param>
    public static DrawnLook ToDrawn(CoreLook look, string? id = null, string? stage = null)
    {
        if (id is not null) { if (stage is not null) Stages[id] = stage; else Stages.TryGetValue(id, out stage); }
        var render = look.ToRender();
        var flat = new Dictionary<string, object>();
        foreach (var key in render.Keys) flat[key] = render[key];
        return Hearth.People.Individual.Known(DrawnLook.FromJson(JsonSerializer.Serialize(flat)), id, stage);
    }

    /// <summary>Text that changes whenever anything the figure is built from changes.</summary>
    public static string KeyOf(CoreLook look)
    {
        var render = look.ToRender();
        var flat = new Dictionary<string, object>();
        foreach (var key in render.Keys) flat[key] = render[key];
        return JsonSerializer.Serialize(flat);
    }
}

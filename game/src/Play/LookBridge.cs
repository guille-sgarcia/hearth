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
    public static DrawnLook ToDrawn(CoreLook look)
    {
        var render = look.ToRender();
        var flat = new Dictionary<string, object>();
        foreach (var key in render.Keys) flat[key] = render[key];
        return DrawnLook.FromJson(JsonSerializer.Serialize(flat));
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

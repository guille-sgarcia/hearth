using System.Collections.Generic;
using System.Text.Json;

namespace Hearth.Core.Sim.Look;

/// <summary>
/// What each small child is drawn in: their own look at their age, dressed. A child is not known by a name and a year only: another saved day has
/// someone else under the same ones, and one here may be dressed anew. So what is kept is kept by the look itself, all that a figure is made from;
/// the same object is given back for as long as that is the same, for whoever draws it sees a new look by a new object.
/// </summary>
public sealed class LittleLooks
{
    /// <summary>How many times it is asked before the look is read through again, though it is the same object (somebody may have changed it in place).</summary>
    public const int Every = 30;

    sealed class Kept { public required LookV2 From; public double Years; public required string Key; public required Appearance Look; public int Asked; }
    readonly Dictionary<string, Kept> _kept = new();

    /// <param name="years">Whole years: they grow by the year.</param>
    public Appearance Of(string id, LookV2 look, double years)
    {
        if (_kept.TryGetValue(id, out var had) && ReferenceEquals(had.From, look) && had.Years == years && ++had.Asked < Every) return had.Look;
        var drawn = YoungLook.Apply(LookProject.WornLook(look, new Wearing { Occasion = "everyday", Outfit = look.Outfits["everyday"][0].Id }, LookData.CATALOGUE), years);
        var key = JsonSerializer.Serialize(drawn.ToRender());
        // (Asked again and the same: the look there is stays, or it would be cut again every half second.)
        if (had != null && had.Key == key) { (had.From, had.Years, had.Asked) = (look, years, 0); return had.Look; }
        _kept[id] = new Kept { From = look, Years = years, Key = key, Look = drawn };
        return drawn;
    }

    /// <summary>Whoever is not here any more is let go of.</summary>
    public void Forget(string id) => _kept.Remove(id);
}

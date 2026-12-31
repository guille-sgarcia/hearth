using System;
using System.Collections.Generic;
using System.Linq;

namespace Hearth.Core.Building;

/// <summary>
/// A world revision need not change every lot. Match by place and by the saved drawing,
/// including finishes, even if a load has replaced or reordered the models.
/// </summary>
public sealed class BuildingViews<T> where T : class
{
    readonly Dictionary<string, (T View, string Drawing, bool Bath)> _lots = new();
    // The play loop iterates this array directly every frame.
    public T[] Views { get; private set; } = Array.Empty<T>();

    public void Sync(IReadOnlyList<HouseholdModel> models, bool ashBath, Func<T> create,
        Action<T, HouseholdModel> rebuild, Action<T> remove)
    {
        bool changed = false;
        foreach (var place in _lots.Keys.Where(id => !models.Any(m => m.ResidencePlaceId == id)).ToArray())
        {
            remove(_lots[place].View);
            _lots.Remove(place);
            changed = true;
        }
        foreach (var model in models)
        {
            var place = model.ResidencePlaceId;
            var drawing = BuildingIndex.SerializeBuilding(model);
            var bath = model.AdoptedStructureId == AshBath.HOUSE && ashBath;
            if (_lots.TryGetValue(place, out var current) && current.Drawing == drawing && current.Bath == bath) continue;
            changed |= current.View == null;
            var view = current.View ?? create();
            rebuild(view, model);
            _lots[place] = (view, drawing, bath);
        }
        if (changed) Views = _lots.Values.Select(pair => pair.View).ToArray();
    }
}

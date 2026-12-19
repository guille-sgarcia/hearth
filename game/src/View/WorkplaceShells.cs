using System.Collections.Generic;
using Godot;
using Hearth.Core.Sim;

namespace Hearth.View;

/// <summary>
/// The workplaces the baked lane stops short of: the clinic and the reading room stand past the print shop
/// (x 117 to 132), beyond <c>cinder-lane.glb</c>. Each is a Sculta-authored shell
/// (<c>art/sculta/*.sculta</c> to <c>public/models/shells/*.glb</c>, copied by <c>tools/sync-models.sh</c>),
/// 6.4 by 5.4 m round its centre with the door on its street side, so it goes on the sim's
/// <see cref="WorkSite"/> centre as it is.
/// </summary>
public static class WorkplaceShells
{
    /// <summary>The sites drawn from a shell rather than the baked lane.</summary>
    public static readonly IReadOnlyList<string> Sites = new[] { "clinic", "reading-room" };

    public static string PathOf(string siteId) => $"res://models/shells/{siteId}.glb";

    /// <summary>Where a site's shell stands: the centre of its plan, on the street's ground.</summary>
    public static Vector3 PlaceOf(WorkSite site) =>
        new((float)((site.MinX + site.MaxX) / 2), 0, (float)((site.MinZ + site.MaxZ) / 2));

    /// <summary>Stands every shell that was synced under <paramref name="parent"/>; returns how many.</summary>
    public static int Place(Node3D parent)
    {
        var placed = 0;
        foreach (var id in Sites)
        {
            var site = Workplaces.WorkSiteById(id);
            var path = PathOf(id);
            if (site == null || !ResourceLoader.Exists(path))
            {
                GD.PushWarning($"WorkplaceShells: no {path}; run tools/sync-models.sh");
                continue;
            }
            var shell = GD.Load<PackedScene>(path).Instantiate<Node3D>();
            shell.Name = $"Shell_{id}";
            shell.Position = PlaceOf(site);
            parent.AddChild(shell);
            placed += 1;
        }
        return placed;
    }
}

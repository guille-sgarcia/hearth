using System;
using System.Linq;
using Hearth.Core.Building;

namespace Hearth.Core.Sim;

/// <summary>A flat-pack cottage. Salvage and sale use the bundle prices actually paid.</summary>
public static class StarterHome
{
    public const int Price = 28;
    public static bool Available(HouseholdModel model) => HomePlots.Find(model.AdoptedStructureId) != null &&
        model.Walls.Count == 0 && model.Furniture.Count == 0 && model.Stairs.Count == 0 &&
        model.Roofs.Count == 0 && (model.Floors?.Count ?? 0) == 0;

    public static BuildingResult<HouseholdModel> Build(HouseholdModel plot)
    {
        if (!Available(plot)) return Model.Fail("plot", "Start with a clear plot");
        var site = HomePlots.Find(plot.AdoptedStructureId)!;
        var x = (site.MinX + site.MaxX) / 2;
        var result = Validate.TryAddRoom(plot, "cottage", new(x - 3.5, -21.5), new(x + 3.5, -14.5));
        if (!result.Ok) return result;
        foreach (var wall in result.Value.Walls)
        {
            wall.Paid = 1;
            wall.Interior = "reed";
            wall.Exterior = "clapboard";
        }
        // One continuous roof over the footprint before the bathroom partitions split it.
        var shell = Stories.CoverClosedRooms(result.Value);
        if (shell.Roofs.Count == 0) return Model.Fail("roof", "The cottage needs a roof");
        var roof = shell.Roofs[0];
        // The two porch windows come with the shell. Keep the full removable
        // chimney charge on the roof so taking it off and putting it back balances.
        roof.Paid = Cost.MARKS.chimney;
        roof.Covering = "slate";
        roof.Color = "slate-dark";
        roof.Chimney = true;
        result = Model.Ok(shell);
        var corner = new Vec2(x + .75, -18.6);
        foreach (var (id, end) in new[] { ("bath", new Vec2(x + 3.5, -18.6)), ("partition", new Vec2(x + .75, -21.5)) })
        {
            result = Validate.TryAddWall(result.Value, new WallSegment
            {
                Id = id, A = corner, B = end, Height = 2.4, Thickness = .2, Interior = "delft", Paid = 1,
            });
            if (!result.Ok) return result;
        }
        foreach (var (id, wall, design, center) in new[]
        {
            ("entry", "cottage-north", "door-orchard", 3.5), ("privacy", "bath", "door-linen", 1.25),
            ("front-left", "cottage-north", "window-porch", 1.35), ("front-right", "cottage-north", "window-porch", 5.65),
            ("side", "cottage-west", "window-garden", 2.6), ("back", "cottage-south", "window-porch", 2.2),
            ("bath-window", "cottage-east", "window-lookout", 1.55),
        })
        {
            var opening = Joinery.Card(design).Make(id, wall, center) with { Paid = id is "front-left" or "front-right" ? 0 : 1 };
            if (id == "privacy") (opening.Along, opening.Width) = (center - .6, 1.2);
            result = Validate.TryAddOpening(result.Value, opening);
            if (!result.Ok) return result;
        }
        foreach (var (id, item, dx, z, paid) in new[]
        {
            ("first", "city-bed", -2.6, -20.1, 1), ("second", "city-bed", -.85, -20.1, 1),
            ("cold", "fridge", 2.85, -16.9, 2), ("wc", "toilet", 2.86, -20.74, 2), ("wash", "sink", 1.61, -20.93, 1),
            ("dining", "table", -2.35, -16.25, 1), ("chair", "seat", -2.35, -17.1, 1),
            ("lamp", "floor-lamp", -3, -15.13, 1), ("bath-light", "floor-lamp", 1.16, -19.14, 1),
            ("mat", "rug", -.48, -17.32, 1),
        })
        {
            var entry = Catalog.ShelfEntry(item)!;
            result = Validate.TryAddFurniture(result.Value, new FurniturePiece
            {
                Id = id, Kind = entry.Kind!, Catalog = entry.Catalog, Footprint = entry.Footprint!,
                Position = new(x + dx, z), Paid = paid,
            });
            if (!result.Ok) return result;
        }
        var model = result.Value;
        foreach (var room in Rooms.DeriveRooms(model))
            model.FloorFinishes[room.Id] = Geom.PointInPolygon(new(x + 2, -20), room.Polygon) ? "sea" : "parquet";
        return HomePlots.Missing(model) is { } issue ? Model.Fail("home", issue) : Model.Ok(model);
    }
}

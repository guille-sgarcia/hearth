using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Building;
using Hearth.Core.Js;

namespace Hearth.Core.Sim;

// The houses of a lane of other people, on its first morning: the same plans, with a bed for each who lives there, a lamp in
// every room, and colours, pictures and a pastime of their own. A house nobody lives in stays as bare as it was.
internal sealed partial class LaneInteriors
{
    /// <summary>
    /// Where the beds go beyond those the plan has, in the order they are filled, then the cot and a corner for toys: metres from the shell's corner, and the turn. Worked out with
    /// build mode's own rules (<see cref="Furnish.FreePlace"/>), all of them standing at once, and kept here: looking for them takes most of a second.
    /// </summary>
    sealed record Places((double X, double Z, double Turn, double Story)[] Beds, (double X, double Z, double Turn, double Story) Cot, (double X, double Z, double Turn, double Story) Toys);

    static readonly Dictionary<string, (int Has, Places At)> PLACES = new()
    {
        ["ash-house"] = (2, new(new (double, double, double, double)[] { (7.48, 8.91, Up, 0), (1.48, 8.91, Up, 0), (0.78, 1.1, 0, 0), (2, 2.5, 0, 0), (0.78, 1.1, 0, 1), (6.1, 0.78, Right, 1) }, (10.84, 0.54, 0, 0), (8.33, 9.63, Up, 0))),
        ["birch-house"] = (2, new(new (double, double, double, double)[] { (7.33, 1.1, 0, 0), (9.91, 0.78, Left, 0), (1.1, 3.73, Right, 0), (4.5, 3, 0, 0), (6.5, 3, 0, 0) }, (7.41, 8.46, Up, 0), (8.22, 0.37, 0, 0))),
        ["cedar-house"] = (1, new(new (double, double, double, double)[] { (6.83, 1.1, 0, 0), (8.91, 1.78, Left, 0), (4, 3, 0, 0), (4, 4.5, Right, 0), (5, 6.5, Right, 0), (6, 4, 0, 0) }, (2.33, 0.54, 0, 0), (3.42, 0.37, 0, 0))),
        ["maple-house"] = (1, new(new (double, double, double, double)[] { (5.97, 3.03, Left, 0), (10.34, 1.1, 0, 0), (10.48, 3.73, Up, 0), (10.91, 5.6, Left, 0), (10.91, 7.85, Left, 0), (4.18, 10.91, Up, 0), (2.93, 10.91, Up, 0) }, (6.52, 0.83, Left, 0), (5.17, 0.37, 0, 0))),
        ["moss-house"] = (1, new(new (double, double, double, double)[] { (6.56, 1.53, Right, 0), (8.24, 1.1, 0, 0), (8.91, 2.78, Left, 0), (8.65, 8.79, 0, 0), (1.1, 6.48, Right, 0), (1.1, 5.23, Right, 0), (2.5, 1.5, Right, 0) }, (3.83, 0.54, 0, 0), (4.92, 0.37, 0, 0))),
        ["orchard-house"] = (1, new(new (double, double, double, double)[] { (10.91, 1.53, Left, 0), (10.48, 3.79, Up, 0), (8.1, 1.61, Right, 0), (4.03, 1.1, 0, 0), (5.28, 1.1, 0, 0), (1.1, 5.73, Right, 0), (2.5, 8.5, Right, 0) }, (10.08, 0.54, 0, 0), (1.17, 0.37, 0, 0))),
        ["willow-house"] = (1, new(new (double, double, double, double)[] { (5.47, 2.28, Left, 0), (7.66, 1.53, Right, 0), (9.34, 1.1, 0, 0), (9.91, 2.78, Left, 0), (9.91, 4.03, Left, 0), (8.86, 9.39, 0, 0), (1.1, 7.2, Right, 0) }, (5.08, 0.54, 0, 0), (6.19, 0.42, Left, 0))),
    };

    /// <summary>How many the house sleeps once it is fitted out for them.</summary>
    internal static int Sleeps(string house) => PLACES.TryGetValue(house, out var row) ? row.Has + row.At.Beds.Length : 0;

    /// <summary>Fit out every house somebody lives in. A new game's own, once everybody is there and before anything has happened; free, and nobody's news.</summary>
    internal static void Live(World world)
    {
        var colours = PALETTES.OrderBy((one) => Life.Hash(world, one.Main + one.Cover, "palette")).ToList();
        var turn = 0;
        foreach (var home in world.Households.Where((one) => one.MemberIds.Count > 0 && PLACES.ContainsKey(one.HomeChunkId)).OrderBy((one) => one.HomeChunkId, StringComparer.Ordinal))
        {
            var people = world.Agents.Where((agent) => agent.HouseholdId == home.Id).ToList();
            Furnish.Bare(world, home.HomeChunkId);
            world.Buildings.Remove(home.HomeChunkId);
            var shell = BuildLife.ShellFor(world, home.Id, home.HomeChunkId);
            var plan = new LaneInteriors(shell);
            plan.Draw();
            plan.Sofa();
            plan.Own(world, home, people);
            plan.Beds(people.Count, Family.InfantsAt(world, home.Id).Any());
            var own = PaletteOf(home.HomeChunkId);
            plan.FinishRooms(colours[turn++ % colours.Count] with { WindowX = own.WindowX, BackWindow = own.BackWindow });
            plan.Covers(world, people);
            plan.Lights();
            world.Buildings[home.HomeChunkId] = shell;
        }
        world.BuildRevision++;
        BuildLife.PublishHousehold(world);
        // (They stood about in a bare house: walls and pieces have come where some of them were.)
        foreach (var home in world.Households) if (world.Buildings.ContainsKey(home.HomeChunkId)) Casting.Stand(world, home);
    }

    void Draw()
    {
        switch (site.Id)
        {
            case "ash-house": Ash(); Loft(); break;
            case "birch-house": Birch(); break;
            case "cedar-house": Cedar(); break;
            case "maple-house": Maple(); break;
            case "willow-house": Willow(); break;
            case "moss-house": Moss(); break;
            case "orchard-house": Orchard(); break;
            default: throw new ArgumentException(site.Id);
        }
        story = 0;
    }

    void Take(Func<FurniturePiece, bool> which) => model.Furniture.RemoveAll((piece) => which(piece));

    /// <summary>Two of the plans were drawn for one person, with an armchair and no sofa.</summary>
    void Sofa()
    {
        if (site.Id == "cedar-house")
        {
            Take((piece) => piece.Builtin == "cedar-armchair" || piece.Catalog == "living/side-table");
            Put("loveseat", 9.42, 3.2, Left);
        }
        if (site.Id == "moss-house")
        {
            Take((piece) => piece.Builtin == "moss-armchair");
            Put("loveseat", 1.86, 8.62);
        }
    }

    static readonly string[][] PICTURES = { new[] { "picture-garden", "picture-tides", "picture-stones" }, new[] { "picture-tides", "picture-stones" }, new[] { "picture-stones" } };
    static readonly string[] ON_A_TABLE = { "books-stack", "vase-flowers", "room-decor-photo-frame", "room-study-globe", "room-kitchen-fruit-bowl", "room-decor-vase", "jars" };
    static readonly Dictionary<string, string> PASTIME = new() { ["painting"] = "easel", ["music"] = "guitar", ["logic"] = "chess-table", ["writing"] = "books-stack" };

    /// <summary>What makes it these people's: other pictures and small things in the same places, and something to do that is what one of them is best at.</summary>
    void Own(World world, Household home, List<Agent> people)
    {
        double Of(string what) => Life.Hash(world, home.Id + site.Id, what);
        T One<T>(IReadOnlyList<T> list, string what) => list[Math.Min(list.Count - 1, (int)(Of(what) * list.Count))];
        var best = people.SelectMany((agent) => PASTIME.Keys.Select((skill) => (Skill: skill, Points: Skills.Points(agent, skill)))).OrderByDescending((row) => row.Points).ThenBy((row) => row.Skill, StringComparer.Ordinal).First();
        for (var i = 0; i < model.Furniture.Count; i++)
        {
            var piece = model.Furniture[i];
            if (piece.Builtin != null || piece.Catalog == null) continue;
            var id = Shelf(piece.Catalog);
            if (id == null) continue;
            string? other = null;
            if (PICTURES.FirstOrDefault((row) => row[0] == id) is { } pictures) other = One(pictures, piece.Id);
            else if (ON_A_TABLE.Contains(id)) other = One(ON_A_TABLE, piece.Id);
            else if (id is "easel" or "telescope" or "chess-table")
            {
                // (Only what is no bigger than what stood there.)
                var fits = id switch { "easel" => new[] { "easel", "telescope", "guitar", "chess-table" }, "chess-table" => new[] { "chess-table", "telescope", "guitar" }, _ => new[] { "telescope", "guitar" } };
                other = best.Points >= 12 && fits.Contains(PASTIME[best.Skill]) ? PASTIME[best.Skill] : One(fits, "pastime");
            }
            else if (id == "plant-palm" && Of(piece.Id) < 0.4) other = "plant-snake";
            else if (id == "vase-tall" && Of(piece.Id) < 0.5) other = "plant-snake";
            if (other == null || other == id || Catalog.ShelfEntry(other) is not { } entry) continue;
            model.Furniture[i] = piece with { Id = $"home-own-{i}-{other}", Kind = entry.Kind!, Catalog = entry.Catalog, Footprint = entry.Footprint! };
        }
        if (people.Any((agent) => Aging.YearsOf(agent) < 13) || Family.InfantsAt(world, home.Id).Any())
        {
            var at = PLACES[site.Id].At.Toys;
            story = at.Story;
            Put("toy-blocks", at.X, at.Z, at.Turn);
            story = 0;
        }
    }

    static readonly Dictionary<string, string> SHELF = new[] { "picture-garden", "picture-tides", "picture-stones", "easel", "telescope", "chess-table", "plant-palm", "vase-tall" }.Concat(ON_A_TABLE).ToDictionary((id) => Catalog.ShelfEntry(id)!.Catalog!, (id) => id);
    static string? Shelf(string catalog) => SHELF.GetValueOrDefault(catalog);

    /// <summary>A bed for each of them, and a cot where there is a little one: placed as pieces, as a newcomer's is.</summary>
    void Beds(int people, bool little)
    {
        var (has, at) = PLACES[site.Id];
        void Set(string kind, int n, string piece, string catalog, Footprint size, (double X, double Z, double Turn, double Story) spot) => model.Furniture.Add(new FurniturePiece
        {
            Id = $"newcomer-{kind}-{n}", Kind = piece, Catalog = catalog, Footprint = size, Position = At(spot.X, spot.Z), Rotation = spot.Turn, Story = spot.Story, Paid = 0,
        });
        if (little) Set("cot", 1, "prop", "bedroom/cot", new Footprint(1.26, 0.74), at.Cot);
        for (var i = 0; i < Math.Min(people - has, at.Beds.Length); i++) Set("bed", i + 1, "bed", "bed", new Footprint(1.15, 1.85), at.Beds[i]);
    }

    static readonly string[] COVERS = { "navy", "mustard", "rust", "sage", "berry", "cloth", "linen" };

    /// <summary>Each bed has the cover of whoever sleeps in it.</summary>
    void Covers(World world, List<Agent> people)
    {
        var beds = model.Furniture.Where((piece) => piece.Kind == "bed").ToList();
        // (Each its own, as far as there are covers to go round.)
        var cloths = COVERS.Where((cover) => Swatches.Has(cover) && cover != beds[0].Finish).OrderBy((cover) => Life.Hash(world, people[0].Id + cover, "cover")).ToList();
        for (var i = 1; i < beds.Count; i++)
        {
            JsJson.AddKey(beds[i], "finish");
            beds[i].Finish = cloths[(i - 1) % cloths.Count];
        }
    }

    /// <summary>A room with no lamp in it has one overhead.</summary>
    void Lights()
    {
        foreach (var level in Rooms.StoriesOf(model).ToList())
            foreach (var room in Rooms.DeriveRooms(model, level))
            {
                if (model.Furniture.Any((piece) => (piece.Story ?? 0) == level && BuildLife.FixtureOfPiece(piece) == "lamp" && Geom.PointInPolygon(piece.Position, room.Polygon))) continue;
                var (x, z) = (room.Polygon.Average((p) => p.X), room.Polygon.Average((p) => p.Z));
                if (!Geom.PointInPolygon(new Vec2(x, z), room.Polygon)) continue;
                story = level;
                Put("room-decor-ceiling-light", x - site.MinX, z - site.MinZ);
                story = 0;
            }
    }

    /// <summary>Colours that go together, one set to a house and no two alike on a lane.</summary>
    static readonly Palette[] PALETTES =
    {
        new("mist", "sage", "parquet", "diamond", "navy", "cloth", "linen", 0), new("linen", "panel", "ash", "checker", "mustard", "navy", "cloth", 0),
        new("sage", "linen", "walnut", "terracotta", "cloth", "rust", "linen", 0), new("peach", "mist", "parquet", "slate", "navy", "linen", "cloth", 0),
        new("paper", "reed", "ash", "sea", "rust", "cloth", "linen", 0), new("reed", "milk", "walnut", "diamond", "linen", "mustard", "mustard", 0),
        new("stripe", "sage", "parquet", "sea", "cloth", "navy", "navy", 0),
    };
}

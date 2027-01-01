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
    /// Where the beds go beyond those the plan has, in the order they are filled, then the cot, a corner for toys and the middle of the table: metres from the shell's corner, and the turn. Worked out with
    /// build mode's own rules, all of them standing at once, and by those of anybody who has furnished a house (HousePlanTests): heads to a wall, nobody by the stove,
    /// room between a bed and the next and the sofa, near where the first bed is. Kept here, as looking for them takes seconds.
    /// </summary>
    sealed record Places((double X, double Z, double Turn, double Story)[] Beds, (double X, double Z, double Turn, double Story) Cot, (double X, double Z, double Turn, double Story) Toys, (double X, double Z, double Turn) Table);

    static readonly Dictionary<string, (int Has, Places At)> PLACES = new()
    {
        ["ash-house"] = (2, new(new (double, double, double, double)[] { (3.94, 1.1, 0, 1), (5.7, 1.1, 0, 1), (7.26, 1.1, 0, 1), (1.1, 5.47, Right, 1), (6.1, 3.41, Right, 1), (1.1, 1.46, Right, 0) }, (2.07, 0.54, 0, 1), (0.37, 1.36, Right, 1), (6.4, 7.2, 0))),
        ["birch-house"] = (2, new(new (double, double, double, double)[] { (7.07, 7.91, Up, 0), (1.29, 3.91, Up, 0), (7.31, 3.91, Up, 0), (9.91, 0.7, Left, 0) }, (8.62, 4.46, Up, 0), (5.6, 5.37, 0, 0), (4.2, 2.95, Right))),
        ["cedar-house"] = (1, new(new (double, double, double, double)[] { (7.43, 6.91, Up, 0), (6, 6.91, Up, 0), (4.62, 6.91, Up, 0) }, (3.52, 7.18, Right, 0), (7.98, 5.13, 0, 0), (4.2, 2.55, 0))),
        ["maple-house"] = (1, new(new (double, double, double, double)[] { (8.15, 2.15, Right, 0), (10.91, 0.7, Left, 0), (10.91, 5.52, Left, 0), (4.26, 10.91, Up, 0), (1.1, 10.95, Right, 0) }, (7.6, 3.7, Right, 0), (9.62, 4.45, Up, 0), (3.6, 3.2, 0))),
        ["moss-house"] = (1, new(new (double, double, double, double)[] { (8.44, 1.1, 0, 0), (6.56, 1.46, Right, 0), (8.91, 8.39, Left, 0), (6.55, 9.91, Up, 0), (1.1, 6.23, Right, 0) }, (4.59, 0.54, 0, 0), (9.63, 2.86, Left, 0), (3.4, 3.4, 0))),
        ["orchard-house"] = (1, new(new (double, double, double, double)[] { (8.1, 2.15, Right, 0), (10.7, 1.1, 0, 0), (5.62, 1.1, 0, 0), (10.91, 9.04, Left, 0), (1.1, 5.39, Right, 0) }, (7.54, 3.77, Right, 0), (9.74, 0.37, 0, 0), (3.8, 3.6, 0))),
        ["willow-house"] = (1, new(new (double, double, double, double)[] { (9.06, 1.1, 0, 0), (5.86, 1.1, 0, 0), (9.02, 9.39, 0, 0), (1.1, 6.39, Right, 0), (1.1, 7.95, Right, 0), (3.76, 10.91, Up, 0) }, (10.46, 3.27, Left, 0), (6.93, 2.62, Right, 0), (3.4, 3.4, 0))),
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
            plan.Living(people.Count);
            plan.Table(people.Count);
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

    /// <summary>
    /// A place to sit in: a sofa where the plan, drawn for one person, has an armchair; and sofa, chairs, rug and what they are turned to close together on the floor, as
    /// the table and its rug are, and not each along its own wall.
    /// </summary>
    void Living(int people)
    {
        // (To where it is wanted, by what it is.)
        void Set(string catalog, double x, double z, double turn = 0) { foreach (var piece in model.Furniture) if (piece.Builtin == null && piece.Catalog == catalog) (piece.Position, piece.Rotation) = (At(x, z), turn); }
        switch (site.Id)
        {
            case "cedar-house":
                Take((piece) => piece.Builtin is "cedar-armchair" or "cedar-bench" || piece.Catalog is "living/side-table" or "home/rug-round" or "home/lamp-plain" or "home/plant-snake");
                // A wall before the beds, and two ways through: to them, and to the cot and the bathroom.
                Wall(4.3, 4.76, 6.2, 4.76);
                // (Out of the way to the palm.)
                Put("plant-snake", 7, 0.5);
                Put("loveseat", 9.42, 2.2, Left);
                Move("cedar-stereo", 7.1, 2.2);
                Put("rug-round", 8.2, 2.2);
                Put("lamp-plain", 9.45, 3.5);
                // (The bathroom door half a metre up, clear of the cot.)
                model.Openings.Single((one) => one.Id.StartsWith("interior-", StringComparison.Ordinal) && one.Kind == "door").Along = 0.25;
                // Behind the low wall they sleep, side by side with their heads to the back of the house.
                Take((piece) => piece.Catalog is "bedroom/nightstand" or "bedroom/bedside-lamp" or "bedroom/dresser" or "decor/laundry-basket");
                Move("cedar-bed", 9.28, 6.88);
                Put("nightstand", 8.38, 7.6, Up);
                Put("room-decor-ceiling-light", 7.4, 6.3);
                Put("dresser", 8.35, 4.33, Up);
                break;
            case "willow-house":
                Take((piece) => piece.Catalog is "living/loveseat" or "home/lamp-plain");
                // (In the middle of the big room, with its back to the front door: that makes a hall of what is behind it.)
                Put("loveseat", 4.4, 9, Up);
                Move("willow-stereo", 4.4, 6.5, Left);
                Set("home/rug-round", 4.4, 7.7);
                Put("armchair", 6.3, 7.7, Left);
                Put("lamp-plain", 3.2, 9.1);
                Put("rug-woven", 3.4, 3.4);
                break;
            case "moss-house":
                Take((piece) => piece.Builtin == "moss-armchair");
                Put("loveseat", 2.1, 8.3);
                Set("living/rug", 2.3, 9.45);
                Set("living/side-table", 3.3, 8.3);
                Set("decor/photo-frame", 3.3, 8.3);
                Set("home/lamp-plain", 0.8, 8.3);
                Set("home/chess-table", 5.3, 7.5);
                Set("home/plant-snake", 0.5, 10.5);
                Put("armchair", 0.75, 9.45, Right);
                Put("rug-woven", 3.4, 3.4);
                break;
            case "maple-house":
                Set("living/loveseat", 8.5, 9.75, Up);
                Set("living/coffee-table", 8.5, 8.3);
                Set("living/rug", 8.5, 8.4);
                Set("living/armchair", 10.4, 8.3, Left);
                Put("armchair", 6.6, 8.3, Right);
                Set("home/rug-woven", 3.6, 3.2);
                break;
            case "orchard-house":
                Set("home/sofa-plain", 3.8, 6.8);
                Set("home/rug-round", 3.8, 8.2);
                Move("orchard-armchair", 3.5, 9.9);
                Set("living/side-table", 2.5, 6.9);
                Set("kitchen/fruit-bowl", 2.5, 6.9);
                Set("home/lamp-good", 2.5, 9.9);
                Put("armchair", 5.7, 8.2, Left);
                Put("rug-woven", 3.8, 3.6);
                break;
        }
    }

    /// <summary>A table, and a chair at it for each who is old enough for one, six at the most.</summary>
    void Table(int people)
    {
        var (x, z, turn) = PLACES[site.Id].At.Table;
        // (What stands on it and hangs over it goes with it.)
        var was = model.Furniture.First((piece) => AtTable(piece) && BuildLife.FixtureOfPiece(piece) is "table" or "counter").Position;
        foreach (var piece in model.Furniture)
            if (piece.Story is null or 0 && (piece.Catalog?.EndsWith("pendant", StringComparison.Ordinal) == true || Shelf(piece.Catalog ?? "") is { } id && ON_A_TABLE.Contains(id) && Geom.Dist(piece.Position, was) < 0.7)) piece.Position = At(x, z);
        Take(AtTable);
        var seats = Math.Clamp(people, 2, 6);
        // (With a chair on every side of it nobody gets to a table.)
        var (table, chair) = seats > 3 ? ("room-dining-large-table", "room-dining-dining-chair") : site.Id switch
        {
            "maple-house" => ("table-good", "chair-good"), "ash-house" or "orchard-house" => ("table-good", "room-dining-dining-chair"), "willow-house" => ("room-dining-small-table", "room-dining-dining-chair"),
            "moss-house" => ("room-dining-small-table", "chair-plain"), _ => ("table-plain", "chair-plain"),
        };
        var size = Catalog.ShelfEntry(table)!.Footprint!;
        Put(table, x, z, turn);
        // Two facing each other, then the ends; at a long one all along the sides, so there is a way to it at the ends.
        var (w, d) = (size.Width / 2 + 0.38, size.Depth / 2 + 0.42);
        var at = seats > 4 ? new[] { (-0.66, -d, 0.0), (0.66, -d, 0.0), (-0.66, d, Up), (0.66, d, Up), (0.0, -d, 0.0), (0.0, d, Up) }
            : seats > 3 ? new[] { (-0.5, -d, 0.0), (0.5, -d, 0.0), (-0.5, d, Up), (0.5, d, Up) } : new[] { (0.0, -d, 0.0), (0.0, d, Up), (-w, 0.0, Right), (w, 0.0, Left) };
        foreach (var (dx, dz, facing) in at.Take(seats))
            Put(chair, x + dx * Math.Cos(turn) + dz * Math.Sin(turn), z - dx * Math.Sin(turn) + dz * Math.Cos(turn), facing + turn);
    }

    /// <summary>What a plan has to eat at: it is set anew for as many as they are.</summary>
    internal static bool AtTable(FurniturePiece piece) => piece.Builtin is "ash-table" or "ash-seat" || piece.Catalog is "home/table-plain" or "home/table-good" or "dining/small-table" or "dining/large-table" or "home/chair-plain" or "home/chair-good" or "dining/dining-chair";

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

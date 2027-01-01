using System;
using System.Linq;
using Hearth.Core.Building;
using Hearth.Core.Js;

namespace Hearth.Core.Sim;

/// <summary>Starting furniture belongs to the lot. These are ordinary editable walls and
/// pieces with no resale credit. Coordinates are metres from the minimum X,Z of each shell.
/// Never run this on a load, a move or a change of household.</summary>
internal sealed partial class LaneInteriors
{
    readonly HouseholdModel model;
    readonly Structure site;
    double story;

    LaneInteriors(HouseholdModel model)
    {
        this.model = model;
        site = Layout.StructureById(model.ResidencePlaceId)!;
    }

    public static void Arrange(World world)
    {
        foreach (var home in world.Households)
        {
            var shell = BuildLife.ShellFor(world, home.Id, home.HomeChunkId);
            var plan = new LaneInteriors(shell);
            switch (home.HomeChunkId)
            {
                case "ash-house": plan.Ash(); plan.Loft(); break;
                case "birch-house": plan.Birch(); break;
                case "cedar-house": plan.Cedar(); break;
                case "maple-house": plan.Maple(); break;
                case "willow-house": plan.Willow(); break;
                case "moss-house": plan.Moss(); break;
                case "orchard-house": plan.Orchard(); break;
                default: continue;
            }
            plan.FinishRooms();
            world.Buildings[home.HomeChunkId] = shell;
        }
        world.BuildRevision++;
        BuildLife.PublishHousehold(world);
    }

    // Choose finishes once. Build mode and saves own the same wall, floor and cloth fields.
    sealed record Palette(string Main, string Bedroom, string Boards, string Bath, string Cover,
        string Seating, string Curtains, double WindowX, bool BackWindow = false);

    void FinishRooms() => FinishRooms(PaletteOf(site.Id));

    static Palette PaletteOf(string house) => house switch
        {
            "ash-house" => new Palette("mist", "sage", "parquet", "diamond", "navy", "cloth", "linen", 4.5, true),
            "birch-house" => new Palette("linen", "panel", "ash", "checker", "mustard", "navy", "cloth", 6.785, true),
            "cedar-house" => new Palette("sage", "linen", "walnut", "terracotta", "cloth", "rust", "linen", 8.33, true),
            "maple-house" => new Palette("peach", "mist", "parquet", "slate", "navy", "linen", "cloth", 10.5),
            "willow-house" => new Palette("paper", "reed", "ash", "sea", "rust", "cloth", "linen", 9.17),
            "moss-house" => new Palette("reed", "milk", "walnut", "diamond", "linen", "mustard", "mustard", 8.33),
            "orchard-house" => new Palette("stripe", "sage", "parquet", "sea", "cloth", "navy", "navy", 10.5),
            _ => throw new ArgumentException(house),
        };

    void FinishRooms(Palette colors)
    {
        story = 0;
        Put("curtains", colors.WindowX, colors.BackWindow ? site.MaxZ - site.MinZ - .33 : .33, colors.BackWindow ? Up : 0);
        var beds = model.Furniture.Where(p => p.Kind == "bed").ToList();
        foreach (var piece in model.Furniture)
        {
            string? finish = piece.Catalog == "home/curtains" ? colors.Curtains :
                piece.Kind == "bed" ? (piece == beds[0] ? colors.Cover : colors.Seating) :
                BuildLife.FixtureOfPiece(piece) is "lounge" or "seat" ? colors.Seating : null;
            if (finish == null) continue;
            JsJson.AddKey(piece, "finish");
            piece.Finish = finish;
        }

        foreach (var wall in model.Walls)
        {
            bool bedroom = beds.Any(b => Geom.DistToSegment(wall.A, wall.B, b.Position) < 2.5);
            JsJson.AddKey(wall, "interior");
            wall.Interior = wall.Story == 1 ? "peach" : bedroom ? colors.Bedroom : colors.Main;
        }

        var toilet = model.Furniture.Single(p => BuildLife.FixtureOfPiece(p) == "toilet");
        var stove = model.Furniture.Single(p => p.Catalog?.Contains("stove") == true);
        foreach (var level in Rooms.StoriesOf(model))
        foreach (var room in Rooms.DeriveRooms(model, level))
        {
            string finish = level > 0 ? "parquet" :
                Geom.PointInPolygon(toilet.Position, room.Polygon) ? colors.Bath :
                site.Id == "ash-house" && Geom.PointInPolygon(stove.Position, room.Polygon) ? "checker" : colors.Boards;
            model.FloorFinishes[room.Id] = finish;
        }
    }

    const double Right = Math.PI / 2, Left = -Right, Up = Math.PI;
    Vec2 At(double x, double z) => new(site.MinX + x, site.MinZ + z);

    void Wall(double x, double z, double endX, double endZ, double? door = null)
    {
        var id = $"interior-{model.Walls.Count}";
        model.Walls.Add(new WallSegment
        {
            Id = id, A = At(x, z), B = At(endX, endZ), Story = story,
            Height = 2.7, Thickness = .2, Paid = 0, Interior = "plaster",
        });
        if (door is double centre)
            model.Openings.Add(new Opening
            {
                Id = id + "-door", WallId = id, Along = centre - (x == endX ? z : x) - .6,
                Width = 1.2, Height = 2.4, Kind = "door", Paid = 0,
            });
    }

    /// <summary>Which way somebody lying in this bed has their feet, as a piece turned by nothing has them along +z. (The lane's own beds are turned from how each was modelled.)</summary>
    internal static double FeetOf(FurniturePiece bed) => bed.Rotation + (bed.Builtin switch { "birch-bed" => Left, "cedar-bed" or "birch-bed-2" => Up, { } id when id.Contains("spare") => Math.Atan2(Furnish.PieceById(id)!.UseX - Furnish.PieceById(id)!.X, Furnish.PieceById(id)!.UseZ - Furnish.PieceById(id)!.Z), _ => 0 });

    void Move(string id, double x, double z, double turn = 0)
    {
        var p = model.Furniture.Single(p => p.Builtin == id);
        p.Position = At(x, z);
        p.Rotation = turn;
    }

    void Put(string id, double x, double z, double rotation = 0)
    {
        var entry = Catalog.ShelfEntry(id) ?? throw new ArgumentException(id);
        model.Furniture.Add(new FurniturePiece
        {
            Id = $"home-{model.Furniture.Count}-{id}", Kind = entry.Kind!, Catalog = entry.Catalog,
            Footprint = entry.Footprint!, Position = At(x, z), Rotation = rotation, Story = story, Paid = 0,
        });
    }

    // Mira & Jonah Ellison
    void Ash()
    {
        Wall(7.27, 0, 7.27, 1.82);
        Move("ash-bed", 8.02, 1.07);
        Move("ash-spare-bed-1", 9.48, 1.21, Up);
        Move("ash-lamp", 8.42, 2.24);
        // Keep the cupboard under the stairs clear. The loft desk is independent.
        Move("ash-desk", 10.55, 2.95);
        Move("ash-desk-chair", 9.95, 2.95);
        Wall(8.76, 0, 8.76, 2.55);
        Put("room-decor-ceiling-light", 9.48, 1.32);
        Move("ash-bedroom-bookcase", 8.04, 4.65, Left);
        Move("ash-plant", 8.67, 4.74);
        Move("ash-house-rug", 6.08, 2.88);
        // Against the solid partition, clear of the two-metre passage into the hall.
        Move("ash-fridge", 4.44, 1.20, Up);
        Move("ash-sofa", 3.1, 7.98);
        Move("ash-television", 2.58, 5.71, Up);
        Move("ash-stereo", 3.88, 5.62, Up);
        Move("ash-bookcase", 1.22, 5.57);
        Put("runner", 2.42, 2.66);
        Put("room-bedroom-mirror", 8.42, 6.47, Left);
        Put("room-decor-ceiling-light", 6, 1.35);
        Put("room-kitchen-stove", 1.69, 4.57, Up);
        Put("room-kitchen-sink", 3.97, 4.57, Up);
        Put("room-dining-dining-chair", 5.43, 7.25, Right);
        Put("dresser", 7.05, 4.65, Up);
        Move("ash-phone", 4.69, 8.65);
        Put("armchair", 1.16, 7.42, Right);
        Put("rug", 2.98, 7.17);
        Put("room-kitchen-bread-box", 2.53, 4.55);
        Put("room-kitchen-cutting-board", 3.08, 4.55);
        Put("picture-tides", 2.42, 5.48);
        Put("room-dining-pendant", 6.35, 6.22);
        Put("floor-lamp", 0.62, 9.42);
    }

    // Jonah Ellison
    void Loft()
    {
        story = 1;
        Put("loveseat", 1.92, 2.45, Right);
        Put("rug-woven", 7.52, 4.28);
        Put("plant-palm", 8.86, 1.29);
        Wall(0, 4.7, 3.28, 4.7);
        Wall(5, 0, 5, 4.7);
        Put("nightstand", 3.08, 1.06);
        Put("wardrobe", 4.43, 3.2, Left);
        Put("room-bedroom-blanket-chest", 1.05, 4.24, Up);
        Move("ash-loft-bookcase", 7.44, 9.61);
        Put("rug-round", 3.32, 7.59);
        Put("coffee-table", 3.31, 7.45);
        Put("armchair", 1.28, 7.3, Right);
        Put("room-study-writing-desk", 11.3, 6.65, Left);
        Put("room-bedroom-desk-chair", 10.58, 6.65, Right);
        Put("room-bedroom-bedside-lamp", 3.08, 1.06);
        Put("room-study-globe", 11.3, 6.16);
        Put("books-stack", 11.3, 7.04);
        Put("guitar", 5.17, 9.22);
        Put("floor-lamp", 1.86, 9.11);
    }

    // Adele Voss & Ren Park
    void Birch()
    {
        Wall(3.81, 6.4, 3.81, 7.34);
        Wall(8.24, 5, 8.24, 9, 6.77);
        Put("room-bathroom-arched-mirror", 9.16, 5.33);
        Put("room-decor-ceiling-light", 5.5, 1.35);
        Put("fridge-plain", 0.5, 0.56);
        Put("city-counter", 1.665, 0.56);
        Put("stove-plain", 2.74, 0.56);
        Put("room-kitchen-sink", 3.505, 0.56);
        Move("birch-cupboard", .55, 2.57);
        Put("table-plain", 2.58, 2.88);
        Put("chair-plain", 1.65, 2.88, Right);
        Put("chair-plain", 3.51, 2.88, Left);
        Put("room-bathroom-shower-stall", 10.26, 5.83);
        Put("room-bathroom-skirted-toilet", 9.02, 8.4, Up);
        Move("birch-bed-2", 2.35, 7.84);
        Move("birch-bed", 5.51, 7.86, Left);
        Put("dresser", 1.04, 8.52, Up);
        Put("wardrobe", 0.61, 6.57, Right);
        Move("birch-desk", 4.15, 8.47);
        Move("birch-stereo", 7.61, 2.59);
        Put("sofa-plain", 9.85, 2.64, Left);
        Put("side-table", 10.36, 4.01);
        Put("rug-woven", 8.55, 2.7, Right);
        Put("room-study-printer", 4.5, 8.47, Up);
        Put("books-stack", 3.74, 8.62);
        Put("picture-garden", 8.87, 4.67, Up);
        Put("room-decor-table-lamp", 10.36, 4.01);
        Put("room-kitchen-pendant", 2.58, 2.06);
        Put("floor-lamp", 3.28, 7.71);
    }

    // Soren Hale
    void Cedar()
    {
        Wall(2.95, 4.78, 2.95, 8, 6.1);
        Put("room-bathroom-arched-mirror", .33, 5.79, Right);
        Wall(0, 4.78, 2.95, 4.78);
        Wall(7.45, 4.76, 10, 4.76);
        Put("room-decor-ceiling-light", 5, 1.35);
        Put("stove-plain", 0.53, 2.74, Right);
        Put("city-counter", 0.53, 1.675, Right);
        Put("fridge-plain", 0.53, 0.6, Right);
        Put("room-kitchen-sink", 0.53, 3.495, Right);
        Move("cedar-cupboard", 1.63, 4.24, Up);
        Put("table-plain", 2.73, 2.59);
        Move("cedar-bench", 2.73, 3.44);
        Put("chair-plain", 2.73, 1.82);
        Put("room-bathroom-skirted-toilet", 2.29, 7.37, Up);
        Put("room-bathroom-shower-stall", 0.75, 7.2, Up);
        Move("cedar-bed", 8.84, 6.28, Right);
        Put("dresser", 5.18, 7.52, Up);
        Put("nightstand", 9.55, 7.25);
        Move("cedar-stereo", 7.08, 3.43);
        Put("rug-round", 8.25, 3.39);
        Put("side-table", 9.29, 2.58);
        Put("room-kitchen-fruit-bowl", 2.76, 2.59);
        Put("plant-palm", 9.24, 0.76);
        Put("plant-snake", 8.42, 0.63);
        Put("room-decor-laundry-basket", 3.65, 7.38);
        Put("lamp-plain", 9.39, 4.38);
        Put("room-bedroom-bedside-lamp", 9.55, 7.25);
        Put("room-kitchen-pendant", 2.08, 1.62);
    }

    // Nia Calder
    void Maple()
    {
        Wall(3.12, 4.93, 3.12, 8.19, 6.63);
        Put("room-bathroom-arched-mirror", .33, 6.48, Right);
        Wall(0, 4.93, 3.12, 4.93);
        Wall(0, 8.19, 3.12, 8.19);
        Wall(7.06, 0, 7.06, 4.82);
        Wall(9.05, 4.82, 12, 4.82);
        Put("room-decor-ceiling-light", 6, 10.65);
        Put("rug-woven", 5.6, 6.79);
        Put("room-kitchen-stove", 0.77, 0.57);
        Put("room-kitchen-counter", 2.135, 0.57);
        Put("room-kitchen-fridge", 3.52, 0.57);
        Put("room-kitchen-sink", 4.365, 0.57);
        Move("maple-bed", 10.91, 3.95, Left);
        Move("maple-cupboard", 5.79, 0.53, Left);
        Put("table-good", 3.38, 3.02);
        Put("chair-good", 2.26, 3.02, Right);
        Put("chair-good", 4.5, 3.02, Left);
        Put("room-dining-sideboard", 0.5, 3, Right);
        Put("room-bathroom-skirted-toilet", 1.65, 7.56, Up);
        Put("room-bathroom-shower-stall", 0.81, 5.72);
        Put("room-bathroom-bath-mat", 1.75, 6.64);
        Put("wardrobe", 8.82, .54);
        Put("nightstand", 11.6, 3.05, Left);
        Put("dresser", 11.5, 1.97, Left);
        Put("loveseat", 9.81, 10.79, Up);
        Put("coffee-table", 9.21, 8.93);
        Put("rug", 9.51, 9.41);
        Put("armchair", 11.27, 8.94, Left);
        Put("room-decor-coat-rack", 7.65, 11.37);
        Put("picture-tides", 10.34, 5.13);
        Put("telescope", 11.18, 6.85, Right);
        Put("room-decor-photo-frame", 0.5, 3.41);
        Put("room-kitchen-kettle", 2.4, 0.56);
        Put("lamp-good", 3.29, 9.45);
        Put("room-bedroom-bedside-lamp", 11.6, 3.05);
        Put("room-decor-ceiling-light", 3.33, 2.26);
    }

    // Maren Holt
    void Willow()
    {
        Wall(8.08, 5.12, 8.08, 8.29, 6.69);
        Put("room-bathroom-arched-mirror", 9.94, 7.98, Up);
        Wall(8.08, 5.12, 11, 5.12);
        Wall(8.08, 8.29, 11, 8.29);
        Wall(6.56, 0, 6.56, 3.23);
        Put("room-decor-ceiling-light", 5.5, 10.65);
        Put("fridge-good", 0.73, 0.54);
        Put("room-kitchen-stove", 1.675, 0.54);
        Put("city-counter", 2.81, 0.54);
        Put("room-kitchen-sink", 3.965, 0.54);
        Move("willow-bed", 9.05, 4.03, Up);
        Move("willow-cupboard", 0.53, 2.87);
        Put("room-dining-small-table", 3.16, 3.12);
        Put("room-dining-dining-chair", 3.16, 2.28);
        Put("room-dining-dining-chair", 3.16, 3.96, Up);
        Put("room-dining-sideboard", 2.27, 5.46);
        Move("willow-sink", 10.61, 6.94);
        Put("room-bathroom-skirted-toilet", 8.8, 5.78);
        Put("room-bathroom-shower-stall", 10.19, 5.95);
        Put("room-bathroom-lidded-hamper", 8.63, 7.83);
        Put("dresser", 7.73, 0.54);
        Put("nightstand", 10, 4.7);
        Move("willow-desk", 8.6, 11.5);
        Move("willow-bookcase", 10.59, 9.04);
        Put("loveseat", 2.72, 10.05, Left);
        Put("rug-round", 2.12, 10);
        Put("easel", 7.44, 8.96, Left);
        Put("vase-tall", 1.03, 5.47);
        Put("room-decor-vase", 1.88, 5.45);
        Put("vase-flowers", 2.68, 5.45);
        Put("picture-stones", 9.22, 8.6);
        Put("room-study-desk-lamp", 8.19, 11.64, Up);
        Put("lamp-plain", 2.22, 8.80);
        Put("room-kitchen-pendant", 3.85, 2.44);
    }

    // Tess Quinn
    void Moss()
    {
        Wall(7.12, 4.75, 7.12, 7.69, 6.13);
        Put("room-bathroom-arched-mirror", 9.67, 6.0, Left);
        Wall(7.12, 4.75, 10, 4.75);
        Wall(7.12, 7.69, 10, 7.69);
        Wall(5.46, 0, 5.46, 2.99);
        Put("room-decor-ceiling-light", 5, 9.65);
        Put("runner", 5.52, 5.95, Right);
        Put("fridge-plain", 0.56, 0.77, Right);
        Put("city-counter", 0.56, 1.835, Right);
        Put("room-kitchen-sink", 0.56, 2.99, Right);
        Put("stove-plain", 0.56, 3.755, Right);
        Move("moss-bed", 7.95, 3.66, Up);
        Move("moss-cupboard", 2.88, 0.51, Left);
        Put("room-dining-small-table", 3.21, 3.19);
        Put("chair-plain", 2.35, 3.19, Right);
        Put("chair-plain", 4.07, 3.19, Left);
        Move("moss-sink", 9.59, 6.4);
        Put("bath-plain", 8.64, 5.35, Right);
        Put("room-bathroom-skirted-toilet", 7.86, 7.05, Up);
        Put("nightstand", 8.88, 4.33);
        Put("dresser", 6.52, 0.51);
        Put("room-bedroom-laundry-hamper", 9.5, 4);
        Move("moss-desk", 8, 10.48);
        Put("rug", 2.04, 8.21);
        Put("side-table", 1.74, 7.51);
        Put("room-study-filing-cabinet", 9.35, 10.35);
        Put("chess-table", 3.21, 8.68);
        Put("room-decor-photo-frame", 1.74, 7.51);
        Put("books-stack", 7.6, 10.63);
        Put("exercise-mat", 0.90, 5.85);
        Put("plant-snake", 0.62, 9.96);
        Put("room-study-desk-lamp", 8.4, 10.48, Up);
        Put("lamp-plain", 0.62, 7.53);
        Put("room-kitchen-pendant", 3.19, 2.4);
    }

    // Hugo Pell
    void Orchard()
    {
        Wall(9.02, 4.88, 9.02, 8.34, 6.59);
        Put("room-bathroom-arched-mirror", 11.67, 7.75, Left);
        Wall(9.02, 4.88, 12, 4.88);
        Wall(9.02, 8.34, 12, 8.34);
        Wall(7, 0, 7, 4.88);
        Wall(7, 4.88, 7.46, 4.88);
        Put("room-decor-ceiling-light", 6, 9.65);
        Put("room-kitchen-fridge", 0.57, 0.7, Right);
        Put("room-kitchen-stove", 0.57, 1.625, Right);
        Put("room-kitchen-counter", 0.57, 2.99, Right);
        Put("room-kitchen-sink", 0.57, 4.375, Right);
        Move("orchard-bed", 10.2, 3.79, Up);
        Move("orchard-cupboard", 3.12, 0.56, Left);
        Put("room-dining-large-table", 3.89, 3.51, Right);
        Put("room-dining-dining-chair", 3, 3, Right);
        Put("room-dining-dining-chair", 3, 4.02, Right);
        Put("room-dining-dining-chair", 4.78, 3, Left);
        Put("room-dining-dining-chair", 4.78, 4.02, Left);
        Put("room-dining-hutch", 6.52, 1.76, Left);
        Put("room-bathroom-skirted-toilet", 9.72, 5.55);
        Put("room-bathroom-shower-stall", 11.17, 5.71);
        Put("room-bathroom-linen-column", 9.58, 7.78);
        Put("nightstand", 9.28, 4.46);
        Put("wardrobe", 8.82, .54);
        Put("dresser", 11.52, 3.82, Left);
        Move("orchard-desk", 9, 10.48);
        Move("orchard-bookcase", 0.41, 10.33);
        Put("room-study-bookshelf", 0.41, 7.78, Right);
        Put("side-table", 3.79, 10.22);
        Put("rug-round", 2.83, 8.77);
        Put("sofa-plain", 2.91, 7.33);
        Put("room-study-bookshelf", 11.56, 10.36, Left);
        Put("books-stack", 3.79, 10.22);
        Put("room-study-globe", 9.37, 10.48);
        Put("vase-flowers", 3.92, 3.51);
        Put("plant-snake", 0.57, 6.7);
        Put("lamp-good", 2, 10.36);
        Put("room-study-desk-lamp", 8.6, 10.63, Up);
        Put("room-dining-pendant", 4.57, 2.11);
    }
}

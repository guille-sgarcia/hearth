using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Building;
using Hearth.Core.Economy;
using Catalog = Hearth.Core.Building.Catalog;
using Validate = Hearth.Core.Building.Validate;
using Hearth.Core.Js;
using EconomyHousehold = Hearth.Core.Economy.Household;

namespace Hearth.Core.Sim;

/// <summary>The ground-story cells a walk from the house's door reaches, round one house.</summary>
public interface IReach
{
    bool Has(double x, double z, double story = 0);
}

/// <summary>build-life.ts: the edited house becomes the walls, walk field and pieces the sim uses.</summary>
public static class BuildLife
{
    const string BUILT = "raised-";

    sealed record UseSpec(string Kind, string Fixture, double? Servings, string VerbLabel);

    static readonly Dictionary<string, UseSpec> USE = new()
    {
        ["bed"] = new("bed", "bed", null, "Bed"),
        ["food_storage"] = new("fridge", "larder", 8, "Larder"),
        ["seat"] = new("sofa", "seat", null, "Seat"),
        ["table"] = new("counter", "table", null, "Table"),
        ["desk"] = new("desk", "desk", null, "Desk"),
        ["counter"] = new("counter", "counter", null, "Counter"),
        ["bench"] = new("bench", "bench", null, "Bench"),
        ["cupboard"] = new("cupboard", "cupboard", 6, "Cupboard"),
        ["sofa"] = new("sofa", "lounge", null, "Lounge"),
        ["prop"] = new("bench", "bench", null, "Prop"),
    };

    static readonly Dictionary<string, (string Kind, string Fixture, double? Servings)> PROP_USE = new()
    {
        ["fridge"] = ("fridge", "larder", 8),
        ["range"] = ("counter", "counter", null),
        ["microwave"] = ("counter", "counter", null),
        ["sink"] = ("sink", "sink", null),
        ["lidded-grill"] = ("grill", "grill", null),
        ["garden-bench"] = ("bench", "bench", null),
        // Kit props that already have offers in play.
        ["television"] = ("television", "television", null),
        ["washer"] = ("washer", "washer", null),
        ["dryer"] = ("dryer", "dryer", null),
        ["toilet"] = ("toilet", "toilet", null),
        ["shower"] = ("shower", "shower", null),
        ["tub"] = ("tub", "tub", null),
        ["phone"] = ("phone", "phone", null),
        ["bookcase"] = ("bookcase", "bookcase", null),
    };

    /// <summary>A furnishing's <see cref="ShelfEntry.Use"/> as the sim object it becomes: (kind, fixture, servings).</summary>
    static readonly Dictionary<string, (string Kind, string Fixture, double? Servings)> FIXTURE_USE = new()
    {
        ["bookcase"] = ("bookcase", "bookcase", null),
        ["plant"] = ("plant", "plant", null),
        ["rug"] = ("rug", "rug", null),
        ["art"] = ("art", "art", null),
        ["radio"] = ("stereo", "radio", null),
        ["seat"] = ("sofa", "seat", null),
        ["lounge"] = ("sofa", "lounge", null),
        ["lamp"] = ("lamp", "lamp", null),
        ["cot"] = ("cot", "cot", null),
        // The home set (HomeShelf).
        ["bed"] = ("bed", "bed", null),
        ["table"] = ("counter", "table", null),
        ["desk"] = ("desk", "desk", null),
        ["counter"] = ("counter", "counter", null),
        ["larder"] = ("fridge", "larder", 8),
        ["sink"] = ("sink", "sink", null),
        ["tub"] = ("tub", "tub", null),
        ["toilet"] = ("toilet", "toilet", null),
        ["shower"] = ("shower", "shower", null),
        ["television"] = ("television", "television", null),
        ["bench"] = ("bench", "bench", null),
        ["grill"] = ("grill", "grill", null),
        ["easel"] = ("easel", "easel", null),
        ["chess"] = ("chess", "chess", null),
        ["guitar"] = ("guitar", "guitar", null),
        ["telescope"] = ("telescope", "telescope", null),
        ["mat"] = ("mat", "mat", null),
        ["treadmill"] = ("treadmill", "treadmill", null),
        ["press"] = ("press", "press", null),
    };

    static (string Kind, string Fixture, double? Servings)? PropUse(FurniturePiece piece)
    {
        if (Catalog.EntryOf(piece)?.Use is { } use && FIXTURE_USE.TryGetValue(use, out var fixture)) return fixture;
        return PROP_USE.TryGetValue(piece.Catalog ?? "", out var found) ? found : null;
    }

    static List<ShelfEntry>? SHELF;

    static string PieceLabel(FurniturePiece piece, string fallback)
    {
        var shelf = SHELF ??= Catalog.KIT_SHELF.Concat(Catalog.CITY_SHELF).Concat(Catalog.FURNISH_SHELF).ToList();
        var entry = shelf.FirstOrDefault(item => item.Kind == piece.Kind && (item.Catalog ?? item.Id) == (piece.Catalog ?? item.Id));
        return entry?.Label ?? fallback;
    }

    const double USE_REACH = 0.47;

    static double OpenSide(FurniturePiece piece) => piece.Kind == "seat" ? -1 : 1;

    /// <summary>Where a placed piece is used from (local to the plot) when there is room.</summary>
    public static Vec2 UseOffset(FurniturePiece piece)
    {
        var reach = (piece.Footprint.Depth / 2 + USE_REACH) * OpenSide(piece);
        return new Vec2(piece.Position.X + JsTrig.Sin(piece.Rotation) * reach, piece.Position.Z + JsTrig.Cos(piece.Rotation) * reach);
    }

    static readonly double[] OUTS = { 0, 0.12, 0.25 };
    static readonly double[] SLIDES = { 0, -0.15, 0.15, -0.3, 0.3 };

    static Vec2? UseSpot(HouseholdModel model, FurniturePiece piece, IReach? walkable)
    {
        var story = piece.Story ?? 0;
        var sin = JsTrig.Sin(piece.Rotation);
        var cos = JsTrig.Cos(piece.Rotation);
        var halfD = piece.Footprint.Depth / 2;
        var halfW = piece.Footprint.Width / 2;
        var open = OpenSide(piece);
        var sink = FixtureOfPiece(piece) == "sink";
        var sides = new[]
        {
            (sin * open, cos * open, halfD),
            (cos, -sin, halfW),
            (-cos, sin, halfW),
            (-sin * open, -cos * open, halfD),
        };
        foreach (var (dx, dz, half) in sides)
        {
            foreach (var outward in OUTS)
            {
                foreach (var slide in SLIDES)
                {
                    var reach = half + USE_REACH + outward;
                    var local = new Vec2(piece.Position.X + dx * reach - dz * slide, piece.Position.Z + dz * reach + dx * slide);
                    var city = Geom.LocalToCity(model.CityAnchor, local);
                    if (Grid.BodyBlocked(city.X, city.Z, Grid.BODY_RADIUS, story)) continue;
                    if (walkable != null && !walkable.Has(city.X, city.Z, story)) continue;
                    // The yard may be reachable through the door. That
                    // doesn't make it possible to wash through a wall.
                    if (sink && model.Walls.Any(w => (w.Story ?? 0) == story &&
                        Geom.SegmentsCross(w.A, w.B, piece.Position, local))) continue;
                    return local;
                }
            }
        }
        return null;
    }

    const double REACH_YARD = 4;

    sealed class FloodReach : IReach
    {
        public int LoIx, LoIz, HiIx, HiIz, Cols;
        readonly Dictionary<double, bool[]> seen = new();

        int Key(int ix, int iz) => ix < LoIx || ix > HiIx || iz < LoIz || iz > HiIz ? -1 : (iz - LoIz) * Cols + (ix - LoIx);

        public bool Has(double x, double z, double story = 0)
        {
            var cell = Grid.CellOf(x, z);
            var at = Key(cell.Ix, cell.Iz);
            return at < 0 ? story == 0 : seen.TryGetValue(story, out var floor) && floor[at];
        }

        public bool Fill(Spot start, double story)
        {
            if (!seen.TryGetValue(story, out var floor))
                seen[story] = floor = new bool[Cols * (HiIz - LoIz + 1)];
            bool Visited(int x, int z)
            {
                var key = Key(x, z);
                return key < 0 || floor[key];
            }
            var grew = false;
            Grid.Flood(start, story, Visited, (x, z) => floor[Key(x, z)] = grew = true);
            return grew;
        }
    }

    /// <summary>Walk from the street through the actual door and up each connected flight.</summary>
    public static IReach? HouseReach(HouseholdModel model)
    {
        var structure = Layout.StructureById(model.ResidencePlaceId);
        if (structure == null || Households.DoorStep(structure.Id) is not { } start) return null;
        var lo = Grid.CellOf(structure.MinX - REACH_YARD, structure.MinZ - REACH_YARD);
        var hi = Grid.CellOf(structure.MaxX + REACH_YARD, structure.MaxZ + REACH_YARD);
        var reach = new FloodReach { LoIx = lo.Ix, LoIz = lo.Iz, HiIx = hi.Ix, HiIz = hi.Iz, Cols = hi.Ix - lo.Ix + 1 };
        reach.Fill(start, 0);
        if (model.Stairs.Count == 0) return reach;
        bool Climb(StairPortal stair, Vec2 from, double story, Vec2 to, double next)
        {
            var foot = Actions.StairEnd(stair, from, story);
            var land = Actions.StairEnd(stair, to, next);
            return reach.Has(foot.X, foot.Z, story) && !Grid.BodyBlocked(land.X, land.Z, Grid.PINCH_RADIUS, next)
                && reach.Fill(land, next);
        }
        for (var grew = true; grew;)
        {
            grew = false;
            foreach (var stair in Occupy.WalkField().Stairs)
            {
                if (!model.Stairs.Any(s => s.Id == stair.Id)) continue;
                grew |= Climb(stair, stair.Foot, stair.FromStory, stair.Land, stair.ToStory)
                    | Climb(stair, stair.Land, stair.ToStory, stair.Foot, stair.FromStory);
            }
        }
        return reach;
    }

    internal static bool Usable(HouseholdModel model, FurniturePiece piece, IReach? reach, HashSet<Vec2>? keepClear)
    {
        if (Catalog.MountOf(piece) == "ceiling") return true;
        bool Reached(double x, double z)
        {
            if (reach?.Has(x, z, piece.Story ?? 0) == false) return false;
            if ((piece.Story ?? 0) != 0 || Households.DoorStep(model.ResidencePlaceId) is not { } step) return true;
            var walk = Grid.FindPath(step.X, step.Z, x, z, lived: true);
            if (walk == null) return false;
            if (keepClear != null)
                foreach (var point in walk) keepClear.Add(Geom.CityToLocal(model.CityAnchor, new(point.X, point.Z)));
            return true;
        }
        if (Builtins.ById(piece.Builtin) is { ObjectId: { } id } def && Baked(id, model.Walls.Any(w => w.Id == AshBath.WALL_ID)) is { } baked)
        {
            var (turn, x, z) = Builtins.Pose(model, piece);
            var at = Builtins.Carry(def, turn, x, z, baked.UseX, baked.UseZ);
            return !Grid.BodyBlocked(at.X, at.Z, .02, piece.Story ?? 0) && Reached(at.X, at.Z);
        }
        if (UseSpot(model, piece, reach) is not { } local) return false;
        var city = Geom.LocalToCity(model.CityAnchor, local);
        return Reached(city.X, city.Z);
    }

    /// <summary>The carriageway. Yard paths and rails stay off it. The verge can still be claimed.</summary>
    public static bool OnSharedLane(Vec2 point) => point.X >= -42 && point.X <= 122 && point.Z <= 0.7 && point.Z >= -9.2;

    public static string? AddressRefusal(Vec2 point)
    {
        var b = Layout.BOUNDS;
        if (point.X < b.MinX + 1 || point.X > b.MaxX - 1 || point.Z < b.MinZ + 1 || point.Z > b.MaxZ - 1) return "That ground is off the city";
        if (OnSharedLane(point)) return "That is the shared lane";
        foreach (var structure in Layout.STRUCTURES)
        {
            if (point.X > structure.MinX - 0.4 && point.X < structure.MaxX + 0.4 && point.Z > structure.MinZ - 0.4 && point.Z < structure.MaxZ + 0.4)
                return "That ground already has a house";
        }
        return null;
    }

    public static Vec2 ToCity(HouseholdModel model, Vec2 point) => Geom.LocalToCity(model.CityAnchor, point);

    /// <summary>Keep existing encroachments editable. A removal or repaint introduces no new footprint.</summary>
    public static bool OutsideLot(HouseholdModel model, HouseholdModel? before = null)
    {
        if (model.AdoptedStructureId is not { } id || Layout.ChunkById(id)?.Bounds is not { } b) return false;
        double Excess(Vec2 at, double pad) =>
            Math.Max(0, b.MinX - at.X + pad) + Math.Max(0, at.X + pad - b.MaxX) +
            Math.Max(0, b.MinZ - at.Z + pad) + Math.Max(0, at.Z + pad - b.MaxZ);
        IEnumerable<(string, string, Vec2, Vec2, double)> Spans(HouseholdModel m)
        {
            foreach (var w in m.Walls) yield return ("wall", w.Id, w.A, w.B, 0);
            foreach (var f in m.Floors ?? new()) yield return ("floor", f.Id, f.A, f.B, 0);
            foreach (var p in m.Furniture.Concat(m.Stairs.Select(Validate.StairPiece)))
            {
                var corners = Validate.CornersOf(p);
                yield return ("piece", p.Id, corners[0], corners[2], 0);
                yield return ("piece", p.Id, corners[1], corners[3], 0);
            }
            foreach (var r in m.Roofs)
            {
                var scale = r.Depth / (2 * Math.Max(.001, Geom.Dist(r.A, r.B)));
                var x = (r.B.Z - r.A.Z) * scale;
                var z = (r.A.X - r.B.X) * scale;
                foreach (var sign in new[] { -1, 1 })
                    yield return ("roof", r.Id, new(r.A.X + sign * x, r.A.Z + sign * z),
                        new(r.B.X + sign * x, r.B.Z + sign * z), 0);
            }
            foreach (var patch in m.Terrain ?? new())
                yield return ("ground", patch.Id, new(patch.X, patch.Z), new(patch.X, patch.Z), patch.Radius);
            if (m.Yard is not { } yard) yield break;
            foreach (var p in yard.Paths) yield return ("path", p.Id, p.A, p.B, p.Width / 2);
            foreach (var f in yard.Fences ?? new()) yield return ("fence", f.Id, f.A, f.B, 0);
            foreach (var r in yard.Rails) yield return ("rail", r.Id, r.A, r.B, 0);
            foreach (var h in yard.Hedges ?? new()) yield return ("hedge", h.Id, h.A, h.B, 0);
        }
        foreach (var span in Spans(model))
        {
            var (kind, key, a, end, pad) = span;
            if (Excess(a, pad) + Excess(end, pad) <= .00001) continue;
            if (before == null || before.AdoptedStructureId != id) return true;
            if (kind == "wall" && before.Walls.FirstOrDefault(w => w.Id == key) is { } old &&
                ((a == old.A && Excess(end, 0) < Excess(old.B, 0)) ||
                 (end == old.B && Excess(a, 0) < Excess(old.A, 0)))) continue;
            if (!Spans(before).Contains(span)) return true;
        }
        return false;
    }

    public static BuildingResult<HouseholdModel> OpenHome(World world, string? lot = null)
    {
        var player = world.Agents.FirstOrDefault(a => a.Role == "player");
        var home = world.Households.FirstOrDefault(h => h.Id == player?.HouseholdId);
        if (home == null || PurseHousehold(world) == null) return Model.Fail("household", "Choose a household first");
        if (lot == "cinder-green" && world.Buildings.TryGetValue(lot, out var green))
            return Model.Ok(Model.CloneModel(green));
        lot ??= home.HomeChunkId;
        if (lot != home.HomeChunkId && !HomePlots.Owned(world, lot, home.Id)) return Model.Fail("permission", $"You can only edit your own home, {home.Name}");
        return Model.Ok(ShellFor(world, home.Id, lot));
    }

    internal static HouseholdModel ShellFor(World world, string householdId, string lot)
    {
        if (!world.Buildings.TryGetValue(lot, out var shell))
        {
            shell = AdoptStructure(Sample.CreateHousehold(householdId, lot), lot, AshBathOn(world), joinery: true);
            // A migrated house can already own the original unqualified object ids.
            if (lot != AshBath.HOUSE || world.Buildings.Values.Any(m => m.AdoptedStructureId != null && m.ObjectPrefix == null))
                shell.ObjectPrefix = lot + "/";
        }
        return Builtins.Adopt(Model.CloneModel(shell), world);
    }

    public static PursePort PursePort(World world) => new(marks => ChargePurse(world, marks), marks => RefundPurse(world, marks));

    static EconomyHousehold? PurseHousehold(World world)
    {
        var player = world.Agents.FirstOrDefault(agent => agent.Role == "player");
        return world.Economy.Households.FirstOrDefault(item => item.Id == player?.HouseholdId);
    }

    public static bool ChargePurse(World world, double marks)
    {
        if (marks <= 0) return true;
        var household = PurseHousehold(world);
        if (household == null) return false;
        var drawn = Money.DrawMarks(household, marks);
        if (drawn.Unpaid > 0) return false;
        world.Economy = world.Economy with
        {
            Households = world.Economy.Households.Select(item => item.Id == household.Id ? drawn.Household : item).ToList(),
        };
        Mirror(world);
        return true;
    }

    public static void RefundPurse(World world, double marks, string? householdId = null)
    {
        if (marks <= 0) return;
        var household = householdId == null ? PurseHousehold(world) :
            world.Economy.Households.FirstOrDefault(item => item.Id == householdId);
        if (household == null) return;
        var next = Money.CreditMarks(household, marks);
        world.Economy = world.Economy with
        {
            Households = world.Economy.Households.Select(item => item.Id == household.Id ? next : item).ToList(),
        };
        Mirror(world);
    }

    static void Mirror(World world)
    {
        foreach (var home in world.Economy.Households)
        {
            foreach (var agent in world.Agents)
            {
                if (agent.HouseholdId == home.Id) agent.Money = home.Marks;
            }
        }
    }

    /// <summary>The sim fixture a placed piece is (bed, larder, bookcase, plant...), or null for one that is only decor.</summary>
    public static string? FixtureOfPiece(FurniturePiece piece)
    {
        // What the house came with is what the layout says it is.
        if (Builtins.ById(piece.Builtin)?.ObjectId is { } own && Baked(own) is { } baked) return ObjectActions.FixtureOf(baked);
        if (piece.Kind == "prop") return PropUse(piece)?.Fixture;
        return USE.TryGetValue(piece.Kind, out var spec) ? spec.Fixture : null;
    }

    static SimObject? ObjectFromPiece(HouseholdModel model, FurniturePiece piece, IReach? walkable)
    {
        // A builtin that is a layout object stays that object (moved by SyncBuiltins), not a raised copy.
        if (Builtins.ById(piece.Builtin)?.ObjectId != null) return null;
        (string Kind, string Fixture, double? Servings)? prop = null;
        if (piece.Kind == "prop") prop = PropUse(piece);
        if (piece.Kind == "prop" && prop == null) return null;
        var at = Geom.LocalToCity(model.CityAnchor, piece.Position);
        // Ceiling switches act immediately and need no place to stand below the bulb.
        var spot = Catalog.MountOf(piece) == "ceiling" ? piece.Position : UseSpot(model, piece, walkable);
        var reach = piece.Footprint.Depth / 2 + USE_REACH;
        var use = Geom.LocalToCity(model.CityAnchor, spot ?? new Vec2(piece.Position.X + JsTrig.Sin(piece.Rotation) * reach, piece.Position.Z + JsTrig.Cos(piece.Rotation) * reach));
        var spec = prop != null ? new UseSpec(prop.Value.Kind, prop.Value.Fixture, prop.Value.Servings, USE["prop"].VerbLabel) : USE[piece.Kind];
        return new SimObject
        {
            Id = BUILT + model.ObjectPrefix + piece.Id,
            Kind = spec.Kind,
            ChunkId = model.AdoptedStructureId ?? model.ResidencePlaceId,
            Label = PieceLabel(piece, spec.VerbLabel),
            Fixture = spec.Fixture,
            X = at.X,
            Z = at.Z,
            Yaw = piece.Rotation + model.CityAnchor.Yaw,
            UseX = use.X,
            UseZ = use.Z,
            Block = new Block(piece.Footprint.Width, piece.Footprint.Depth),
            Servings = spec.Servings,
            OccupantId = null,
            Story = piece.Story ?? 0,
            Unreachable = spot == null ? true : null,
            Lit = spec.Kind == "lamp" ? true : null,
            Front = SideOn(piece, prop?.Fixture, spot) ? piece.Rotation + model.CityAnchor.Yaw : null,
        };
    }

    /// <summary>Whether it hangs from a ceiling: its switch works from anywhere, so the spot it is used from is right below it.</summary>
    public static bool Overhead(SimObject obj) =>
        obj.Fixture == "lamp" && obj.Id.StartsWith(BUILT, StringComparison.Ordinal) && obj.UseX == obj.X && obj.UseZ == obj.Z;

    /// <summary>Whether a home chair or sofa is got onto from another side than its front (a chair tucked in at a table): whoever sits on it faces its own way.</summary>
    static bool SideOn(FurniturePiece piece, string? fixture, Vec2? spot)
    {
        if (fixture is not ("seat" or "lounge" or "bench") || spot is not { } at || piece.Catalog?.StartsWith("home/", StringComparison.Ordinal) != true) return false;
        var ahead = (at.X - piece.Position.X) * JsTrig.Sin(piece.Rotation) + (at.Z - piece.Position.Z) * JsTrig.Cos(piece.Rotation);
        return ahead < piece.Footprint.Depth / 2;
    }

    sealed class PublishKey
    {
        public World? World;
        public HouseholdModel? Model;
        public double Revision;
        public object? Walls, Furniture, Addresses, Terrain, Floors, Stairs;
        public bool AshBath, OpenLawn, Club;

        public bool Same(PublishKey other) =>
            ReferenceEquals(World, other.World) && AshBath == other.AshBath && OpenLawn == other.OpenLawn && Club == other.Club && ReferenceEquals(Model, other.Model) && Revision.Equals(other.Revision) &&
            ReferenceEquals(Walls, other.Walls) && ReferenceEquals(Furniture, other.Furniture) && ReferenceEquals(Addresses, other.Addresses) &&
            ReferenceEquals(Terrain, other.Terrain) && ReferenceEquals(Floors, other.Floors) && ReferenceEquals(Stairs, other.Stairs);
    }

    static PublishKey? PUBLISHED;

    /// <summary>Whether this world's Ash House has its bathroom walled in (<see cref="AshBath"/>): new games, not older saves.</summary>
    public static bool AshBathOn(World world) => world.Town?.AshBath == true;

    /// <summary>Forget what was last published (a fresh world, or a test that swaps worlds).</summary>
    public static void ResetPublished() => PUBLISHED = null;

    /// <summary>The edit is the house: walls block steps, doors stay open, and placed pieces can be walked to.</summary>
    public static void PublishHousehold(World world)
    {
        var model = world.Building;
        var key = new PublishKey
        {
            World = world,
            Model = model,
            Revision = world.BuildRevision,
            Walls = model?.Walls,
            Furniture = model?.Furniture,
            Addresses = model?.Addresses,
            Terrain = model?.Terrain,
            Floors = model?.Floors,
            Stairs = model?.Stairs,
            AshBath = AshBathOn(world),
            OpenLawn = Rhythm.On(world),
            Club = Club.On(world),
        };
        var last = PUBLISHED;
        if (last != null && last.Same(key))
        {
            OnTheGreen.Publish(world);
            return;
        }
        PUBLISHED = key;
        var models = world.Buildings.Values.Where(Occupy.Placed).ToList();
        Occupy.PublishModels(models, AshBathOn(world), Rhythm.On(world), Club.On(world));
        var before = new Dictionary<string, SimObject>();
        foreach (var obj in world.Objects.Where(obj => obj.Id.StartsWith(BUILT, StringComparison.Ordinal))) before[obj.Id] = obj;
        var built = new List<SimObject>();
        foreach (var lot in models) AddObjects(lot, built);
        RestoreObjects(world, before, built);
        SyncBuiltins(world);
        OnTheGreen.Publish(world);
    }

    static void AddObjects(HouseholdModel model, List<SimObject> built)
    {
        var walkable = model.Furniture.Count > 0 ? HouseReach(model) : null;
        foreach (var piece in model.Furniture)
            if (ObjectFromPiece(model, piece, walkable) is { } obj) built.Add(obj);
        foreach (var claim in model.Addresses ?? new List<AddressClaim>())
        {
            built.Add(new SimObject
            {
                Id = $"{BUILT}{model.ObjectPrefix}address-{claim.Id}",
                Kind = "bench",
                ChunkId = "cinder-street",
                Label = claim.Name,
                X = claim.X,
                Z = claim.Z,
                Yaw = 0,
                UseX = claim.X,
                UseZ = claim.Z + 0.8,
                Block = null,
                Servings = null,
                OccupantId = null,
                Story = 0,
            });
        }
    }

    static void RestoreObjects(World world, Dictionary<string, SimObject> before, List<SimObject> built)
    {
        var moved = new HashSet<string>();
        foreach (var obj in built)
        {
            if (!before.TryGetValue(obj.Id, out var was)) continue;
            // A lamp keeps its switch through a re-publish.
            if (was.Lit != null && obj.Lit != null) obj.Lit = was.Lit;
            // So does a fridge what is left in it, and a plant its thirst.
            if (was.Servings != null && obj.Servings != null) obj.Servings = was.Servings;
            if (was.Label.StartsWith(obj.Label + " (", StringComparison.Ordinal)) obj.Label = was.Label;
            var same = Math.Abs(was.X - obj.X) < 1e-6 && Math.Abs(was.Z - obj.Z) < 1e-6 && Math.Abs(was.Yaw - obj.Yaw) < 1e-6 && (was.Story ?? 0) == (obj.Story ?? 0);
            if (same) obj.OccupantId = was.OccupantId;
            else moved.Add(obj.Id);
        }
        foreach (var id in before.Keys) if (!built.Any(obj => obj.Id == id)) moved.Add(id);
        world.Objects = world.Objects.Where(obj => !obj.Id.StartsWith(BUILT, StringComparison.Ordinal)).Concat(built).ToList();
        if (moved.Count > 0) LetGoOf(world, moved, before);
    }

    /// <summary>The objects each builtin last stood as, so a shell that lets go of them (an undone adoption) puts them back.</summary>
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<World, HashSet<string>> SHIFTED = new();

    /// <summary>
    /// The adopted house's own pieces follow the shell (<see cref="Builtins"/>): a moved or turned bed, cupboard or
    /// sink is the same sim object at its new place (its use spot carried with it), a cleared one is gone, and
    /// whoever was using or walking to one lets go of it. Pieces the shell does not govern stand as baked.
    /// </summary>
    /// <param name="loading">A save just read: the pieces are put where the shell had them already, so nobody lets go.</param>
    public static void SyncBuiltins(World world, bool loading = false)
    {
        var shifted = SHIFTED.GetValue(world, (_) => new HashSet<string>());
        var touched = new HashSet<string>();
        var before = new Dictionary<string, SimObject>();
        var governed = new HashSet<string>();
        foreach (var model in world.Buildings.Values)
        foreach (var def in Builtins.Of(model.AdoptedStructureId))
        {
            if (def.ObjectId == null || !Builtins.Governed(model, def.Id)) continue;
            governed.Add(def.ObjectId);
            var piece = model!.Furniture.FirstOrDefault((item) => item.Builtin == def.Id);
            var obj = world.Objects.FirstOrDefault((item) => item.Id == def.ObjectId);
            if (piece == null)
            {
                if (obj == null) continue;
                before[obj.Id] = obj.Copy();
                world.Objects = world.Objects.Where((item) => item.Id != def.ObjectId).ToList();
                touched.Add(def.ObjectId);
                shifted.Add(def.ObjectId);
                continue;
            }
            var baked = Baked(def.ObjectId, AshBathOn(world));
            if (baked == null) continue;
            if (obj == null)
            {
                // Gone for some other reason than a clear here (taken away by the sim or a test): leave it.
                if (!shifted.Contains(def.ObjectId)) continue;
                // Cleared and put back (undo): a fresh copy of the baked object.
                obj = baked.Copy();
                world.Objects = world.Objects.Concat(new[] { obj }).ToList();
            }
            var (turn, x, z) = Builtins.Pose(model, piece);
            var use = Builtins.Carry(def, turn, x, z, baked.UseX, baked.UseZ);
            var quarter = ((int)Math.Round(turn / (Math.PI / 2)) % 2 + 2) % 2 == 1;
            var block = baked.Block == null ? null : quarter ? new Block(baked.Block.Sz, baked.Block.Sx) : new Block(baked.Block.Sx, baked.Block.Sz);
            var same = Math.Abs(obj.X - x) < 1e-6 && Math.Abs(obj.Z - z) < 1e-6 && Math.Abs(obj.Yaw - (baked.Yaw + turn)) < 1e-6;
            if (same) continue;
            before[obj.Id] = obj.Copy();
            obj.X = x;
            obj.Z = z;
            obj.Yaw = baked.Yaw + turn;
            obj.UseX = use.X;
            obj.UseZ = use.Z;
            obj.Block = block;
            if (!loading) obj.OccupantId = null;
            touched.Add(obj.Id);
            shifted.Add(obj.Id);
        }
        // Ones moved before that the shell no longer governs go back where the lane has them.
        foreach (var id in shifted.ToList())
        {
            if (governed.Contains(id)) continue;
            shifted.Remove(id);
            var baked = Baked(id, AshBathOn(world));
            if (baked == null) continue;
            var obj = world.Objects.FirstOrDefault((item) => item.Id == id);
            if (obj == null) world.Objects = world.Objects.Concat(new[] { baked.Copy() }).ToList();
            else
            {
                before[id] = obj.Copy();
                obj.X = baked.X;
                obj.Z = baked.Z;
                obj.Yaw = baked.Yaw;
                obj.UseX = baked.UseX;
                obj.UseZ = baked.UseZ;
                obj.Block = baked.Block;
                obj.OccupantId = null;
            }
            touched.Add(id);
        }
        if (touched.Count > 0 && !loading) LetGoOf(world, touched, before);
    }

    static Dictionary<string, SimObject>? BAKED;
    static SimObject? BATH_TUB;

    static SimObject InBathroom(SimObject tub)
    {
        tub.UseX = AshBath.TUB_USE.X;
        tub.UseZ = AshBath.TUB_USE.Z;
        return tub;
    }

    /// <summary>
    /// The bathroom's own furniture as this world has it: where Ash House's is walled in, the tub is used from inside the
    /// room (the layout's spot is where the wall now stands). A tub the shell has moved is put right by <see cref="SyncBuiltins"/>.
    /// </summary>
    public static void SettleBath(World world)
    {
        if (!AshBathOn(world)) return;
        if (world.Objects.FirstOrDefault((obj) => obj.Id == AshBath.TUB) is { } tub) InBathroom(tub);
    }

    /// <summary>A builtin's object as the lane has it: a layout template, or a <see cref="Furnish"/> piece.</summary>
    static SimObject? Baked(string id, bool ashBath = false)
    {
        BAKED ??= Worlds.TemplateObjects().ToDictionary((obj) => obj.Id);
        if (ashBath && id == AshBath.TUB) return BATH_TUB ??= InBathroom(BAKED[id].Copy());
        if (BAKED.TryGetValue(id, out var template)) return template;
        var piece = Furnish.PieceById(id);
        if (piece == null) return null;
        return new SimObject
        {
            Id = piece.Id, Kind = piece.Kind, ChunkId = piece.ChunkId, Label = piece.Label, X = piece.X, Z = piece.Z, Yaw = piece.Yaw,
            UseX = piece.UseX, UseZ = piece.UseZ, Block = new Block(piece.Sx, piece.Sz), Fixture = piece.Fixture,
        };
    }

    static void LetGoOf(World world, HashSet<string> ids, Dictionary<string, SimObject> before)
    {
        foreach (var agent in world.Agents)
        {
            if (agent.Queue != null && agent.Queue.Any(item => ids.Contains(item.ObjectId))) agent.Queue = agent.Queue.Where(item => !ids.Contains(item.ObjectId)).ToList();
            var action = agent.Action;
            if (action?.Type == "use" && ids.Contains(action.ObjectId!))
            {
                before.TryGetValue(action.ObjectId!, out var was);
                Consent.Ended(world, agent);
                Actions.ReleaseObject(world, agent);
                if (agent.Action?.Type == "use" && was != null)
                {
                    var from = was.Copy();
                    from.OccupantId = null;
                    agent.Action.From = from;
                }
            }
            else if (action?.Type == "go" && action.Next!.Type == "use" && ids.Contains(action.Next.ObjectId!))
            {
                Actions.ReleaseObject(world, agent);
                Channels.DropTargeted(agent, ids);
                Actions.PromoteQueue(world, agent);
            }
            else
            {
                Channels.DropTargeted(agent, ids);
            }
        }
    }

    public static List<Wall> AdoptWalls(string structureId) => Layout.WALLS.Where(wall => wall.StructureId == structureId).ToList();

    /// <summary>
    /// The baked house the player is standing in becomes the shell they edit. <paramref name="ashBath"/>: Ash House has its
    /// bathroom walled in (<see cref="AshBathOn"/>), so that wall and its door come too, in place of the layout's stubs.
    /// </summary>
    public static HouseholdModel AdoptStructure(HouseholdModel model, string structureId, bool ashBath = false, bool joinery = false)
        => AdoptStructure(model, structureId, ashBath, joinery, legacy: false);

    static HouseholdModel AdoptStructure(HouseholdModel model, string structureId, bool ashBath, bool joinery, bool legacy)
    {
        var measured = joinery && !legacy && Layout.StructureById(structureId)?.Kind == "house";
        var bath = ashBath && structureId == AshBath.HOUSE;
        var next = Model.CloneModel(model);
        next.CityAnchor = new CityAnchor(0, 0, 0);
        next.ResidencePlaceId = structureId;
        next.Walls = new List<WallSegment>();
        next.Openings = new List<Opening>();
        next.AdoptedStructureId = structureId;
        if (joinery) next.AdoptedWindows = true;
        if (measured) next.LaneFacade = "measured";
        foreach (var wall in AdoptWalls(structureId))
        {
            if (bath && AshBath.Stub(wall.X, wall.Z, wall.Sx, wall.Sz)) continue;
            var alongX = wall.Sx >= wall.Sz;
            var a = alongX ? new Vec2(wall.X - wall.Sx / 2, wall.Z) : new Vec2(wall.X, wall.Z - wall.Sz / 2);
            var b = alongX ? new Vec2(wall.X + wall.Sx / 2, wall.Z) : new Vec2(wall.X, wall.Z + wall.Sz / 2);
            var length = JsMath.Hypot(b.X - a.X, b.Z - a.Z);
            if (length < 0.35 || length > 40) continue;
            var lift = measured && wall.Window ? LaneOpenings.Lift(structureId) : 0;
            var segment = new WallSegment
            {
                Id = $"kept-{structureId}-{next.Walls.Count}",
                A = a,
                B = b,
                Thickness = Math.Min(0.4, Math.Max(0.12, Math.Min(wall.Sx, wall.Sz))),
                Height = Math.Min(4.2, Math.Max(0.9, wall.H + lift)),
                Exterior = wall.Exterior ? "clapboard" : null,
                Interior = "plaster",
                Story = 0,
                Paid = 0,
            };
            var added = Validate.TryAddWall(next, segment);
            if (!added.Ok) continue;
            next = added.Value;
            if (!joinery || !wall.Exterior || !wall.Window) continue;
            if (measured)
            {
                foreach (var opening in LaneOpenings.Windows(segment.Id, length, lift))
                    next = Validate.TryAddOpening(next, opening).Value;
                continue;
            }
            // Non-residential structures and recognition of the old drawing in saved games.
            var pane = Joinery.Card("window-porch");
            var count = Math.Max(1, (int)JsMath.Round(length / 3.2));
            for (var i = 0; i < count; i++)
            {
                var opening = pane.Make($"{segment.Id}-light-{i}", segment.Id, (i + 0.5) * length / count);
                var glazed = Validate.TryAddOpening(next, opening with { Paid = 0 });
                if (glazed.Ok) next = glazed.Value;
            }
        }
        // The lane mesh fills a gap between wall ends. Give the player an editable door there.
        if (joinery && Layout.StructureById(structureId) is { DoorX: double doorX } house)
        {
            var z = house.MinZ >= 0 ? house.MinZ : house.MaxZ;
            var front = next.Walls.Where(w => w.A.Z == z && w.B.Z == z);
            var left = front.Where(w => w.B.X < doorX).MaxBy(w => w.B.X);
            var right = front.Where(w => w.A.X > doorX).MinBy(w => w.A.X);
            if (left != null && right != null)
            {
                var lintel = left with { Id = $"entry-{structureId}", A = left.B, B = right.A };
                var span = Validate.TryAddWall(next, lintel);
                if (span.Ok)
                {
                    var door = Joinery.Card("door-orchard").Make($"front-{structureId}", lintel.Id, doorX - left.B.X);
                    if (measured) door = LaneOpenings.Front(door, structureId == AshBath.HOUSE);
                    var fitted = Validate.TryAddOpening(span.Value, door with { Paid = 0 });
                    if (fitted.Ok) next = fitted.Value;
                }
            }
        }
        if (bath)
        {
            var closed = Validate.TryAddWall(next, AshBath.Wall());
            if (closed.Ok) next = closed.Value;
            var door = Validate.TryAddOpening(next, AshBath.Door());
            if (door.Ok) next = door.Value;
        }
        next.AdoptedStructureId = structureId;
        var covered = Stories.CoverClosedRooms(next);
        foreach (var roof in covered.Roofs ?? new List<RoofSpan>())
        {
            if (!string.IsNullOrEmpty(roof.RoomId)) roof.Paid = 0;
        }
        // The house's own furnishings come into the shell too, so they can be moved, finished or cleared.
        if (structureId == "ash-house") return Builtins.Adopt(AshLoft.AddAshLoft(covered));
        return Builtins.Adopt(covered);
    }

    public static bool InteriorPartition(string? wallId) => wallId?.StartsWith("interior-", StringComparison.Ordinal) == true;

    // Only the seven houses and their historical layouts. Never expose these mutable
    // models to editing. Rebuilding a furnished baseline for every brush stroke is costly.
    static readonly System.Collections.Concurrent.ConcurrentDictionary<(string Lot, bool Bath, bool Windows, bool Legacy), HouseholdModel> LaneModels = new();

    static bool Spaced(HouseholdModel model) => model.LaneFacade == "spaced" ||
        model.LaneFacade == null && model.Openings.Any(o => o.Id == $"front-{model.AdoptedStructureId}" && o.Width == 1.1 && o.Height == 2.15);

    static HouseholdModel Baseline(HouseholdModel model, bool ashBath, bool matchLegacy = true) =>
        LaneModels.GetOrAdd((model.AdoptedStructureId!, ashBath, model.AdoptedWindows == true, matchLegacy && Spaced(model)),
            key => AdoptStructure(Sample.CreateHousehold("lane", key.Lot), key.Lot, key.Bath, key.Windows, key.Legacy));

    // Only opt an older save in when it was showing the original lane house on entry.
    // Keep its old spacing even if the first thing moved is the telltale front door.
    public static void BeginFacadeEdit(HouseholdModel opened, HouseholdModel edited, bool ashBath)
    {
        if (edited.LaneFacade == null && opened.AdoptedStructureId is { } lot && edited.AdoptedStructureId == lot &&
            Layout.StructureById(lot)?.Kind == "house" && OriginalShell(opened, ashBath).Walls && !OriginalShell(edited, ashBath).Walls)
            edited.LaneFacade = Spaced(opened) ? "spaced" : "measured";
    }

    static bool SameRun(WallSegment a, WallSegment b) =>
        (a.Id, a.A, a.B, a.Height, a.Thickness, a.Story ?? 0) == (b.Id, b.A, b.B, b.Height, b.Thickness, b.Story ?? 0);

    static bool SameOpening(Opening a, Opening b) =>
        (a.Id, a.WallId, a.Along, a.Width, a.Height, a.Kind, a.Style, a.Sill) ==
        (b.Id, b.WallId, b.Along, b.Width, b.Height, b.Kind, b.Style, b.Sill);

    public static bool OriginalBath(HouseholdModel model) =>
        model.Walls.Find(w => w.Id == AshBath.WALL_ID) is { } wall && SameRun(wall, AshBath.Wall()) &&
        model.Openings.Find(o => o.Id == AshBath.DOOR_ID) is { } door && SameOpening(door, AshBath.Door());

    public record LaneChange(WallSegment Original, bool PaintOnly, Opening[] WindowsKept);

    /// <summary>Changes to imported runs only. Newly built walls and the added bathroom are always kit geometry.</summary>
    public static IEnumerable<LaneChange> ChangedRuns(HouseholdModel model, bool ashBath)
    {
        if (model.LaneFacade == null || model.AdoptedStructureId == null || model.Foundation?.Height > 0) yield break;
        var original = Baseline(model, ashBath);
        foreach (var old in original.Walls)
        {
            if ((old.Story ?? 0) != 0 || old.Id == AshBath.WALL_ID) continue;
            var wall = model.Walls.Find(w => w.Id == old.Id);
            var same = wall != null && SameRun(old, wall);
            var before = original.Openings.Where(o => o.WallId == old.Id).ToArray();
            var after = model.Openings.Where(o => o.WallId == old.Id).ToArray();
            var kept = same ? before.Where(o => after.Any(n => SameOpening(o, n))).ToArray() : [];
            var intact = same && kept.Length == before.Length && kept.Length == after.Length;
            if (intact && old.Exterior == wall!.Exterior) continue;
            yield return new(old with { }, intact, kept.Where(o => o.Kind == "window").Select(o => o with { }).ToArray());
        }
    }

    /// <summary>Which original lane meshes can still be used in play. Prices and save key order
    /// have no bearing on the drawing. A window change leaves the original roof in place.</summary>
    public static (bool Walls, bool Roof) OriginalShell(HouseholdModel model, bool ashBath, bool matchLegacy = true)
    {
        if (model.AdoptedStructureId is not { } lot || HomePlots.Find(lot) != null ||
            Layout.StructureById(lot) == null || model.Foundation?.Height > 0) return (false, false);
        // Compare a previously adopted home against its own generation of the shell.
        // This affects only the drawing. Never replace openings in the player's model.
        var original = Baseline(model, ashBath, matchLegacy);
        var shell = model.Walls.Where(w => !InteriorPartition(w.Id)).ToArray();
        var sameShape = shell.Length == original.Walls.Count && shell.Zip(original.Walls, SameRun).All(x => x);
        var openings = model.Openings.Where(o => !InteriorPartition(o.WallId)).ToArray();
        var walls = sameShape && shell.Select(w => w.Exterior).SequenceEqual(original.Walls.Select(w => w.Exterior)) &&
            openings.Length == original.Openings.Count && openings.Zip(original.Openings, SameOpening).All(x => x);
        // The roof rests on the perimeter, not on a movable room divider.
        var perimeter = sameShape || model.LaneFacade != null &&
            shell.Where(w => w.Exterior != null).Select(w => (w.Id, w.A, w.B, w.Height, w.Thickness, w.Story ?? 0))
                .SequenceEqual(original.Walls.Where(w => w.Exterior != null).Select(w => (w.Id, w.A, w.B, w.Height, w.Thickness, w.Story ?? 0)));
        var roof = perimeter && model.Roofs.Select(r => (r.A, r.B, r.Depth, r.Eave, r.Rise, r.Covering, r.Color, r.Form, r.Chimney, r.Dormer, r.Story ?? 0))
            .SequenceEqual(original.Roofs.Select(r => (r.A, r.B, r.Depth, r.Eave, r.Rise, r.Covering, r.Color, r.Form, r.Chimney, r.Dormer, r.Story ?? 0)));
        return (walls, roof);
    }

    public static WalkField FieldFromModel(HouseholdModel model) => Occupy.FieldFromModel(model);
}

using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Js;
using Hearth.Core.Sim.Look;

namespace Hearth.Core.Sim;

/// <summary>world.ts: the starting lane.</summary>
public static partial class Worlds
{
    /// <summary>A starting person's look, wearing and appearance from a v1 flat look.</summary>
    static (LookV2 Look, Wearing Wearing, Appearance Appearance) Dressed(double seed, string id, Appearance flat)
    {
        var h = JsInt.ToUint32(seed);
        if (h == 0) h = 1;
        foreach (var ch in id) h = JsInt.ToUint32(JsInt.Imul(JsInt.ToInt32(JsInt.ToUint32(h) ^ (uint)ch), 16777619));
        var look = LookMigrate.LookFromV1(flat, LookData.CATALOGUE, new RngStream(h).Next);
        var wearing = new Wearing { Occasion = "everyday", Outfit = look.Outfits["everyday"][0].Id };
        return (look, wearing, LookProject.WornLook(look, wearing, LookData.CATALOGUE));
    }

    static Household Ash() => new() { Id = "ash", Name = "Ash House", HomeChunkId = "ash-house", MemberIds = new() { "mira", "jonah" }, Tenure = "rent" };
    static Household Birch() => new() { Id = "birch", Name = "Birch House", HomeChunkId = "birch-house", MemberIds = new() { "adele", "ren" }, Tenure = "rent" };
    static Household Maple() => new() { Id = "maple", Name = "Maple House", HomeChunkId = "maple-house", MemberIds = new() { "nia" }, Tenure = "own" };
    // The four houses that stood empty: each has one resident who owns it and leaves for an open shift.
    static Household Cedar() => new() { Id = "cedar", Name = "Cedar House", HomeChunkId = "cedar-house", MemberIds = new() { "soren" }, Tenure = "own" };
    static Household Willow() => new() { Id = "willow", Name = "Willow House", HomeChunkId = "willow-house", MemberIds = new() { "maren" }, Tenure = "own" };
    static Household Moss() => new() { Id = "moss", Name = "Moss House", HomeChunkId = "moss-house", MemberIds = new() { "tess" }, Tenure = "own" };
    static Household Orchard() => new() { Id = "orchard", Name = "Orchard House", HomeChunkId = "orchard-house", MemberIds = new() { "hugo" }, Tenure = "own" };

    static Agent Resident(double seed, string id, string name, string? role, double x, double z, double yaw, NeedValues needs, Traits traits, double money, Appearance flat, Household home)
    {
        var ageYears = Aging.KnownAge(id);
        var (look, wearing, appearance) = Dressed(seed, id, flat);
        // `{ ...partial, role, householdId, ... }`: the player's partial names its role up front.
        var keys = role != null
            ? new[] { "id", "name", "role", "x", "z", "yaw", "needs", "traits", "money", "look", "wearing", "householdId", "homeChunkId", "ageYears", "lifeStage", "action", "memory", "socialCooldown", "thinkAt" }
            : new[] { "id", "name", "x", "z", "yaw", "needs", "traits", "money", "look", "wearing", "role", "householdId", "homeChunkId", "ageYears", "lifeStage", "action", "memory", "socialCooldown", "thinkAt" };
        return JsJson.WithKeys(new Agent
        {
            Id = id,
            Name = name,
            Role = role ?? "resident",
            X = x,
            Z = z,
            Yaw = yaw,
            Needs = needs,
            Traits = traits,
            Money = money,
            Look = look,
            Wearing = wearing,
            Appearance = appearance,
            HouseholdId = home.Id,
            HomeChunkId = home.HomeChunkId,
            AgeYears = ageYears,
            LifeStage = Aging.LifeStageOf(ageYears),
            Action = null,
            Memory = new List<Memory>(),
            SocialCooldown = 0,
            ThinkAt = 0,
        }, keys);
    }

    static string FixtureFor(PropTemplate prop)
    {
        if (prop.Id.Contains("bookcase")) return "bookcase";
        if (prop.Id.Contains("stereo")) return "stereo";
        if (prop.Id.Contains("seat") || prop.Id.Contains("chair")) return "seat";
        if (prop.Id.Contains("table")) return "table";
        return prop.Kind switch
        {
            "bed" => "bed",
            "fridge" => "larder",
            "desk" => "desk",
            "grill" => "grill",
            "bench" => "bench",
            "cupboard" => "cupboard",
            "washer" => "washer",
            "dryer" => "dryer",
            "toilet" => "toilet",
            "sink" => "sink",
            "shower" => "shower",
            "tub" => "tub",
            "phone" => "phone",
            "bookcase" => "bookcase",
            "sofa" => "lounge",
            "lamp" => "lamp",
            "television" => "television",
            _ => "counter",
        };
    }

    /// <summary>The authored furniture of the lot, fresh: every piece free, lamps lit.</summary>
    static readonly string[] GROUND_KEYS = { "id", "kind", "chunkId", "label", "x", "z", "yaw", "useX", "useZ", "block", "servings", "fixture", "lit", "occupantId" };
    /// <summary>The loft pieces: `{ ...piece, chunkId, block, servings: null, story: 1 }`.</summary>
    static readonly string[] LOFT_KEYS = { "id", "kind", "label", "x", "z", "yaw", "useX", "useZ", "block", "chunkId", "servings", "story", "fixture", "lit", "occupantId" };

    public static List<SimObject> TemplateObjects() => Layout.PROP_TEMPLATES.Select(prop => JsJson.WithKeys(new SimObject
    {
        Id = prop.Id,
        Kind = prop.Kind,
        ChunkId = prop.ChunkId,
        Label = prop.Label,
        X = prop.X,
        Z = prop.Z,
        Yaw = prop.Yaw,
        UseX = prop.UseX,
        UseZ = prop.UseZ,
        Block = prop.Block != null ? new Block(prop.Block.Sx, prop.Block.Sz) : null,
        Servings = prop.Servings,
        Story = prop.Story,
        Fixture = FixtureFor(prop),
        Lit = prop.Kind == "lamp" ? true : null,
        OccupantId = null,
    }, prop.Story != null ? LOFT_KEYS : GROUND_KEYS)).ToList();

    static NeedValues Needs4(double hunger, double energy, double social, double purpose) => new() { Hunger = hunger, Energy = energy, Social = social, Purpose = purpose };

    static Traits T(double sociability, double diligence, bool nightOwl, double playfulness, double neatness) =>
        new() { Sociability = sociability, Diligence = diligence, NightOwl = nightOwl, Playfulness = playfulness, Neatness = neatness };

    static Appearance Look(params (string, object)[] patch) => Appearances.MakeAppearance(patch);

    public static World CreateWorld(double seed = 1)
    {
        var rng = (double)JsInt.ToUint32(seed);
        if (rng == 0) rng = 1;
        var ash = Ash();
        var birch = Birch();
        var maple = Maple();
        var cedar = Cedar();
        var willow = Willow();
        var moss = Moss();
        var orchard = Orchard();
        var world = new World
        {
            SchemaVersion = SimSchema.SCHEMA_VERSION,
            Seed = seed,
            Rng = rng,
            Clock = new Clock { Day = 1, Minute = 9 * 60 + 24, TimeScale = Time.DEFAULT_TIMESCALE, Accumulator = 0 },
            AgeYearsPerDay = Aging.DEFAULT_YEARS_PER_DAY,
            Neighborhood = new NeighborhoodRecord(),
            Agents = new List<Agent>
            {
                Resident(seed, "mira", "Mira Ellison", "player", 12.9, 6.45, -1.752, Needs4(72, 78, 64, 70), T(0.55, 0.62, false, 0.58, 0.5), 24, Look(
                    ("frame", "feminine"), ("height", 0.48), ("weight", 0.42), ("muscle", 0.35), ("chest", 0.55), ("waist", 0.42), ("hips", 0.6),
                    ("skin", "#e2ab85"), ("eye", "#5d7a3c"), ("hair", "long"), ("hairColor", "#b5522a"),
                    ("eyeSize", 0.62), ("lips", 0.6), ("cheeks", 0.55), ("jaw", 0.42), ("browArch", 0.6), ("blush", 0.4), ("lipTint", 0.5), ("liner", 0.5), ("lipColor", "#b8615c"),
                    ("topStyle", "croptop"), ("top", "#c8202c"), ("topAccent", "#f4f1ec"), ("bottomStyle", "jeans"), ("bottom", "#4a5a7a"), ("shoeStyle", "sneakers"), ("shoes", "#f4f1ec"),
                    ("belt", "pink"), ("necklace", "pendant"), ("earrings", "studs"), ("freckles", 0.7), ("smile", 0.6)), ash),
                Resident(seed, "jonah", "Jonah Ellison", null, 24.0, 1.05, -0.87, Needs4(38, 74, 58, 66), T(0.86, 0.34, false, 0.88, 0.24), 18, Look(
                    ("frame", "masculine"), ("height", 0.72), ("weight", 0.36), ("muscle", 0.7), ("shoulders", 0.68), ("chest", 0.6), ("waist", 0.42), ("hips", 0.4),
                    ("skin", "#efc4a4"), ("eye", "#4f7fae"), ("hair", "sidepart"), ("hairColor", "#d9a860"),
                    ("jaw", 0.62), ("chin", 0.6), ("browWeight", 0.6), ("noseSize", 0.55), ("lips", 0.45), ("blush", 0.05), ("lipTint", 0.05), ("liner", 0.05),
                    ("topStyle", "tee"), ("top", "#2f6f8f"), ("topAccent", "#f4f1ec"), ("print", "star"), ("belt", "brown"), ("bottomStyle", "trousers"), ("bottom", "#4b4f44"), ("shoeStyle", "sneakers"), ("shoes", "#2a2a2e")), ash),
                Resident(seed, "adele", "Adele Voss", null, 7.1, 10.05, 0, Needs4(70, 76, 62, 34), T(0.36, 0.92, false, 0.2, 0.9), 42, Look(
                    ("frame", "feminine"), ("height", 0.3), ("weight", 0.3), ("muscle", 0.45), ("shoulders", 0.4), ("chest", 0.4), ("waist", 0.4), ("hips", 0.45),
                    ("skin", "#94603c"), ("eye", "#4a2c17"), ("hair", "bob"), ("hairColor", "#17120f"),
                    ("jaw", 0.36), ("cheeks", 0.42), ("eyeSize", 0.55), ("eyeTilt", 0.62), ("noseWidth", 0.55), ("lips", 0.66), ("blush", 0.2), ("lipTint", 0.6), ("liner", 0.6), ("lipColor", "#8a3d52"),
                    ("topStyle", "collar"), ("top", "#f4f1ec"), ("topAccent", "#2c3e6b"), ("bottomStyle", "skirt"), ("bottom", "#2c3e6b"), ("shoeStyle", "flats"), ("shoes", "#1f1d22"),
                    ("necklace", "pearls"), ("earrings", "hoops")), birch),
                Resident(seed, "ren", "Ren Park", null, 21.15, 4.55, 0.9, Needs4(64, 68, 36, 60), T(0.48, 0.4, true, 0.74, 0.36), 15, Look(
                    ("frame", "masculine"), ("height", 0.5), ("weight", 0.5), ("muscle", 0.4), ("shoulders", 0.5), ("chest", 0.45), ("waist", 0.52), ("hips", 0.5),
                    ("skin", "#e8c4a4"), ("eye", "#3f7f6a"), ("hair", "crop"), ("hairColor", "#3a2619"),
                    ("jaw", 0.5), ("cheeks", 0.58), ("eyeSize", 0.5), ("eyeTilt", 0.58), ("noseSize", 0.42), ("lips", 0.5), ("blush", 0.05), ("lipTint", 0.05), ("liner", 0.05),
                    ("topStyle", "hoodie"), ("top", "#f0c94a"), ("topAccent", "#f4f1ec"), ("bottomStyle", "shorts"), ("bottom", "#4a5a7a"), ("shoeStyle", "boots"), ("shoes", "#5a3a22")), birch),
                Resident(seed, "nia", "Nia Calder", null, 10, -16, Math.PI, Needs4(70, 74, 52, 64), T(0.42, 0.58, false, 0.4, 0.66), 22, Look(
                    ("frame", "feminine"), ("height", 0.58), ("weight", 0.48), ("muscle", 0.4), ("shoulders", 0.46), ("chest", 0.5), ("waist", 0.46), ("hips", 0.55),
                    ("skin", "#c48862"), ("eye", "#6a3a28"), ("hair", "pony"), ("hairColor", "#1c140f"),
                    ("jaw", 0.4), ("cheeks", 0.5), ("eyeSize", 0.58), ("lips", 0.55), ("blush", 0.25), ("lipTint", 0.35),
                    ("topStyle", "sweater"), ("top", "#6e8f72"), ("topAccent", "#f4f1ec"), ("bottomStyle", "trousers"), ("bottom", "#3d342c"), ("shoeStyle", "flats"), ("shoes", "#2a2420")), maple),
                Resident(seed, "soren", "Soren Hale", null, -27.2, 9.2, Math.PI, Needs4(62, 70, 48, 40), T(0.35, 0.72, false, 0.55, 0.4), 18, Look(
                    ("frame", "masculine"), ("height", 0.62), ("weight", 0.52), ("muscle", 0.62), ("shoulders", 0.62), ("chest", 0.55), ("waist", 0.48), ("hips", 0.44),
                    ("skin", "#d7a57a"), ("eye", "#6b4a26"), ("hair", "crop"), ("hairColor", "#3a2618"),
                    ("jaw", 0.6), ("chin", 0.55), ("browWeight", 0.58), ("noseSize", 0.5), ("lips", 0.45), ("blush", 0.05), ("lipTint", 0.05), ("liner", 0.05), ("freckles", 0.3),
                    ("topStyle", "tee"), ("top", "#6a8f4a"), ("topAccent", "#f4f1ec"), ("belt", "brown"), ("bottomStyle", "jeans"), ("bottom", "#4a4034"), ("shoeStyle", "boots"), ("shoes", "#5a3a22")), cedar),
                Resident(seed, "maren", "Maren Holt", null, -13.2, -16.5, 0, Needs4(66, 58, 44, 36), T(0.28, 0.8, true, 0.33, 0.7), 27, Look(
                    ("frame", "feminine"), ("height", 0.44), ("weight", 0.46), ("muscle", 0.42), ("shoulders", 0.44), ("chest", 0.5), ("waist", 0.44), ("hips", 0.56),
                    ("skin", "#e8c4a4"), ("eye", "#3f7f6a"), ("hair", "long"), ("hairColor", "#6b3a28"),
                    ("jaw", 0.4), ("cheeks", 0.52), ("eyeSize", 0.56), ("browArch", 0.55), ("lips", 0.55), ("blush", 0.3), ("lipTint", 0.4), ("liner", 0.3), ("lipColor", "#d98a7e"),
                    ("topStyle", "cardigan"), ("top", "#c47a52"), ("topAccent", "#f4f1ec"), ("bottomStyle", "trousers"), ("bottom", "#3d342c"), ("shoeStyle", "boots"), ("shoes", "#2a2420"),
                    ("earrings", "studs")), willow),
                Resident(seed, "tess", "Tess Quinn", null, -29.2, -15.2, 0, Needs4(74, 72, 40, 48), T(0.7, 0.64, false, 0.36, 0.78), 31, Look(
                    ("frame", "feminine"), ("height", 0.36), ("weight", 0.4), ("muscle", 0.4), ("shoulders", 0.42), ("chest", 0.46), ("waist", 0.42), ("hips", 0.5),
                    ("skin", "#c48862"), ("eye", "#4a2c17"), ("hair", "bob"), ("hairColor", "#1c140f"),
                    ("jaw", 0.38), ("cheeks", 0.55), ("eyeSize", 0.6), ("lips", 0.6), ("smile", 0.6), ("blush", 0.25), ("lipTint", 0.45), ("liner", 0.4), ("lipColor", "#b8615c"),
                    ("topStyle", "collar"), ("top", "#f4f1ea"), ("topAccent", "#5e8a84"), ("bottomStyle", "trousers"), ("bottom", "#5e8a84"), ("shoeStyle", "flats"), ("shoes", "#1f1d22"),
                    ("necklace", "chain")), moss),
                Resident(seed, "hugo", "Hugo Pell", null, 25.2, -15.4, 0, Needs4(68, 66, 55, 32), T(0.22, 0.84, false, 0.48, 0.6), 16, Look(
                    ("frame", "masculine"), ("height", 0.55), ("weight", 0.58), ("muscle", 0.4), ("shoulders", 0.52), ("chest", 0.52), ("waist", 0.6), ("hips", 0.5),
                    ("skin", "#efc4a4"), ("eye", "#7f8e9c"), ("hair", "sidepart"), ("hairColor", "#2a241c"),
                    ("jaw", 0.55), ("chin", 0.5), ("browWeight", 0.66), ("noseSize", 0.6), ("lips", 0.42), ("ears", 0.55), ("blush", 0.05), ("lipTint", 0.05), ("liner", 0.05),
                    ("topStyle", "sweater"), ("top", "#3e4c66"), ("topAccent", "#f4f1ec"), ("bottomStyle", "trousers"), ("bottom", "#c4a574"), ("shoeStyle", "flats"), ("shoes", "#5a3a22")), orchard),
            },
            Objects = TemplateObjects(),
            Relationships = new List<Relationship>
            {
                new() { A = "adele", B = "mira", Affinity = 18, Talks = 1 },
                new() { A = "jonah", B = "mira", Affinity = 46, Talks = 4 },
                new() { A = "mira", B = "ren", Affinity = 14, Talks = 0 },
                new() { A = "adele", B = "jonah", Affinity = 22, Talks = 1 },
                new() { A = "jonah", B = "ren", Affinity = 16, Talks = 0 },
                new() { A = "adele", B = "ren", Affinity = 11, Talks = 0 },
                new() { A = "nia", B = "soren", Affinity = 14, Talks = 1 },
                new() { A = "maren", B = "soren", Affinity = 11, Talks = 0 },
                new() { A = "maren", B = "tess", Affinity = 18, Talks = 1 },
                new() { A = "hugo", B = "tess", Affinity = 9, Talks = 0 },
                new() { A = "hugo", B = "nia", Affinity = 16, Talks = 1 },
            },
            Society = null!,
            Households = new List<Household> { ash, birch, maple, cedar, willow, moss, orchard },
            Visits = new List<Visit>
            {
                new() { GuestId = "adele", HostHouseholdId = "ash" },
                new() { GuestId = "ren", HostHouseholdId = "ash" },
            },
            ActiveChunks = new List<string>(),
            Control = new Control { WishX = 0, WishZ = 0, Interact = false },
            MoneyMode = "simple",
            ShiftRun = new List<string>(),
            ShiftBank = new OrderedMap<double>(),
            Economy = null!,
            EconomyRemainder = 0,
            BondCity = null!,
            Building = null!,
            BuildRevision = 0,
            Duties = Duties.SeedDuties(),
            ShopBank = 0,
        };
        var opened = world.Clock.Day * 1440 + world.Clock.Minute;
        foreach (var visit in world.Visits) visit.Since = opened;
        foreach (var agent in world.Agents)
        {
            agent.Motives = Needs.StartingMotives(agent.Needs);
            agent.NeedSet = agent.Role == "player" ? "simple" : "wellbeing";
            agent.Goals = Goals.SeedGoals(agent, opened);
        }
        world.Neighborhood = BlockLife.FreshNeighborhood(world);
        Streams.ApplyStream(world);
        Link.AttachModules(world);
        var jonah = world.Agents.First(agent => agent.Id == "jonah");
        var adele = world.Agents.First(agent => agent.Id == "adele");
        var ren = world.Agents.First(agent => agent.Id == "ren");
        jonah.Action = new Action { Type = "go", Waypoints = new List<Waypoint> { new(21.2, 3.3) }, Next = Followup.Idle(), Stuck = 0 };
        jonah.ThinkAt = 1 * 1440 + 9 * 60 + 80;
        adele.Action = new Action { Type = "use", ObjectId = "ash-sofa", Verb = "sit", Clip = "sit", Remaining = 40, Stage = "hold", Label = "Sit" };
        var sofa = world.Objects.FirstOrDefault(obj => obj.Id == "ash-sofa");
        if (sofa != null) sofa.OccupantId = adele.Id;
        ren.Action = new Action { Type = "talk", PartnerId = "adele", Remaining = 25 };
        SocialModel.EnsureSociety(world);
        // The parity world keeps the base sim's day (Rhythm off): its golden snapshots replay it. Play opens CreateLane.
        Town.Ensure(world).Rhythm = false;
        return world;
    }
}

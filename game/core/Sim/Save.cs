using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using Hearth.Core.Js;
using Hearth.Core.Sim.Look;

namespace Hearth.Core.Sim;

/// <summary>
/// save.ts: the JSON save. <see cref="SaveWorld"/> writes the same text as the TypeScript
/// serializeWorld for the same world; <see cref="LoadWorld"/> reads a TypeScript save and repairs it
/// the way deserializeWorld does, so saving it again gives the TypeScript's text too.
///
/// The save is read with <see cref="JsJson.Lenient"/>: a value of the wrong JSON type (a string where
/// a number belongs, `outfits: 7`) reads as NaN or null and is repaired as the TypeScript repairs it.
/// Missing keys and nulls are repaired as in the TypeScript. A wrong-typed value the TypeScript keeps
/// as it is (it checks nothing there) cannot be held by the typed world and reads as NaN or null.
/// </summary>
public static class SaveFormat
{

    static void Write<T>(Utf8JsonWriter writer, string key, T value)
    {
        writer.WritePropertyName(key);
        JsonSerializer.Serialize(writer, value, JsJson.Options);
    }

    static void WriteWorld(Utf8JsonWriter writer, World world, bool typeScriptOnly)
    {
        SocialModel.EnsureSociety(world);
        RunNote.Take(world);
        writer.WriteStartObject();
        Write(writer, "schemaVersion", typeScriptOnly ? 2 : world.SchemaVersion);
        Write(writer, "seed", world.Seed);
        Write(writer, "rng", world.Rng);
        Write(writer, "clock", world.Clock);
        Write(writer, "ageYearsPerDay", world.AgeYearsPerDay);
        Write(writer, "neighborhood", new NeighborhoodRecord
        {
            Bustle = world.Neighborhood.Bustle,
            Pull = world.Neighborhood.Pull,
            ResidentIds = world.Neighborhood.ResidentIds,
            OpenShopIds = world.Neighborhood.OpenShopIds,
            Drift = world.Neighborhood.Drift,
        });
        // The appearance is derived from look + wearing and is never saved ([JsonIgnore] on Agent).
        Write(writer, "agents", world.Agents);
        Write(writer, "objects", typeScriptOnly ? world.Objects.Where((obj) => !Club.Is(obj)).ToList() : world.Objects);
        Write(writer, "relationships", world.Relationships);
        // Affinity saturation can erase the last remaining effect between nudges.
        if (!typeScriptOnly) foreach (var row in world.Society.Feelings) BondLedger.Trim(row);
        Write(writer, "society", world.Society);
        Write(writer, "households", world.Households);
        Write(writer, "visits", world.Visits);
        Write(writer, "activeChunks", world.ActiveChunks);
        Write(writer, "moneyMode", world.MoneyMode == "tracked" ? "tracked" : "simple");
        Write(writer, "shiftRun", world.ShiftRun);
        Write(writer, "shiftBank", world.ShiftBank);
        Write(writer, "economy", world.Economy);
        Write(writer, "economyRemainder", world.EconomyRemainder);
        Write(writer, "bondCity", world.BondCity);
        if (typeScriptOnly) Write(writer, "building", world.Building);
        else
        {
            Write(writer, "buildings", world.Buildings);
            Write(writer, "buildingLot", world.BuildingLot);
            if (world.PlotOwners.Count > 0) Write(writer, "plotOwners", world.PlotOwners);
        }
        Write(writer, "buildRevision", world.BuildRevision);
        Write(writer, "duties", world.Duties);
        if (world.ShopBank is double bank) Write(writer, "shopBank", bank);
        if (world.Life != null) Write(writer, "life", world.Life);
        // Hearth's own (no TypeScript save has it): the street's calendar, happenings and notices.
        if (world.Town != null && !typeScriptOnly) Write(writer, "town", world.Town);
        if (world.Looks != null && !typeScriptOnly) Write(writer, "looks", world.Looks);
        if (world.Game != null && !typeScriptOnly) Write(writer, "game", world.Game);
        writer.WriteEndObject();
    }

    /// <summary>
    /// serializeWorld(world, savedAt): the save envelope as JSON text. `typeScriptOnly` leaves out
    /// what the TypeScript never wrote (<c>town</c>, the club's pieces), for comparing with the TypeScript's saves.
    /// </summary>
    public static string SaveWorld(World world, string? savedAt = null, bool typeScriptOnly = false)
    {
        savedAt ??= DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", System.Globalization.CultureInfo.InvariantCulture);
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Encoder = JsJson.Options.Encoder, SkipValidation = true }))
        {
            writer.WriteStartObject();
            Write(writer, "schemaVersion", typeScriptOnly ? 2 : SimSchema.SCHEMA_VERSION);
            writer.WriteString("savedAt", savedAt);
            if (!typeScriptOnly)
            {
                writer.WriteNumber("storyRoles", 1);
                writer.WriteNumber("closedStories", 1);
            }
            writer.WritePropertyName("world");
            WriteWorld(writer, world, typeScriptOnly);
            writer.WriteEndObject();
        }
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    static bool Has(JsObject value, string key) => value.JsonKeyOrder == null || value.JsonKeyOrder.Contains(key);

    static void Delete(JsObject value, string key) => JsJson.DeleteKey(value, key);

    /// <summary>A seed per agent for the migration's outfit choices: deterministic per save and person.</summary>
    static uint AgentSeed(World world, string id)
    {
        var h = JsInt.ToUint32(world.Seed);
        if (h == 0) h = 1;
        foreach (var ch in id) h = unchecked((h ^ ch) * 16777619u);
        return h == 0 ? 1 : h;
    }

    /// <summary>Schema 1 → 2: each flat appearance becomes a look whose Everyday outfit is what they wore.</summary>
    static void UpgradeV1toV2(World world)
    {
        foreach (var agent in world.Agents)
        {
            var flat = agent.JsonExtra != null && agent.JsonExtra.TryGetValue("appearance", out var element) ? element : default;
            var look = LookMigrate.LookFromV1(Appearances.NormalizeAppearance(flat), LookData.CATALOGUE, new RngStream(AgentSeed(world, agent.Id)).Next);
            agent.Look = look;
            agent.Wearing = new Wearing { Occasion = "everyday", Outfit = look.Outfits["everyday"][0].Id };
            agent.JsonExtra?.Remove("appearance");
            var order = (agent.JsonKeyOrder ?? Array.Empty<string>()).Where((key) => key != "appearance" && key != "look" && key != "wearing").ToList();
            order.Add("look");
            order.Add("wearing");
            agent.JsonKeyOrder = order.ToArray();
        }
        world.SchemaVersion = 2;
    }

    static void UpgradeV2toV3(World world)
    {
        // Reading "building" put the single model on its own lot, even when another family was played.
        var player = world.Agents.FirstOrDefault(a => a.Role == "player");
        if (world.Building?.AdoptedStructureId is { } lot && player != null && player.HomeChunkId != lot &&
            world.Economy?.Households.Any(h => h.Id == player.HouseholdId) == true)
        {
            // Version two didn't name a payer. A change of control didn't transfer the
            // building investment. Use the current resident, falling back for a vacant lot.
            var shell = world.Building;
            var resident = world.Households.FirstOrDefault(h => h.HomeChunkId == lot && h.MemberIds.Count > 0);
            BuildLife.RefundPurse(world, Building.Cost.ChargedTotal(shell), resident?.Id);
            Building.Cost.Transfer(shell, contents: true);
        }
        world.SchemaVersion = 3;
    }

    static readonly Dictionary<double, Action<World>> UPGRADES = new() { [1] = UpgradeV1toV2, [2] = UpgradeV2toV3 };

    /// <summary>deserializeWorld(raw): read a save, upgrade it to the current schema and repair it.</summary>
    public static World LoadWorld(string raw) => LoadWorld(raw, out _);

    internal static World LoadWorld(string raw, out double sourceVersion)
    {
        try
        {
            return Read(raw, out sourceVersion);
        }
        catch (Exception error) when (error is not InvalidDataException and not OutOfMemoryException)
        {
            // Damaged in a way nothing below repairs: a refusal the caller can tell the player of, not a crash.
            throw new InvalidDataException($"Save is damaged ({error.GetType().Name}: {error.Message})", error);
        }
    }

    static World Read(string raw, out double sourceVersion)
    {
        SaveCheck.Demand(raw);
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(raw);
        }
        catch (JsonException)
        {
            throw new InvalidDataException("Save is not valid JSON");
        }
        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Save is empty");
            var versionOk = root.TryGetProperty("schemaVersion", out var versionElement) && versionElement.ValueKind == JsonValueKind.Number;
            var version = versionOk ? versionElement.GetDouble() : double.NaN;
            sourceVersion = version;
            if (!versionOk || !(version == SimSchema.SCHEMA_VERSION || UPGRADES.ContainsKey(version)))
            {
                throw new InvalidDataException($"Unsupported save schema {(versionOk ? JsNumber.Format(version) : versionElement.ValueKind == JsonValueKind.Undefined ? "undefined" : versionElement.ToString())}");
            }
            if (!root.TryGetProperty("world", out var worldElement) || worldElement.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Save is missing simulation state");
            foreach (var key in new[] { "agents", "objects", "relationships" })
            {
                if (!worldElement.TryGetProperty(key, out var list) || list.ValueKind != JsonValueKind.Array) throw new InvalidDataException("Save is missing simulation state");
            }
            foreach (var agentElement in worldElement.GetProperty("agents").EnumerateArray())
            {
                if (agentElement.ValueKind != JsonValueKind.Object || !agentElement.TryGetProperty("needs", out var needs) || needs.ValueKind is JsonValueKind.Null or JsonValueKind.False)
                {
                    throw new InvalidDataException("Save agent is missing needs");
                }
            }
            var world = worldElement.Deserialize<World>(JsJson.Lenient)!;
            while (version != SimSchema.SCHEMA_VERSION)
            {
                UPGRADES[version](world);
                version += 1;
            }
            // (Once: a roof taken off since then is meant to be off.)
            if (!root.TryGetProperty("closedStories", out _) && world.Buildings != null)
                foreach (var lot in world.Buildings.Keys.ToList()) world.Buildings[lot] = Building.Stories.CloseOldStories(world.Buildings[lot]);
            return Repair(world, !root.TryGetProperty("storyRoles", out var roles) ||
                roles.ValueKind != JsonValueKind.Number || !roles.TryGetInt32(out var step) || step < 1);
        }
    }

    static double Clamp(double value) => !double.IsFinite(value) ? 0 : Math.Max(0, Math.Min(100, value));

    static World Repair(World world, bool legacyRoles)
    {
        foreach (var agent in world.Agents) RepairAgent(agent, world);
        foreach (var body in world.Life?.Crime?.Bodies ?? new()) if (body?.Left?.Who is { Id.Length: > 0 } unfound) RepairAgent(unfound, world);
        if (legacyRoles) SocialStories.RestoreRoles(world);
        world.Objects = RefreshFurniture(world.Objects);
        world.SchemaVersion = SimSchema.SCHEMA_VERSION;
        world.Control = new Control();
        world.ShopBank = world.ShopBank is double bank && double.IsFinite(bank) && bank >= 0 ? bank : 0;
        world.Visits = (world.Visits ?? new List<Visit>()).Where((visit) => visit != null && visit.GuestId != null && visit.HostHouseholdId != null).ToList();
        if (world.MoneyMode != "simple" && world.MoneyMode != "tracked") world.MoneyMode = "simple";
        world.ShiftRun = (world.ShiftRun ?? new List<string>()).Where((id) => id != null).ToList();
        var shiftBank = new OrderedMap<double>();
        foreach (var (key, value) in world.ShiftBank ?? new OrderedMap<double>())
        {
            if (double.IsFinite(value) && value >= 0) shiftBank[key] = value;
        }
        world.ShiftBank = shiftBank;
        world.Watch = null;
        HomeHousing.EnsureTenure(world);
        world.Buildings ??= new();
        world.PlotOwners = (world.PlotOwners ?? new()).Where(p => HomePlots.Find(p.Key) != null && world.Buildings.ContainsKey(p.Key)
            && world.Households.Any(h => h.Id == p.Value && (h.MemberIds.Count > 0 || Crime.Unfound(world, h.HomeChunkId)))
            && !world.Households.Any(h => h.HomeChunkId == p.Key && h.MemberIds.Count > 0)).ToDictionary();
        if (world.Buildings.Count == 0) world.Building = Link.EmptyLot();
        if (world.BuildingLot == null || !world.Buildings.ContainsKey(world.BuildingLot)) world.BuildingLot = world.Buildings.Keys.First();
        if (world.Economy == null || world.BondCity == null) Link.AttachModules(world);
        else Link.EnsureBondPeople(world);
        foreach (var lot in world.PlotOwners.Keys) HomePlots.RetireVacancies(world, lot);
        world.Economy = CleanPurses(world.Economy!);
        SocialModel.EnsureSociety(world);
        world.Duties = Duties.EnsureDuties(Has(world, "duties") ? world.Duties : null);
        world.AgeYearsPerDay = Aging.CleanAgeSpeed(Has(world, "ageYearsPerDay") ? world.AgeYearsPerDay : null);
        world.Neighborhood = BlockLife.CleanNeighborhood(world, Has(world, "neighborhood") ? world.Neighborhood : null);
        LifeSave.CleanWorld(world);
        // (Someone made or born before faces were kept with people: theirs is worked out once, from who they are and whose child.)
        foreach (var agent in world.Agents) if (Heads.Fill(world, agent.Id, agent.Look)) LookApply.SetLook(agent, agent.Look);
        foreach (var infant in world.Life?.Family?.Infants ?? new()) Heads.Fill(world, infant.Id, infant.Look);
        foreach (var infant in world.Life?.Family?.Infants ?? new()) if (infant.Look != null) PlayWardrobe.RefreshNight(infant.Look);
        Town.Ensure(world);
        BuildLife.SettleBath(world);
        Club.Ensure(world);
        BuildLife.SyncBuiltins(world, loading: true);
        if (Broken(world) is { } broken) throw new InvalidDataException($"Save is damaged ({broken})");
        ClearOfFittings(world);
        Upkeep.Labels(world);
        RunNote.Restore(world);
        Actions.JoinRoads(world);
        // (Their mood is worked out once a sim minute and not saved: worked out again now, not nought until the next.)
        foreach (var agent in world.Agents)
        {
            if (agent.Life == null) continue;
            // (What they feel, though, is as it was: from a memory faded since by a hair, someone came back sad, and the
            // whole lane's day went another way.)
            var (felt, feeling, mood) = (agent.Emotion, agent.Life.Feeling, agent.Life.Mood);
            Moods.Refresh(world, agent);
            agent.Emotion = felt;
            if (feeling != null) (agent.Life.Feeling, agent.Life.Mood) = (feeling, mood);
        }
        return world;
    }

    /// <summary>How far before a workplace its bench, its barrow, its rail or the posts of its porch reach, and somebody beside them (m).</summary>
    const double YARD = 1.85;

    /// <summary>A workplace has been furnished since: whoever was saved where a piece now stands is on the clear floor beside it, and who was at work there is at their work.</summary>
    static void ClearOfFittings(World world)
    {
        foreach (var agent in world.Agents)
        {
            if ((agent.Story ?? 0) != 0 || Workplaces.WORK_SITES.FirstOrDefault(room => agent.X > room.MinX && agent.X < room.MaxX && agent.Z > room.MinZ - YARD && agent.Z < room.MaxZ) is not { } site) continue;
            if (site.Tools.Exists(tool => JsMath.Hypot(Math.Max(0, Math.Abs(agent.X - tool.X) - tool.Sx / 2), Math.Max(0, Math.Abs(agent.Z - tool.Z) - tool.Sz / 2)) < Grid.PINCH_RADIUS) &&
                Actions.ClearSpot(world, agent, site.DoorX, agent.Z > site.MinZ ? site.UseZ - 1 : site.MinZ - YARD, 0) is { } clear) (agent.X, agent.Z) = (clear.X, clear.Z);
            if (WorkSpots.Has(site) && agent.Action is { Type: "shift" } shift && shift.WorkplaceId == site.Id &&
                !WorkSpots.Stands(site).Any(at => JsMath.Hypot(agent.X - at.X, agent.Z - at.Z) < .6)) Careers.Beside(world, agent, site);
        }
    }

    /// <summary>What a day cannot be played without and nothing above makes good: the first of it that is missing, or null.</summary>
    static string? Broken(World world)
    {
        if (!double.IsFinite(world.Clock.Day) || !double.IsFinite(world.Clock.Minute)) return "the clock";
        if (world.Agents.Count == 0) return "nobody in it";
        foreach (var agent in world.Agents)
            if (string.IsNullOrEmpty(agent.Id) || agent.Name == null || agent.Traits == null || !double.IsFinite(agent.X) || !double.IsFinite(agent.Z)) return $"the person {agent.Id}";
        if (world.Households.Any((home) => home?.Id == null || home.MemberIds == null || home.HomeChunkId == null)) return "a household";
        if (world.Relationships.Any((row) => row?.A == null || row.B == null)) return "a relationship";
        if (world.ActiveChunks == null) return "the street";
        // Meetings away from a known venue fall back to the street.
        if (world.BondCity.Places == null || !world.BondCity.Places.Any(p => p?.Id == Link.STREET_PLACE) ||
            world.BondCity.Places.Any(p => p == null)) return "the neighbourhood's meeting places";
        if (world.Economy is not { Ledger: not null, Careers: not null, Stalls: not null, City.Places: not null } economy || economy.Careers.Any((c) => c == null) || economy.City.Places.Any((p) => p == null)) return "the town's money";
        if (economy.Households.Any((home) => home?.Employments == null || home.Employments.Any((job) => job?.CharacterId == null))) return "a job";
        foreach (var (id, model) in world.Buildings)
            if (model is not { Walls: not null, Openings: not null, Stairs: not null, Furniture: not null } ||
                id != (model.AdoptedStructureId ?? model.ResidencePlaceId)) return "the house";
        return null;
    }

    /// <summary>Every purse adds up, or the first wage paid into it stopped the day.</summary>
    static Hearth.Core.Economy.EconomyState CleanPurses(Hearth.Core.Economy.EconomyState economy)
    {
        static bool Marks(double value) => double.IsFinite(value) && value >= 0 && value == Math.Floor(value);
        static bool Sound(Hearth.Core.Economy.Household home) => Marks(home.Marks) && double.IsFinite(home.Arrears) && home.Arrears >= 0
            && Shares(home) && home.Envelopes is { } held && Hearth.Core.Economy.Money.EnvelopeSum(held) == home.Marks && Marks(held.Shelter) && Marks(held.Provisions) && Marks(held.Leisure);
        static bool Shares(Hearth.Core.Economy.Household home) => home.BudgetShares is { } s && Marks(s.Shelter) && Marks(s.Provisions) && Marks(s.Leisure) && s.Shelter + s.Provisions + s.Leisure == 100;
        if (economy.Households.All(Sound)) return economy;
        return economy with
        {
            Households = economy.Households.Select((home) =>
            {
                if (Sound(home)) return home;
                var marks = double.IsFinite(home.Marks) ? Math.Max(0, Math.Floor(home.Marks)) : 0;
                var shares = Shares(home) ? home.BudgetShares : Hearth.Core.Economy.Catalog.DEFAULT_BUDGET_SHARES;
                return home with { Marks = marks, Arrears = double.IsFinite(home.Arrears) ? Math.Max(0, home.Arrears) : 0, BudgetShares = shares, Envelopes = Hearth.Core.Economy.Money.Allocate(marks, shares) };
            }).ToList(),
        };
    }

    static void RepairAgent(Agent agent, World world)
    {
        agent.Needs.Hunger = Clamp(agent.Needs.Hunger);
        agent.Needs.Energy = Clamp(agent.Needs.Energy);
        agent.Needs.Social = Clamp(agent.Needs.Social);
        agent.Needs.Purpose = Clamp(agent.Needs.Purpose);
        // Fun and hygiene: kept since schema 2's motives; a save without them seeds them on use.
        if (agent.Motives != null)
        {
            var raw = agent.Motives;
            var seeded = Needs.StartingMotives(agent.Needs);
            double Read(bool has, double value, double fallback) => has && double.IsFinite(value) ? Clamp(value) : fallback;
            var motives = new Motives
            {
                Fun = Read(Has(raw, "fun"), raw.Fun, seeded.Fun),
                Hygiene = Read(Has(raw, "hygiene"), raw.Hygiene, seeded.Hygiene),
            };
            if (raw.Comfort is double comfort && double.IsFinite(comfort)) motives.Comfort = Clamp(comfort);
            agent.Motives = motives;
        }
        else Delete(agent, "motives");
        CleanTraits(agent);
        CleanMemory(agent);
        CleanGoals(agent, world);
        CleanMind(agent);
        CleanSkills(agent);
        var look = LookValidate.ValidateLook(Has(agent, "look") ? agent.Look : null, LookData.CATALOGUE).Value;
        PlayWardrobe.RefreshNight(look);
        agent.Wearing = LookApply.ValidateWearing(Has(agent, "wearing") ? agent.Wearing : null, look);
        agent.LastWorn = CleanLastWorn(agent.LastWorn);
        if (agent.LastWorn == null) Delete(agent, "lastWorn");
        if (agent.DressLock is not double dressLock || !double.IsFinite(dressLock))
        {
            agent.DressLock = null;
            Delete(agent, "dressLock");
        }
        if (!Has(agent, "ageYears") || !double.IsFinite(agent.AgeYears))
        {
            if (!Has(agent, "ageYears")) JsJson.AddKey(agent, "ageYears");
            agent.AgeYears = Aging.KnownAge(agent.Id);
        }
        else agent.AgeYears = Math.Max(0, Math.Min(120, agent.AgeYears));
        var hands = agent.Hands;
        if (hands == null || hands.ObjectId == null || hands.Clip == null)
        {
            agent.Hands = null;
            Delete(agent, "hands");
        }
        else agent.Hands = new Hands { ObjectId = hands.ObjectId, Clip = hands.Clip };
        var carried = CleanCarried(agent.Carried);
        if (carried != null) agent.Carried = carried;
        else
        {
            agent.Carried = null;
            Delete(agent, "carried");
        }
        LookApply.SetLook(agent, look, LookData.CATALOGUE);
        Aging.CleanAgentLife(agent);
        LifeSave.CleanAgent(agent);
        CleanDoing(agent);
        if (Wools.Of(agent.Wool) == null)
        {
            agent.Wool = null;
            Delete(agent, "wool");
        }
    }

    /// <summary>What they were in the middle of: anything half there is let go of, and they choose again.</summary>
    static void CleanDoing(Agent agent)
    {
        if (agent.Channels is { } channels)
        {
            if (!Whole(channels.Posture)) channels.Posture = null;
            if (!Whole(channels.Hands)) channels.Hands = null;
            if (!Whole(channels.Attention)) channels.Attention = null;
            if (channels.Paused == null || channels.Paused.Any((item) => item?.Action == null || item.Channel == null || !Whole(item.Action)))
                channels.Paused = (channels.Paused ?? new()).Where((item) => item?.Action != null && item.Channel != null && Whole(item.Action)).ToList();
        }
        if (!Whole(agent.Action)) agent.Action = null;
        // What the save wrote out twice (as their action and in its channel) is one thing again: as two, time in it was counted on one of them only.
        else if (agent.Action != null && agent.Channels is { } body)
            foreach (var part in new[] { body.Posture, body.Hands, body.Attention })
                if (part != null && part.Type == agent.Action.Type && (part.Type is not ("use" or "talk" or "shift" or "go") || Channels.SameActivity(part, agent.Action))) { agent.Action = part; break; }
        // Queued uses store a concrete clip. A missing JSON field becomes
        // the empty string and cannot be used to look up stage durations.
        agent.Queue?.RemoveAll(item => item == null || item.To == null &&
            (string.IsNullOrEmpty(item.Clip) || !ObjectActions.ENTER_SECONDS.ContainsKey(item.Clip) ||
             !ObjectActions.EXIT_SECONDS.ContainsKey(item.Clip)));
    }

    static bool Whole(Action? action) => action == null || (action.Type switch
    {
        "go" => action.Next is { } next && Whole(next) && Walkable(action.Waypoints),
        "ride" => Whole(action.Aim) && Walkable(action.Waypoints) && Actions.OnItsWay(action),
        "use" => action.ObjectId != null && action.Verb != null && (action.Clip == null || ObjectActions.ENTER_SECONDS.ContainsKey(action.Clip)) && Finite(action.Remaining) && (action.StageTime == null || Finite(action.StageTime)),
        "talk" => action.PartnerId != null && Finite(action.Remaining),
        "shift" => action.WorkplaceId != null && Finite(action.Banked) && (action.Waypoints == null || Walkable(action.Waypoints)),
        null or "" => false,
        _ => true,
    });

    static bool Whole(Followup next) => next.Type switch
    {
        "use" => next.ObjectId != null && next.Verb != null && (next.Clip == null || ObjectActions.ENTER_SECONDS.ContainsKey(next.Clip)),
        "talk" => next.PartnerId != null,
        "ride" or "board" or "arrive" => Whole(next.Aim),
        null or "" => false,
        _ => next.Aim == null || Whole(next.Aim),
    };

    static bool Whole(CommuteAim? aim) => aim != null && (aim.Place == "home" || (aim.Place == "work" && aim.WorkplaceId != null));

    static bool Finite(double? value) => value is { } v && double.IsFinite(v);

    static bool Walkable(List<Waypoint>? points) => points != null && points.All((p) => p != null && double.IsFinite(p.X) && double.IsFinite(p.Z));

    /// <summary>
    /// The authored furniture follows the current layout: a save keeps only what happened to each
    /// piece (servings left, who is using it, a lamp's switch), and pieces added since the save was
    /// made are put in. Pieces raised in build mode, which the layout does not know, are kept as saved.
    /// </summary>
    static List<SimObject> RefreshFurniture(List<SimObject> saved)
    {
        var fresh = Worlds.TemplateObjects();
        var byId = new Dictionary<string, SimObject>();
        foreach (var obj in saved) byId[obj.Id] = obj;
        var known = new HashSet<string>(fresh.Select((obj) => obj.Id));
        var authored = fresh.Select((piece) =>
        {
            if (!byId.TryGetValue(piece.Id, out var was)) return piece;
            var copy = piece.Copy();
            copy.Servings = Has(was, "servings") ? was.Servings : piece.Servings;
            copy.OccupantId = was.OccupantId;
            if (piece.Lit != null) copy.Lit = was.Lit ?? piece.Lit;
            return copy;
        });
        return authored.Concat(saved.Where((obj) => !known.Contains(obj.Id))).ToList();
    }

    /// <summary>Food in the hands, or a dirty dish. Anything else is dropped.</summary>
    static Carried? CleanCarried(Carried? raw)
    {
        if (raw == null) return null;
        if (raw.Kind == "food")
        {
            if (raw.From != "fridge" && raw.From != "counter") return null;
            return new Carried { Kind = "food", From = raw.From };
        }
        if (raw.Kind == "dish" && raw.Dirty == true) return new Carried { Kind = "dish", Dirty = true };
        return null;
    }

    static OrderedMap<string>? CleanLastWorn(OrderedMap<string>? raw)
    {
        if (raw == null) return null;
        var output = new OrderedMap<string>();
        foreach (var occasion in LookSlots.OCCASIONS)
        {
            if (raw.TryGetValue(occasion, out var id) && id != null) output[occasion] = id;
        }
        return output.Count > 0 ? output : null;
    }

    static readonly HashSet<string> EMOTIONS = new(Moods.EMOTIONS);
    static readonly HashSet<string> HORIZONS = new() { "now", "today", "week", "month", "year", "life" };
    static readonly HashSet<string> GOAL_ACTIONS = new() { "eat", "sleep", "work", "fun", "wash", "social", "comfort" };

    static void CleanTraits(Agent agent)
    {
        var traits = agent.Traits;
        if (traits == null) return;
        if (traits.Playfulness is double playfulness && double.IsFinite(playfulness)) traits.Playfulness = Math.Max(0, Math.Min(1, playfulness));
        else
        {
            traits.Playfulness = null;
            Delete(traits, "playfulness");
        }
        if (traits.Neatness is double neatness && double.IsFinite(neatness)) traits.Neatness = Math.Max(0, Math.Min(1, neatness));
        else
        {
            traits.Neatness = null;
            Delete(traits, "neatness");
        }
    }

    static void CleanMemory(Agent agent)
    {
        if (agent.Memory == null)
        {
            agent.Memory = new List<Memory>();
            return;
        }
        var next = new List<Memory>();
        foreach (var item in agent.Memory)
        {
            if (item == null) continue;
            var memory = new Memory
            {
                Minute = Has(item, "minute") && double.IsFinite(item.Minute) ? item.Minute : 0,
                Day = Has(item, "day") && double.IsFinite(item.Day) ? item.Day : 1,
                Text = item.Text ?? "",
            };
            if (item.Participants != null)
            {
                var participants = item.Participants.Where((id) => !string.IsNullOrEmpty(id)).ToList();
                if (participants.Count > 0) memory.Participants = participants;
            }
            if (!string.IsNullOrEmpty(item.Place)) memory.Place = item.Place;
            if (item.Weight is double weight) memory.Weight = Memories.ClampWeight(weight);
            if (item.Slant is double slant) memory.Slant = Memories.ClampSlant(slant);
            // Plain news can have an identity even though it isn't notable.
            if (item.Kind == null && !string.IsNullOrEmpty(item.Id)) memory.Id = item.Id;
            LifeSave.CleanMemory(item, memory);
            next.Add(memory);
        }
        agent.Memory = next;
    }

    static void CleanGoals(Agent agent, World world)
    {
        var clock = Has(world, "clock") ? world.Clock : null;
        var day = clock != null && Has(clock, "day") && double.IsFinite(clock.Day) ? clock.Day : 1;
        var minute = clock != null && Has(clock, "minute") && double.IsFinite(clock.Minute) ? clock.Minute : 0;
        var now = day * 1440 + minute;
        if (agent.Goals == null)
        {
            if (!Has(agent, "goals")) JsJson.AddKey(agent, "goals");
            agent.Goals = Goals.SeedGoals(agent, now);
            return;
        }
        var next = new List<Goal>();
        foreach (var item in agent.Goals)
        {
            if (item == null) continue;
            if (string.IsNullOrEmpty(item.Id) || !HORIZONS.Contains(item.Horizon) || !GOAL_ACTIONS.Contains(item.Action)) continue;
            var progress = Has(item, "progress") && double.IsFinite(item.Progress) ? Math.Max(0, Math.Min(1, item.Progress)) : 0;
            var weight = Has(item, "weight") && double.IsFinite(item.Weight) ? Math.Max(0, item.Weight) : 4;
            var since = Has(item, "since") && double.IsFinite(item.Since) ? item.Since : now;
            next.Add(new Goal { Id = item.Id, Horizon = item.Horizon, Action = item.Action, Progress = progress, Weight = weight, Since = since });
        }
        agent.Goals = next.Count > 0 ? next : Goals.SeedGoals(agent, now);
    }

    static void CleanSkills(Agent agent)
    {
        if (agent.Skills == null)
        {
            Delete(agent, "skills");
            return;
        }
        var next = new List<Skill>();
        foreach (var item in agent.Skills)
        {
            if (item == null) continue;
            if (!Has(item, "tick") || !double.IsFinite(item.Tick)) continue;
            // Live mode's skills (cooking, charisma...) sit beside the page skill; one of each is kept.
            if (item.Part == Skills.PART && Skills.Known(item.Id) && !next.Any((s) => s.Id == item.Id && s.Part == Skills.PART))
            {
                next.Add(new Skill { Id = item.Id, Part = Skills.PART, Tick = Clamp(item.Tick) });
                continue;
            }
            if (item.Id != "reading" || item.Part != "page") continue;
            next.Add(new Skill { Id = "reading", Part = "page", Tick = Clamp(item.Tick) });
        }
        if (next.Count == 0)
        {
            agent.Skills = null;
            Delete(agent, "skills");
        }
        else agent.Skills = next;
    }

    static void CleanMind(Agent agent)
    {
        if (agent.NeedSet != "simple" && agent.NeedSet != "wellbeing")
        {
            agent.NeedSet = null;
            Delete(agent, "needSet");
        }
        if (string.IsNullOrEmpty(agent.LastAct))
        {
            agent.LastAct = null;
            Delete(agent, "lastAct");
        }
        var dawn = agent.Dawn;
        if (dawn == null || !Has(dawn, "day") || !double.IsFinite(dawn.Day) || string.IsNullOrEmpty(dawn.Kind) || string.IsNullOrEmpty(dawn.ObjectId))
        {
            agent.Dawn = null;
            Delete(agent, "dawn");
        }
        else agent.Dawn = new Dawn { Day = Math.Floor(dawn.Day), Kind = dawn.Kind, ObjectId = dawn.ObjectId };
        var emotion = agent.Emotion;
        if (emotion == null || !Has(emotion, "strength") || !double.IsFinite(emotion.Strength) || emotion.Name == null || !EMOTIONS.Contains(emotion.Name))
        {
            agent.Emotion = null;
            Delete(agent, "emotion");
            return;
        }
        agent.Emotion = new Emotion { Name = emotion.Name, Strength = Math.Max(0, Math.Min(1, emotion.Strength)) };
    }
}

/// <summary>
/// app-save.ts: a save slot, a file in a directory: <c>save.json</c> in the app's data directory (the desktop app kept it the
/// same way), or another name beside it (<see cref="Hearth.Core.Menu.SaveSlots"/>).
/// </summary>
public static class AppSave
{
    /// <summary>The slot the game has always had.</summary>
    public const string NAME = "save";
    public const string FILE_NAME = NAME + ".json";
    /// <summary>The save before the last one: read when the last one cannot be.</summary>
    public const string PREVIOUS_NAME = NAME + PREVIOUS;
    /// <summary>A save that could not be read, put aside so the next save does not write over it.</summary>
    public const string DAMAGED_NAME = NAME + DAMAGED;
    public const string PREVIOUS = ".previous.json", DAMAGED = ".damaged.json";
    /// <summary>The save before the last one, or a damaged one, under a name with a number: the usual one was held by another program when it was its turn.</summary>
    const string KEPT = ".kept-", ASIDE = ".aside-";

    /// <summary>The saves there are to go back to, the latest first. (There is more than one only after another program held the backup.)</summary>
    public static List<string> Before(string directory, string name = NAME)
    {
        var files = Numbered(directory, name, KEPT);
        var previous = Path.Combine(directory, name + PREVIOUS);
        if (File.Exists(previous)) files.Add(previous);
        // (A file keeps its time when it is given another name.)
        return files.Count < 2 ? files : files.OrderByDescending(File.GetLastWriteTimeUtc).ToList();
    }

    static List<string> Numbered(string directory, string name, string what)
    {
        try { return Directory.Exists(directory) ? Directory.GetFiles(directory, $"{name}{what}*.json").OrderByDescending((path) => path.Length).ThenByDescending((path) => path, StringComparer.Ordinal).ToList() : []; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return []; }
    }

    /// <summary>All the files of a slot that hold a day of it, for who removes it.</summary>
    public static List<string> Files(string directory, string name) =>
        [.. new[] { ".json", PREVIOUS, DAMAGED, ".v2" }.Select((end) => Path.Combine(directory, name + end)).Where(File.Exists), .. Numbered(directory, name, KEPT), .. Numbered(directory, name, ASIDE)];

    /// <summary>The save that was replaced takes its place as the backup; when that is held, a name nobody can be holding. Only if even that is refused does it stay under the name it was copied to.</summary>
    static void SetAside(string aside, string directory, string name, bool whole)
    {
        static bool Refused(Exception error) => error is IOException or UnauthorizedAccessException;
        try
        {
            Hearth.Core.Menu.SafeFile.Patiently(() => { File.Move(aside, Path.Combine(directory, name + (whole ? PREVIOUS : DAMAGED)), overwrite: true); return true; });
        }
        catch (Exception error) when (Refused(error))
        {
            var what = whole ? KEPT : ASIDE;
            var used = Numbered(directory, name, what);
            for (var n = 1; ; n++)
            {
                var to = Path.Combine(directory, $"{name}{what}{n}.json");
                if (used.Contains(to) || File.Exists(to)) continue;
                try { File.Move(aside, to); break; }
                catch (Exception again) when (Refused(again)) { if (!File.Exists(to)) return; }
            }
            if (whole) Drop(used);
            return;
        }
        if (whole) Drop(Numbered(directory, name, KEPT));

        // (Older than the one that has just been kept.)
        static void Drop(List<string> older)
        {
            foreach (var path in older)
                try { File.Delete(path); }
                catch (Exception error) when (Refused(error)) { }
        }
    }

    /// <summary>
    /// Write the save into the data directory. The one it replaces is kept beside it: as the one before when it reads, put aside
    /// as damaged when it does not. The new one is whole on the disk before anything else is touched, and the old one stands in
    /// its place until the moment the new one takes it. Throws, with the old save where it was, when the old one cannot be read
    /// just now: that is no damage, only another program holding it.
    /// </summary>
    /// <param name="known">Says that these bytes, of a save without a check of its own (<see cref="SaveCheck"/>), are as they were written: then it need not be loaded to be believed.</param>
    /// <returns>The bytes on the disk: the save with its check.</returns>
    public static byte[] WriteSave(string directory, string data, string name = NAME, Func<byte[], bool>? known = null)
    {
        var written = new UTF8Encoding(false).GetBytes(SaveCheck.Seal(data));
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, name + ".json");
        // (Two copies of the game may be writing.)
        var temp = $"{path}.{Guid.NewGuid():N}{Hearth.Core.Menu.SafeFile.TEMP}";
        var aside = $"{path}.{Guid.NewGuid():N}{Hearth.Core.Menu.SafeFile.TEMP}";
        bool? whole = null;
        var stands = false;
        try
        {
            using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write))
            {
                file.Write(written);
                // On the disk before it takes the old one's place, or a power cut leaves an empty file under the good name.
                file.Flush(flushToDisk: true);
            }
            if (File.Exists(path))
            {
                var old = Bytes(path);
                Hearth.Core.Menu.SafeFile.Write(aside, old);
                whole = Whole(old, known);
            }
            Hearth.Core.Menu.SafeFile.Patiently(() => { File.Move(temp, path, overwrite: true); return true; });
            stands = true;
            // (The backup changes last: a save that could not take its place leaves the older day where it was. And once the new one
            // stands it is saved, whatever becomes of the one before: that is never dropped, though, only kept under another name.)
            if (whole is { } good) SetAside(aside, directory, name, good);
            return written;
        }
        finally
        {
            if (!stands && File.Exists(aside)) File.Delete(aside);
            if (File.Exists(temp)) File.Delete(temp);
        }
    }

    /// <summary>A save that may stand as the one to go back to: its own check fits; or, without one, it is known or opens.</summary>
    public static bool Whole(byte[] bytes, Func<byte[], bool>? known = null) => SaveCheck.Of(bytes) switch
    {
        SaveCheck.State.Good => true,
        SaveCheck.State.Broken => false,
        _ => known?.Invoke(bytes) == true || Loads(bytes),
    };

    static byte[] Bytes(string path)
    {
        try { return Hearth.Core.Menu.SafeFile.Patiently(() => File.ReadAllBytes(path)); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            throw new IOException("the save that is there cannot be read just now. Another program may be holding it: try again in a moment", error);
        }
    }

    /// <summary>These bytes are a save the game can open.</summary>
    public static bool Loads(byte[] bytes)
    {
        try { World(bytes); return true; }
        catch (InvalidDataException) { return false; }
    }

    /// <summary>The world in a save's bytes; whatever is wrong with them is an <see cref="InvalidDataException"/>.</summary>
    static World World(byte[] bytes) => World(bytes, out _);

    static World World(byte[] bytes, out double version)
    {
        using var reader = new StreamReader(new MemoryStream(bytes), Encoding.UTF8);
        var text = reader.ReadToEnd();
        World world;
        try { world = SaveFormat.LoadWorld(text, out version); }
        catch (Exception error) when (error is not (InvalidDataException or OutOfMemoryException)) { throw new InvalidDataException(error.Message, error); }
        // (A save from before games had names: the same one is the same game each time.)
        if (!Hearth.Core.Menu.SaveSlots.IsGame(world.Game)) world.Game = Hearth.Core.Menu.SaveSlots.GameFrom(text);
        return world;
    }

    /// <summary>
    /// Open the save slot: the last save, or the one before it when that one is damaged (<paramref name="say"/> tells the
    /// player). Nothing is moved: a damaged one is put aside when the next save has been written. Null when there is none;
    /// throws <see cref="InvalidDataException"/> when neither can be read, and <see cref="IOException"/> when the disk or
    /// another program does not let it be read now.
    /// </summary>
    public static World? OpenSave(string directory, Action<string>? say = null, string name = NAME)
    {
        var path = Path.Combine(directory, name + ".json");
        World Read(string source)
        {
            var bytes = Bytes(source);
            var world = World(bytes, out var version);
            // Only upgrade a played slot, never an in-memory copy for build mode.
            // Keep an explicit opt-out when bringing the station to an older game.
            if (Careers.On(world) && world.Life?.Police == null && Crime.PettyAsked(world) != false)
            {
                Life.Ensure(world);
                PoliceDay.Register(world);
            }
            // (A save from before homes had lots is kept as it was, once.)
            var backup = Path.Combine(directory, name + ".v2");
            if (version == 2 && !File.Exists(backup)) Hearth.Core.Menu.SafeFile.Write(backup, bytes);
            return world;
        }
        var before = Before(directory, name);
        World Older()
        {
            for (var n = 0; ; n++)
                try { return Read(before[n]); }
                catch (InvalidDataException) when (n + 1 < before.Count) { }
        }
        if (!File.Exists(path)) return before.Count > 0 ? Older() : null;
        try
        {
            return Read(path);
        }
        catch (InvalidDataException) when (before.Count > 0)
        {
            var world = Older();
            say?.Invoke("The last save could not be read. This is the one before it");
            return world;
        }
    }

    /// <summary>Read that save, or null when there is none.</summary>
    public static string? ReadSave(string directory)
    {
        var path = Path.Combine(directory, FILE_NAME);
        return File.Exists(path) ? File.ReadAllText(path, Encoding.UTF8) : null;
    }
}

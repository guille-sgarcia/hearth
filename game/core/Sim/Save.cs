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
        writer.WriteStartObject();
        Write(writer, "schemaVersion", world.SchemaVersion);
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
        Write(writer, "objects", world.Objects);
        Write(writer, "relationships", world.Relationships);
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
        Write(writer, "building", world.Building);
        Write(writer, "buildRevision", world.BuildRevision);
        Write(writer, "duties", world.Duties);
        if (world.ShopBank is double bank) Write(writer, "shopBank", bank);
        if (world.Life != null) Write(writer, "life", world.Life);
        // Hearth's own (no TypeScript save has it): the street's calendar, happenings and notices.
        if (world.Town != null && !typeScriptOnly) Write(writer, "town", world.Town);
        if (world.Looks != null && !typeScriptOnly) Write(writer, "looks", world.Looks);
        writer.WriteEndObject();
    }

    /// <summary>
    /// serializeWorld(world, savedAt): the save envelope as JSON text. `typeScriptOnly` leaves out
    /// what the TypeScript never wrote (<c>town</c>), for comparing with the TypeScript's saves.
    /// </summary>
    public static string SaveWorld(World world, string? savedAt = null, bool typeScriptOnly = false)
    {
        savedAt ??= DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", System.Globalization.CultureInfo.InvariantCulture);
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Encoder = JsJson.Options.Encoder, SkipValidation = true }))
        {
            writer.WriteStartObject();
            Write(writer, "schemaVersion", SimSchema.SCHEMA_VERSION);
            writer.WriteString("savedAt", savedAt);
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

    static readonly Dictionary<double, Action<World>> UPGRADES = new() { [1] = UpgradeV1toV2 };

    /// <summary>deserializeWorld(raw): read a save, upgrade it to the current schema and repair it.</summary>
    public static World LoadWorld(string raw)
    {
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
            return Repair(world);
        }
    }

    static double Clamp(double value) => !double.IsFinite(value) ? 0 : Math.Max(0, Math.Min(100, value));

    static World Repair(World world)
    {
        foreach (var agent in world.Agents) RepairAgent(agent, world);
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
        if (world.Economy == null || world.BondCity == null || world.Building == null) Link.AttachModules(world);
        else Link.EnsureBondPeople(world);
        SocialModel.EnsureSociety(world);
        world.Duties = Duties.EnsureDuties(Has(world, "duties") ? world.Duties : null);
        world.AgeYearsPerDay = Aging.CleanAgeSpeed(Has(world, "ageYearsPerDay") ? world.AgeYearsPerDay : null);
        world.Neighborhood = BlockLife.CleanNeighborhood(world, Has(world, "neighborhood") ? world.Neighborhood : null);
        LifeSave.CleanWorld(world);
        Town.Ensure(world);
        BuildLife.SettleBath(world);
        return world;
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
    }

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

/// <summary>app-save.ts: the one save slot, a file in the app's data directory (the desktop app kept it the same way).</summary>
public static class AppSave
{
    public const string FILE_NAME = "save.json";

    /// <summary>Write the save into the data directory.</summary>
    public static void WriteSave(string directory, string data)
    {
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, FILE_NAME);
        var temp = path + ".tmp";
        File.WriteAllText(temp, data, new UTF8Encoding(false));
        File.Move(temp, path, overwrite: true);
    }

    /// <summary>Read that save, or null when there is none.</summary>
    public static string? ReadSave(string directory)
    {
        var path = Path.Combine(directory, FILE_NAME);
        return File.Exists(path) ? File.ReadAllText(path, Encoding.UTF8) : null;
    }
}

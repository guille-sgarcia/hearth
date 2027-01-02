using System.Collections.Generic;
using System.Text.Json.Serialization;
using Hearth.Core.Building;
using Hearth.Core.Economy;
using Hearth.Core.Js;
using Hearth.Core.Relationships;
using Hearth.Core.Sim.Look;

namespace Hearth.Core.Sim;

// types.ts. String unions stay strings so a save reads and writes the same JSON. Optional fields
// are nullable and left out of the JSON when null; a field the TypeScript writes as `null` carries
// [JsonIgnore(Condition = Never)].

public static class SimSchema
{
    /// <summary>3: edited shells indexed by lot. Schema 2 introduced looks.</summary>
    public const double SCHEMA_VERSION = 3;
}

public sealed class NeedValues : JsObject
{
    public double Hunger { get; set; }
    public double Energy { get; set; }
    public double Social { get; set; }
    public double Purpose { get; set; }

    public double this[string id]
    {
        get => id switch { "hunger" => Hunger, "energy" => Energy, "social" => Social, "purpose" => Purpose, _ => double.NaN };
        set
        {
            switch (id)
            {
                case "hunger": Hunger = value; break;
                case "energy": Energy = value; break;
                case "social": Social = value; break;
                case "purpose": Purpose = value; break;
            }
        }
    }

    public static readonly string[] Ids = { "hunger", "energy", "social", "purpose" };

    public NeedValues Copy() => (NeedValues)MemberwiseClone();
}

public sealed class Motives : JsObject
{
    public double Fun { get; set; }
    public double Hygiene { get; set; }
    public double? Comfort { get; set; }

    public Motives Copy() => (Motives)MemberwiseClone();
}

public sealed class Skill : JsObject
{
    public string Id { get; set; } = "reading";
    public string Part { get; set; } = "page";
    public double Tick { get; set; }
}

public sealed class Goal : JsObject
{
    public string Id { get; set; } = "";
    public string Horizon { get; set; } = "";
    public string Action { get; set; } = "";
    public double Progress { get; set; }
    public double Weight { get; set; }
    public double Since { get; set; }
}

public sealed class Traits : JsObject
{
    public double Sociability { get; set; }
    public double Diligence { get; set; }
    public bool NightOwl { get; set; }
    public double? Playfulness { get; set; }
    public double? Neatness { get; set; }
}

public sealed class Memory : JsObject
{
    public double Minute { get; set; }
    public double Day { get; set; }
    public string Text { get; set; } = "";
    public List<string>? Participants { get; set; }
    public string? Place { get; set; }
    public double? Weight { get; set; }
    public double? Slant { get; set; }
    // Life (core/Sim/Life): a notable memory has a kind; the rest stay plain journal lines.
    /// <summary>A notable memory's id ("m12"), so gossip can tell it has heard this one before.</summary>
    public string? Id { get; set; }
    /// <summary>"good_talk", "argument", "gift", "turned_away", "meal", "broken_promise", "kept_promise", "lost_job", "promoted", "first_kiss", "breakup", "moved_in", "moved_out", "arrived", "left", "birthday", "heard", "want", "feud", "friends", "flirt", "together", "confided"...</summary>
    public string? Kind { get; set; }
    /// <summary>The person the memory is about.</summary>
    public string? About { get; set; }
    /// <summary>Second-hand: who told it, and the memory it came from.</summary>
    public string? Heard { get; set; }
    public string? From { get; set; }
    /// <summary>Second-hand: the kind the teller's own memory had ("saw_row"), so what the lane says of someone can be read back (null on old saves).</summary>
    public string? Told { get; set; }
    public string? StoryId { get; set; }
    /// <summary>The person responsible has already made amends for this specific hurt.</summary>
    public bool? Repaired { get; set; }
    /// <summary>Weight lost per sim minute; notable memories fade slower than the journal's 0.035.</summary>
    public double? Fade { get; set; }

    [JsonIgnore]
    public bool Notable => Kind != null;
}

public sealed class FloorPoint : JsObject
{
    public double X { get; set; }
    public double Z { get; set; }
    public double Story { get; set; }
}

public sealed class QueuedUse : JsObject
{
    public string? PantryId { get; set; }
    public string ObjectId { get; set; } = "";
    public string Verb { get; set; } = "";
    public string Clip { get; set; } = "";
    public string Label { get; set; } = "";
    public double Hold { get; set; }
    public bool? UntilRested { get; set; }
    public FloorPoint? To { get; set; }
    /// <summary>Waits until this is over: "work", "school" or "event" (<see cref="NeedOrder.Bound"/>). Absent: until they are free.</summary>
    public string? After { get; set; }
    /// <summary>The sim minute they began to wait outside a bathroom for this (<see cref="Washroom"/>); null otherwise.</summary>
    public double? Since { get; set; }
    /// <summary>They could not get there before: how often, and the sim minute before which they do not try again (<see cref="Consent.Later"/>).</summary>
    public double? Tries { get; set; }
    public double? From { get; set; }
}

/// <summary>`{ place: "work", workplaceId } | { place: "home" }`.</summary>
public sealed class CommuteAim : JsObject
{
    public string Place { get; set; } = "home";
    public string? WorkplaceId { get; set; }

    public static CommuteAim Home() => new() { Place = "home" };
    public static CommuteAim Work(string workplaceId) => new() { Place = "work", WorkplaceId = workplaceId };
    public CommuteAim Copy() => (CommuteAim)MemberwiseClone();
}

public sealed class CommuteTrip : JsObject
{
    public double Day { get; set; }
    public string WorkplaceId { get; set; } = "";
    /// <summary>"going" | "arrived" | "left" | "missed".</summary>
    public string Status { get; set; } = "";
    /// <summary>"walk" | "ride".</summary>
    public string By { get; set; } = "";
}

/// <summary>What a walk does when it arrives. `Type` says which fields it carries.</summary>
public sealed class Followup : JsObject
{
    /// <summary>Keys go in the order they are set, as in the TypeScript literal it stands for.</summary>
    public Followup() { JsonKeyOrder = System.Array.Empty<string>(); }

    public string Type { get => _type; set { if (value != null) JsJson.NoteKey(this, "type"); _type = value!; } }
    string _type = "idle";
    public string? Label { get => _label; set { if (value != null) JsJson.NoteKey(this, "label"); _label = value; } }
    string? _label;
    public string? ObjectId { get => _objectId; set { if (value != null) JsJson.NoteKey(this, "objectId"); _objectId = value; } }
    string? _objectId;
    public string? PantryId { get => _pantryId; set { if (value != null) JsJson.NoteKey(this, "pantryId"); _pantryId = value; } }
    string? _pantryId;
    public string? Verb { get => _verb; set { if (value != null) JsJson.NoteKey(this, "verb"); _verb = value; } }
    string? _verb;
    public string? Clip { get => _clip; set { if (value != null) JsJson.NoteKey(this, "clip"); _clip = value; } }
    string? _clip;
    public double? Hold { get => _hold; set { if (value != null) JsJson.NoteKey(this, "hold"); _hold = value; } }
    double? _hold;
    public bool? UntilRested { get => _untilRested; set { if (value != null) JsJson.NoteKey(this, "untilRested"); _untilRested = value; } }
    bool? _untilRested;
    public string? PartnerId { get => _partnerId; set { if (value != null) JsJson.NoteKey(this, "partnerId"); _partnerId = value; } }
    string? _partnerId;
    /// <summary>How often they set out for it before and could not get there (<see cref="QueuedUse.Tries"/>).</summary>
    public double? Tries { get => _tries; set { if (value != null) JsJson.NoteKey(this, "tries"); _tries = value; } }
    double? _tries;
    public CommuteAim? Aim { get => _aim; set { if (value != null) JsJson.NoteKey(this, "aim"); _aim = value; } }
    CommuteAim? _aim;
    public string? By { get => _by; set { if (value != null) JsJson.NoteKey(this, "by"); _by = value; } }
    string? _by;
    public string? WorkplaceId { get => _workplaceId; set { if (value != null) JsJson.NoteKey(this, "workplaceId"); _workplaceId = value; } }
    string? _workplaceId;
    public string? HostHouseholdId { get => _hostHouseholdId; set { if (value != null) JsJson.NoteKey(this, "hostHouseholdId"); _hostHouseholdId = value; } }
    string? _hostHouseholdId;

    public static Followup Idle(string? label = null) => new() { Type = "idle", Label = label };
    public Followup Copy() => (Followup)MemberwiseClone();
}

public sealed class Waypoint : JsObject
{
    public double X { get; set; }
    public double Z { get; set; }
    public double? Story { get; set; }

    public Waypoint() { }
    public Waypoint(double x, double z, double? story = null) { X = x; Z = z; Story = story; }
    public Waypoint Copy() => (Waypoint)MemberwiseClone();
}

/// <summary>A go, use, talk, shift or ride. `Type` says which fields it carries.</summary>
public sealed class Action : JsObject
{
    /// <summary>Keys go in the order they are set, as in the TypeScript literal it stands for.</summary>
    public Action() { JsonKeyOrder = System.Array.Empty<string>(); }

    public string Type { get => _type; set { if (value != null) JsJson.NoteKey(this, "type"); _type = value!; } }
    string _type = "";
    // go / ride
    public List<Waypoint>? Waypoints { get => _waypoints; set { if (value != null) JsJson.NoteKey(this, "waypoints"); _waypoints = value; } }
    List<Waypoint>? _waypoints;
    public Followup? Next { get => _next; set { if (value != null) JsJson.NoteKey(this, "next"); _next = value; } }
    Followup? _next;
    public double? Stuck { get => _stuck; set { if (value != null) JsJson.NoteKey(this, "stuck"); _stuck = value; } }
    double? _stuck;
    public double? Replans { get => _replans; set { if (value != null) JsJson.NoteKey(this, "replans"); _replans = value; } }
    double? _replans;
    public double? Best { get => _best; set { if (value != null) JsJson.NoteKey(this, "best"); _best = value; } }
    double? _best;
    public double? BestLeft { get => _bestLeft; set { if (value != null) JsJson.NoteKey(this, "bestLeft"); _bestLeft = value; } }
    double? _bestLeft;
    public double? Idle { get => _idle; set { if (value != null) JsJson.NoteKey(this, "idle"); _idle = value; } }
    double? _idle;
    // use
    public string? ObjectId { get => _objectId; set { if (value != null) JsJson.NoteKey(this, "objectId"); _objectId = value; } }
    string? _objectId;
    public string? PantryId { get => _pantryId; set { if (value != null) JsJson.NoteKey(this, "pantryId"); _pantryId = value; } }
    string? _pantryId;
    public string? Verb { get => _verb; set { if (value != null) JsJson.NoteKey(this, "verb"); _verb = value; } }
    string? _verb;
    public string? Clip { get => _clip; set { if (value != null) JsJson.NoteKey(this, "clip"); _clip = value; } }
    string? _clip;
    // use / talk
    public double? Remaining { get => _remaining; set { if (value != null) JsJson.NoteKey(this, "remaining"); _remaining = value; } }
    double? _remaining;
    public string? Stage { get => _stage; set { if (value != null) JsJson.NoteKey(this, "stage"); _stage = value; } }
    string? _stage;
    public double? StageTime { get => _stageTime; set { if (value != null) JsJson.NoteKey(this, "stageTime"); _stageTime = value; } }
    double? _stageTime;
    public bool? UntilRested { get => _untilRested; set { if (value != null) JsJson.NoteKey(this, "untilRested"); _untilRested = value; } }
    bool? _untilRested;
    public string? Label { get => _label; set { if (value != null) JsJson.NoteKey(this, "label"); _label = value; } }
    string? _label;
    public SimObject? From { get => _from; set { if (value != null) JsJson.NoteKey(this, "from"); _from = value; } }
    SimObject? _from;
    // talk
    public string? PartnerId { get => _partnerId; set { if (value != null) JsJson.NoteKey(this, "partnerId"); _partnerId = value; } }
    string? _partnerId;
    // shift
    public PoliceOrder? PoliceOrder { get => _policeOrder; set { if (value != null) JsJson.NoteKey(this, "policeOrder"); _policeOrder = value; } }
    PoliceOrder? _policeOrder;
    public List<string>? PoliceWait { get => _policeWait; set { if (value != null) JsJson.NoteKey(this, "policeWait"); _policeWait = value; } }
    List<string>? _policeWait;
    public string? WorkplaceId { get => _workplaceId; set { if (value != null) JsJson.NoteKey(this, "workplaceId"); _workplaceId = value; } }
    string? _workplaceId;
    public double? Banked { get => _banked; set { if (value != null) JsJson.NoteKey(this, "banked"); _banked = value; } }
    double? _banked;
    // ride
    public CommuteAim? Aim { get => _aim; set { if (value != null) JsJson.NoteKey(this, "aim"); _aim = value; } }
    CommuteAim? _aim;
    // ride on the lane (Road/Actions.Rides.cs): metres driven and metres a second. Absent in saves from before cars kept to the road.
    public double? Along { get => _along; set { if (value != null) JsJson.NoteKey(this, "along"); _along = value; } }
    double? _along;
    public double? Speed { get => _speed; set { if (value != null) JsJson.NoteKey(this, "speed"); _speed = value; } }
    double? _speed;
    // linger (Town/Happenings): the happening this person is at
    public string? EventId { get => _eventId; set { if (value != null) JsJson.NoteKey(this, "eventId"); _eventId = value; } }
    string? _eventId;

    public Action Copy() => (Action)MemberwiseClone();
}

public sealed class PausedActivity : JsObject
{
    public string Channel { get; set; } = "";
    public Action Action { get; set; } = new();
}

public sealed class BodyChannels : JsObject
{
    [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
    public Action? Posture { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
    public Action? Hands { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
    public Action? Attention { get; set; }
    public List<PausedActivity> Paused { get; set; } = new();

    public Action? Get(string channel) => channel switch { "posture" => Posture, "hands" => Hands, _ => Attention };

    public void Set(string channel, Action? action)
    {
        if (channel == "posture") Posture = action;
        else if (channel == "hands") Hands = action;
        else Attention = action;
    }
}

public sealed class Emotion : JsObject
{
    public string Name { get; set; } = "content";
    public double Strength { get; set; }
}

public sealed class Dawn : JsObject
{
    public double Day { get; set; }
    public string Kind { get; set; } = "";
    public string ObjectId { get; set; } = "";
}

public sealed class Hands : JsObject
{
    public string ObjectId { get; set; } = "";
    public string Clip { get; set; } = "";
}

/// <summary>`{ kind: "food", from } | { kind: "dish", dirty: true }`.</summary>
public sealed class Carried : JsObject
{
    public string Kind { get; set; } = "";
    public string? From { get; set; }
    public bool? Dirty { get; set; }
}

public sealed class Agent : JsObject
{
    internal (Commute.DepartureKey Key, double LeaveBy)? EarlyDeparture;
    // Optional keys note themselves when first set, so a save lists them in the order the
    // TypeScript object gained them (see JsJson.NoteKey).
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>"player" | "resident".</summary>
    public string Role { get; set; } = "resident";
    public string HouseholdId { get; set; } = "";
    public string HomeChunkId { get; set; } = "";
    public double X { get; set; }
    public double Z { get; set; }
    public double Yaw { get; set; }
    public NeedValues Needs { get; set; } = new();
    public Motives? Motives { get => _motives; set { if (value != null) JsJson.NoteKey(this, "motives"); _motives = value; } }
    Motives? _motives;
    public string? NeedSet { get => _needSet; set { if (value != null) JsJson.NoteKey(this, "needSet"); _needSet = value; } }
    string? _needSet;
    public Traits Traits { get; set; } = new();
    public double Money { get; set; }
    public double AgeYears { get; set; }
    public string LifeStage { get; set; } = "adult";
    public double? Story { get => _story; set { if (value != null) JsJson.NoteKey(this, "story"); _story = value; } }
    double? _story;
    [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
    public Action? Action { get; set; }
    public CommuteTrip? Commute { get => _commute; set { if (value != null) JsJson.NoteKey(this, "commute"); _commute = value; } }
    CommuteTrip? _commute;
    public BodyChannels? Channels { get => _channels; set { if (value != null) JsJson.NoteKey(this, "channels"); _channels = value; } }
    BodyChannels? _channels;
    public List<QueuedUse>? Queue { get => _queue; set { if (value != null) JsJson.NoteKey(this, "queue"); _queue = value; } }
    List<QueuedUse>? _queue;
    public List<Memory> Memory { get; set; } = new();
    public List<Goal>? Goals { get => _goals; set { if (value != null) JsJson.NoteKey(this, "goals"); _goals = value; } }
    List<Goal>? _goals;
    public Emotion? Emotion { get => _emotion; set { if (value != null) JsJson.NoteKey(this, "emotion"); _emotion = value; } }
    Emotion? _emotion;
    public string? LastAct { get => _lastAct; set { if (value != null) JsJson.NoteKey(this, "lastAct"); _lastAct = value; } }
    string? _lastAct;
    public Dawn? Dawn { get => _dawn; set { if (value != null) JsJson.NoteKey(this, "dawn"); _dawn = value; } }
    Dawn? _dawn;
    public double SocialCooldown { get; set; }
    public double ThinkAt { get; set; }
    public LookV2 Look { get; set; } = new();
    public Wearing Wearing { get; set; } = new();
    public OrderedMap<string>? LastWorn { get => _lastWorn; set { if (value != null) JsJson.NoteKey(this, "lastWorn"); _lastWorn = value; } }
    OrderedMap<string>? _lastWorn;
    public double? DressLock { get => _dressLock; set { if (value != null) JsJson.NoteKey(this, "dressLock"); _dressLock = value; } }
    double? _dressLock;
    public List<Skill>? Skills { get => _skills; set { if (value != null) JsJson.NoteKey(this, "skills"); _skills = value; } }
    List<Skill>? _skills;
    /// <summary>Derived from look and wearing. Not saved.</summary>
    [JsonIgnore]
    public Appearance Appearance { get; set; } = new();
    public Hands? Hands { get => _hands; set { if (value != null) JsJson.NoteKey(this, "hands"); _hands = value; } }
    Hands? _hands;
    public Carried? Carried { get => _carried; set { if (value != null) JsJson.NoteKey(this, "carried"); _carried = value; } }
    Carried? _carried;
    /// <summary>Moodlets, wants, fears and standing (core/Sim/Life). Missing on old saves; made on the first life tick.</summary>
    public AgentLife? Life { get => _life; set { if (value != null) JsJson.NoteKey(this, "life"); _life = value; } }
    AgentLife? _life;
    /// <summary>The name of their wool in the interface (<see cref="Look.Wools"/>). Missing on old saves; chosen when the interface first shows them.</summary>
    public string? Wool { get => _wool; set { if (value != null) JsJson.NoteKey(this, "wool"); _wool = value; } }
    string? _wool;
}

public sealed class Block : JsObject
{
    public double Sx { get; set; }
    public double Sz { get; set; }

    public Block() { }
    public Block(double sx, double sz) { Sx = sx; Sz = sz; }
    public Block Copy() => (Block)MemberwiseClone();
}

public sealed class SimObject : JsObject
{
    public string Id { get; set; } = "";
    public string Kind { get; set; } = "";
    public string ChunkId { get; set; } = "";
    public string Label { get; set; } = "";
    public string? Fixture { get; set; }
    public double X { get; set; }
    public double Z { get; set; }
    public double Yaw { get; set; }
    public double UseX { get; set; }
    public double UseZ { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
    public Block? Block { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
    public double? Servings { get; set; }
    public bool? Lit { get => _lit; set { if (value != null) JsJson.NoteKey(this, "lit"); _lit = value; } }
    bool? _lit;
    [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
    public string? OccupantId { get; set; }
    public double? Story { get => _story; set { if (value != null) JsJson.NoteKey(this, "story"); _story = value; } }
    double? _story;
    public bool? Unreachable { get => _unreachable; set { if (value != null) JsJson.NoteKey(this, "unreachable"); _unreachable = value; } }
    bool? _unreachable;
    /// <summary>The way whoever sits on it faces, where that is not toward its use point (a home chair got onto from the side).</summary>
    public double? Front { get => _front; set { if (value != null) JsJson.NoteKey(this, "front"); _front = value; } }
    double? _front;

    public SimObject Copy()
    {
        var copy = (SimObject)MemberwiseClone();
        copy.Block = Block?.Copy();
        return copy;
    }
}

public sealed class Relationship : JsObject
{
    public string A { get; set; } = "";
    public string B { get; set; } = "";
    public double Affinity { get; set; }
    public double Talks { get; set; }
}

public sealed class Household : JsObject
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string HomeChunkId { get; set; } = "";
    public List<string> MemberIds { get; set; } = new();
    /// <summary>"rent" | "own". Missing on old saves.</summary>
    public string? Tenure { get; set; }
}

public sealed class NeighborhoodRecord : JsObject
{
    public double Bustle { get; set; }
    public double Pull { get; set; }
    public List<string> ResidentIds { get; set; } = new();
    public List<string> OpenShopIds { get; set; } = new();
    public List<string> Drift { get; set; } = new();
}

public sealed class Visit : JsObject
{
    public string GuestId { get; set; } = "";
    public string HostHouseholdId { get; set; } = "";
    public double? Since { get; set; }
}

public sealed class Clock : JsObject
{
    public double Day { get; set; }
    public double Minute { get; set; }
    public double TimeScale { get; set; }
    public double Accumulator { get; set; }
}

public sealed class Control : JsObject
{
    public double WishX { get; set; }
    public double WishZ { get; set; }
    public bool Interact { get; set; }
}

public sealed class Watch : JsObject
{
    public double X { get; set; }
    public double Z { get; set; }
}

public sealed class World : JsObject
{
    public double SchemaVersion { get; set; } = SimSchema.SCHEMA_VERSION;
    public double Seed { get; set; }
    public double Rng { get; set; }
    public Clock Clock { get; set; } = new();
    public double AgeYearsPerDay { get; set; }
    public NeighborhoodRecord Neighborhood { get; set; } = new();
    public List<Agent> Agents { get; set; } = new();
    public List<SimObject> Objects { get; set; } = new();
    public List<Relationship> Relationships { get; set; } = new();
    public Society Society { get; set; } = null!;
    public List<Household> Households { get; set; } = new();
    public List<Visit> Visits { get; set; } = new();
    public List<string> ActiveChunks { get; set; } = new();
    public Control? Control { get; set; } = new();
    /// <summary>"simple" | "tracked".</summary>
    public string MoneyMode { get; set; } = "simple";
    public List<string> ShiftRun { get; set; } = new();
    public OrderedMap<double> ShiftBank { get; set; } = new();
    public EconomyState Economy { get; set; } = null!;
    public double EconomyRemainder { get; set; }
    public CityRelationships BondCity { get; set; } = null!;
    public Dictionary<string, HouseholdModel> Buildings { get; set; } = new();
    public Dictionary<string, string> PlotOwners { get; set; } = new();
    public string BuildingLot { get; set; } = "cinder-green";

    /// <summary>The current workbench for single-lot tools. Also reads the schema 2 building.</summary>
    public HouseholdModel Building
    {
        get => Buildings.GetValueOrDefault(BuildingLot)!;
        set
        {
            if (value == null) return;
            BuildingLot = value.AdoptedStructureId ?? value.ResidencePlaceId;
            Buildings[BuildingLot] = value;
        }
    }
    public double BuildRevision { get; set; }
    public DutyState Duties { get; set; } = new();
    public double? ShopBank { get; set; }
    /// <summary>Bond stages, promises, house tidiness and the lane's story log (core/Sim/Life). Missing on old saves.</summary>
    public LifeState? Life { get; set; }
    internal DirectedFeelings? PreviewFeelings;
    internal bool PreviewingOffer;
    internal SocialMenu? PreviewMenu;
    /// <summary>
    /// Runs the sim without the life layer (memories that matter, moodlets, wants, bond arcs, life
    /// stages): the base sim as the TypeScript build ran it, for the parity traces. Not stored.
    /// </summary>
    [JsonIgnore]
    public bool LifeOff { get; set; }
    /// <summary>The street's own life (Town): calendar, happenings and notices. Null on a save from before it.</summary>
    public TownState? Town { get; set; }
    /// <summary>The creator's saved looks (the library's JSON text), kept in the save slot as well as on disk. Null on a save from before it.</summary>
    public string? Looks { get; set; }
    /// <summary>
    /// Which game this is, so its autosaves take only each other's places (<see cref="Hearth.Core.Menu.SaveSlots.NextAuto"/>).
    /// Given at a game's first save; null until then, and on a save from before it.
    /// </summary>
    public string? Game { get; set; }
    /// <summary>Camera on the ground plane. Not stored.</summary>
    [JsonIgnore]
    public Watch? Watch { get; set; }
    /// <summary>Recent knocks when visitors call at a house door (for spatial knock sound). Not stored.</summary>
    [JsonIgnore]
    public List<DoorKnock> DoorKnocks { get; } = new();
}

/// <summary>One visitor calling at a house door (transient view audio cue; never serialized).</summary>
public readonly record struct DoorKnock(string AgentId, double X, double Z, double Story, double Stamp);

// ---- social/types.ts

public sealed class DirectedFeelings : JsObject
{
    public List<BondChange>? Contributions { get; set; }
    // Daily easing since the current feud started, in remaining resentment points.
    public double? TimeRelief { get; set; }
    public string From { get; set; } = "";
    public string To { get; set; } = "";
    public double Friendship { get; set; }
    public double Trust { get; set; }
    public double Respect { get; set; }
    public double Attraction { get; set; }
    public double Familiarity { get; set; }
    public double Closeness { get; set; }
    public double Resentment { get; set; }

    public static readonly string[] FEELINGS = { "friendship", "trust", "respect", "attraction", "familiarity", "closeness", "resentment" };

    public double this[string id]
    {
        get => id switch
        {
            "friendship" => Friendship, "trust" => Trust, "respect" => Respect, "attraction" => Attraction,
            "familiarity" => Familiarity, "closeness" => Closeness, "resentment" => Resentment, _ => double.NaN,
        };
        set
        {
            switch (id)
            {
                case "friendship": Friendship = value; break;
                case "trust": Trust = value; break;
                case "respect": Respect = value; break;
                case "attraction": Attraction = value; break;
                case "familiarity": Familiarity = value; break;
                case "closeness": Closeness = value; break;
                case "resentment": Resentment = value; break;
            }
        }
    }
}

public sealed class KinLink : JsObject
{
    public string A { get; set; } = "";
    public string B { get; set; } = "";
    public string Kind { get; set; } = "";
}

public sealed class SocialOpening : JsObject
{
    public string Id { get; set; } = "";
    public string Place { get; set; } = "";
    public string Detail { get; set; } = "";
    public List<string> KnownBy { get; set; } = new();
}

public sealed class NewsItem : JsObject
{
    public string Id { get; set; } = "";
    public string Kind { get; set; } = "";
    public string Text { get; set; } = "";
    public List<string> About { get; set; } = new();
    public string FromId { get; set; } = "";
    public List<string> HeardBy { get; set; } = new();
    public string? OpeningId { get; set; }
    public double Minute { get; set; }
    public double Day { get; set; }
}

public sealed class TalkSlot : JsObject
{
    public string Id { get; set; } = "";
    public double X { get; set; }
    public double Z { get; set; }
}

public sealed class Point2 : JsObject
{
    public double X { get; set; }
    public double Z { get; set; }

    public Point2() { }
    public Point2(double x, double z) { X = x; Z = z; }
}

public sealed class Conversation : JsObject
{
    public List<BondChange>? PendingFeelings { get; set; }
    public string Id { get; set; } = "";
    public List<string> MemberIds { get; set; } = new();
    public Point2 Center { get; set; } = new();
    public double Story { get; set; }
    public string Mode { get; set; } = "stand";
    public string Tone { get; set; } = "chat";
    public double Remaining { get; set; }
    public double Revision { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
    public string? LeadId { get; set; }
    public string StartedBy { get; set; } = "";
    public string FocusId { get; set; } = "";
    public List<TalkSlot> Slots { get; set; } = new();
    /// <summary>What is being said now (core/Sim/Live/Chatter): topic, speaker and reactions. Null without a life, and on old saves.</summary>
    public ChatState? Chat { get; set; }
}

public sealed class SocialMark : JsObject
{
    public double Day { get; set; }
    public string From { get; set; } = "";
    public string To { get; set; } = "";
    public string OfferId { get; set; } = "";
    public string Result { get; set; } = "";
    public string? Instead { get; set; }
    public string? MemoryId { get; set; }
}

public sealed class GatheringMark : JsObject
{
    public double Day { get; set; }
    public List<string> MemberIds { get; set; } = new();
    public string Tone { get; set; } = "";
}

public sealed class Society : JsObject
{
    public List<DirectedFeelings> Feelings { get; set; } = new();
    public List<KinLink> Kin { get; set; } = new();
    public List<SocialOpening> Openings { get; set; } = new();
    public List<NewsItem> News { get; set; } = new();
    public List<Conversation> Groups { get; set; } = new();
    public List<SocialMark> Marks { get; set; } = new();
    public List<GatheringMark> Gatherings { get; set; } = new();
    public double NextId { get; set; }
    /// <summary>What the last full <see cref="SocialModel.EnsureSociety"/> worked out; never saved.</summary>
    internal SocietyIndex? Index;
}

/// <summary>The society's rows by pair, good while the same people and rows are in it.</summary>
internal sealed class SocietyIndex
{
    public required List<DirectedFeelings> Feelings;
    public required int Count;
    public required string[] AgentIds;
    public required HashSet<string> Ids;
    public required Dictionary<(string, string), DirectedFeelings> Rows;
    public required List<(DirectedFeelings, DirectedFeelings, int, int)> Pairs;
}

// ---- duties.ts types

public sealed class DutyPost : JsObject
{
    public string WorkplaceId { get; set; } = "";
    public string Attendance { get; set; } = "follow";
    [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
    public string? Carried { get; set; }
    public bool RoutineDone { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
    public string? Choice { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
    public string? Objective { get; set; }
    public bool Running { get; set; }
    public double Worked { get; set; }
    public double Banked { get; set; }
    public bool WantsBuild { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
    public string? Laid { get; set; }
    public double LayFrom { get; set; }
    public bool Late { get; set; }
}

public sealed class DutyState : JsObject
{
    public List<DutyPost> Posts { get; set; } = new();
}

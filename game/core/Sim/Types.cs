using System.Collections.Generic;
using System.Text.Json.Serialization;
using Hearth.Core.Sim.Deps.Building;
using Hearth.Core.Sim.Deps.Economy;
using Hearth.Core.Sim.Deps.Js;
using Hearth.Core.Sim.Deps.Relationships;
using Hearth.Core.Sim.Look;

namespace Hearth.Core.Sim;

// types.ts. String unions stay strings so a save reads and writes the same JSON. Optional fields
// are nullable and left out of the JSON when null; a field the TypeScript writes as `null` carries
// [JsonIgnore(Condition = Never)].

public static class SimSchema
{
    /// <summary>2: agents carry `look` and `wearing` (Appearance v2); `appearance` is derived and not saved.</summary>
    public const double SCHEMA_VERSION = 2;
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
}

public sealed class FloorPoint : JsObject
{
    public double X { get; set; }
    public double Z { get; set; }
    public double Story { get; set; }
}

public sealed class QueuedUse : JsObject
{
    public string ObjectId { get; set; } = "";
    public string Verb { get; set; } = "";
    public string Clip { get; set; } = "";
    public string Label { get; set; } = "";
    public double Hold { get; set; }
    public bool? UntilRested { get; set; }
    public FloorPoint? To { get; set; }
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
    public string Type { get; set; } = "idle";
    public string? Label { get; set; }
    public string? ObjectId { get; set; }
    public string? Verb { get; set; }
    public string? Clip { get; set; }
    public double? Hold { get; set; }
    public bool? UntilRested { get; set; }
    public string? PartnerId { get; set; }
    public CommuteAim? Aim { get; set; }
    public string? By { get; set; }
    public string? WorkplaceId { get; set; }
    public string? HostHouseholdId { get; set; }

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
    public string Type { get; set; } = "";
    // go / ride
    public List<Waypoint>? Waypoints { get; set; }
    public Followup? Next { get; set; }
    public double? Stuck { get; set; }
    public double? Replans { get; set; }
    public double? Best { get; set; }
    public double? BestLeft { get; set; }
    public double? Idle { get; set; }
    // use
    public string? ObjectId { get; set; }
    public string? Verb { get; set; }
    public string? Clip { get; set; }
    // use / talk
    public double? Remaining { get; set; }
    public string? Stage { get; set; }
    public double? StageTime { get; set; }
    public bool? UntilRested { get; set; }
    public string? Label { get; set; }
    public SimObject? From { get; set; }
    // talk
    public string? PartnerId { get; set; }
    // shift
    public string? WorkplaceId { get; set; }
    public double? Banked { get; set; }
    // ride
    public CommuteAim? Aim { get; set; }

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
    public Motives? Motives { get; set; }
    public string? NeedSet { get; set; }
    public Traits Traits { get; set; } = new();
    public double Money { get; set; }
    public double AgeYears { get; set; }
    public string LifeStage { get; set; } = "adult";
    public double? Story { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
    public Action? Action { get; set; }
    public CommuteTrip? Commute { get; set; }
    public BodyChannels? Channels { get; set; }
    public List<QueuedUse>? Queue { get; set; }
    public List<Memory> Memory { get; set; } = new();
    public List<Goal>? Goals { get; set; }
    public Emotion? Emotion { get; set; }
    public string? LastAct { get; set; }
    public Dawn? Dawn { get; set; }
    public double SocialCooldown { get; set; }
    public double ThinkAt { get; set; }
    public LookV2 Look { get; set; } = new();
    public Wearing Wearing { get; set; } = new();
    public OrderedMap<string>? LastWorn { get; set; }
    public double? DressLock { get; set; }
    public List<Skill>? Skills { get; set; }
    /// <summary>Derived from look and wearing. Not saved.</summary>
    [JsonIgnore]
    public Appearance Appearance { get; set; } = new();
    public Hands? Hands { get; set; }
    public Carried? Carried { get; set; }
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
    public bool? Lit { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
    public string? OccupantId { get; set; }
    public double? Story { get; set; }
    public bool? Unreachable { get; set; }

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
    public HouseholdModel Building { get; set; } = null!;
    public double BuildRevision { get; set; }
    public DutyState Duties { get; set; } = new();
    public double? ShopBank { get; set; }
    /// <summary>Camera on the ground plane. Not stored.</summary>
    [JsonIgnore]
    public Watch? Watch { get; set; }
}

// ---- social/types.ts

public sealed class DirectedFeelings : JsObject
{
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
}

public sealed class SocialMark : JsObject
{
    public double Day { get; set; }
    public string From { get; set; } = "";
    public string To { get; set; } = "";
    public string OfferId { get; set; } = "";
    public string Result { get; set; } = "";
    public string? Instead { get; set; }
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

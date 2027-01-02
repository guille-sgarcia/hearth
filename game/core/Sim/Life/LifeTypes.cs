using System.Collections.Generic;
using System.Text.Json.Serialization;
using Hearth.Core.Js;

namespace Hearth.Core.Sim;

// The life layer's saved state. Everything here is optional in a save: a world without it gets it
// on its first life tick (Life.Ensure), so old saves load and then grow a life.

/// <summary>
/// One labelled, timed piece of mood. Stored moodlets are events (a birthday, a want fulfilled, a
/// fear touched) with an end; needs, memories and surroundings give derived ones each minute.
/// </summary>
public sealed class Moodlet : JsObject
{
    public string Id { get; set; } = "";
    public string Label { get; set; } = "";
    /// <summary>Signed mood points, about -20..+20.</summary>
    public double Value { get; set; }
    /// <summary>The emotion it pushes: "happy", "sad", "angry", "tense", "flirty", or a need's ("hungry", "tired", ...).</summary>
    public string Emotion { get; set; } = "";
    /// <summary>"need", "memory", "place", "event" or "fear".</summary>
    public string Source { get; set; } = "event";
    /// <summary>Absolute sim minute it ends (stored moodlets); 0 for derived ones.</summary>
    public double Until { get; set; }
}

/// <summary>A short-term want: "talk:maren", "cook", "promotion", "fix_house"...</summary>
public sealed class Want : JsObject
{
    public string Id { get; set; } = "";
    /// <summary>"talk", "date", "kiss", "partner", "movein", "make_up", "gift", "meet_new", "cook", "fix_house", "fun", "read", "promotion", "visit", "rest".</summary>
    public string Kind { get; set; } = "";
    public string? Target { get; set; }
    public string Label { get; set; } = "";
    public double Since { get; set; }
    public bool Pinned { get; set; }
}

/// <summary>A person's life: what they feel and why, what they want, what they fear, how work stands.</summary>
public sealed class AgentLife : JsObject
{
    /// <summary>The whole years of age last seen, so a birthday is noticed once.</summary>
    public double Years { get; set; }
    /// <summary>The five-way life stage last seen ("child", "teen", "young", "adult", "elder").</summary>
    public string Stage { get; set; } = "";
    public List<Moodlet> Moodlets { get; set; } = new();
    public List<Want> Wants { get; set; } = new();
    /// <summary>"alone", "job", "rejection", "mess", "dark".</summary>
    public List<string> Fears { get; set; } = new();
    /// <summary>Want kinds fulfilled lately, newest last, so the next ones vary.</summary>
    public List<string> Recent { get; set; } = new();
    // Only a spoken refusal advances the choice. Opening a menu never does.
    public int? LastQuietLine { get; set; }
    /// <summary>The sim minute the next want may come.</summary>
    public double WantAt { get; set; }
    /// <summary>How work stands: up with each shift kept, down with each one missed.</summary>
    public double Standing { get; set; }
    public double Streak { get; set; }
    /// <summary>The career step last seen (economy promotions), -1 with no job.</summary>
    public double Step { get; set; } = -1;
    /// <summary>The career held before a job was lost, and when, to be taken back later.</summary>
    public string? LostCareer { get; set; }
    public double LostAt { get; set; }
    public double PromotedAt { get; set; }
    /// <summary>The day of the last lunch eaten at work.</summary>
    public double Lunch { get; set; }
    /// <summary>Wants met, all told.</summary>
    public double Met { get; set; }
    // Live mode (core/Sim/Live). All optional: null on old saves and until first set.
    /// <summary>How much a person does on their own: "full" (null), "low" (only pressing needs) or "off".</summary>
    public string? Autonomy { get; set; }
    public List<string>? Traits { get; set; }
    /// <summary>The current activity (including its walk and followups) belongs to free will, not a player order.</summary>
    public bool? SelfDirected { get; set; }
    /// <summary>The player told them to do what they are at, and has gone on to control somebody else (<see cref="Consent"/>).</summary>
    public bool? Told { get; set; }
    /// <summary>What they were told to do and had to leave for something that could not wait, oldest first: taken up again after (<see cref="Consent"/>).</summary>
    public List<QueuedUse>? Aside { get; set; }
    public double? IdleSince { get; set; }
    public double? PracticeDay { get; set; }
    public Dictionary<string, double>? PracticeGains { get; set; }
    /// <summary>Leaving a conversation once the line in progress ends (a polite interrupt): why, or null.</summary>
    public string? Leaving { get; set; }
    /// <summary>The urgent need they have already been stopped for, while it lasts; or null.</summary>
    public string? Urged { get; set; }
    /// <summary>When a plate of food was last brought to them (<see cref="Hunger"/>).</summary>
    public double? Plate { get; set; }
    /// <summary>Something carried for a while (groceries from the market), and the sim minute it is put away.</summary>
    public string? Carry { get; set; }
    /// <summary>Minutes of conversation lately (rises while talking, ebbs after); "talked out" past a while.</summary>
    public double? Talked { get; set; }
    public double? CarryUntil { get; set; }
    /// <summary>Times the walk over to a moving partner has been turned toward them (a few, then they give up). Null when not chasing.</summary>
    public double? Chased { get; set; }
    /// <summary>Long-term goals, perks and what they count (<see cref="LifeGoals"/>). Null until one is chosen or something is counted.</summary>
    public GoalBook? Goals { get; set; }
    /// <summary>The day the played person's own shift was last counted (<see cref="Life.NoteWorked"/>).</summary>
    public double? Worked { get; set; }
    /// <summary>What this person used in the last couple of hours, and when (sim minutes), so a loaded game goes on choosing as the saved one did. Null when nothing.</summary>
    public Dictionary<string, double>? Used { get; set; }
    /// <summary>The walk they are on and how it gets on, and what they let go of for getting nowhere, until when (<see cref="Headway"/>).</summary>
    public WalkWatch? Walk { get; set; }
    public Dictionary<string, double>? Avoid { get; set; }
    /// <summary>What the sim keeps beside them, noted as a save is written and put back as it is read (<see cref="RunNote"/>); null otherwise.</summary>
    public RunNote? Run { get; set; }

    /// <summary>Their working life: the boss, the crew, how the days go (core/Sim/Work). Null until a job is held in a game with costs.</summary>
    public WorkBook? Work { get; set; }

    // Families (core/Sim/Family), optional too.
    /// <summary>Carrying a baby since this sim minute.</summary>
    public double? Expecting { get; set; }
    /// <summary>The day they stay home from work: a little one, a birth, a loss.</summary>
    public double? OffDay { get; set; }
    /// <summary>The day the player had them leave their shift: they do not go back to it by themselves (<see cref="Shift.Leave"/>).</summary>
    public double? LeftWork { get; set; }
    /// <summary>What they had worked of an hour when they left, in the economy's seconds, and where: their next shift there goes on from it.</summary>
    public double? PartHour { get; set; }
    public string? PartHourAt { get; set; }
    /// <summary>Growing up: school, habits, how home has been. Null once grown.</summary>
    public Youth? Youth { get; set; }
    /// <summary>Got up for a crying little one: until this sim minute that comes first.</summary>
    public double? Tend { get; set; }
    /// <summary>In bed asleep (<see cref="Care"/>): nobody bumps into them.</summary>
    public bool? Abed { get; set; }

    /// <summary>The last thing they did about someone they saw (a wave, a look away), for the view (core/Sim/Live/Reactions). Not saved.</summary>
    [JsonIgnore] public Reaction? React { get; set; }

    /// <summary>How they feel, as the last life minute had it: what they do goes by it, so a loaded day must not work it out afresh. Null on older saves.</summary>
    public Emotion? Feeling { get; set; }
    public double Mood { get; set; }
    // Derived each life minute; not saved.
    [JsonIgnore] public List<Moodlet> Shown { get; set; } = new();
    /// <summary>Why the last thing chosen on their own was chosen: the top two reasons ("Hungry · Close by"). Not saved.</summary>
    [JsonIgnore] public string Why { get; set; } = "";
    /// <summary>What that choice was ("Eat", "Talk to Jonah"). Not saved.</summary>
    [JsonIgnore] public string WhyWhat { get; set; } = "";
}

/// <summary>Where a pair stands. Friendship stage, romance and feud are kept apart so each can change on its own.</summary>
public sealed class PairBond : JsObject
{
    public string A { get; set; } = "";
    public string B { get; set; } = "";
    /// <summary>"stranger", "acquaintance", "friend", "good_friend", "close_friend".</summary>
    public string Stage { get; set; } = "stranger";
    /// <summary>"", "attracted", "flirting", "dating", "partners", "living" or "ex".</summary>
    public string Romance { get; set; } = "";
    /// <summary>Engagement or marriage sits alongside the existing dating / shared-home ladder.</summary>
    public string? Union { get; set; }
    /// <summary>Town event at which this pair agreed to meet: date or wedding.</summary>
    public string? MeetingId { get; set; }
    public int? KeptDates { get; set; }
    public double? PartnersSince { get; set; }
    public string? BrokenPromiseId { get; set; }
    public double? BrokenPromiseAt { get; set; }
    public bool? Rebooked { get; set; }
    public bool? Met { get; set; }
    public double? SpaceUntil { get; set; }
    public double? PeaceAt { get; set; }
    public Partnership? Partnership { get; set; }
    public int? Refusals { get; set; }
    public Dictionary<string, int>? TrustEarned { get; set; }
    /// <summary>"", "rivals" or "enemies".</summary>
    public string Feud { get; set; } = "";
    /// <summary>Since when they are enemies; and since when sworn ones, and over what (core/Sim/Crime). Null otherwise.</summary>
    public double? EnemiesSince { get; set; }
    public double? Sworn { get; set; }
    public string? SwornOver { get; set; }
    public double Since { get; set; }
    public double RomanceSince { get; set; }
    /// <summary>Who moved in, and the household they left, when the pair moved in together.</summary>
    public string? Mover { get; set; }
    public string? LeftHome { get; set; }
}

/// <summary>"I'll come by": made in a heart-to-heart, kept by talking again before it is due.</summary>
public sealed class Promise : JsObject
{
    public string From { get; set; } = "";
    public string To { get; set; } = "";
    public double Due { get; set; }
}

/// <summary>A line of the lane's story: stage changes, moves, jobs, birthdays.</summary>
public sealed class LifeEvent : JsObject
{
    public double Day { get; set; }
    public double Minute { get; set; }
    public string Text { get; set; } = "";
    public List<string> About { get; set; } = new();
}

public sealed class LifeState : JsObject
{
    public PlayerQuestion? Question { get; set; }
    public List<SocialMoment>? Moments { get; set; }
    public List<PairBond> Bonds { get; set; } = new();
    public List<Promise> Promises { get; set; } = new();
    /// <summary>Household id → how tidy the home is, 0..100.</summary>
    public OrderedMap<double> Tidy { get; set; } = new();
    public List<LifeEvent> Log { get; set; } = new();
    public double NextId { get; set; } = 1;
    /// <summary>The last whole sim minute the life layer ran.</summary>
    public double Minute { get; set; } = -1;
    /// <summary>Meals cooked for a household and waiting on the table (core/Sim/Live). Null until the first.</summary>
    public List<SharedMeal>? Meals { get; set; }
    /// <summary>Houses edited enough to be news (<see cref="HomeRooms.Notice"/>). Missing until one is.</summary>
    public List<Renovation>? Renovations { get; set; }
    /// <summary>When each plant was last watered (absolute sim minute), by object id (core/Sim/Live/Plants). Null with no plants.</summary>
    public OrderedMap<double>? Watered { get; set; }
    /// <summary>The line templates each pair heard lately ("a|b" → keys, oldest first), so talk does not repeat (core/Sim/Live/Lines).</summary>
    public OrderedMap<List<string>>? Said { get; set; }
    /// <summary>The homes' better pieces and the day they were last billed (<see cref="HomePurse"/>). Null until there is something in it.</summary>
    public HomeBook? Purse { get; set; }
    /// <summary>The first day's guide of a new game (<see cref="Guide"/>). Null in every other world, and once done or dismissed.</summary>
    public GuideState? Guide { get; set; }
    /// <summary>What was just done where others may see it: a row, a kiss (core/Sim/Live/Reactions). Null when nothing was.</summary>
    public List<Scene>? Scenes { get; set; }
    /// <summary>"greet|a|b" → the absolute sim minute the next such reaction may come. Null until the first.</summary>
    public OrderedMap<double>? Glances { get; set; }
    public List<ReactionRecord>? RecentReactions { get; set; }
    /// <summary>The household journal (core/Sim/Life/Journal). Null until something happens.</summary>
    public JournalState? Journal { get; set; }
    /// <summary>What is worn or broken at home, what has been made, and what neighbours have asked for (core/Sim/Work). Null until there is some.</summary>
    public WorksState? Works { get; set; }
    /// <summary>The families: the tree, little ones, those on the way (core/Sim/Family). Null until the lane's first life tick.</summary>
    public PoliceBook? Police { get; set; }
    public FamilyState? Family { get; set; }
    /// <summary>What has come up between people, what is on its way because of it, and how their goals ended (core/Sim/Story). Null until the lane's first life tick.</summary>
    public StoryState? Story { get; set; }
    /// <summary>Crime and justice: cases, clues, custody and the "Dark stories" setting (core/Sim/Crime). Null until there is any of it.</summary>
    public CrimeState? Crime { get; set; }
}

/// <summary>A house whose rooms an edit lifted: from what score to what, since when, and who has seen it.</summary>
public sealed class Renovation : JsObject
{
    /// <summary>The house's structure id ("moss-house").</summary>
    public string House { get; set; } = "";
    public double Before { get; set; }
    public double After { get; set; }
    /// <summary>The sim day (with its fraction) it became news.</summary>
    public double Day { get; set; }
    public List<string> Seen { get; set; } = new();
    /// <summary>The lane has heard of it.</summary>
    public bool Told { get; set; }
}

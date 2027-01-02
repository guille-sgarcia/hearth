using System.Collections.Generic;
using Hearth.Core.Sim;

namespace Hearth.Hud;

/// <summary>One need bar: <c>needs.ts shownNeedIds / shownNeedValue</c>, 0..100.</summary>
public sealed record HudNeed(string Id, string Label, double Value)
{
    /// <summary>Seen to already (<c>NeedOrder.Seen</c>): "now", "listed", or empty.</summary>
    public string Seen { get; init; } = "";
}
public sealed record HudHelp(HudNeed Need, string ObjectId, string Place, string Offer, string Verb, double X, double Z, double Story);

/// <summary>
/// A row of the bonds list: first name and the bond's word (<c>describeBond</c>), and where the pair
/// stands in life ("Close friend", "Dating", "Rivals"; empty before they have met).
/// </summary>
public sealed record HudBond(string AgentId, string FirstName, string Word, string Title, string Stage = "")
{
    /// <summary>Two independent senses of closeness, never inferred from the pair's label.</summary>
    public (int Mine, int Theirs)? Closeness { get; init; }
    public bool Friend { get; init; }
    public string FullName { get; init; } = "";
    public string Style => Word switch { "Sore" => "knotted", "Guarded" => "frayed", "New" => "dotted",
        "Known" or "Distant" => "single", _ => "twisted" };
    /// <summary>"brother", "grandmother"; empty for no kin.</summary>
    public string Kin { get; init; } = "";
    public string Activity { get; init; } = "";
    public string Place { get; init; } = "";
    public string? ApologyId { get; init; }
    public RememberedLines Memories { get; init; } = new(null, null);
}

/// <summary>One cause of the mood: "+6 Well rested", signed points, and where it comes from ("need", "memory", "place", "event", "fear").</summary>
public sealed record HudCause(string Label, double Value, string Source)
{
    public string Id { get; init; } = "";
    public string? About { get; init; }
    public string Memory { get; init; } = "";
    public MemoryLink? Evidence { get; init; }
}

public sealed record HudMemory(string Kind, string Text, string When, string? About, MemoryLink? Evidence)
{
    public string? MoodFades { get; init; }
    public string? Mend { get; init; }
    public ReactionThread? Reason { get; init; }
}

/// <summary>A want of the played person; a pinned one is kept and counts double when met.</summary>
public sealed record HudWant(string Id, string Label, bool Pinned);

/// <summary>
/// The played person's inner life (core/Sim/Life): the emotion and why, wants, fears, life stage
/// and the memories that matter most.
/// </summary>
public sealed record HudLife
{
    public List<string> NamedTraits { get; init; } = new();
    /// <summary>The emotion's id (<c>Moods.EMOTIONS</c>) and its label ("Cheerful").</summary>
    public string Emotion { get; init; } = "content";
    public string EmotionLabel { get; init; } = "Content";
    /// <summary>0..1.</summary>
    public double Strength { get; init; }
    /// <summary>The sum of the moodlets, about -60..+60.</summary>
    public double Mood { get; init; }
    public List<HudCause> Causes { get; init; } = new();
    /// <summary>Every cause that weighs a point or more, for the opened list.</summary>
    public List<HudCause> AllCauses { get; init; } = new();
    public List<HudWant> Wants { get; init; } = new();
    public List<string> Fears { get; init; } = new();
    public IReadOnlyList<HudMemory> Memories { get; init; } = System.Array.Empty<HudMemory>();
    /// <summary>"Young adult", "Elder".</summary>
    public string Stage { get; init; } = "";
    /// <summary>"Turns 31 in 3 days".</summary>
    public string Age { get; init; } = "";
    /// <summary>What the lane says of the played person.</summary>
    public List<HudStanding> Standing { get; init; } = new();
    /// <summary>Wants met, all told.</summary>
    public double Met { get; init; }
}

/// <summary>What the lane says of someone, and why (core/Sim/Life/Repute): "Good cook", "Three people loved Maren's stew".</summary>
public sealed record HudStanding(string Label, string Reason, bool Good);

/// <summary>A member of the controlled household, for the People menu.</summary>
public sealed record HudMember(string Id, string Name, string? Occasion)
{
    /// <summary>The emotion's id, for the mark on their picture.</summary>
    public string Emotion { get; init; } = "content";
    /// <summary>The need that is lowest, when it is low (<c>Needs</c>' ids); empty when none is.</summary>
    public string Low { get; init; } = "";
    /// <summary>What they are doing ("Cook a meal").</summary>
    public string Doing { get; init; } = "";
    /// <summary>What the house can say of them while they are out of sight: "At work until 13:00", "Last seen at 20:00" (<see cref="Believed.Out"/>). Null: nothing to say.</summary>
    public string? Missing { get; init; }
}

/// <summary>A household on the lane, for the Homes menu.</summary>
public sealed record HudHome(string Id, string Name, bool Played, List<HudMember>? Residents = null);

/// <summary>
/// A pill over the shelf: what the played person does now (Stop), or a
/// waiting use (Drop at <see cref="Index"/>). From action-menu.ts paintQueue.
/// </summary>
public sealed record HudQueueItem(string Kind, string AgentId, int Index, string Label, string Place, bool Disabled, string Hint)
{
    /// <summary>A waiting use that can move up one place on the list.</summary>
    public bool Raisable { get; init; }
    /// <summary>Of what runs: which of the things a person can do at once it is ("posture", "hands", "attention"); Stop ends that one.</summary>
    public string Channel { get; init; } = "";
    public double Duration { get; init; }
    public double Remaining { get; init; }
    /// <summary>The thing itself, to tell it from the next one, which may say the same. Only the sim looks into it (<see cref="HudSimCommands"/>).</summary>
    public object? What { get; init; }
    /// <summary>Another number for each of them.</summary>
    public int Which => What == null ? 0 : System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(What);
}

/// <summary>
/// A line of conversation over someone's head (core/Sim/Live/Chatter): the speaker's topic and line,
/// or a listener's reaction ("lands", "flat", "awkward", "offends"). <see cref="Age"/> is sim minutes
/// since it was said, so the bubble can fade.
/// </summary>
public sealed record HudTalk(string AgentId, double X, double Y, double Z, string Topic, string Label, string Line, string Reaction, bool Speaker, double Age, string Say = "");

/// <summary>
/// A household member's long-term goal (core/Sim/Life/LifeGoals) as the panel shows it: the goal's steps as they
/// stand, the perks earned, and the goals on offer. <see cref="Key"/> is empty between goals.
/// </summary>
public sealed record HudAim(string AgentId, string Name, string Key, string Title, List<StepStand> Steps, List<PerkDef> Perks, List<GoalOffer> Offers, int Finished);

/// <summary>The first day's guide: each thing to try and whether it is done. Null in the state when there is none.</summary>
public sealed record HudGuide(List<(GuideStep Step, bool Done)> Steps);

/// <summary>The household's wages over the last day, the coming morning's costs, the better pieces to be had and the day's extras.</summary>
public sealed record HudPurse(double Earned, List<HomeCost> Costs, List<HomeBuy> Better, List<HomeBuy> Extras);

/// <summary>Anyone, as the interface names them.</summary>
public sealed record HudPerson(string First, string Wool)
{
    public (Appearance Look, string Stage, string Emotion) Portrait { get; init; }
}

/// <summary>What the played person could use from where they stand. <see cref="Verb"/> is empty when it cannot be used now, and <see cref="Name"/> says why.</summary>
/// <param name="Kind">"object", "person", "door" or "work".</param>
public sealed record HudPhone(string ObjectId, string Offer, string Refusal);

public sealed record HudReach(string Kind, string Id, string Verb, string Name, double X, double Y, double Z);

/// <summary>One line of an action card.</summary>
public sealed record HudCardItem(string Id, string Label, bool Disabled, string Hint)
{
    public string? Refusal { get; init; }
}

/// <summary>
/// The open action card (action-menu.ts): its title, why uses are greyed, its offers, and the world
/// point it hangs beside. <see cref="Kind"/> is "object", "person", "stair" or "ground".
/// </summary>
public sealed record HudCard(string Target, string Kind, string Title, string Note, List<HudCardItem> Items,
    double X, double Y, double Z, double HalfX, double HalfZ, double Yaw, double Story = 0)
{
    /// <summary>A person's card: where the pair stands and what the played person remembers of them.</summary>
    public ReactionThread? LatestDecision { get; init; }
    public string Kin { get; init; } = "";
    public string Stage { get; init; } = "";
    public string Feeling { get; init; } = "";
    public List<string> Traits { get; init; } = new();
    public List<string> Memories { get; init; } = new();
    /// <summary>A person's card: what the lane says of them.</summary>
    public List<HudStanding> Standing { get; init; } = new();
    /// <summary>A person's card: topics the played person can raise ("topic:gossip", "Gossip about Rowan").</summary>
    public List<HudCardItem> Topics { get; init; } = new();
    /// <summary>A household member's autonomy ("Full", "Low", "Off"); empty for anyone else.</summary>
    public string Autonomy { get; init; } = "";
    /// <summary>What a household member is doing now, with a Stop; null for anyone else or someone idle.</summary>
    public HudQueueItem? Doing { get; init; }
}

/// <summary>
/// Everything the HUD shows, captured from a <see cref="World"/> in one go by <see cref="HudCapture.Capture"/>.
/// Immutable once built, so it can cross from the sim thread to the main thread.
/// </summary>
public sealed record HudState
{
    public long Stamp { get; init; }
    public string AgentId { get; init; } = "";
    public string Name { get; init; } = "";
    /// <summary>"Content", "Steady" or a strained word (<c>moodLabel</c>).</summary>
    public string Mood { get; init; } = "";
    /// <summary>The emotion's name (<c>agent.emotion.name</c>).</summary>
    public string Emotion { get; init; } = "";
    public string JobLine { get; init; } = "";
    public Appearance? Look { get; init; }
    public List<HudNeed> Needs { get; init; } = new();

    public List<HudHelp> Help { get; init; } = new();
    public string Household { get; init; } = "";
    public double Marks { get; init; }
    public string PurseLabel { get; init; } = "";
    public string RentNote { get; init; } = "";
    public bool Owned { get; init; }
    /// <summary>What a rented home pays a day.</summary>
    public double Rent { get; init; }
    public string TenureLabel { get; init; } = "";
    /// <summary>"Play Birch" for the next household; empty when there is none.</summary>
    public string SwitchLabel { get; init; } = "";
    public string? SwitchHomeId { get; init; }
    /// <summary>"simple" or "tracked".</summary>
    public string MoneyMode { get; init; } = "simple";

    public double Day { get; init; }
    public double Minute { get; init; }
    public double TimeScale { get; init; }
    /// <summary>Index into <c>Time.PACE_SCALE</c>, or -1.</summary>
    public int Pace { get; init; } = -1;
    public string Clock { get; init; } = "";
    /// <summary>"Monday · Morning · Storm · Day 1 · Ash House".</summary>
    public string PhaseLine { get; init; } = "";
    /// <summary>"Adult · busy block".</summary>
    public string LaneLine { get; init; } = "";

    public List<HudBond> Bonds { get; init; } = new();
    /// <summary>The played person's inner life; null when the world runs without lives.</summary>
    public HudLife? Life { get; init; }
    public JusticeView? Justice { get; init; }
    public QuestionView? Question { get; init; }
    public MeetingReminder? Reminder { get; init; }
    public string? WorkReminder { get; init; }
    /// <summary>The household's long-term goals, the played person first; empty without lives.</summary>
    public List<HudAim> Aims { get; init; } = new();
    /// <summary>The played person's gathering coming up or on ("Supper at Ash House · tomorrow at 17:30"), or empty.</summary>
    public string Hosting { get; init; } = "";
    /// <summary>What having people round comes to.</summary>
    public double HostCost { get; init; } = LifeGoals.HOST_COST;
    /// <summary>What needs the player's eye now (<see cref="Attention"/>).</summary>
    public List<Alert> Alerts { get; init; } = new();
    public HudGuide? Guide { get; init; }
    /// <summary>What the home costs a day and what the purse could buy.</summary>
    public HudPurse? Purse { get; init; }
    public List<HudMember> Members { get; init; } = new();
    public List<HudHome> Homes { get; init; } = new();

    /// <summary>What E does from where the person stands (<c>promptFor</c>).</summary>
    public string Prompt { get; init; } = "";
    /// <summary>The same, in its parts and with where it is, for the label that hangs on it; null for nothing.</summary>
    public HudReach? Reach { get; init; }
    /// <summary>The telephone of their own home, and what stands in the way of using it now; null without one.</summary>
    public HudPhone? Phone { get; init; }

    /// <summary>What they are at that a need does not break off (<c>NeedOrder.Bound</c>): "work", "school", "event", "this", or empty.</summary>
    public string Bound { get; init; } = "";
    /// <summary>The played person's wool (<see cref="Hearth.Core.Sim.Look.Wools"/>).</summary>
    public string Wool { get; init; } = "";
    /// <summary>Everyone in the world by id: the first name and the wool, for labels and hoops.</summary>
    public IReadOnlyDictionary<string, HudPerson> People { get; init; } = new Dictionary<string, HudPerson>();
    /// <summary>The town's date, events and news.</summary>
    public TownView Town { get; init; } = TownView.Empty;
    /// <summary>"Rain" and the air's degrees.</summary>
    public string Sky { get; init; } = "";
    public double Celsius { get; init; }
    public string Weekday { get; init; } = "";

    /// <summary>Every workplace's board (<c>dutyView</c>), in <c>WORK_SITES</c> order.</summary>
    public List<DutyView> Duties { get; init; } = new();
    /// <summary>The workplace the person works or stands in, or empty.</summary>
    public string DutyHere { get; init; } = "";
    /// <summary>The workplace they are on duty at: on a shift there, or in it and employed there; else empty.</summary>
    public string OnDuty { get; init; } = "";
    /// <summary>They are on a shift now, not only in the place they work at.</summary>
    public bool OnShift { get; init; }

    public List<HudQueueItem> Queue { get; init; } = new();
    public HudCard? Card { get; init; }
    /// <summary>Fresh lines of conversation near the played person, for the bubbles over heads.</summary>
    public List<HudTalk> Talks { get; init; } = new();
    /// <summary>The household journal and the evening's recap; null before anything has been written.</summary>
    public string DecisionName(string id) => People.GetValueOrDefault(id)?.First ??
        PersonNames.GetValueOrDefault(id)?.Split(' ')[0] ?? "someone";
    public IReadOnlyDictionary<string, string> PersonNames { get; init; } = new Dictionary<string, string>();
    public IReadOnlyDictionary<string, IReadOnlyList<ReactionThread>> HouseholdReactions { get; init; } = new Dictionary<string, IReadOnlyList<ReactionThread>>();
    public IReadOnlyList<ReactionThread> RecentReactions { get; init; } = System.Array.Empty<ReactionThread>();
    public HudJournal? Journal { get; init; }
    /// <summary>The household's family and the lane's tree; null where families are off.</summary>
    public HudFamily? Family { get; init; }
    /// <summary>The played person's work, skills and trade; null where homes have no costs.</summary>
    public HudWork? Work { get; init; }
    /// <summary>What has come up at work for anybody of the household, and waits for the player.</summary>
    public WorkAsk? WorkAsk { get; init; }
    /// <summary>What has come up and waits for the player, or a goal of the household's come to a turning (core/Sim/Story); null when nothing does.</summary>
    public StoryCard? Story { get; init; }
}

using System.Collections.Generic;
using Hearth.Core.Js;

namespace Hearth.Core.Sim;

// What crime and justice add to a save (docs/swarm/crime-contract.md), all of it optional: a world without it has none.
// A field marked TRUTH is what really happened. The interface and the police never read it: they read a CaseFile.

/// <summary>Something that happened and may be looked into, from a killing down to a lost cat.</summary>
public sealed class Case : JsObject
{
    public string Id { get; set; } = "";
    /// <summary>One of <see cref="Crime.KINDS"/>: "killing", "attempt", "threat", "theft", "vandalism", "brawl", "noise", "lost".</summary>
    public string Kind { get; set; } = "";
    /// <summary>"hidden" (nobody has told the police), "open", "cold", "charged" (a hearing is set), "solved" or "closed" (put away without an answer).</summary>
    public string State { get; set; } = "hidden";
    /// <summary>When it happened (absolute sim minute), and where: a chunk id and the very place.</summary>
    public double At { get; set; }
    public string Place { get; set; } = "";
    public double X { get; set; }
    public double Z { get; set; }
    public double Story { get; set; }
    /// <summary>Who it was done to, if anybody; they may be gone from the lane and still be in the tree (<see cref="Family.NameOf"/>).</summary>
    public string? Victim { get; set; }
    /// <summary>What it is about, in a few words: "the takings from the stall", "the cat".</summary>
    public string? What { get; set; }
    /// <summary>A small case: what is gone or was broken by it, in marks; and how it was settled ("word", "fine", "amends" or "returned").</summary>
    public double? Marks { get; set; }
    public string? Settled { get; set; }
    /// <summary>When the police were told, and by whom.</summary>
    public double? Reported { get; set; }
    public string? ReportedBy { get; set; }
    /// <summary>Who runs it: a grown resident in the police, or <see cref="Crime.TOWN"/>. Null: nobody yet.</summary>
    public string? Lead { get; set; }
    /// <summary>Who came in late that evening has been written down.</summary>
    public bool? Evening { get; set; }
    /// <summary>It had gone cold, and somebody of the police has looked at it once more by themselves.</summary>
    public bool? Second { get; set; }
    /// <summary>The first officer at the scene, who kept it as it was.</summary>
    public string? Secured { get; set; }
    /// <summary>A threat: when the police last had a word with whoever is behind it.</summary>
    public double? Worded { get; set; }
    /// <summary>The last time anything new was learnt: ten days without, and it goes cold.</summary>
    public double Stirred { get; set; }
    public List<Suspect> Suspects { get; set; } = new();
    public List<Statement> Statements { get; set; } = new();
    /// <summary>Search spot id → the effort put into it so far (<see cref="Detecting.Search"/>).</summary>
    public OrderedMap<double> Looked { get; set; } = new();
    public Hearing? Hearing { get; set; }
    public double? Closed { get; set; }
    /// <summary>The wrong person was made to answer for it, and it has been put right.</summary>
    public bool? PutRight { get; set; }
    /// <summary>TRUTH: who did it (null: nobody did, as with a lost cat), and the plan it came of.</summary>
    public string? Doer { get; set; }
    public string? PlanId { get; set; }
    /// <summary>TRUTH: where the doer says they were (a chunk id; null: at home), and where everybody was about then, kept from the lane's own record.</summary>
    public string? Alibi { get; set; }
    /// <summary>TRUTH: what it does to the one who did it, 0..100; null: nothing (cold), or nobody did it.</summary>
    public double? Guilt { get; set; }
    /// <summary>TRUTH: it shows on their clothes. And who, having nothing to do with it, was too frightened to say where they were.</summary>
    public bool? Torn { get; set; }
    public List<string>? Afraid { get; set; }
    /// <summary>TRUTH: who else had it in for the victim, as it stood that night (the dead have no feuds left).</summary>
    public List<string>? Rows { get; set; }
    /// <summary>TRUTH: the player's person is at something about it (<see cref="After"/>), with whom in mind, and what they have done so far.</summary>
    public PlanErrand? Errand { get; set; }
    public string? ErrandTo { get; set; }
    public OrderedMap<double>? Done { get; set; }
    /// <summary>TRUTH: somebody saw, and has asked the player's person for something to forget it.</summary>
    public HushAsk? Press { get; set; }
    public bool? Asked { get; set; }
    /// <summary>The one it was about left the lane over it.</summary>
    public bool? Fled { get; set; }
    /// <summary>The house it happened in (a chunk id): it is spoken of for a while.</summary>
    public string? House { get; set; }
    /// <summary>TRUTH: who knows and is paid to keep quiet about it.</summary>
    public string? Hush { get; set; }
    /// <summary>When the dead were found, and by whom (null: the constable from the town).</summary>
    public double? Found { get; set; }
    public string? FoundBy { get; set; }
    public List<Stay> Stays { get; set; } = new();
}

/// <summary>"For so much I saw nothing", waiting for the player's answer.</summary>
public sealed class HushAsk : JsObject
{
    public string From { get; set; } = "";
    public double Until { get; set; }
}

/// <summary>TRUTH: somebody was at a place (a chunk id) for a while.</summary>
public sealed class Stay : JsObject
{
    public string Who { get; set; } = "";
    public string Place { get; set; } = "";
    public double From { get; set; }
    public double Until { get; set; }
}

/// <summary>
/// One real trace of something that truly happened. Made only by the crime side, at the moment it happened and from the
/// sim's own records; the police find it or do not.
/// </summary>
public sealed class Clue : JsObject
{
    public string Id { get; set; } = "";
    /// <summary>The case it belongs to; empty while what it is part of has not happened yet (a thing bought beforehand).</summary>
    public string CaseId { get; set; } = "";
    public string? PlanId { get; set; }
    /// <summary>One of <see cref="Crime.CLUES"/>: "seen", "quarrel", "bought", "thing", "print", "cloth", "trace", "manner" (how somebody has been since) or "slip" (something they said). (A false alibi is a <see cref="Statement"/>, and shows as a <see cref="Clash"/>.)</summary>
    public string Kind { get; set; } = "";
    /// <summary>What it speaks to: "motive", "chance" or "means".</summary>
    public string Shows { get; set; } = "chance";
    /// <summary>When it was made, and where it lies: a chunk, a search spot there (<see cref="SearchSpot.Id"/>) and the place.</summary>
    public double At { get; set; }
    public string Place { get; set; } = "";
    public string Spot { get; set; } = "";
    public double X { get; set; }
    public double Z { get; set; }
    public double Story { get; set; }
    /// <summary>Who carries it in their head (a witness: only asking them brings it out), or null: it lies somewhere.</summary>
    public string? Holder { get; set; }
    /// <summary>Who it points to once it is read. With a planted one, not who left it.</summary>
    public string? Points { get; set; }
    /// <summary>Nobody was known, only seen: everybody on the lane whom the description fits.</summary>
    public List<string>? Fits { get; set; }
    /// <summary>TRUTH: whoever saw it was honestly mistaken in whom they saw.</summary>
    public bool? Mistaken { get; set; }
    /// <summary>0..1: how much it proves, and how easily it is found.</summary>
    public double Strength { get; set; }
    /// <summary>What anyone sees ("A torn bit of blue cloth"), and what it says once read ("It is from Ren's coat").</summary>
    public string Text { get; set; } = "";
    public string? Reading { get; set; }
    /// <summary>It says nothing of whom it points to until the lab has had it.</summary>
    public bool? Lab { get; set; }
    /// <summary>"there", "found", "faded" or "cleaned".</summary>
    public string State { get; set; } = "there";
    /// <summary>The sim minute it is gone by itself if nobody has found it; null: it keeps.</summary>
    public double? Fades { get; set; }
    public string? FoundBy { get; set; }
    public double? FoundAt { get; set; }
    /// <summary>The lab has read it.</summary>
    public bool? Read { get; set; }
    /// <summary>TRUTH: whose doing left it, whether it was put there to mislead, and the record it comes from ("memory:m12", "statement:s4", "sight", "sale").</summary>
    public string? Maker { get; set; }
    public bool? Planted { get; set; }
    public string Source { get; set; } = "";
}

/// <summary>Somebody the police have named in a case. How strongly is worked out each time (<see cref="Law.Weigh"/>), never stored.</summary>
public sealed class Suspect : JsObject
{
    public string Who { get; set; } = "";
    /// <summary>"named", "held", "charged", "cleared" or "guilty".</summary>
    public string State { get; set; } = "named";
    public string By { get; set; } = "";
    public double At { get; set; }
    /// <summary>What was proved against them when a hearing let them go (0..100): the same again is no charge.</summary>
    public double? Acquitted { get; set; }
    /// <summary>What there was against them when they said it was not them (<see cref="Settling"/>): the same again will not do.</summary>
    public double? Denied { get; set; }
    /// <summary>What there was against them when their name came off the board: more than that, and they can be named again.</summary>
    public double? Cleared { get; set; }
}

/// <summary>What somebody told the police.</summary>
public sealed class Statement : JsObject
{
    public string Id { get; set; } = "";
    public string Who { get; set; } = "";
    public string TakenBy { get; set; } = "";
    public double At { get; set; }
    /// <summary>One of <see cref="Detecting.TOPICS"/>: "where", "saw", "heard" or "about" (with <see cref="About"/>).</summary>
    public string Topic { get; set; } = "";
    public string? About { get; set; }
    /// <summary>One of <see cref="Detecting.WAYS"/>: "calm", "firm" or "clever".</summary>
    public string Way { get; set; } = "";
    public string Text { get; set; } = "";
    /// <summary>Where they say they were when it happened (a chunk id). Null: they cannot say, or it was not asked.</summary>
    public string? Claims { get; set; }
    /// <summary>Who, by this, was not where they say they were: this one was there, and they were not.</summary>
    public string? Denies { get; set; }
    /// <summary>For whom this is an alibi: they say they were together then. (Somebody who loves them may say so when it is not so.)</summary>
    public string? Backs { get; set; }
    /// <summary>The clues this brought out.</summary>
    public List<string> Clues { get; set; } = new();
    /// <summary>The officer had the feeling that there was more. Nerves look the same as a secret.</summary>
    public bool? Uneasy { get; set; }
    /// <summary>TRUTH: it is not so, or they know more than they said.</summary>
    public bool? False { get; set; }
    public bool? Kept { get; set; }
}

/// <summary>The hearing of a case: when it is, whose, and what was decided.</summary>
public sealed class Hearing : JsObject
{
    public string Who { get; set; } = "";
    /// <summary>Absolute sim minute it is held.</summary>
    public double At { get; set; }
    /// <summary>Null until it has been held.</summary>
    public bool? Guilty { get; set; }
    /// <summary>What was proved, 0..100 (<see cref="Weight.Total"/> as it stood).</summary>
    public double Proof { get; set; }
    /// <summary>The sentence in days, or a fine in marks for the small things.</summary>
    public double Days { get; set; }
    public double Fine { get; set; }
    /// <summary>Who has set out for it, while it is still to come; and who was there.</summary>
    public List<JailVisit>? Goers { get; set; }
    public List<string>? Came { get; set; }
}

/// <summary>Somebody on their way to see one who is locked in, or there.</summary>
public sealed class JailVisit : JsObject
{
    public string Who { get; set; } = "";
    public double Until { get; set; }
    public double Sent { get; set; }
    public double Stood { get; set; }
}

/// <summary>Somebody who is not free to go: held for a hearing, in jail, or out on parole.</summary>
public sealed class Custody : JsObject
{
    public string Id { get; set; } = "";
    public string Who { get; set; } = "";
    public string CaseId { get; set; } = "";
    /// <summary>"held", "jail", "parole" or "over".</summary>
    public string State { get; set; } = "held";
    public string By { get; set; } = "";
    public double From { get; set; }
    /// <summary>When this state ends by itself (absolute sim minute): the hearing, the last day in jail, the end of parole.</summary>
    public double Until { get; set; }
    /// <summary>The whole sentence, in days.</summary>
    public double Days { get; set; }
    /// <summary>How they carry themselves in there, -100..100: a good one comes out sooner.</summary>
    public double Conduct { get; set; }
    /// <summary>They were let go as not the one ("released"), did their time ("served"), paid ("fined") were found not guilty ("acquitted") or are no longer here ("gone").</summary>
    public string? Ended { get; set; }
    /// <summary>Which cell, whether they are in it yet (they are led there), and when they were last sent on the way.</summary>
    public double? Cell { get; set; }
    public bool? Inside { get; set; }
    public double? Sent { get; set; }
    /// <summary>When the sentence began; let out before the end of it for good conduct; and out of the cell again.</summary>
    public double? Jailed { get; set; }
    public bool? Early { get; set; }
    public bool? Freed { get; set; }
    /// <summary>How they spend the days in there: one of <see cref="Jail.WAYS"/>.</summary>
    public string? Way { get; set; }
    /// <summary>The day of the last letter; who is coming to see them; and who has been, and when.</summary>
    public double? Wrote { get; set; }
    public JailVisit? Visitor { get; set; }
    public OrderedMap<double> Seen { get; set; } = new();
    /// <summary>The children who went to live with somebody else because of it.</summary>
    public List<string> Children { get; set; } = new();
}

/// <summary>Something the lane may know of a case, for the feed, the case board and the view. Nothing in it gives the truth away.</summary>
public sealed class CrimeEvent : JsObject
{
    /// <summary>Counts up by one: ask for those after the last one seen (<see cref="Crime.EventsSince"/>).</summary>
    public double Serial { get; set; }
    /// <summary>One of <see cref="Crime.EVENTS"/>.</summary>
    public string Kind { get; set; } = "";
    public double At { get; set; }
    public string CaseId { get; set; } = "";
    public string? Who { get; set; }
    public string? Other { get; set; }
    /// <summary>The clue, statement or custody it is about.</summary>
    public string? Ref { get; set; }
    public string Text { get; set; } = "";
}

// ---- before and after: motive, plan, warning, body (all TRUTH: the player sees their own plan's card and their own danger's)

/// <summary>What somebody cannot let go of: who it is against, over what, and how far it has got (0..100).</summary>
public sealed class Grudge : JsObject
{
    public string Who { get; set; } = "";
    public string Target { get; set; } = "";
    /// <summary>"feud", "cheated", "betrayed", "ruined", "shamed", "attacked" or "bereaved" (<see cref="Wrong.Kind"/>), in words, and the memory it stands on.</summary>
    public string Kind { get; set; } = "";
    public string Text { get; set; } = "";
    public string? MemoryId { get; set; }
    public double Since { get; set; }
    public double Heat { get; set; }
    /// <summary>The last look: good talks since then count.</summary>
    public double Eased { get; set; }
    /// <summary>What was done to them, as it still hurts: the memory of the day fades long before this does.</summary>
    public List<Wound> Wounds { get; set; } = new();
    /// <summary>Since when it has been as bad as it gets (<see cref="Brooding.DARK"/>); null: it is not.</summary>
    public double? Hot { get; set; }
}

/// <summary>One sort of wrong by one person, and how much of it is left (0..1). The same again opens it further.</summary>
public sealed class Wound : JsObject
{
    /// <summary><see cref="Wrong.Kind"/>, the words for the worst of it, and the memories already counted.</summary>
    public string Kind { get; set; } = "";
    public string Text { get; set; } = "";
    public double Force { get; set; }
    public double Worst { get; set; }
    public List<string> Counted { get; set; } = new();
}

/// <summary>One thing to be done for a plan, on a day of its own.</summary>
public sealed class PlanStep : JsObject
{
    /// <summary>One of <see cref="Plots.STEPS"/>: "habits", "way", "thing" or "alibi".</summary>
    public string Id { get; set; } = "";
    /// <summary>"todo", "doing" or "done".</summary>
    public string State { get; set; } = "todo";
    public double? At { get; set; }
}

/// <summary>Somebody saw the one with the plan at it, and wondered.</summary>
public sealed class PlanNotice : JsObject
{
    public string Who { get; set; } = "";
    public string Step { get; set; } = "";
    public double At { get; set; }
    /// <summary>When they last had a good talk with them about it; and whether they told the one it was about.</summary>
    public double? Talked { get; set; }
    public bool? Told { get; set; }
}

/// <summary>Where they have to be for it now, and for how long.</summary>
public sealed class PlanErrand : JsObject
{
    /// <summary>A step's id, "deed" (going to them) or "away" (after it).</summary>
    public string For { get; set; } = "";
    public string Place { get; set; } = "";
    public double X { get; set; }
    public double Z { get; set; }
    public double Story { get; set; }
    /// <summary>Minutes to be spent there, spent so far, and until when it is tried.</summary>
    public double Need { get; set; }
    public double Stood { get; set; }
    public double Until { get; set; }
    public double Sent { get; set; }
    /// <summary>What has stood in the way, in words, if it comes to nothing.</summary>
    public string? Why { get; set; }
}

/// <summary>Somebody truly saw the one with the plan, at a minute and a place, while it was being done.</summary>
public sealed class Sighting : JsObject
{
    public string Who { get; set; } = "";
    /// <summary>Whom they saw, when it was somebody else who was about there; null: the one with the plan.</summary>
    public string? Of { get; set; }
    public string Place { get; set; } = "";
    public double X { get; set; }
    public double Z { get; set; }
    public double Story { get; set; }
    public double At { get; set; }
    /// <summary>It was dark, and not close by.</summary>
    public bool? Dark { get; set; }
}

/// <summary>A plan against somebody, from the first dark thought to after the deed or the giving up.</summary>
public sealed class Plan : JsObject
{
    public string Id { get; set; } = "";
    public string Who { get; set; } = "";
    public string Target { get; set; } = "";
    /// <summary>What it is over: the wrong's kind and words.</summary>
    public string Kind { get; set; } = "";
    public string Text { get; set; } = "";
    public double Since { get; set; }
    /// <summary>"planning", "ready" (only the hour to wait for), "moment" (it is happening), "away" (getting away) or "over".</summary>
    public string State { get; set; } = "planning";
    /// <summary>How it ended: "passed" (it wore off), "talked" (talked out of it), "failed" (gave up), "heart" (a change of heart at the last), "warned" (the police had a word), "attempt", "killing".</summary>
    public string? End { get; set; }
    /// <summary>Why it came to nothing, in a plain sentence.</summary>
    public string? Because { get; set; }
    /// <summary>The way (<see cref="Way.Id"/>), where ("home" or "out") and at what minute of the day; null until chosen.</summary>
    public string? Way { get; set; }
    public string? Place { get; set; }
    public double? Hour { get; set; }
    /// <summary>The place they mean to be seen at after it (a chunk id).</summary>
    public string? Alibi { get; set; }
    public List<PlanStep> Steps { get; set; } = new();
    /// <summary>0..100: how near they are to letting it go.</summary>
    public double Doubt { get; set; }
    /// <summary>What has worked on them most lately.</summary>
    public string? Swayed { get; set; }
    /// <summary>The earliest minute the next thing is tried, how often something has gone wrong, how often the hour had to be put off.</summary>
    public double Next { get; set; }
    public double Tries { get; set; }
    public double Postponed { get; set; }
    public PlanErrand? Errand { get; set; }
    public List<PlanNotice> Notices { get; set; } = new();
    public List<Sighting> Seen { get; set; } = new();
    public double? MomentUntil { get; set; }
    public string? CaseId { get; set; }
}

/// <summary>Something the one it is meant for has noticed, or been told: enough to do something about it.</summary>
public sealed class Sign : JsObject
{
    public string Id { get; set; } = "";
    public string Target { get; set; } = "";
    public string PlanId { get; set; } = "";
    /// <summary>"watched", "bought", "warned", "door" (somebody tried it), "stare" or "police".</summary>
    public string Kind { get; set; } = "";
    public string Text { get; set; } = "";
    /// <summary>Whom it is about, where they can tell.</summary>
    public string? About { get; set; }
    /// <summary>Who told them, if they did not see it for themselves.</summary>
    public string? By { get; set; }
    public double At { get; set; }
}

/// <summary>How close somebody was to one who is dead, kept until it is known.</summary>
public sealed class Near : JsObject
{
    public string Who { get; set; } = "";
    public double How { get; set; }
    public string Relation { get; set; } = "";
}

/// <summary>One line of somebody's list of people, for as long as nobody knows that there is nobody behind it.</summary>
public sealed class Known : JsObject
{
    public string Who { get; set; } = "";
    public string Word { get; set; } = "";
    public string Title { get; set; } = "";
    public string Stage { get; set; } = "";
    /// <summary>How close they felt, this one to them and they to this one (0..100), and whether they were friends.</summary>
    public double Mine { get; set; }
    public double Theirs { get; set; }
    public bool? Friend { get; set; }
}

/// <summary>Somebody who has been killed and not been found yet. They are off the lane already; nobody knows it.</summary>
public sealed class Body : JsObject
{
    public string Who { get; set; } = "";
    public string CaseId { get; set; } = "";
    public string Name { get; set; } = "";
    public string HouseholdId { get; set; } = "";
    public double Years { get; set; }
    public double At { get; set; }
    public string Place { get; set; } = "";
    public double X { get; set; }
    public double Z { get; set; }
    public double Story { get; set; }
    public List<Near> Close { get; set; } = new();
    /// <summary>Where they worked.</summary>
    public string? Career { get; set; }
    /// <summary>How they stood with those who knew them, as those people's lists had it.</summary>
    public List<Known> Known { get; set; } = new();
    /// <summary>What a list of the household still shows of them: which place they had in it, their wool, and how they looked and how old (for their picture).</summary>
    public double? Seat { get; set; }
    public string? Wool { get; set; }
    public Appearance? Look { get; set; }
    public string? Stage { get; set; }
    /// <summary>Whom their marks go to once they are found, and how many.</summary>
    public string? Heir { get; set; }
    public double? Marks { get; set; }
}

/// <summary>What there is to be seen where it happened, for the view: "dust" (the moment), "sheet", then "outline". Never who.</summary>
public sealed record CrimeScene(string CaseId, string Kind, string Place, double X, double Z, double Story, double At);

public sealed class CrimeState : JsObject
{
    /// <summary>"off", "mine" or "everyone" (<see cref="Crime.DarkOf"/>); null is "mine", as in a save from before it.</summary>
    public string? Dark { get; set; }
    /// <summary>The small cases (theft, a brawl, a lost cat) happen on this lane. Null: they do not.</summary>
    public bool? Petty { get; set; }
    /// <summary>When the last of them happened (<see cref="Scrapes"/>).</summary>
    public double? SmallAt { get; set; }
    public double NextId { get; set; } = 1;
    public double NextEvent { get; set; } = 1;
    /// <summary>The last time motives were looked at; and until when no resident begins a new plan.</summary>
    public double Looked { get; set; }
    /// <summary>The minute wounds were last seen to.</summary>
    public double Brooded { get; set; }
    public double Calm { get; set; }
    public List<Case> Cases { get; set; } = new();
    public List<Clue> Clues { get; set; } = new();
    public List<Custody> Custody { get; set; } = new();
    /// <summary>Oldest first, <see cref="Crime.KEEP_EVENTS"/> at most.</summary>
    public List<CrimeEvent> Events { get; set; } = new();
    public List<Grudge> Grudges { get; set; } = new();
    public List<Plan> Plans { get; set; } = new();
    public List<Sign> Signs { get; set; } = new();
    public List<Body> Bodies { get; set; } = new();
    /// <summary>Where everybody has been lately, kept only while there is a reason to (<see cref="Trail"/>).</summary>
    public List<Stay> Trail { get; set; } = new();
    /// <summary>Household id → until when they keep the door locked.</summary>
    public OrderedMap<double> Locks { get; set; } = new();
}

// ---- what is read: no truth in any of these

/// <summary>Everything the police know of a case, for the case board.</summary>
public sealed record CaseFile(string Id, string Kind, string State, string Title, double At, string Place, double X, double Z, double Story,
    string? Victim, string? Lead, double? Reported, string? ReportedBy,
    IReadOnlyList<ClueView> Clues, IReadOnlyList<StatementView> Statements, IReadOnlyList<SuspectView> Suspects, IReadOnlyList<Clash> Clashes, Hearing? Hearing)
{
    /// <summary>A small case that is over: "word", "fine", "amends" or "returned".</summary>
    public string? Settled { get; init; }
    /// <summary>Is there nothing to be gained by putting this name on the board? It is there; or it came off, and nothing has been found since.</summary>
    public bool Knows(string who) => System.Linq.Enumerable.Any(Suspects, (row) => row.Who == who && !row.Again);
}

/// <summary>A clue in hand. <paramref name="Points"/> and <paramref name="Shows"/> are null while the lab still has to read it.</summary>
public sealed record ClueView(string Id, string Kind, string Text, string? Points, string? Shows, double Strength, string Place, double X, double Z, double Story, bool NeedsLab, string FoundBy, double FoundAt, string? Witness)
{
    /// <summary>Whom a description fits, where nobody was known.</summary>
    public IReadOnlyList<string> Fits { get; init; } = System.Array.Empty<string>();
}

public sealed record StatementView(string Id, string Who, string TakenBy, double At, string Topic, string? About, string Way, string Text, string? Claims, IReadOnlyList<string> Clues, bool Uneasy);

public sealed record SuspectView(string Who, string State, Weight Weight)
{
    /// <summary>A hearing has let them go once; it takes more than it had to charge them again.</summary>
    public double? Acquitted { get; init; }
    /// <summary>Their name came off the board, and there is more against them now than there was then.</summary>
    public bool Again { get; init; }
    /// <summary>What one takes on by charging them now (<see cref="Law.Risks"/>): to be shown before it is done.</summary>
    public IReadOnlyList<string> Risks { get; init; } = System.Array.Empty<string>();
}

/// <summary>What speaks against somebody, from what has been found alone. Each part is 0..1, the total 0..100.</summary>
public sealed record Weight(double Motive, double Chance, double Means, double Total, IReadOnlyList<string> Clues, bool Vouched)
{
    /// <summary>Something in the file points at them by name, not only a description that fits, or a contradiction.</summary>
    public bool Named { get; init; }
    public bool MayArrest => Named && Total >= Law.ARREST;
    /// <summary>Nobody else in the file is as likely: they are <see cref="Law.LEAD"/> ahead of the next, or have said themselves that it was them.</summary>
    public bool Ahead { get; init; } = true;
    /// <summary>It would be enough at the hearing as it stands.</summary>
    public bool Holds => Total >= Law.PROVED && Ahead;
    /// <summary>What is still missing for that, in words (<see cref="Law.Lacks"/>); empty when nothing is.</summary>
    public IReadOnlyList<string> Lacks { get; init; } = System.Array.Empty<string>();
}

/// <summary>What somebody said does not go with something found, or with what another says (<paramref name="ClueId"/> is then that statement's id).</summary>
public sealed record Clash(string StatementId, string ClueId, string Text);

/// <summary>Somewhere that can be searched. Every place lists its spots whether or not there is anything in them.</summary>
public sealed record SearchSpot(string Id, string Label, string Place, double X, double Z, double Story, string? ObjectId, double Done);

/// <summary>What a search gave: the clues found by it, and whether the spot has now been gone through well.</summary>
public sealed record SearchResult(IReadOnlyList<ClueView> Found, bool Thorough, string? Refused);

public sealed record AskResult(StatementView? Statement, string? Refused);

public sealed record ArrestResult(Custody? Custody, string? Refused);

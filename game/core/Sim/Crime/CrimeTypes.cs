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
    /// <summary>When the police were told, and by whom.</summary>
    public double? Reported { get; set; }
    public string? ReportedBy { get; set; }
    /// <summary>Who runs it: a grown resident in the police, or <see cref="Crime.TOWN"/>. Null: nobody yet.</summary>
    public string? Lead { get; set; }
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
    public List<Stay> Stays { get; set; } = new();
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
    /// <summary>One of <see cref="Crime.CLUES"/>: "seen", "quarrel", "bought", "thing", "print", "cloth" or "trace". (A false alibi is a <see cref="Statement"/>, and shows as a <see cref="Clash"/>.)</summary>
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

public sealed class CrimeState : JsObject
{
    /// <summary>"off", "mine" or "everyone" (<see cref="Crime.DarkOf"/>); null is "mine", as in a save from before it.</summary>
    public string? Dark { get; set; }
    /// <summary>The small cases (theft, a brawl, a lost cat) happen on this lane. Null: they do not.</summary>
    public bool? Petty { get; set; }
    public double NextId { get; set; } = 1;
    public double NextEvent { get; set; } = 1;
    public List<Case> Cases { get; set; } = new();
    public List<Clue> Clues { get; set; } = new();
    public List<Custody> Custody { get; set; } = new();
    /// <summary>Oldest first, <see cref="Crime.KEEP_EVENTS"/> at most.</summary>
    public List<CrimeEvent> Events { get; set; } = new();
}

// ---- what is read: no truth in any of these

/// <summary>Everything the police know of a case, for the case board.</summary>
public sealed record CaseFile(string Id, string Kind, string State, string Title, double At, string Place, double X, double Z, double Story,
    string? Victim, string? Lead, double? Reported, string? ReportedBy,
    IReadOnlyList<ClueView> Clues, IReadOnlyList<StatementView> Statements, IReadOnlyList<SuspectView> Suspects, IReadOnlyList<Clash> Clashes, Hearing? Hearing);

/// <summary>A clue in hand. <paramref name="Points"/> and <paramref name="Shows"/> are null while the lab still has to read it.</summary>
public sealed record ClueView(string Id, string Kind, string Text, string? Points, string? Shows, double Strength, string Place, double X, double Z, double Story, bool NeedsLab, string FoundBy, double FoundAt, string? Witness);

public sealed record StatementView(string Id, string Who, string TakenBy, double At, string Topic, string? About, string Way, string Text, string? Claims, IReadOnlyList<string> Clues, bool Uneasy);

public sealed record SuspectView(string Who, string State, Weight Weight);

/// <summary>What speaks against somebody, from what has been found alone. Each part is 0..1, the total 0..100.</summary>
public sealed record Weight(double Motive, double Chance, double Means, double Total, IReadOnlyList<string> Clues, bool Vouched)
{
    public bool MayArrest => Total >= Law.ARREST;
}

/// <summary>What somebody said does not go with something found.</summary>
public sealed record Clash(string StatementId, string ClueId, string Text);

/// <summary>Somewhere that can be searched. Every place lists its spots whether or not there is anything in them.</summary>
public sealed record SearchSpot(string Id, string Label, string Place, double X, double Z, double Story, string? ObjectId, double Done);

/// <summary>What a search gave: the clues found by it, and whether the spot has now been gone through well.</summary>
public sealed record SearchResult(IReadOnlyList<ClueView> Found, bool Thorough, string? Refused);

public sealed record AskResult(StatementView? Statement, string? Refused);

public sealed record ArrestResult(Custody? Custody, string? Refused);

using System;
using System.Collections.Generic;
using System.Linq;

namespace Hearth.Core.Sim;

/// <summary>
/// What may follow: how much speaks against somebody, the arrest, the hearing, the sentence and the way out. It goes by what
/// has been found and by nothing else, so it can be wrong, and a wrong can be put right.
/// </summary>
public static class Law
{
    /// <summary>
    /// Of 100. An arrest is a suspicion: this much, and something in the file that points at them by name. The hearing is the
    /// proof, and an officer who can wait waits until there is enough for that (<see cref="Weight.Holds"/>).
    /// </summary>
    public const double ARREST = 30, PROVED = 60;
    /// <summary>
    /// And how far ahead of the next one the file speaks against, for an arrest and at the hearing: where two are as likely, neither is
    /// proved. Who has owned up needs no lead.
    /// </summary>
    public const double LEAD = 10;
    /// <summary>The hour hearings are held.</summary>
    const double HEARING = 10 * 60;
    public const double PAROLE_DAYS = 10;

    // ---- how much speaks against them

    public static Weight Weigh(World world, string caseId, string who) => Crime.CaseOf(world, caseId) is { } item ? Weigh(world, item, who) : new(0, 0, 0, 0, Array.Empty<string>(), false);

    internal static Weight Weigh(World world, Case item, string who)
    {
        var weight = Alone(world, item, who);
        if (weight.MayArrest && !Ahead(world, item, who, weight.Total)) weight = weight with { Ahead = false };
        return weight.Holds ? weight : weight with { Lacks = Lacks(world, item, who, weight) };
    }

    /// <summary>The next one the file speaks against, and how much: whoever something found points at or fits, and whoever is on the board. Not who has been cleared.</summary>
    internal static (string? Who, double Total) Next(World world, Case item, string who)
    {
        (string? Who, double Total) next = (null, 0);
        foreach (var other in Others(world, item, who))
            if (Alone(world, item, other).Total is var total && total > next.Total) next = (other, total);
        return next;
    }

    /// <summary>Everybody else the file speaks of and nobody has cleared.</summary>
    static IEnumerable<string> Others(World world, Case item, string who)
    {
        foreach (var other in Detecting.InHand(world, item).Where((clue) => !Detecting.Waits(clue)).SelectMany((clue) => clue.Points != null ? new[] { clue.Points } : clue.Fits?.ToArray() ?? Array.Empty<string>())
            .Concat(item.Suspects.Select((row) => row.Who)).Distinct())
        {
            if (other == who || other == item.Victim || item.Suspects.Exists((row) => row.Who == other && row.State == "cleared")) continue;
            yield return other;
        }
    }

    /// <summary>
    /// Whom what it was done with points to, when it does not point to this one at all: then motive and opportunity are not enough, however much there is of
    /// them. (Not against whom the victim has looked in the face.)
    /// </summary>
    const bool Norule = true;
    static string? Tied(World world, Case item, string who) =>
        Norule || Named(world, item) == who || Alone(world, item, who).Means > 0 ? null : Others(world, item, who).FirstOrDefault((other) => Alone(world, item, other).Means > 0);

    /// <summary>
    /// Whom the one it was done to knows it was: a face, a voice they know, whoever handed them the cup. As long as they say so, nobody else is
    /// charged with it; unless that one has been cleared, or has an alibi from somebody who is nothing to them.
    /// </summary>
    internal static string? Named(World world, Case item)
    {
        if (item.Kind != "attempt" || Crime.Find(world, item.Victim) == null) return null;
        foreach (var clue in Detecting.InHand(world, item))
            if (clue.Holder == item.Victim && clue.Points is { } named && clue.Kind == "seen" && clue.Shows == "chance" && clue.Strength >= KNEW && !Alibi(world, item, named)) return named;
        return null;
    }

    /// <summary>From here on it is no guess: "I looked them in the face", not "they had been here just before".</summary>
    const double KNEW = 0.75;

    /// <summary>Off the board; or somebody who is neither family nor under the same roof says they were together, and nothing found says otherwise.</summary>
    static bool Alibi(World world, Case item, string who)
    {
        if (item.Suspects.Exists((row) => row.Who == who && row.State == "cleared")) return true;
        var home = Crime.Find(world, who)?.HouseholdId;
        return item.Statements.Exists((said) => said.Backs == who && Family.Relation(world, who, said.Who) == "" && (home == null || Crime.Find(world, said.Who)?.HouseholdId != home))
            && !Detecting.Clashes(world, item).Exists((clash) => item.Statements.Exists((said) => said.Id == clash.StatementId && said.Who == who));
    }

    static bool Ahead(World world, Case item, string who, double total) =>
        !Crime.IsDark(item.Kind) || item.Statements.Exists((said) => said.Who == who && said.Topic == "confess") || (Named(world, item) is not { } named || named == who) && total - Next(world, item, who).Total >= LEAD && Tied(world, item, who) == null;

    /// <summary>What stands against it, for whoever works on it: whom the victim named; or that somebody else is as likely, who is named only where the board has them already.</summary>
    static string AsLikely(World world, Case item, string who, double total) =>
        Named(world, item) is { } named && named != who ? $"{Family.NameOf(world, item.Victim)} says that it was {Family.NameOf(world, named)}" :
        total - Next(world, item, who).Total >= LEAD && Tied(world, item, who) is { } tied ? $"What it was done with points to {(item.Suspects.Exists((row) => row.Who == tied && row.State != "cleared") ? Family.NameOf(world, tied) : "somebody else")}" :
        Next(world, item, who).Who is { } other && item.Suspects.Exists((row) => row.Who == other && row.State != "cleared") ? $"{Family.NameOf(world, other)} is as likely" : "Somebody else is as likely";

    /// <summary>What speaks against this one by itself.</summary>
    static Weight Alone(World world, Case item, string who)
    {
        double motive = 1, chance = 1, means = 1;
        var named = item.Statements.Exists((said) => said.Who == who && said.Topic == "confess");
        var clues = new List<string>();
        foreach (var clue in Detecting.InHand(world, item))
        {
            if (Detecting.Waits(clue)) continue;
            // A description fits more than one: it says a little about each of them.
            if (clue.Points == null && clue.Fits?.Contains(who) == true) { clues.Add(clue.Id); chance *= 1 - clue.Strength; continue; }
            if (clue.Points != who) continue;
            clues.Add(clue.Id);
            named = true;
            if (clue.Shows == "motive") motive *= 1 - clue.Strength;
            else if (clue.Shows == "means") means *= 1 - clue.Strength;
            else chance *= 1 - clue.Strength;
        }
        var by = item.Statements.Where((said) => said.Who == who).Select((said) => said.Id).ToHashSet();
        // (One contradiction may be a mistake; two are hardly that.)
        var against = by.Count == 0 ? 0 : Math.Min(2, Detecting.Clashes(world, item).Where((clash) => by.Contains(clash.StatementId)).Select((clash) => clash.ClueId).Distinct().Count());
        for (var n = 0; n < against; n++) chance *= 0.55;
        // They have said themselves that it was them.
        if (item.Statements.Exists((said) => said.Who == who && said.Topic == "confess")) (motive, chance, means) = (motive * 0.25, chance * 0.25, means * 0.25);
        var vouched = Detecting.Vouched(item, who);
        // Somebody's word for them weighs a good deal; much less against people who saw them elsewhere.
        var there = (1 - chance) * (vouched ? against > 0 ? 0.8 : 0.4 : 1);
        return new Weight(1 - motive, there, 1 - means, Math.Round(100 * (0.3 * (1 - motive) + 0.4 * there + 0.3 * (1 - means))), clues, vouched) { Named = named };
    }

    /// <summary>
    /// What an officer takes on by charging them on what there is now, in words, before it is done: a single witness nobody has
    /// checked, an alibi nobody has asked about, a case that would not hold. It changes nothing about what may be done.
    /// </summary>
    public static IReadOnlyList<string> Risks(World world, string caseId, string who)
    {
        var list = new List<string>();
        if (Crime.CaseOf(world, caseId) is not { } item) return list;
        var against = Detecting.InHand(world, item).Where((clue) => clue.Points == who && !Detecting.Waits(clue)).ToList();
        if (against.Select((clue) => clue.Holder ?? clue.Id).Distinct().Count() == 1 && against[0].Holder != null) list.Add("Only one witness, not checked");
        if (!item.Statements.Exists((said) => said.Who == who && said.Topic == "where")) list.Add("Nobody has asked where they were");
        else if (!item.Statements.Exists((said) => said.Who == who && said.Claims != null)) list.Add("They cannot say where they were");
        else if (!item.Statements.Exists((said) => said.Backs == who || said.Denies == who) && !Detecting.Clashes(world, item).Exists((clash) => item.Statements.Exists((said) => said.Id == clash.StatementId && said.Who == who))) list.Add("Nobody has checked where they say they were");
        var weight = Weigh(world, item, who);
        if (weight.Vouched) list.Add("Somebody says they were together then");
        if (!weight.Holds) list.Add("A hearing would let them go as it stands");
        return list;
    }

    /// <summary>
    /// What a hearing would say is missing, so that an officer can see it before it is held: which of the three is thin, whether
    /// something waits for the lab, whether they have been asked where they were. It goes by the file alone.
    /// </summary>
    static List<string> Lacks(World world, Case item, string who, Weight weight)
    {
        var name = Family.NameOf(world, who);
        var list = new List<string>();
        if (!weight.Ahead) list.Add(AsLikely(world, item, who, weight.Total));
        if (weight.Total >= PROVED) return list;
        if (weight.Motive < 0.4) list.Add($"Nothing much says why {name} should have");
        if (weight.Chance < 0.6) list.Add($"Not enough puts {name} there at the time");
        if (weight.Means < 0.4) list.Add($"Nothing ties {name} to how it was done");
        if (weight.Vouched) list.Add("Somebody says they were together then");
        if (Detecting.InHand(world, item).Any(Detecting.Waits)) list.Add("Something still waits for the lab");
        if (!item.Statements.Exists((said) => said.Who == who && said.Topic == "where")) list.Add($"Nobody has asked {name} where they were");
        return list;
    }

    // ---- held, and heard

    /// <summary>Somebody's custody that still runs, parole too.</summary>
    public static Custody? CustodyOf(World world, string? id)
    {
        if (id != null && world.Life?.Crime is { } state) foreach (var row in state.Custody) if (row.Who == id && row.State != "over") return row;
        return null;
    }

    /// <summary>Locked in: held for a hearing or in jail. (On parole one is free to go about.)</summary>
    public static bool Kept(World world, string? id) => CustodyOf(world, id)?.State is "held" or "jail";

    /// <summary>May they be arrested for this now? The reason why not, or null.</summary>
    public static string? MayArrest(World world, string caseId, string who, string by)
    {
        if (Crime.CaseOf(world, caseId) is not { State: "open" } item) return "The case is not open";
        if (!Crime.Officer(world, by) || by == who) return "They cannot do police work now";
        if (Crime.Find(world, who) is not { } agent) return "They are not here";
        if (!Grown.Is(agent)) return $"{Life.First(agent)} is a child";
        if (item.Suspects.Find((row) => row.Who == who) is not { State: not "cleared" }) return $"{Life.First(agent)} is not a suspect";
        if (Kept(world, who)) return $"{Life.First(agent)} is locked in already";
        if (by != Crime.TOWN && Crime.TooClose(world, item, by) is { } close) return close;
        var weight = Weigh(world, item, who);
        if (!weight.Named) return $"Nothing points at {Life.First(agent)} by name yet";
        if (!weight.MayArrest) return $"There is not enough against {Life.First(agent)} yet";
        if (!weight.Ahead) return AsLikely(world, item, who, weight.Total);
        // They have been heard on this once. It takes more than the hearing had.
        if (item.Suspects.Find((row) => row.Who == who)?.Acquitted is double proof && weight.Total <= proof) return $"The hearing has heard all that against {Life.First(agent)}";
        if (!Minded(world, agent)) return "There is a child at home, and nobody yet to take them in";
        return null;
    }

    /// <summary>Nobody young is left alone by it: there is another grown-up at home, or somebody who would take them in.</summary>
    internal static bool Minded(World world, Agent agent)
    {
        if (Family.GrownAt(world, agent.HouseholdId).Exists((other) => other.Id != agent.Id && !Kept(world, other.Id))) return true;
        var young = world.Agents.Where((other) => other.HouseholdId == agent.HouseholdId && !Grown.Is(other)).Select((other) => other.Id)
            .Concat(Family.InfantsAt(world, agent.HouseholdId).Select((infant) => infant.Id)).ToList();
        return young.All((id) => Passing.Guardian(world, id, agent.HouseholdId) is { } guardian && !Kept(world, guardian.Id));
    }

    /// <summary>Arrest a suspect: they are held, and the hearing is the next morning.</summary>
    public static ArrestResult Arrest(World world, string caseId, string who, string by)
    {
        if (MayArrest(world, caseId, who, by) is { } why) return new(null, why);
        var item = Crime.CaseOf(world, caseId)!;
        var state = Crime.StateOf(world);
        var now = Life.Now(world);
        // (Out on parole for something else: that ends here.)
        if (CustodyOf(world, who) is { } parole) End(world, parole, now, "served");
        var hearing = (Math.Floor(now / 1440) + 1) * 1440 + HEARING;
        var custody = new Custody { Id = Crime.CustodyId(world), Who = who, CaseId = item.Id, By = by, From = now, Until = hearing };
        state.Custody.Add(custody);
        item.Suspects.Find((row) => row.Who == who)!.State = "charged";
        (item.State, item.Stirred) = ("charged", now);
        // (A new hearing: what was put right was the one before.)
        (item.Hearing, item.PutRight) = (new Hearing { Who = who, At = hearing }, null);
        Crime.Note(world, "arrested", item, $"{Family.NameOf(world, who)} was arrested", who, by == Crime.TOWN ? null : by, custody.Id);
        Crime.Note(world, "hearing", item, $"The hearing is tomorrow at {Time.FormatClock(HEARING)}", who, null, custody.Id);
        Jail.Taken(world, custody, Crime.Find(world, who)!);
        return new(custody, null);
    }

    /// <summary>
    /// Let somebody go who is held or in jail. <paramref name="wrong"/>: they were not the one. The case is then open again, and
    /// the wrong is on record as put right.
    /// </summary>
    public static bool Release(World world, string custodyId, string by, bool wrong)
    {
        if (world.Life?.Crime?.Custody.Find((row) => row.Id == custodyId) is not { State: "held" or "jail" or "parole" } custody || !Crime.Officer(world, by)) return false;
        var now = Life.Now(world);
        if (wrong && Crime.CaseOf(world, custody.CaseId) is { } mistaken) { Exonerate(world, mistaken, custody.Who, by); return true; }
        End(world, custody, now, "released");
        if (Crime.CaseOf(world, custody.CaseId) is not { } item) return true;
        if (item.Hearing is { Guilty: null } waiting && waiting.Who == custody.Who) item.Hearing = null;
        var row = item.Suspects.Find((row) => row.Who == custody.Who);
        if (row != null) row.State = row.State == "guilty" ? "guilty" : "named";
        if (item.State == "charged") (item.State, item.Closed, item.Stirred) = ("open", null, now);
        Crime.Note(world, "released", item, $"{Family.NameOf(world, custody.Who)} was let go", custody.Who, by == Crime.TOWN ? null : by, custody.Id);
        return true;
    }

    /// <summary>
    /// It was not them, however that came out: a confession, the real one gone in the night, an officer who sees the mistake. The one
    /// place where a wrong is put right, whatever has become of whoever was taken for it: held, in jail, on parole or long out again.
    /// <paramref name="but"/>: the one it was, if that is known; nobody else is left standing for it.
    /// </summary>
    internal static void SetRight(World world, Case item, string? but, string by)
    {
        foreach (var who in Crime.StateOf(world).Custody.Where((row) => row.CaseId == item.Id && row.Who != but).Select((row) => row.Who).Distinct().ToList()) Exonerate(world, item, who, by);
    }

    static void Exonerate(World world, Case item, string who, string by)
    {
        var now = Life.Now(world);
        var rows = Crime.StateOf(world).Custody.Where((row) => row.CaseId == item.Id && row.Who == who).ToList();
        var running = rows.Find((row) => row.State != "over");
        var convicted = item.Hearing is { Guilty: true } heard && heard.Who == who && item.PutRight != true;
        if (item.Suspects.Find((row) => row.Who == who) is { } suspect) (suspect.State, suspect.Cleared) = ("cleared", Weigh(world, item, who).Total);
        if (item.Hearing is { Guilty: null } waiting && waiting.Who == who) item.Hearing = null;
        // (A hearing had let them go already, or it has all been put right before.)
        if (running == null && !convicted) return;
        if (convicted) item.PutRight = true;
        if (item.State is "charged" or "solved") (item.State, item.Closed, item.Stirred) = ("open", null, now);
        var last = running ?? rows[^1];
        var inside = last.State is "held" or "jail";
        End(world, last, now, "wrong");
        if (Crime.Find(world, who) is { } agent)
        {
            // (Whoever was still inside has been let out by that, with all that belongs to it.)
            if (!inside) Jail.Cleared(world, item, agent);
            foreach (var row in rows) Jail.Home(world, row, agent);
        }
        Crime.Note(world, "released", item, running != null ? $"{Family.NameOf(world, who)} was let go. It was not them" : $"It was not {Family.NameOf(world, who)} after all", who, by == Crime.TOWN ? null : by, last.Id);
    }

    internal static void End(World world, Custody custody, double now, string how)
    {
        var kept = custody.State is "held" or "jail";
        (custody.State, custody.Until, custody.Ended) = ("over", now, how == "wrong" ? "released" : how);
        if (kept) Jail.Out(world, custody, how);
        // Whoever was wanted for something else while they were in there can be charged with it now.
        if (kept && how != "wrong") Awaited(world, custody.Who, now);
    }

    /// <summary>Out again: what they are suspected of beside it is taken up where it was left.</summary>
    static void Awaited(World world, string who, double now)
    {
        foreach (var item in Crime.StateOf(world).Cases.Where((item) => item.State is "open" or "cold" && item.Suspects.Exists((row) => row.Who == who && row.State == "named") && Weigh(world, item, who).MayArrest).ToList())
            if (item.State == "cold") Crime.Reopen(world, item.Id, Crime.TOWN);
            else item.Stirred = now;
    }

    /// <summary>A suspect there is enough against sits for something else, and nothing can be done until they are out.</summary>
    internal static bool Waits(World world, Case item) => item.Suspects.Exists((row) => row.State == "named" && Kept(world, row.Who) && Weigh(world, item, row.Who).MayArrest);

    /// <summary>Days in jail for a kind of case; the small things cost marks (<see cref="FineFor"/>).</summary>
    public static double DaysFor(string kind) => kind switch { "killing" => 20, "attempt" => 10, "threat" => 2, "theft" or "brawl" => 1, _ => 0 };

    public static double FineFor(string kind) => kind switch { "vandalism" => 20, "noise" => 8, _ => 0 };

    internal static void Tick(World world, CrimeState state, double now)
    {
        foreach (var item in state.Cases)
            if (item.State == "charged" && item.Hearing is { Guilty: null } hearing && hearing.At <= now) Hear(world, item, hearing, now);
        foreach (var custody in state.Custody)
        {
            if (custody.State is not ("jail" or "parole") || custody.Until > now || Crime.CaseOf(world, custody.CaseId) is not { } item) continue;
            if (custody.State == "jail" && Crime.IsDark(item.Kind) && item.Kind != "threat")
            {
                (custody.State, custody.Until) = ("parole", now + PAROLE_DAYS * 1440);
                Jail.Out(world, custody, "parole");
                Awaited(world, custody.Who, now);
                Crime.Note(world, "paroled", item, $"{Family.NameOf(world, custody.Who)} is out {(custody.Early == true ? "early, " : "")}on parole", custody.Who, null, custody.Id);
                continue;
            }
            End(world, custody, now, "served");
            Crime.Note(world, "free", item, $"{Family.NameOf(world, custody.Who)} has done their time", custody.Who, null, custody.Id);
        }
    }

    /// <summary>The hearing: what has been found by now is put together, and it is enough or it is not.</summary>
    static void Hear(World world, Case item, Hearing hearing, double now)
    {
        var custody = CustodyOf(world, hearing.Who);
        var suspect = item.Suspects.Find((row) => row.Who == hearing.Who);
        var name = Family.NameOf(world, hearing.Who);
        var weight = Weigh(world, item, hearing.Who);
        hearing.Proof = weight.Total;
        // (Nobody is found guilty of what somebody else has owned up to.)
        var owned = item.Statements.Exists((said) => said.Topic == "confess" && said.Who != hearing.Who);
        hearing.Guilty = custody != null && weight.Holds && !owned;
        item.Stirred = now;
        Hearings.Held(world, item, hearing, hearing.Guilty == true);
        if (custody != null) Careers.ReviewArrest(world, custody.By, hearing.Guilty == true);
        if (hearing.Guilty != true)
        {
            if (custody != null) End(world, custody, now, "acquitted");
            // (Still on the board if the police think so: only their name is not proved.)
            if (suspect != null) (suspect.State, suspect.Acquitted) = ("named", Math.Min(hearing.Proof, PROVED - 1));
            // (Where it was only that somebody else was as likely, the same will do once that has changed.)
            item.State = "open";
            if (custody != null && Crime.Find(world, hearing.Who) is { } freed) Jail.Acquitted(world, item, custody, freed);
            Crime.Note(world, "acquitted", item, weight.Total >= PROVED && !weight.Ahead ? Named(world, item) is { } other && other != hearing.Who ? $"{Family.NameOf(world, item.Victim)} says that it was {Family.NameOf(world, other)}. {name} is free to go" : $"Somebody else was as likely as {name}, who is free to go" : $"There was not enough against {name}, who is free to go", hearing.Who, null, custody?.Id);
            return;
        }
        if (suspect != null) suspect.State = "guilty";
        (item.State, item.Closed) = ("solved", now);
        (hearing.Days, hearing.Fine) = (DaysFor(item.Kind), FineFor(item.Kind));
        // (Who cannot pay sits a day.)
        if (hearing.Days <= 0 && Crime.Find(world, hearing.Who) is { } owes && !Jail.Pays(world, hearing, owes)) (hearing.Days, hearing.Fine) = (1, 0);
        if (hearing.Days <= 0)
        {
            End(world, custody!, now, "fined");
            Crime.Note(world, "fined", item, FormattableString.Invariant($"{name} has to pay {hearing.Fine:0} marks"), hearing.Who, null, custody!.Id);
            return;
        }
        (custody!.State, custody.Days, custody.Until, custody.Jailed) = ("jail", hearing.Days, now + hearing.Days * 1440, now);
        Crime.Note(world, "jailed", item, FormattableString.Invariant($"{name} goes to jail for {hearing.Days:0} {(hearing.Days == 1 ? "day" : "days")}"), hearing.Who, null, custody.Id);
        if (Crime.Find(world, hearing.Who) is { } sent) Jail.Convicted(world, item, custody, sent);
    }
}

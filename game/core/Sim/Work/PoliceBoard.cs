using System;
using System.Collections.Generic;
using System.Linq;

namespace Hearth.Core.Sim;

/// <summary>
/// The case lines of the duty board, for a killing and for a lost glove alike. Short on purpose: a case nobody has taken says only
/// that it can be taken, and whom to hear first; one line asks somebody all there is to ask, and a follow-up opens into its three
/// tones. What decides a case comes first, then whom to ask and where to look, then what has been said.
/// </summary>
public static class PoliceBoard
{
    public sealed record Line(DutyChoice Choice, string File, string Task, string Target);

    /// <summary>What an officer at a desk would think of first; the rest is behind "further along the lane".</summary>
    static readonly string[] FIRST = { "Survivor", "Reported it", "Lives there" };

    /// <summary>" · 80% gone through", or nothing for a spot nobody has touched.</summary>
    static string Looked(SearchSpot spot) => spot.Done > 0 ? FormattableString.Invariant($" · {Math.Round(spot.Done * 100):0}% gone through") : "";

    public static IEnumerable<Line> For(World w, Agent a, CaseFile file)
    {
        if (file.State is not ("open" or "charged" or "cold") || !Careers.HasPoliceRank(w, a, SmallWork.Rank(file.Kind))) yield break;
        Line Do(string id, string label, string task, string target, string? detail = null) => new(new DutyChoice(id, label) { Detail = detail }, file.Id, task, target);
        Line Note(string id, string text) => new(new DutyChoice(id, text) { NoteOnly = true }, file.Id, "", "");
        string Name(string? id) => Family.NameOf(w, id);
        if (file.Suspects.Any(s => s.Who == a.Id && s.State != "cleared"))
        {
            yield return Note($"recused|{file.Id}", "Another officer is handling this file. You are named in it.");
            yield break;
        }
        if (Crime.MayLead(w, file.Id, a.Id) is { } why)
        {
            yield return Note($"recused|{file.Id}", $"{why}. Another officer is handling this file.");
            yield break;
        }
        if (file.State == "cold")
        {
            if (Careers.HasPoliceRank(w, a, PoliceDuty.CompareSuspects)) yield return Do($"reopen|{file.Id}", $"Take it up again · {file.Title}", "reopen", "", "It has gone cold. What is in the file is still there, and people can be asked again");
            yield break;
        }
        var small = !Crime.IsDark(file.Kind);
        var mine = file.Lead == a.Id;
        var leads = Careers.HasPoliceRank(w, a, Crime.LeadRank(file.Kind));
        var detective = small || Careers.HasPoliceRank(w, a, PoliceDuty.SearchScene);
        var book = w.Life?.Police;
        var open = file.State == "open";
        if (!mine && open && leads) yield return Do($"take|{file.Id}", $"Take case · {file.Title}", "take", "", file.Lead is { } other ? $"{(other == Crime.TOWN ? "The constable from the town" : Name(other))} has it now" : null);
        if (!leads && Crime.MaySecure(w, file.Id) && file.Lead == null) yield return Do($"secure|{file.Id}", "Be the first there and keep the scene as it is", "secure", "", "A killing or an attempt is a detective's to lead. What would fade by evening keeps a day longer");
        // ---- what decides it
        if (mine)
        {
            if (Settling.MayReturn(w, file.Id, a.Id) == null) yield return Do($"return|{file.Id}|{file.Victim}", $"Take it back to {Name(file.Victim)}", "return", file.Victim!);
            foreach (var row in file.Suspects.Where(s => s.State == "named").OrderByDescending(s => s.Weight.Total))
            {
                if (small)
                {
                    if (Settling.May(w, file.Id, row.Who, "word", a.Id) is { } refusal) { yield return Note($"thin|{file.Id}|{row.Who}", FormattableString.Invariant($"{Name(row.Who)} · {row.Weight.Total}/100 · {refusal}")); continue; }
                    var sure = row.Weight.Total >= Settling.SURE ? "Enough to go by" : "They may still say it was not them";
                    foreach (var how in Settling.HOW)
                        if (Settling.May(w, file.Id, row.Who, how, a.Id) == null)
                            yield return Do($"settle|{file.Id}|{row.Who}|{how}", FormattableString.Invariant($"{Settling.Label(w, file.Id, row.Who, how)} · {row.Weight.Total}/100"), "settle", row.Who, $"{sure}. {Settling.Note(file.Kind, how)}");
                }
                else if (file.Kind != "threat" && open && Careers.HasPoliceRank(w, a, PoliceDuty.Arrest))
                    yield return Do($"arrest|{file.Id}|{row.Who}", FormattableString.Invariant($"Arrest {Name(row.Who)} · {row.Weight.Total}/100 · Weakest: {PoliceRound.Thin(row.Weight)}"), "arrest", row.Who, PoliceDay.ArrestAdvice(w, a, file, row));
            }
            if (file.Kind == "threat")
                foreach (var who in file.Clues.Select(c => c.Points).OfType<string>().Distinct())
                    if (who != a.Id && book?.Warnings?.Contains(file.Id + "|" + who) != true) yield return Do($"word|{file.Id}|{who}", $"Have a word with {Name(who)}", "word", who);
            if (file.Kind != "threat" && detective)
                foreach (var who in file.Clues.Select(c => c.Points).OfType<string>().Concat(file.Statements.Where(s => s.Topic == "confess").Select(s => s.Who)).Distinct())
                    if (who != a.Id && who != file.Victim && !file.Knows(who) && Crime.Find(w, who) != null) yield return Do($"name|{file.Id}|{who}", $"Put {Name(who)} on the board", "name", who);
            if (detective) foreach (var clue in file.Clues.Where(c => c.NeedsLab)) yield return Do($"lab|{file.Id}|{clue.Id}", "Read a sample in the lab", "lab", clue.Id, clue.Text);
        }
        // ---- whom to ask, and where to look
        var contacts = PoliceRound.Listed(w, a, file).ToArray();
        bool Near(PoliceContact c) => FIRST.Contains(c.Reason) || file.Suspects.Any(s => s.State != "cleared" && Crime.Find(w, s.Who)?.HouseholdId == Crime.Find(w, c.Who)?.HouseholdId);
        bool Unasked(PoliceContact c) => (small && file.Kind == "lost" ? new[] { "saw" } : new[] { "saw", "heard" }).Any(topic => !file.Statements.Any(s => s.Who == c.Who && s.Topic == topic));
        Line Ask(PoliceContact c) => Do($"statement|{file.Id}|{c.Who}|both", $"{(c.Phone ? "Call" : "Ask")} {Name(c.Who)} · {c.Reason switch { "Survivor" => file.Kind == "lost" ? "Lost it" : file.Kind == "attempt" ? "Got away" : "It was done to them", var reason => reason }}", "statement", c.Who, null);
        if (!open) { }
        else if (!mine)
        {
            // Until somebody leads it, whoever is on duty may hear those it happened to.
            if (file.Lead == null || !detective) foreach (var c in contacts.Where(c => c.Reason is "Survivor" or "Reported it" && Unasked(c))) yield return Ask(c);
        }
        else
        {
            var more = book?.More == file.Id;
            foreach (var c in contacts.Where(c => c.Reason is "Survivor" or "Reported it" && Unasked(c))) yield return Ask(c);
            if (detective)
            {
                foreach (var lead in PoliceLeads.Places(w, file)) yield return Do(lead.Choice, lead.Reason, "search", lead.Spot.Id);
                var spots = Detecting.Spots(w, file.Id).Where((spot, n) => more || n < (file.Kind == "lost" ? 7 : 3) || spot.Id.EndsWith("/way", StringComparison.Ordinal)).Where(s => s.Done < 1);
                foreach (var spot in spots) yield return Do($"search|{file.Id}|{spot.Id}", $"Search · {spot.Label}{Looked(spot)}", "search", spot.Id);
            }
            if (small || Careers.HasPoliceRank(w, a, PoliceDuty.Interview))
                foreach (var q in PoliceRound.Compare(file, contacts, Name))
                {
                    // (Once more, and where they were: in a way they have not heard today, the clever one first, in one press.)
                    if (q is { Topic: "where", Way: "clever" })
                    {
                        if (Detecting.WAYS.Reverse().FirstOrDefault(way => Detecting.MayAsk(w, file.Id, q.Who, q.Topic, way) == null) is { } again)
                            yield return Do($"compare|{file.Id}|{q.Who}|{q.Topic}|{again}|{q.About}", $"Ask {Name(q.Who)} once more where they were", "ask", q.Who, q.Reason);
                        continue;
                    }
                    var key = $"{file.Id}|{q.Who}|{q.Topic}|{q.About}";
                    yield return Do($"tone|{key}", $"Ask {Name(q.Who)} {(q.About == null ? "where they were" : $"about {Name(q.About)}")}", "tone", q.Who, q.Reason);
                    if (book?.Asking != key) continue;
                    foreach (var way in Detecting.WAYS)
                        yield return Do($"compare|{file.Id}|{q.Who}|{q.Topic}|{way}|{q.About}", way switch { "calm" => "    Calmly", "firm" => "    Firmly", _ => "    With a clever question" }, "ask", q.Who);
                }
            foreach (var c in contacts.Where(c => c.Reason is not ("Survivor" or "Reported it") && Unasked(c) && (more || Near(c)))) yield return Ask(c);
            var hidden = contacts.Count(c => Unasked(c) && !Near(c));
            if (hidden > 0) yield return Do($"more|{file.Id}", more ? "Leave it at those close by" : $"Ask further along the lane ({hidden})", "more", "");
        }
        // ---- what has been said and found
        foreach (var said in file.Statements)
        {
            var clash = file.Clashes.FirstOrDefault(c => c.StatementId == said.Id);
            yield return Note($"note|{file.Id}|{said.Id}", (said.Who == a.Id ? "I know this myself · " : $"{Name(said.Who)} · ") + $"“{said.Text}”" + (clash != null ? $" Conflict · {clash.Text}" : ""));
        }
        foreach (var clue in file.Clues) if (clue.Witness == null) yield return Note($"clue|{file.Id}|{clue.Id}", clue.Text);
    }
}

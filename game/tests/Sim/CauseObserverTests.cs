using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Sim;
using Hearth.Hud;
using Xunit;
using Xunit.Abstractions;

namespace Hearth.Core.Tests.Sim;

/// <summary>Reduced version of the independent critic's observer. Capture what people learn
/// before checking the explanation. No access to contributions, including in the long run.
/// HEARTH_CAUSE_AUDIT=all runs the two original six-seed cohorts for four weeks.
/// Set it to one seed to run a single slice on a shared machine.</summary>
[Collection("Walk field")]
public class CauseObserverTests(ITestOutputHelper output)
{
    sealed record Seen(string Text, double Day, string? About, double Sign, bool Contact);
    static bool FirstPerson(string text) => new[] { " I ", " my ", " me.", " me,", " me " }.Any(text.Contains);

    [Fact]
    public void ObserveDecisions()
    {
        var mode = Environment.GetEnvironmentVariable("HEARTH_CAUSE_AUDIT");
        int[] seeds = mode == null ? [7, 101] : mode == "all" ? [7, 12, 24, 42, 52, 68, 101, 102, 203, 204, 305, 306] : [int.Parse(mode)];
        var errors = new List<string>();
        foreach (var seed in seeds)
        {
            var withPlayer = seed >= 100;
            var w = Worlds.CreateLane(seed);
            Life.Ensure(w);
            w.Clock.TimeScale = 9;
            var rng = new Random(seed * 7919 + (withPlayer ? 1 : 0));
            var memories = new Dictionary<(string, string), Seen>();
            var seen = new HashSet<ReactionRecord>();
            var journal = new HashSet<string>();
            var counts = new Dictionary<string, (int Named, int Total)>();
            var reasons = new Dictionary<string, int>();
            var busy = new Dictionary<string, int>();
            int groups = 0;
            var pairs = new Dictionary<(string, string), int>();
            int previews = 0, kisses = 0, dates = 0;
            void Check(bool ok, string message)
            {
                if (!ok && errors.Count < 40) errors.Add($"{seed} day {w.Clock.Day} {message}");
            }

            void Observe(bool initial = false)
            {
                foreach (var owner in w.Agents)
                foreach (var m in owner.Memory)
                {
                    if (m.Id == null || memories.ContainsKey((owner.Id, m.Id))) continue;
                    var contact = true;
                    if (!initial && m.Heard != null)
                    {
                        var teller = w.Agents.Find(p => p.Id == m.Heard);
                        contact = teller != null && m.From != null && SocialModel.PostureOf(owner) != "sleep" &&
                            (SocialModel.SharedGroup(w, owner.Id, teller.Id) != null || Sight.Gap(owner, teller) <= Sight.RANGE + 1) &&
                            (teller.Memory.Exists(x => x.Id == m.From) || memories.ContainsKey((teller.Id, m.From)));
                    }
                    else if (!initial && (m.Kind is "saw_row" or "saw_couple" or "saw_breakup" || m.Id.StartsWith("news-")))
                        contact = SocialModel.PostureOf(owner) != "sleep" && w.Agents.Any(p => p != owner &&
                            m.Participants?.Contains(p.Id) == true && Sight.Gap(p, owner) <= Sight.RANGE + 1);
                    memories[(owner.Id, m.Id)] = new(m.Text, m.Day, m.About, m.Slant ?? 0, contact);
                }
            }

            void Read()
            {
                foreach (var entry in w.Life!.Journal?.Today ?? new())
                {
                    if (!journal.Add(entry.Id)) continue;
                    if (entry.Kind == "dating" && entry.Text.Contains("first kiss")) kisses++;
                    if (entry.Kind is "friends" or "feud" or "peace" or "drift" or "rift" or "breakup" or "reconcile")
                        Check(!FirstPerson(entry.Text), entry.Text);
                }
                foreach (var r in w.Life.RecentReactions ?? new())
                {
                    if (!seen.Add(r)) continue;
                    if (r.Kind == "date_kept") dates++;
                    if (r.Kind == "refuse" && r.Basis == "busy")
                    {
                        var reason = r.ReasonKind ?? "nothing";
                        busy[reason] = busy.GetValueOrDefault(reason) + 1;
                    }
                    if (r.Kind == "away")
                    {
                        var pair = (r.ActorId, r.TargetId);
                        pairs[pair] = pairs.GetValueOrDefault(pair) + 1;
                    }
                    if (r.Kind is "away" or "argue" or "feud" or "peace" or "rift" or "triangle" or "jealous" or "reconcile" or "breakup" or "door" ||
                        r.Kind == "refuse" && r.Basis is "mood" or "accumulated" or "bond" or "direct" or "none")
                    {
                        if (r.Kind != "away")
                        {
                            var thread = ReactionHistory.Explain(w, r);
                            var words = string.Join(" / ", thread.Reasons(id => Life.NameOf(w, id))).Replace("\n", " / ");
                            if (r.Causes.Count > 1) groups++;
                            var kind = r.Causes.Count > 0 ? "memory" : string.IsNullOrWhiteSpace(words) ? "nothing" :
                                r.ReasonKind ?? (r.Kind == "door" ? "bond" : "nothing");
                            reasons[kind] = reasons.GetValueOrDefault(kind) + 1;
                            if (r.Kind is "argue" or "triangle" or "reconcile" or "rift" or "breakup" or "peace")
                                output.WriteLine($"MOMENT {seed} d{w.Clock.Day} {Time.FormatClock(w.Clock.Minute)} | {Life.NameOf(w, r.ActorId)} → {Life.NameOf(w, r.TargetId)} {r.Kind} | {r.RuleInputs} | {(words.Length > 0 ? words : "—")}");
                            if (r.Causes.Count == 0 && r.Kind == "refuse" && mode != null)
                                output.WriteLine($"ANSWER {kind} {words}");
                        }
                        var old = counts.GetValueOrDefault(r.Kind);
                        counts[r.Kind] = (old.Named + (r.Causes.Count > 0 ? 1 : 0), old.Total + 1);
                    }
                    if (r.Kind is "feud" or "peace" or "rift" or "reconcile" or "breakup" && r.Line != null)
                        Check(!FirstPerson(r.Line), r.Line);
                    if (r.Kind is not ("away" or "argue" or "refuse" or "feud" or "peace" or "rift" or "breakup" or
                        "door" or "wave" or "warm" or "comfort" or "triangle" or "reconcile")) continue;
                    var positive = r.Kind is "warm" or "wave" or "comfort" or "peace" or "reconcile" or "triangle" ||
                        r.Kind == "feud" && r.Line?.Contains("anger has eased") == true ||
                        r.Kind == "refuse" && r.Line?.Contains("nothing to fight about") == true;
                    foreach (var link in ReactionHistory.Explain(w, r).Causes)
                    {
                        var label = $"{r.ActorId} {r.Kind} {r.TargetId} from {link.HolderId} {link.Id} {link.Text}";
                        if (!memories.TryGetValue((link.HolderId, link.Id), out var fact))
                        {
                            Check(false, "unobserved " + label);
                            continue;
                        }
                        var live = w.Agents.Find(a => a.Id == link.HolderId)?.Memory.Find(m => m.Id == link.Id);
                        Check(live != null && live.Repaired != true, "forgotten or repaired " + label);
                        Check(fact.Text == link.Text && fact.Day == link.Day && fact.Contact, "source " + label);
                        if (r.Basis == "bond")
                        {
                            Check((link.HolderId, fact.About) == (r.ActorId, r.TargetId) ||
                                r.Kind is "feud" or "peace" or "breakup" && (link.HolderId, fact.About) == (r.TargetId, r.ActorId), "pair " + label);
                            Check(positive ? fact.Sign > 0 : fact.Sign < 0, "sign " + label);
                        }
                    }
                }
            }

            Observe(true);
            for (int minute = 0; minute < (mode == null ? 2 : 28) * 1440; minute++)
            {
                SimLoop.Simulate(w, 1 / w.Clock.TimeScale);
                Observe();
                if (withPlayer && w.Clock.Day is 10 or 20 && (int)w.Clock.Minute == 720)
                {
                    w = SaveFormat.LoadWorld(SaveFormat.SaveWorld(w, "fixed"));
                    seen.UnionWith(w.Life!.RecentReactions ?? new());
                }
                if (withPlayer && (int)w.Clock.Minute is >= 540 and <= 1260 && (int)w.Clock.Minute % 180 == 0 &&
                    w.Agents.Find(p => p.Role == "player") is { } player && SocialModel.PostureOf(player) is not ("sleep" or "wash"))
                {
                    if (SocialStories.Pending(w) is { } q) SocialStories.Reply(w, q.Until, rng.NextDouble() < 0.7);
                    var others = w.Agents.Where(p => p.Id != player.Id && SocialModel.PostureOf(p) is not ("sleep" or "wash")).ToList();
                    if (others.Count > 0)
                    {
                        var target = others[rng.Next(others.Count)];
                        if (rng.NextDouble() < 0.5)
                        {
                            Actions.CancelAction(w, player);
                            (player.X, player.Z, player.Story) = (target.X + 0.9, target.Z, target.Story);
                        }
                        SocialOffers.SocialMenuOf(w, player, target);
                        if (HudCapture.CardFor(w, player, "person:" + target.Id) is { Items.Count: > 0 } card)
                        {
                            var specials = card.Items.Where(i => SocialStories.Command(i.Id) || i.Id is "argue" or "apology" or "fond" or
                                "kiss" or "partner" or "movein" or "breakup" or "gift" or "confide" or "joke").ToList();
                            var choices = specials.Count > 0 && rng.NextDouble() < 0.65 ? specials : card.Items;
                            var chosen = choices[rng.Next(choices.Count)];
                            var result = SocialOffers.PerformSocial(w, player, target, chosen.Id, ordered: true);
                            Check(chosen.Refusal == (result.Refused ? result.Line : null), "preview " + chosen.Id);
                            previews++;
                        }
                    }
                    Observe();
                }
                Read();
            }
            output.WriteLine($"BUSY {seed} " + string.Join(" ", busy.Select(k => $"{k.Key}={k.Value}")));
            output.WriteLine($"GROUPS {seed} {groups}");
            output.WriteLine($"REASONS {seed} " + string.Join(" ", reasons.Select(k => $"{k.Key}={k.Value}")));
            output.WriteLine($"AUDIT {seed} previews={previews} kisses={kisses} dates={dates} maxAway={pairs.Values.DefaultIfEmpty().Max()} " +
                string.Join(" ", counts.Select(k => $"{k.Key}={k.Value.Named}/{k.Value.Total}")));
        }
        Assert.True(errors.Count == 0, string.Join("\n", errors));
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Sim;
using Hearth.Hud;
using Xunit;
using Xunit.Abstractions;

namespace Hearth.Core.Tests.Sim;

/// <summary>Reduced version of the independent critic's observer. Capture what people learn
/// before checking the explanation. Strength is measured from evidence at the decision.
/// HEARTH_CAUSE_AUDIT=all runs the two original six-seed cohorts for four weeks.
/// Set it to one seed to run a single slice on a shared machine.</summary>
[Collection("Walk field")]
public class CauseObserverTests(ITestOutputHelper output)
{
    sealed record Seen(string Text, double Day, string? About, double Sign, bool Contact, string? Actor, string? Hurt);
    [Theory]
    [InlineData(65, 5)]
    [InlineData(65, 55)]
    [InlineData(100, 100)]
    public void ReplayEachDailyInfluence(int strong, int weak)
    {
        // The saturated case requires both memories to be removed. A passenger
        // alongside a memory which matters on its own must never be named.
        (double Friendship, double Trust, double Resentment, string[] Causes) Replay(bool first, bool second)
        {
            var w = ReactionTests.Calm(37);
            var owner = w.Agents.Single(a => a.Id == "jonah");
            var other = w.Agents.Single(a => a.Id == "nia");
            var row = SocialModel.Feelings(w, owner.Id, other.Id);
            (row.Friendship, row.Trust, row.Resentment, row.Contributions) = (25, 25, 36, null);
            SocialModel.Feelings(w, other.Id, owner.Id).Resentment = 0;
            if (first) Life.Remember(w, owner, "argument", "A fight", other.Id, strong == 100 ? -1 : -0.8, strong);
            if (second) Life.Remember(w, owner, "broken_promise", "A promise", other.Id, weak == 100 ? -1 : -0.2, weak);
            var total = owner.Memory.Sum(m => (m.Slant ?? 0) * (m.Weight ?? 0) * 0.08);
            var delta = Math.Max(-8, total);
            if (delta <= -0.75)
                BondLedger.Drift(w, owner, other.Id, total, ("friendship", delta * 0.7), ("trust", delta * 0.8), ("resentment", -delta));
            var r = ReactionHistory.Record(w, owner, other, "argue", -1)!;
            return (row.Friendship, row.Trust, row.Resentment, owner.Memory.Where(m => r.Causes.Contains(m.Id!)).Select(m => m.Text).ToArray());
        }

        var both = Replay(true, true);
        bool Changes(bool a, bool b)
        {
            var trial = Replay(a, b);
            return (trial.Friendship, trial.Trust, trial.Resentment) != (both.Friendship, both.Trust, both.Resentment);
        }
        var fight = Changes(false, true);
        var promise = Changes(true, false);
        Assert.True(Changes(false, false));
        Assert.Equal(fight || !promise, both.Causes.Contains("A fight"));
        Assert.Equal(promise || !fight, both.Causes.Contains("A promise"));
    }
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
            var visits = new HashSet<(string, string, double?)>();
            var conversations = new HashSet<string>();
            var pairs = new Dictionary<(string, string), int>();
            int previews = 0, kisses = 0, dates = 0;
            long socialSum = 0, awakeSum = 0, freeSum = 0;
            int samples = 0, awake = 0, freeCount = 0, full = 0, capped = 0, awakeFull = 0, freeFull = 0;
            int asks = 0, refused = 0, quiet = 0, nearby = 0, nearNo = 0, nearQuiet = 0;
            var lines = new int[10];
            var lastQuiet = new Dictionary<string, int>();
            // Probe both directions of a chat without issuing an order or advancing
            // anyone's dialogue. Use the actual friendship stage, including hysteresis.
            void SampleCompany()
            {
                var free = new Dictionary<string, Agent>();
                foreach (var p in w.Agents)
                {
                    var social = p.Needs.Social;
                    var scaled = (long)Math.Round(social * 100);
                    samples++;
                    socialSum += scaled;
                    if (social >= 70) full++;
                    if (social >= 99.99) capped++;
                    var pose = SocialModel.PostureOf(p);
                    if (pose == "sleep") continue;
                    awake++;
                    awakeSum += scaled;
                    if (social >= 70) awakeFull++;
                    if (pose is "wash" or "work" or "eat" || Hearth.Core.Sim.Relationships.IsBusy(p) ||
                        SocialModel.GroupOf(w, p.Id) != null || p.Needs.Hunger < 25 || p.Needs.Energy < 25) continue;
                    free[p.Id] = p;
                    freeCount++;
                    freeSum += scaled;
                    if (social >= 70) freeFull++;
                }
                void Probe(Agent a, Agent b, bool near)
                {
                    asks++;
                    if (near) nearby++;
                    var answer = new OfferPreview(w, a, b).Refusal("chat");
                    if (answer == null) return;
                    refused++;
                    if (near) nearNo++;
                    if (b.Needs.Social < 70 || answer != SocialStories.NotNow(w, b, a)) return;
                    quiet++;
                    if (near) nearQuiet++;
                }
                foreach (var pair in w.Life!.Bonds)
                {
                    if (pair.Stage is not ("friend" or "good_friend" or "close_friend") ||
                        !free.TryGetValue(pair.A, out var a) || !free.TryGetValue(pair.B, out var b)) continue;
                    var near = Sight.Between(a, b, 3);
                    Probe(a, b, near);
                    Probe(b, a, near);
                }
            }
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
                    // Check the event order independently of the production role table.
                    var direct = m.Kind is "insult" or "caught_lie" or "betrayed_secret" or "missed_meeting" &&
                        m.Participants is { Count: 2 };
                    if (direct && SocialStories.NamedActor(m.Kind!, m.Text, owner) &&
                        w.Agents.Count(p => Life.First(p) == Life.First(owner)) == 1)
                        Check(m.Participants![0] == owner.Id, "actor recorded as victim " + m.Text);
                    memories[(owner.Id, m.Id)] = new(m.Text, m.Day, m.About, m.Slant ?? 0, contact,
                        direct ? m.Participants![0] : null, direct ? m.Participants![1] : null);
                }
            }

            void Read()
            {
                foreach (var v in w.Visits) visits.Add((v.GuestId, v.HostHouseholdId, v.Since));
                foreach (var g in w.Society.Groups) conversations.Add(g.Id);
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
                    if (r.Causes.Count > 0)
                    {
                        var evidence = r.Causes.Select(id => r.Evidence?.FirstOrDefault(m => m.Id == id)).ToArray();
                        var strength = evidence.Select(m => m == null ? 0 : Math.Abs((m.Slant ?? 0) * (m.Weight ?? 0)) *
                            (m.Heard == null ? 1 : 0.5)).ToArray();
                        var label = $"{r.Kind} {r.ActorId} → {r.TargetId}";
                        Check(strength.SequenceEqual(strength.OrderDescending()), "strength order " + label);
                        Check(r.Causes.Distinct().Count() == r.Causes.Count, "duplicate evidence " + label);
                        if (r.Kind == "refuse")
                        {
                            Check(r.QuietLine == null && r.Line?.Contains("all talked out") != true, "quiet reply blamed a hurt " + label);
                            Check(evidence.All(m => m?.Kind != "feud"), "milestone refusal " + label);
                            if (r.Basis == "mood") Check(r.Note?.Contains(" felt ") == true, "missing mood " + label);
                        }
                        if (r.Kind == "caught_lie")
                            Check(evidence.All(m => m?.Kind == "believed_lie" && m.About == r.TargetId), "wrong liar " + label);
                        if (r.Kind is "warn" or "apology_for")
                        {
                            var owner = w.Agents.Single(p => p.Id == (r.Kind == "warn" ? r.ActorId : r.TargetId));
                            foreach (var id in r.Causes)
                            {
                                var fact = owner.Memory.Find(m => m.Id == id);
                                Check(fact != null && (r.Kind == "warn" ? Life.Settles(fact) && fact.Slant < -0.25 :
                                    fact.Repaired == true && fact.About == r.ActorId), "wrong or evicted source " + label);
                            }
                        }
                        foreach (var root in ReactionHistory.Explain(w, r).Causes)
                        {
                            if (memories.TryGetValue((root.HolderId, root.Id), out var source) && source.Actor != null)
                                Check(source.Actor == source.About && source.Hurt == root.HolderId, "reversed blame " + label);
                            for (var link = root; link != null; link = link.From)
                                if (link.TellerMissing && link.Heard != null && Family.PersonOf(w, link.Heard) is { } person)
                                    Check(link.From?.HolderName == person.Name.Split(' ')[0], "missing teller " + label);
                        }
                    }
                    if (r.QuietLine is int index)
                    {
                        Check(!lastQuiet.TryGetValue(r.ActorId, out int last) || index != last, $"repeat from {r.ActorId}");
                        lastQuiet[r.ActorId] = index;
                        lines[index]++;
                    }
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
                    if (r.Kind == "second_chance") output.WriteLine($"EXTENSION {seed} d{w.Clock.Day} {r.Line}");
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
                        r.Kind == "feud" && r.Line?.Contains("things have improved") == true ||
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
                if (mode != null && minute % 15 == 0) SampleCompany();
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
            output.WriteLine($"COMPANY {seed} socialSum={socialSum} samples={samples} full={full} capped={capped} awakeSum={awakeSum} awake={awake} awakeFull={awakeFull} freeSum={freeSum} freeCount={freeCount} freeFull={freeFull} asks={asks} refused={refused} quiet={quiet} nearby={nearby} nearNo={nearNo} nearQuiet={nearQuiet} " +
                string.Join(" ", lines.Select((n, i) => $"line{i}={n}")));
            output.WriteLine($"BUSY {seed} " + string.Join(" ", busy.Select(k => $"{k.Key}={k.Value}")));
            output.WriteLine($"GROUPS {seed} {groups}");
            output.WriteLine($"REASONS {seed} " + string.Join(" ", reasons.Select(k => $"{k.Key}={k.Value}")));
            output.WriteLine($"AUDIT {seed} visits={visits.Count} conversations={conversations.Count} previews={previews} kisses={kisses} dates={dates} maxAway={pairs.Values.DefaultIfEmpty().Max()} " +
                string.Join(" ", counts.Select(k => $"{k.Key}={k.Value.Named}/{k.Value.Total}")));
        }
        Assert.True(errors.Count == 0, string.Join("\n", errors));
    }

    [Fact]
    public void WitnessIdentifiesTheOwnerRatherThanTheListener()
    {
        var w = Worlds.CreateLane(307);
        static Agent P(World world, string id) => world.Agents.Single(a => a.Id == id);
        Life.Ensure(w);
        w.Clock.Day = 12; w.Clock.Minute = 1140;
        foreach (var ag in w.Agents) { Actions.CancelAction(w, ag); ag.Needs.Hunger = ag.Needs.Energy = 80; ag.Needs.Social = 50; }
        var jonah = P(w, "jonah"); // betrayer
        var ren = P(w, "ren");     // confidant / listener (AND partner of Jonah in repair window!)
        var tess = P(w, "tess");   // secret owner (far away)
        var nia = P(w, "nia");     // 4th person BYSTANDER who witnesses the betrayal!
        (jonah.X, jonah.Z, ren.X, ren.Z, nia.X, nia.Z) = (10, 0, 11, 0, 11.5, 0.5);
        (tess.X, tess.Z) = (10.5, 0);
        SocialModel.Feelings(w, jonah.Id, tess.Id).Trust = 80;
        SocialModel.Feelings(w, ren.Id, jonah.Id).Trust = 70;
        SocialOffers.PerformSocial(w, tess, jonah, "tell_secret");
        (tess.X, tess.Z) = (30, 0); // Tess walks away

        // Make Jonah & Ren partners in a SecondChance window to see if witness gossip wrongly triggers NewBetrayal on Ren!
        Life.Couple(w, ren, jonah, "partners");
        var rjPair = Life.BondOf(w, ren.Id, jonah.Id)!;
        rjPair.RomanceSince = Life.Now(w) - 10 * 1440; rjPair.PartnersSince = rjPair.RomanceSince;
        var dummyHurt = Life.Remember(w, ren, "broken_promise", "Jonah never came by like they said", jonah.Id, -0.7, 70);
        rjPair.Partnership = new Partnership { Hurt = ren.Id, LastIssue = Life.Now(w) - 2000, ReasonId = dummyHurt.Id, SecondChanceAt = Life.Now(w) - 60 };

        // Jonah betrays TESS's secret to REN while NIA stands 1.5m away!
        SocialOffers.PerformSocial(w, jonah, ren, "betray_secret:" + tess.Id);
        Reactions.Tick(w); // Nia witnesses betrayed_secret!
        var niaSeen = nia.Memory.LastOrDefault(m => m.Kind == "betrayed_secret");
        Assert.NotNull(niaSeen);
        Assert.Equal(tess.Id, niaSeen.Participants![^1]);
        Assert.True(Reactions.In(niaSeen, ren.Id));
        Assert.False(Reactions.In(niaSeen, tess.Id));
        Chatter.Apply(w, nia, ren, new("gossip", "Gossip", 1, jonah.Id, niaSeen.Id), "lands", true);
        Assert.Equal("partners", rjPair.Romance);
        Assert.DoesNotContain(ren.Memory, m => m.From == niaSeen.Id);
        (tess.X, tess.Z) = (12, 0);
        Chatter.Apply(w, nia, tess, new("gossip", "Gossip", 1, jonah.Id, niaSeen.Id), "lands", true);
        var hurt = Assert.Single(tess.Memory, m => m.From == niaSeen.Id);
        Assert.Equal("betrayed_secret", hurt.Kind);
        Assert.Equal(jonah.Id, hurt.About);
    }
}

using System;
using System.Linq;
using Hearth.Core.Sim;
using Xunit;

namespace Hearth.Core.Tests.Sim;

[Collection("Walk field")]
public class DecisionEvidenceTests
{
    static Agent P(World w, string id) => w.Agents.Single(a => a.Id == id);

    [Fact]
    public void ChatAndCardUseTheSameHurt()
    {
        var wNN = ReactionTests.Calm(59);
        var asker = P(wNN, "mira");
        var resp = P(wNN, "jonah");
        (asker.X, asker.Z, resp.X, resp.Z) = (10, 0, 11, 0);
        var rNN = SocialModel.Feelings(wNN, resp.Id, asker.Id);
        (rNN.Friendship, rNN.Resentment, rNN.Contributions) = (50, 0, null);
        var insultNN = Life.Remember(wNN, resp, "insult", "Mira called Jonah a bore", asker.Id, -0.75, 68, participants: new() { asker.Id, resp.Id });
        SocialModel.NudgeFrom(wNN, resp.Id, asker.Id, insultNN, ("friendship", -10), ("resentment", 15));
        resp.Needs.Social = 75;
        resp.Life!.Feeling = new Emotion { Name = "content", Strength = 0.4 };
        var resNN = SocialOffers.PerformSocial(wNN, asker, resp, "chat");
        var recNN = wNN.Life!.RecentReactions!.Last(r => r.Kind == "refuse" && r.ActorId == resp.Id);
        Assert.Contains(insultNN.Id!, recNN.Causes);
        Assert.Contains("stings", resNN.Line);
        Assert.Null(recNN.QuietLine);
    }

    [Fact]
    public void CatchingALieDoesNotBlameTheChallenger()
    {
        var w = ReactionTests.Calm(19);
        var liar = P(w, "jonah");
        var victim = P(w, "mira");
        var third = P(w, "adele");
        foreach (var p in new[] { liar, victim, third }) (p.X, p.Z, p.Story) = (10, 0, 0);
        SocialModel.Feelings(w, victim.Id, liar.Id).Trust = 60;
        SocialModel.Feelings(w, liar.Id, victim.Id).Trust = 60;
        SocialOffers.PerformSocial(w, liar, victim, "lie");
        var believed = victim.Memory.LastOrDefault(m => m.Kind == "believed_lie");
        SocialOffers.PerformSocial(w, victim, liar, "challenge_lie");
        var victimCaught = victim.Memory.LastOrDefault(m => m.Kind == "caught_lie");
        var liarCaught = liar.Memory.LastOrDefault(m => m.Kind == "caught_lie");
        Assert.True(believed!.Repaired);
        Assert.NotNull(victimCaught);
        Assert.Null(liarCaught);
        w.Clock.Day++;
        Assert.Null(new OfferPreview(w, victim, liar).Refusal("lie"));
        SocialOffers.PerformSocial(w, liar, victim, "apology_for:caught_lie");
        Assert.True(victimCaught.Repaired);
        Assert.DoesNotContain(SocialOffers.SocialMenuOf(w, victim, third).Offers, o => o.Id == "warn:" + liar.Id);
    }

    [Fact]
    public void RepairClearsOnlyTheMatchingPromise()
    {
        var w = ReactionTests.Calm(23);
        var player = P(w, "mira");
        var friend = P(w, "adele");
        player.Role = "player";
        (player.X, player.Z, friend.X, friend.Z) = (10, 0, 11, 0);
        Actions.CancelAction(w, player);
        Actions.CancelAction(w, friend);
        Life.Couple(w, player, friend, "partners");
        var bond = Life.BondOf(w, player.Id, friend.Id)!;
        bond.KeptDates = 2;
        bond.BrokenPromiseAt = Life.Now(w);
        var hurt = Life.Remember(w, friend, "broken_promise", "Mira never came", player.Id, -0.6, 55);
        bond.BrokenPromiseId = hurt.Id;
        SocialOffers.PerformSocial(w, player, friend, "apology_for:broken_promise");
        Assert.True(hurt.Repaired);
        Assert.Null(bond.BrokenPromiseAt);
        Assert.True(SocialStories.ReadyToPropose(w, player, friend));
    }

    [Fact]
    public void RepairEndsMoodSorrowAndReputationEffects()
    {
        var wRep = ReactionTests.Calm(71);
        var ra = P(wRep, "jonah");
        var rb = P(wRep, "nia");
        var rc = P(wRep, "adele");
        foreach (var p in new[] { ra, rb, rc }) (p.X, p.Z, p.Story) = (10, 0, 0);
        var repPromise1 = Life.Remember(wRep, rb, "broken_promise", "Jonah never came by like they said", ra.Id, -0.75, 68);
        var repPromise2 = Life.Remember(wRep, rc, "broken_promise", "Jonah never came by like they said", ra.Id, -0.75, 68);
        SocialOffers.PerformSocial(wRep, ra, rb, "apology_for:broken_promise");
        SocialOffers.PerformSocial(wRep, ra, rc, "apology_for:broken_promise");
        Moods.Refresh(wRep, rb);
        var repMoodlet = rb.Life!.Shown.FirstOrDefault(m => m.Source == "memory" && m.Id == repPromise1.Id);
        Life.Remember(wRep, rb, "cried", "Had a good cry", null, -0.4, 30);
        var cryEntry = wRep.Life!.Journal?.Today.LastOrDefault(e => e.Kind == "low");
        var repRepute = Repute.Of(wRep, ra.Id);
        Assert.True(repPromise1.Repaired);
        Assert.True(repPromise2.Repaired);
        Assert.Null(repMoodlet);
        Assert.DoesNotContain("broke a promise", cryEntry?.Text ?? "");
        Assert.DoesNotContain(repRepute, r => r.Id == "unreliable");
    }

    [Fact]
    public void InsulterCannotWarnAboutTheirVictim()
    {
        var wIns = ReactionTests.Calm(73);
        var insulter = P(wIns, "mira");
        var targetV = P(wIns, "hugo");
        var listenerW = P(wIns, "ren");
        foreach (var p in new[] { insulter, targetV, listenerW }) (p.X, p.Z, p.Story) = (10, 0, 0);
        SocialOffers.PerformSocial(wIns, insulter, targetV, "insult");
        var canWarnOwnVictim = SocialOffers.SocialMenuOf(wIns, insulter, listenerW).Offers.Any(o => o.Id == "warn:" + targetV.Id);
        Assert.False(canWarnOwnVictim);
    }

    [Fact]
    public void DailyDriftOmitsRoundingPassengers()
    {
        var w = ReactionTests.Calm(37);
        var a = P(w, "jonah");
        var b = P(w, "nia");
        (a.X, a.Z, b.X, b.Z) = (10, 0, 11, 0);
        var row = SocialModel.Feelings(w, a.Id, b.Id);
        SocialModel.Feelings(w, b.Id, a.Id).Resentment = 0;
        (row.Friendship, row.Trust, row.Resentment, row.Contributions) = (25, 25, 36, null);
        var huge = Life.Remember(w, a, "argument", "Nia picked a fight with me", b.Id, -0.8, 70);
        var tiny = Life.Remember(w, a, "turned_away", "Nia didn't ask me in", b.Id, -0.2, 20);
        huge.Weight = 65;
        tiny.Weight = 5;
        var total = -4.16 + -0.08;
        BondLedger.Drift(w, a, b.Id, total, ("friendship", total * 0.7), ("trust", total * 0.8), ("resentment", -total));
        var rec = ReactionHistory.Record(w, a, b, "argue", -1)!;
        Assert.Contains(huge.Id!, rec.Causes);
        Assert.DoesNotContain(tiny.Id!, rec.Causes);
    }

    [Fact]
    public void ChangingStrengthOrderDoesNotDuplicateAGroup()
    {
        var wDup = ReactionTests.Calm(53);
        var ad = P(wDup, "jonah");
        var bd = P(wDup, "nia");
        var rowD = SocialModel.Feelings(wDup, ad.Id, bd.Id);
        (rowD.Friendship, rowD.Resentment, rowD.Contributions) = (25, 30, null);
        var d1 = Life.Remember(wDup, ad, "argument", "Row 1", bd.Id, -0.7, 60);
        var d2 = Life.Remember(wDup, ad, "broken_promise", "Promise 1", bd.Id, -0.6, 55);
        BondLedger.Drift(wDup, ad, bd.Id, -6, ("friendship", -4.2), ("trust", -4.8), ("resentment", 6));
        d1.Slant = -0.35;
        BondLedger.Drift(wDup, ad, bd.Id, -4, ("friendship", -2.8), ("trust", -3.2), ("resentment", 4));
        Assert.Single(rowD.Contributions!);
    }

    [Fact]
    public void FeudReliefClampsEachDirectionAndNamesFriendship()
    {
        var wF = ReactionTests.Calm(67);
        var fa = P(wF, "jonah");
        var fb = P(wF, "nia");
        var fab = SocialModel.Feelings(wF, fa.Id, fb.Id);
        var fba = SocialModel.Feelings(wF, fb.Id, fa.Id);
        (fab.Friendship, fab.Resentment, fab.Contributions) = (25, 95, null);
        (fba.Friendship, fba.Resentment, fba.Contributions) = (25, 23, null);
        var fMem = Life.Remember(wF, fa, "kind", "Nia apologized", fb.Id, 0.5, 50);
        var fChange = BondLedger.For(wF, fab, fMem)!;
        fChange.Resentment = -10;
        fChange.Friendship = 5;
        var easeRec = BondLedger.Feud(wF, fa, fb, fab, fba, "rivals", easing: true)!;
        (fab.Friendship, fab.Resentment, fab.Contributions) = (26, 65, null);
        (fba.Friendship, fba.Resentment, fba.Contributions) = (26, 65, null);
        var easeRec2 = BondLedger.Feud(wF, fa, fb, fab, fba, "rivals", easing: true)!;
        Assert.Empty(easeRec.Causes);
        Assert.Contains("friendship", easeRec2.Note!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ThreeRetellingsStillReachTheWitness()
    {
        var w = ReactionTests.Calm(17);
        var target = P(w, "nia");
        var a = P(w, "jonah");
        var b = P(w, "adele");
        var c = P(w, "mira");
        var d = P(w, "tess");
        foreach (var p in new[] { a, b, c, d }) (p.X, p.Z, p.Story) = (10, 0, 0);
        (target.X, target.Z) = (30, 0);
        var orig = Life.Remember(w, a, "argument", "Nia picked a fight with me", target.Id, -0.8, 85);
        Chatter.Apply(w, a, b, new("gossip", "Gossip", 1, target.Id, orig.Id), "lands", true);
        var bHeard = b.Memory.LastOrDefault(m => m.From == orig.Id);
        if (bHeard != null) Chatter.Apply(w, b, c, new("gossip", "Gossip", 1, target.Id, bHeard.Id), "lands", true);
        var cHeard = c.Memory.LastOrDefault(m => m.From == bHeard?.Id);
        if (cHeard != null) Chatter.Apply(w, c, d, new("gossip", "Gossip", 1, target.Id, cHeard.Id), "lands", true);
        var dHeard = d.Memory.LastOrDefault(m => m.From == cHeard?.Id);
        Assert.NotNull(dHeard);
        var record = ReactionHistory.Record(w, d, target, "warn", trigger: dHeard)!;
        Assert.Equal(orig.Id, ReactionHistory.Explain(w, record).Causes.Single().From?.From?.From?.Id);
    }

    [Fact]
    public void NamesSurviveDeathAndMissingDaysAreOmitted()
    {
        var w = ReactionTests.Calm(27);
        var teller = P(w, "adele");
        var holder = P(w, "jonah");
        var target = P(w, "nia");
        foreach (var p in new[] { teller, holder, target }) (p.X, p.Z, p.Story) = (10, 0, 0);
        var orig = Life.Remember(w, teller, "insult", "Nia called Adele a bore", target.Id, -0.75, 68, participants: new() { target.Id, teller.Id });
        Chatter.Apply(w, teller, holder, new("gossip", "Gossip", 1, target.Id, orig.Id), "lands", true);
        var heard = holder.Memory.Last(m => m.From == orig.Id);
        var row = SocialModel.Feelings(w, holder.Id, target.Id);
        (row.Friendship, row.Resentment, row.Contributions) = (20, 36, null);
        SocialModel.NudgeFrom(w, holder.Id, target.Id, heard, ("resentment", 6));
        var recBefore = ReactionHistory.Record(w, holder, target, "away", -1)!;
        Passing.Die(w, teller);
        Assert.Equal("Adele", Life.NameOf(w, teller.Id));
        var before = ReactionHistory.Explain(w, recBefore);
        Assert.Contains(before.Reasons(id => id), line => line.StartsWith("Adele ·"));
        recBefore.Evidence = null;
        holder.Memory.Clear();
        Assert.DoesNotContain(ReactionHistory.Explain(w, recBefore).Reasons(id => id), line => line.Contains("Day  ·"));
    }

    [Theory]
    [InlineData(9, false)]
    [InlineData(1, true)]
    public void TheFloorAndAGrudgeAreDifferentDecisions(int seed, bool grudge)
    {
        var w = Worlds.CreateLane(seed);
        Life.Ensure(w);
        foreach (var p in w.Agents)
        {
            Actions.CancelAction(w, p);
            p.Needs.Energy = p.Needs.Hunger = 80;
        }
        var a = P(w, "jonah");
        var b = P(w, "nia");
        (a.X, a.Z, b.X, b.Z) = (10, 0, 11, 0);
        a.Life!.Traits = grudge ? new() { "grudge-holder" } : new();
        Life.Couple(w, a, b, "partners");
        var pair = Life.BondOf(w, a.Id, b.Id)!;
        pair.PartnersSince = Life.Now(w) - 10 * 1440;
        pair.Partnership = new() { Hurt = a.Id, LastIssue = Life.Now(w) - 2000 };
        var f = SocialModel.Feelings(w, a.Id, b.Id);
        (f.Trust, f.Closeness, f.Resentment) = grudge ? (79, 81, 10) : (10, 10, 15);
        w.Clock.Minute = 600;
        SocialStories.RelationshipsTick(w);
        var result = Assert.Single(w.Life!.RecentReactions!, r => r.Kind is "breakup" or "reconcile");
        Assert.Equal(grudge ? "trait" : "nothing", result.ReasonKind);
    }

    [Theory]
    [InlineData("warn")]
    [InlineData("apology_for")]
    public void AReactionKeepsItsEvidenceDuringTheExchange(string kind)
    {
        var w = ReactionTests.Calm(21);
        var a = P(w, "jonah");
        var b = P(w, "adele");
        var third = P(w, "nia");
        (a.X, a.Z, b.X, b.Z) = (10, 0, 11, 0);
        var owner = kind == "warn" ? a : b;
        for (int i = 0; i < Memories.NOTABLE_CAP - 1; i++)
            Life.Remember(w, owner, "sample" + i, "Earlier event", null, 0.4, 90);
        var hurt = Life.Remember(w, owner, "broken_promise", "A missed visit", kind == "warn" ? third.Id : a.Id, -0.65, 15);
        SocialOffers.PerformSocial(w, a, b, kind == "warn" ? "warn:nia" : "apology_for:broken_promise");
        var record = w.Life!.RecentReactions!.Last(r => r.Kind == kind);
        Assert.Contains(hurt.Id!, record.Causes);
        Assert.Contains(hurt, owner.Memory);
    }

    [Fact]
    public void StrongestAccountsComeFirstEvenAcrossGroups()
    {
        var w = ReactionTests.Calm(13);
        var a = P(w, "jonah");
        var b = P(w, "nia");
        var row = SocialModel.Feelings(w, a.Id, b.Id);
        BondChange Change(double weight) => BondLedger.For(w, row,
            Life.Remember(w, a, "event" + weight, "Remembered event", b.Id, -1, weight))!;
        var weak = Change(15);
        var strong = Change(85);
        var medium = Change(50);
        var record = ReactionHistory.Record(w, a, b, "warn")!;
        BondLedger.Attach(record, new() { weak, medium, strong }, "History");
        Assert.Equal(new[] { strong.Chain[0].Id, medium.Chain[0].Id, weak.Chain[0].Id }, record.Causes);
    }

    [Fact]
    public void MoodRefusalsNameTheFeelingAndDistinguishWitnesses()
    {
        var w = ReactionTests.Calm();
        var owner = P(w, "jonah");
        var other = P(w, "nia");
        var third = P(w, "adele");
        var milestone = Life.Remember(w, owner, "feud", "Fell out", third.Id, -1, 90);
        Moods.Refresh(w, owner);
        Assert.DoesNotContain(owner.Life!.Shown, m => m.Id == milestone.Id);
        owner.Life.Feeling = new Emotion { Name = "angry", Strength = 1 };
        var hurt = Life.Remember(w, owner, "argument", "Adele picked a fight with me", third.Id, -1, 90);
        var refusal = ReactionHistory.Record(w, owner, other, "refuse", trigger: hurt, fromMood: true)!;
        var words = ReactionHistory.Explain(w, refusal).Reasons(id => Life.NameOf(w, id)).ToArray();
        Assert.Contains("Jonah felt angry.", words);
        Assert.Contains(words, line => line.Contains("Adele picked a fight with Jonah"));
        Assert.Equal("Adele gave Jonah a long-awaited gift",
            ReactionThread.Account("Jonah", "Adele gave me something I had wanted for years"));
        Assert.Equal("Adele and Jonah had a terrible row", ReactionThread.Account("Jonah", "Adele and I had a terrible row"));
        Life.Remember(w, other, "insult", "Nia called Adele a bore", third.Id, -1, 70, participants: new() { other.Id, third.Id });
        SocialStories.Witness(w, owner, other, third, "insult");
        Assert.StartsWith("Saw: ", owner.Memory.Last().Text);
        Assert.Equal("Jonah told me Nia called Adele a bore.", Reactions.Retell(w, owner, owner.Memory.Last()));
    }

    [Fact]
    public void DepartedSpeakerCannotSpeakInTwoGroups()
    {
        var w = ReactionTests.Calm();
        var talk = SocialModel.FormGroup(w, new() { "maren", "adele", "hugo" }, "stand", "chat", "maren", "adele", 12);
        talk.Chat = new ChatState { SpeakerId = "maren", Topic = "weather", Line = "Rain again.", Beats = 2 };
        SocialModel.DropMember(w, "maren");
        SocialModel.FormGroup(w, new() { "maren", "tess" }, "stand", "chat", "tess", "maren", 5);
        Assert.Empty(talk.Chat.Topic);
        Assert.Equal(2, talk.Chat.Beats);
    }

    [Fact]
    public void UrgentHungerCanEndATalkWhoseGroupHasDissolved()
    {
        var w = ReactionTests.Calm();
        var p = P(w, "maren");
        p.Channels = null;
        p.Action = new() { Type = "talk", PartnerId = "soren", Remaining = 90 };
        p.Life!.Leaving = "Talked out";
        p.Needs.Hunger = 9;
        Autonomy.Interrupts(w);
        Assert.Null(Channels.LiveTalk(p));
        Assert.Null(p.Life.Leaving);
        Assert.Equal(Life.Now(w), p.ThinkAt);
    }
}

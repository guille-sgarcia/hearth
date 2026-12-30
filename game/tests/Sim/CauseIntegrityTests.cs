using System;
using System.Linq;
using Hearth.Core.Sim;
using Xunit;

namespace Hearth.Core.Tests.Sim;

public class CauseIntegrityTests
{
    static (World, Agent, Agent, DirectedFeelings) Pair()
    {
        var w = ReactionTests.Calm(7);
        var a = w.Agents.Single(p => p.Id == "jonah");
        var b = w.Agents.Single(p => p.Id == "nia");
        (a.X, a.Z, b.X, b.Z) = (9, 0, 10, 0);
        var row = SocialModel.Feelings(w, a.Id, b.Id);
        (row.Friendship, row.Trust, row.Resentment, row.Familiarity, row.Contributions) = (25, 20, 35, 50, null);
        return (w, a, b, row);
    }

    [Fact]
    public void OnlySpokenQuietRepliesRotateEvenAcrossReload()
    {
        var (w, a, b, _) = Pair();
        var previous = "";
        for (var i = 0; i < 12; i++)
        {
            if (i == 6)
            {
                w = SaveFormat.LoadWorld(SaveFormat.SaveWorld(w, "fixed"));
                a = w.Agents.Single(p => p.Id == "jonah");
                b = w.Agents.Single(p => p.Id == "nia");
            }
            a.Needs.Social = 95;
            a.Life!.Feeling = new Emotion { Name = "content" };
            var preview = new OfferPreview(w, b, a);
            var text = preview.Refusal("chat");
            Assert.NotNull(text);
            Assert.Equal(text, preview.Refusal("chat"));
            Assert.NotEqual(previous, text);
            var actual = SocialOffers.PerformSocial(w, b, a, "chat");
            Assert.True(actual.Refused);
            Assert.Equal(text, actual.Line);
            Assert.Equal(text, w.Life!.RecentReactions!.Last(r => r.Kind == "refuse").Note);
            previous = text;
        }
        a.Needs.Energy = 10;
        Assert.Contains("eyes open", new OfferPreview(w, b, a).Refusal("joke"));
    }

    [Fact]
    public void TheHistoryBehindAStateDoesNotClaimToHaveTriggeredIt()
    {
        var (w, a, b, row) = Pair();
        var reverse = SocialModel.Feelings(w, b.Id, a.Id);
        reverse.Resentment = 80;
        var fight = Life.Remember(w, a, "argument", "A row at dinner", b.Id, -0.8, 80);
        var slight = Life.Remember(w, a, "offended", "A cutting remark", b.Id, -0.4, 35);
        SocialModel.NudgeFrom(w, a.Id, b.Id, fight, ("resentment", 20));
        SocialModel.NudgeFrom(w, a.Id, b.Id, slight, ("resentment", 5));
        var record = ReactionHistory.Record(w, a, b, "argue", -1)!;
        Assert.Empty(record.Causes);
        Assert.Contains(fight.Text, record.Background);
        Assert.True(record.Background!.IndexOf(fight.Text, StringComparison.Ordinal) <
            record.Background.IndexOf(slight.Text, StringComparison.Ordinal));
        fight.Repaired = true;
        Assert.DoesNotContain(fight.Text, ReactionHistory.Record(w, a, b, "argue", -1)!.Background);
        row.TimeRelief = 10;
        BondLedger.Move(row, "resentment", 60, 80, null);
        Assert.Equal(5, row.TimeRelief);
        row.Resentment = reverse.Resentment = 20;
        var peace = BondLedger.Feud(w, a, b, row, reverse, "", true)!;
        Assert.Empty(peace.Causes);
        Assert.Contains("faded with time", peace.Background);
    }

    [Fact]
    public void ANewEventCannotRewriteAnOldOne()
    {
        var (w, a, b, _) = Pair();
        Memory Add(string text, double sign) => Life.Remember(w, a, "meal", text, b.Id, sign, 60);
        var first = Add("Pie", -1);
        var second = Add("Pie", 1);
        var third = Add("Curry", 1);
        w.Clock.Day++;
        var fourth = Add("Curry", 1);
        Assert.Equal(4, new[] { first.Id, second.Id, third.Id, fourth.Id }.Distinct().Count());
    }

    [Fact]
    public void AnAudienceDoesNotFallForOneHalfOfACouple()
    {
        var (w, a, b, _) = Pair();
        var viewer = w.Agents.Single(p => p.Id == "mira");
        Life.Remember(w, a, "plan_date", "A date was set", b.Id, 0.7, 68);
        SocialStories.Witness(w, viewer, a, b, "plan_date");
        Assert.Equal(0, viewer.Memory.Last().Slant);
    }

    [Fact]
    public void ARefusalIsNotTheRefusersPrivateHurt()
    {
        var (w, a, b, row) = Pair();
        SocialOffers.PerformSocial(w, b, a, "confide");
        Assert.Contains(a.Memory.Concat(b.Memory), m => m.Kind == "turned_away");
        Assert.DoesNotContain(row.Contributions ?? new(), c => c.Holder != a.Id);
    }

    [Fact]
    public void WantingQuietDoesNotCreateResentment()
    {
        var (w, a, b, row) = Pair();
        a.Needs.Social = 98;
        var reverse = SocialModel.Feelings(w, b.Id, a.Id);
        var before = (row.Resentment, reverse.Resentment);
        SocialOffers.PerformSocial(w, b, a, "chat");
        Assert.Equal(before, (row.Resentment, reverse.Resentment));
    }

    [Fact]
    public void CannotStartARowOverTheOtherPersonsPrivateNews()
    {
        var (w, a, b, _) = Pair();
        var row = SocialModel.Feelings(w, b.Id, a.Id);
        row.Resentment = 20;
        var news = Life.Remember(w, b, "heard", "Someone told me", a.Id, -1, 80, heard: "adele");
        SocialModel.NudgeFrom(w, b.Id, a.Id, news, ("resentment", 25));
        Assert.Empty(ReactionHistory.Record(w, a, b, "argue", -1)!.Causes);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OldHurtCannotExplainANewDecision(bool repaired)
    {
        var (w, a, b, row) = Pair();
        var hurt = Life.Remember(w, a, "insult", "A remark", b.Id, -1, 70);
        SocialModel.NudgeFrom(w, a.Id, b.Id, hurt, ("resentment", 12), ("friendship", -21));
        a.Needs.Social = 67;
        if (repaired) hurt.Repaired = true;
        else a.Memory.Clear();
        Assert.DoesNotContain("stings", SocialStories.NotNow(w, a, b));
        Assert.Empty(ReactionHistory.Record(w, a, b, "away", -1)!.Causes);
    }

    [Fact]
    public void OnlyRemovingBothSaturatedHurtsChangesTheDecision()
    {
        var (w, a, b, row) = Pair();
        a.Memory.Clear();
        SocialModel.Feelings(w, b.Id, a.Id).Resentment = 0;
        Life.Remember(w, a, "argument", "A row", b.Id, -1, 100);
        Life.Remember(w, a, "broken_promise", "A promise", b.Id, -1, 100);
        BondLedger.Drift(w, a, b.Id, -16, ("friendship", -5.6), ("trust", -6.4), ("resentment", 8));
        Assert.Equal(43, row.Resentment);
        var joint = Assert.Single(row.Contributions!);
        Assert.Equal(35, BondLedger.Without(row, new[] { joint }).Resentment);
        var decision = ReactionHistory.Record(w, a, b, "argue", -1)!;
        Assert.Equal(2, decision.Causes.Count);
        Assert.Equal("Partly because", ReactionHistory.Explain(w, decision).Heading);
        row.Resentment = 55;
        Assert.Empty(ReactionHistory.Record(w, a, b, "argue", -1)!.Causes);
        row.Resentment = 43;
        a.Memory[1].Repaired = true;
        Assert.Empty(ReactionHistory.Record(w, a, b, "argue", -1)!.Causes);
    }

    [Fact]
    public void ReplayingTheDayWithoutTheGroupChangesTheActualMenu()
    {
        (bool Offered, int Named) Play(bool row, bool promise, bool reverse = false)
        {
            var (w, a, b, feelings) = Pair();
            feelings.Resentment = 38;
            SocialModel.Feelings(w, b.Id, a.Id).Resentment = reverse ? 55 : 0;
            if (row) Life.Remember(w, a, "argument", "A row", b.Id, -1, 100);
            if (promise) Life.Remember(w, a, "broken_promise", "A promise", b.Id, -1, 100);
            w.Clock.Day++;
            w.Clock.Minute = 0;
            w.Life!.Minute = Life.Now(w) - 1;
            Life.Tick(w, 1);
            var offered = SocialOffers.SocialMenuOf(w, a, b).Offers.Any(o => o.Id == "argue");
            return (offered, ReactionHistory.Record(w, a, b, "argue", -1)!.Causes.Count);
        }
        Assert.Equal((true, 2), Play(true, true));
        Assert.True(Play(false, true).Offered);
        Assert.True(Play(true, false).Offered);
        Assert.Equal((false, 0), Play(false, false));
        Assert.Equal((true, 0), Play(true, true, reverse: true));
    }

    [Fact]
    public void FightNewsCannotTravelAcrossTownByItself()
    {
        var (w, a, b, _) = Pair();
        var mira = w.Agents.Single(p => p.Id == "mira");
        mira.X = 50;
        var news = SocialModel.SpreadNews(w, new NewsInput { Kind = "fight", About = new() { b.Id, a.Id }, FromId = b.Id, Text = "A fight" });
        Assert.DoesNotContain(mira.Id, news.HeardBy);
    }

    [Fact]
    public void NoInventedMilestoneExplanation()
    {
        var (w, a, b, _) = Pair();
        Life.Remember(w, a, "gift", "A gift", b.Id, 1, 100);
        Assert.Empty(Journal.Thanks(w, a, b));
    }

    [Fact]
    public void ALeakCanBlockHelpThroughBothMemoryAndTrust()
    {
        var w = Worlds.CreateLane(7);
        Life.Ensure(w);
        var a = w.Agents.Single(p => p.Id == "mira");
        var b = w.Agents.Single(p => p.Id == "adele");
        var c = w.Agents.Single(p => p.Id == "jonah");
        foreach (var p in new[] { a, b, c }) { Actions.CancelAction(w, p); (p.X, p.Z) = (10, 0); }
        var row = SocialModel.Feelings(w, c.Id, a.Id);
        (row.Friendship, row.Trust, row.Resentment, row.Contributions) = (50, 35, 0, null);
        SocialModel.Feelings(w, a.Id, c.Id).Trust = 80;
        SocialOffers.PerformSocial(w, c, a, "tell_secret");
        SocialOffers.PerformSocial(w, a, b, "betray_secret:" + c.Id);
        var answer = SocialOffers.PerformSocial(w, a, c, "favour");
        Assert.Contains("secret", answer.Line);
        Assert.True(row.Trust < 25);
        var refusal = w.Life!.RecentReactions!.Last(r => r.Kind == "refuse" && r.ActorId == c.Id);
        Assert.Equal(c.Memory.Last(m => m.Kind == "betrayed_secret").Id, Assert.Single(refusal.Causes));
    }

    [Fact]
    public void APromiseCanBlockMarriageThroughBothCooldownAndTrust()
    {
        var w = Worlds.CreateLane(7);
        Life.Ensure(w);
        var a = w.Agents.Single(p => p.Id == "mira");
        var b = w.Agents.Single(p => p.Id == "adele");
        Actions.CancelAction(w, a);
        Actions.CancelAction(w, b);
        (a.X, a.Z, b.X, b.Z) = (10, 0, 11, 0);
        Life.Couple(w, a, b, "partners");
        var pair = Life.BondOf(w, a.Id, b.Id)!;
        pair.KeptDates = 2;
        var row = SocialModel.Feelings(w, b.Id, a.Id);
        (row.Trust, row.Closeness, row.Resentment, row.Contributions) = (58, 70, 0, null);
        var promise = Life.Remember(w, b, "broken_promise", "Mira never came", a.Id, -0.6, 55);
        pair.BrokenPromiseAt = Life.Now(w);
        pair.BrokenPromiseId = promise.Id;
        SocialModel.NudgeFrom(w, b.Id, a.Id, promise, ("trust", -6), ("resentment", 5));
        var answer = SocialOffers.PerformSocial(w, a, b, "propose");
        Assert.Contains("promise", answer.Line);
        var refusal = w.Life!.RecentReactions!.Last(r => r.Kind == "refuse" && r.ActorId == b.Id);
        Assert.Equal(promise.Id, Assert.Single(refusal.Causes));
    }

    [Fact]
    public void OnlyNearbyListenersLearnWhoKeptASecret()
    {
        var (w, a, b, _) = Pair();
        var listener = w.Agents.Single(p => p.Id == "mira");
        var confidence = Life.Remember(w, a, "kept_secret", "Jonah kept Nia's secret", b.Id, 0.8, 68);
        void Tell() => Chatter.Apply(w, a, listener, new("gossip", "Pass it on", 1, b.Id, confidence.Id), "lands", true);
        (listener.X, listener.Z) = (60, 0);
        Tell();
        Assert.DoesNotContain(listener.Memory, m => m.From == confidence.Id);
        listener.X = 8;
        Tell();
        Assert.Equal(a.Id, Assert.Single(listener.Memory, m => m.From == confidence.Id).About);
    }

    [Fact]
    public void TheInsultTravelsWithThePersonWhoSaidIt()
    {
        var (w, a, b, _) = Pair();
        var listener = w.Agents.Single(p => p.Id == "mira");
        (listener.X, listener.Z) = (8, 0);
        var victim = SocialModel.Feelings(w, listener.Id, b.Id);
        var before = victim.Resentment;
        var insult = Life.Remember(w, a, "insult", "Jonah called Nia a bore", b.Id, -0.75, 68, participants: new() { a.Id, b.Id });
        Chatter.Apply(w, a, listener, new("gossip", "Pass it on", 1, b.Id, insult.Id), "lands", true);
        var heard = Assert.Single(listener.Memory, m => m.From == insult.Id);
        Assert.Equal(a.Id, heard.About);
        Assert.Equal(before, victim.Resentment);
        Assert.True(heard.Slant < 0);
    }
}

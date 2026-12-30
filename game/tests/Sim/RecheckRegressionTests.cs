using System.Linq;
using Hearth.Core.Sim;
using Hearth.Hud;
using Xunit;

namespace Hearth.Core.Tests.Sim;

[Collection("Walk field")]
public class RecheckRegressionTests
{
    static Agent P(World w, string id) => w.Agents.Single(a => a.Id == id);

    [Fact]
    public void EveryStoryDeclaresWhoseAccountCanCount()
    {
        foreach (var (kind, story) in SocialStories.Stories)
        {
            var first = new Memory { Kind = kind, Participants = new() { "a", "b" }, About = "b" };
            var second = new Memory { Kind = kind, Participants = new() { "a", "b" }, About = "a" };
            var expected = story.Roles switch
            {
                SocialStories.Roles.ActorFirst => (false, true),
                SocialStories.Roles.Outcome => (false, false),
                SocialStories.Roles.Shared or SocialStories.Roles.AboutDidIt => (true, true),
                _ => throw new System.InvalidOperationException(kind)
            };
            if (story.Roles is SocialStories.Roles.ActorFirst or SocialStories.Roles.AboutDidIt)
                Assert.Equal(("a", "b"), SocialStories.Parties(second)!.Value);
            Assert.Equal(expected, (Life.Settles(first), Life.Settles(second)));
            if (story.Rift || story.Apology != null) Assert.True(Life.Settles(second), kind);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void BetrayingASecretCannotMakeTheTellerTheVictim(bool blame)
    {
        var w = Worlds.CreateLane(251);
        Life.Ensure(w);
        foreach (var ag in w.Agents) { Actions.CancelAction(w, ag); ag.Needs.Hunger = ag.Needs.Energy = 80; ag.Needs.Social = 50; }
        var tess = P(w, "tess");   // secret owner / partner / victim
        var jonah = P(w, "jonah"); // betrayer
        var ren = P(w, "ren");     // listener
        var nia = P(w, "nia");     // 4th person
        (jonah.X, jonah.Z, ren.X, ren.Z) = (10, 0, 11, 0);
        (tess.X, tess.Z, nia.X, nia.Z) = (30, 0, 12, 0); // Tess is far away, does NOT hear the leak
        Life.Couple(w, tess, jonah, "partners");
        var pair = Life.BondOf(w, tess.Id, jonah.Id)!;
        pair.RomanceSince = Life.Now(w) - 10 * 1440;
        pair.PartnersSince = pair.RomanceSince;
        pair.Partnership = new Partnership { LastIssue = -99999 };
        var fJT = SocialModel.Feelings(w, jonah.Id, tess.Id);
        (fJT.Trust, fJT.Closeness, fJT.Friendship, fJT.Resentment) = (80, 80, 80, 0);
        var fJR = SocialModel.Feelings(w, jonah.Id, ren.Id);
        (fJR.Trust, fJR.Closeness, fJR.Friendship, fJR.Resentment) = (60, 40, 60, 0);

        // Step 1: Tess trusts Jonah with a secret (stand close briefly)
        (tess.X, tess.Z) = (10.5, 0);
        SocialOffers.PerformSocial(w, tess, jonah, "tell_secret");
        (tess.X, tess.Z) = (30, 0); // Tess leaves

        // Step 2: Jonah betrays Tess's secret to Ren on Day 1!
        w.Clock.Day = 3;
        w.Clock.Minute = 600;
        SocialOffers.PerformSocial(w, jonah, ren, "betray_secret:" + tess.Id);
        var jonahMems = jonah.Memory.Where(m => m.Kind == "betrayed_secret").ToList();

        Assert.Equal(2, jonahMems.Count);
        if (blame)
        {
            Assert.DoesNotContain(jonahMems, Life.Settles);
            (tess.X, tess.Z) = (10.5, 0);
            Assert.Equal("accept", SocialOffers.AnswerOffer(w, tess, jonah, "favour").Kind);
            SocialStories.RelationshipsTick(w);
            Assert.NotEqual(jonah.Id, pair.Partnership!.Hurt);
            return;
        }
        var renLeak = ren.Memory.LastOrDefault(m => m.Kind == "betrayed_secret");
        w.Clock.Day = 5; // 2 days AFTER the Day 3 betrayal!
        w.Clock.Minute = 700;
        (ren.X, ren.Z, tess.X, tess.Z) = (20, 0, 21, 0);

        Assert.NotNull(renLeak);
        Chatter.Apply(w, ren, tess, new("gossip", "Gossip", 1, jonah.Id, renLeak.Id), "lands", true);
        var tessDiscovered = tess.Memory.LastOrDefault(m => m.Kind == "betrayed_secret");

        Assert.NotNull(tessDiscovered);
        Assert.Equal(ren.Id, tessDiscovered.Heard);
        Assert.Equal(renLeak.Id, tessDiscovered.From);
        Assert.Equal((renLeak.Day, renLeak.Minute), (tessDiscovered.Day, tessDiscovered.Minute));
    }

    [Fact]
    public void BeyondTheChanceCeilingEvenPerfectTrustWouldNotHelp()
    {
        var w = Worlds.CreateLane(2);
        Life.Ensure(w);
        w.Clock.Day = 12;
        w.Clock.Minute = 1140;
        foreach (var ag in w.Agents) { Actions.CancelAction(w, ag); ag.Needs.Hunger = ag.Needs.Energy = 80; ag.Needs.Social = 50; }
        var tess = P(w, "tess");
        var soren = P(w, "soren");
        tess.Life!.Traits = new();
        (tess.X, tess.Z, tess.Story, soren.X, soren.Z, soren.Story) = (10, 0, 0, 11, 0, 0);
        Life.Couple(w, tess, soren, "partners");
        var pb = Life.BondOf(w, tess.Id, soren.Id)!;
        pb.RomanceSince = Life.Now(w) - 10 * 1440;
        pb.PartnersSince = pb.RomanceSince;
        var f = SocialModel.Feelings(w, tess.Id, soren.Id);
        (f.Trust, f.Closeness, f.Resentment, f.Contributions) = (10, 10, 5, null); // score/240 = 0.0625 <= 0.12, Chance = 0.12, draw >= 0.93 >= 0.92 ceiling!
        pb.Partnership = new Partnership { Hurt = tess.Id, LastIssue = Life.Now(w) - 2000, ReasonId = "none", Repairs = 0 };
        SocialStories.RelationshipsTick(w);
        var bRec = (w.Life!.RecentReactions ?? new()).LastOrDefault(r => r.Kind == "breakup");

        Assert.NotNull(bRec);
        Assert.Equal("nothing", bRec.ReasonKind);
    }

    [Fact]
    public void SaturatedGroupOmitsTheTinySlight()
    {
        var w = ReactionTests.Calm(257);
        var a = P(w, "tess");
        var b = P(w, "hugo");
        var row = SocialModel.Feelings(w, a.Id, b.Id);
        (row.Friendship, row.Trust, row.Resentment, row.Contributions) = (25, 25, 36, null);
        SocialModel.Feelings(w, b.Id, a.Id).Resentment = 0;
        var m1 = Life.Remember(w, a, "argument", "Huge fight 1", b.Id, -1.0, 100);      // Force = -8.0 (saturated alone)
        var m2 = Life.Remember(w, a, "caught_lie", "Huge lie 2", b.Id, -1.0, 100);       // Force = -8.0 (saturated alone)
        var m3 = Life.Remember(w, a, "turned_away", "Tiny slight 3", b.Id, -0.1, 10);    // Force = -0.08 (0.5% of total, ZERO impact even if m1 or m2 removed!)
        var total = -8.0 - 8.0 - 0.08;
        BondLedger.Drift(w, a, b.Id, total, ("friendship", -8 * 0.7), ("trust", -8 * 0.8), ("resentment", 8));
        var rec = ReactionHistory.Record(w, a, b, "argue", -1)!;

        Assert.Equal(2, rec.Causes.Count);
        Assert.DoesNotContain(m3.Id!, rec.Causes);
    }

    [Fact]
    public void BothSidesOfTheFriendshipAreClampedBeforeAveraging()
    {
        var w = ReactionTests.Calm(37);
        var adele = P(w, "adele");
        var hugo = P(w, "hugo");
        var ab = SocialModel.Feelings(w, hugo.Id, adele.Id);
        var ba = SocialModel.Feelings(w, adele.Id, hugo.Id);
        (ab.Friendship, ab.Resentment, ab.Contributions) = (100, 0, null);
        (ba.Friendship, ba.Resentment, ba.Contributions) = (10, 0, null);
        var fakeCrossMem = Life.Remember(w, adele, "gift", "Hugo brought me a gift", hugo.Id, 0.7, 65);
        var cCross = BondLedger.For(w, ba, fakeCrossMem)!;
        cCross.Friendship = 20;
        var thanksText = Journal.Thanks(w, hugo, adele, 50);

        Assert.Empty(thanksText);
    }

    [Theory]
    [InlineData("I have a keepsake from Soren", "Jonah has a keepsake from Soren")]
    [InlineData("Soren saw I was down and stayed with me", "Soren stayed to comfort Jonah")]
    [InlineData("Let Tess know", "Jonah shared feelings with Tess")]
    [InlineData("Talk to Mira", "Jonah talked to Mira")]
    public void MemoriesReadAsAccounts(string text, string expected) =>
        Assert.Equal(expected, ReactionThread.Account("Jonah", text));

    [Fact]
    public void EasingRivalryHasItsOwnTitle()
    {
        var r = new ReactionThread("a", "b", "feud", 0, 0, 0, 0, "A and B are still rivals, but things have improved", [], null);
        Assert.Contains("getting along better", r.Title("A", "B"));
    }

    [Fact]
    public void FormerResidentsStillHaveNames()
    {
        var state = new HudState { PersonNames = new System.Collections.Generic.Dictionary<string, string> { ["tess"] = "Tess Hill" } };
        Assert.Equal("Tess", state.DecisionName("tess"));
    }

    [Fact]
    public void CoolingOffAndJokingIdentifyWhoSaidNo()
    {
        var w = ReactionTests.Calm(97);
        var ren = P(w, "ren");
        var adele = P(w, "adele");
        adele.Life!.Traits = new() { "hot-headed" };
        adele.Needs.Social = 66;
        adele.Needs.Energy = adele.Needs.Hunger = 80;
        adele.Traits.Sociability = 0.2;
        SocialModel.Feelings(w, adele.Id, ren.Id).Friendship = 2;
        var reply = SocialOffers.AnswerOffer(w, ren, adele, "chat");
        Assert.Contains("cool off", reply.Line);
        Assert.Contains("cool off", reply.Note);
        Assert.Equal("Adele prefers joking with close friends.", SocialOffers.AnswerOffer(w, ren, adele, "joke").Note);
    }

    [Fact]
    public void TwoActsOfKindnessAreNotThePassageOfTime()
    {
        var w = ReactionTests.Calm(37);
        var a = P(w, "adele");
        var b = P(w, "mira");
        var reaction = new ReactionRecord { Causes = new() { "first", "second" } };
        SocialStories.FeudChanged(w, new PairBond { Feud = "" }, a, b, "", true, reaction);
        Assert.Equal("Adele and Mira made peace", reaction.Line);
    }
}

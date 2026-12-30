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
        Assert.Single(tess.Memory, m => m.From == renLeak.Id);
        (jonah.X, jonah.Z) = (20, 0);
        var row = SocialModel.Feelings(w, tess.Id, jonah.Id);
        (row.Trust, row.Friendship, row.Resentment) = (80, 80, 0);
        var refusal = SocialOffers.AnswerOffer(w, jonah, tess, "favour");
        Assert.Equal(tessDiscovered, Assert.Single(RefusalEvidence.Causes(w, jonah, tess, "favour", refusal)));
        w.Clock.Day++;
        Assert.False(SocialOffers.PerformSocial(w, jonah, tess, "apology_for:betrayed_secret").Refused);
        Assert.True(tessDiscovered.Repaired);
        Assert.Equal("accept", SocialOffers.AnswerOffer(w, jonah, tess, "favour").Kind);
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

    [Theory]
    [InlineData(0.1)]
    [InlineData(1.0)]
    public void SaturatedGroupOmitsTheSmallestSlight(double slant)
    {
        var w = ReactionTests.Calm(257);
        var a = P(w, "tess");
        var b = P(w, "hugo");
        var row = SocialModel.Feelings(w, a.Id, b.Id);
        (row.Friendship, row.Trust, row.Resentment, row.Contributions) = (25, 25, 36, null);
        SocialModel.Feelings(w, b.Id, a.Id).Resentment = 0;
        var m1 = Life.Remember(w, a, "argument", "Huge fight 1", b.Id, -1.0, 100);      // Force = -8.0 (saturated alone)
        var m2 = Life.Remember(w, a, "caught_lie", "Huge lie 2", b.Id, -1.0, 100);       // Force = -8.0 (saturated alone)
        var m3 = Life.Remember(w, a, "turned_away", "Tiny slight 3", b.Id, -slant, 10);
        var total = -8.0 - 8.0 - slant * 0.8;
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

    [Fact]
    public void MissingTheSameDateIsNotStandingSomeoneUp()
    {
        var w = Worlds.CreateLane(313);
        Life.Ensure(w);
        w.Clock.Day = 5; w.Clock.Minute = 1270;
        var a = P(w, "adele"); var b = P(w, "maren");
        Life.Couple(w, a, b, "partners");
        var pair = Life.BondOf(w, a.Id, b.Id)!;
        var ev = Happenings.HostGathering(w, a.Id, "plan_date", "Date", 5, 1080, 1260, "cinder-green", new[] { b.Id })!;
        ev.State = "done";
        ev.Came.Clear();
        pair.MeetingId = ev.Id;
        SocialStories.Meetings(w);
        foreach (var person in new[] { a, b })
        {
            var regret = Assert.Single(person.Memory, m => m.Kind == "mutual_miss");
            Assert.False(Life.Settles(regret));
            Assert.Null(SocialStories.Parties(regret));
        }
    }

    [Fact]
    public void AFormerSaveWithoutParticipantsRecoversTheInjuredPerson()
    {
        var w = ReactionTests.Calm(317);
        var a = P(w, "jonah"); // perpetrator
        var b = P(w, "tess");  // victim
        var c = P(w, "nia");   // third party
        foreach (var p in new[] { a, b, c }) (p.X, p.Z, p.Story) = (10, 0, 0);

        // Inject old-save memories with Participants = null (as in pre-Participants saves), then round-trip through SaveFormat!
        var oldInsultPerp = new Memory { Id = "old1", Day = 1, Minute = 500, Kind = "insult", Text = "Jonah called Tess a bore", About = b.Id, Slant = -0.75, Weight = 68, Participants = null };
        var oldBetrayPerp = new Memory { Id = "old2", Day = 1, Minute = 510, Kind = "betrayed_secret", Text = "Jonah told Nia a secret belonging to Tess", About = b.Id, Slant = -0.5, Weight = 65, Participants = null };
        var oldCaughtPerp = new Memory { Id = "old3", Day = 1, Minute = 520, Kind = "caught_lie", Text = "Tess caught Jonah lying about a parcel", About = b.Id, Slant = -0.85, Weight = 68, Participants = null };
        var oldMissPerp   = new Memory { Id = "old4", Day = 1, Minute = 530, Kind = "missed_meeting", Text = "Jonah left Tess waiting at their date", About = b.Id, Slant = -0.25, Weight = 68, Participants = null };
        a.Memory.AddRange(new[] { oldInsultPerp, oldBetrayPerp, oldCaughtPerp, oldMissPerp });

        var oldInsultVic  = new Memory { Id = "old5", Day = 1, Minute = 500, Kind = "insult", Text = "Jonah called Tess a bore", About = a.Id, Slant = -0.75, Weight = 68, Participants = null };
        var oldBetrayVic  = new Memory { Id = "old6", Day = 1, Minute = 510, Kind = "betrayed_secret", Text = "Jonah told Nia a secret belonging to Tess", About = a.Id, Slant = -0.9, Weight = 85, Participants = null };
        var oldPromiseVic = new Memory { Id = "old7", Day = 1, Minute = 540, Kind = "broken_promise", Text = "Jonah never came by like they said", About = a.Id, Slant = -0.6, Weight = 55, Participants = null };
        b.Memory.AddRange(new[] { oldInsultVic, oldBetrayVic, oldPromiseVic });

        var loaded = SaveFormat.LoadWorld(SaveFormat.SaveWorld(w, "fixed"));
        var la = P(loaded, "jonah"); var lb = P(loaded, "tess"); var lc = P(loaded, "nia");
        Assert.DoesNotContain(la.Memory.Where(m => m.Id!.StartsWith("old")), Life.Settles);
        Assert.Contains(la.Memory, m => m.Kind == "admitted_lie");
        Assert.All(lb.Memory.Where(m => m.Id!.StartsWith("old")), m => Assert.True(Life.Settles(m)));
        Assert.DoesNotContain(SocialOffers.SocialMenuOf(loaded, la, lc).Offers, o => o.Id == "warn:tess");
    }

    [Fact]
    public void ActorCannotAccidentallyWriteAVictimAccount()
    {
        var w = ReactionTests.Calm(317);
        var actor = P(w, "jonah");
        var memory = Life.Remember(w, actor, "insult", "Jonah called Tess a bore", "tess", -0.7, 65,
            participants: new() { actor.Id, "tess" });
        Assert.True(SocialStories.NamedActor(memory.Kind!, memory.Text, actor));
        Assert.True(SocialStories.OwnAct(memory));
    }

    [Theory]
    [InlineData("caught_lie")]
    [InlineData("insult")]
    [InlineData("missed_meeting")]
    public void WitnessCannotGiveTheVictimADuplicateHurt(string kind)
    {
        var w = ReactionTests.Calm(307);
        var nia = P(w, "nia");
        var tess = P(w, "tess");
        (nia.X, nia.Z, tess.X, tess.Z) = (10, 0, 11, 0);
        var hurt = Life.Remember(w, tess, kind, "An incident", "jonah", -0.7, 70,
            participants: new() { "jonah", "tess" });
        var seen = Life.Remember(w, nia, kind, "Saw: An incident", "jonah", -0.6, 68,
            participants: new() { "nia", "jonah", "tess" });
        Chatter.Apply(w, nia, tess, new("gossip", "Gossip", 1, "jonah", seen.Id), "lands", true);
        Assert.Contains(hurt, tess.Memory);
        Assert.DoesNotContain(tess.Memory, m => m.From == seen.Id);
    }

    [Fact]
    public void MissingRolesUseTheOtherAccountOrStayUnattributed()
    {
        var w = ReactionTests.Calm(317);
        var actor = P(w, "jonah");
        var victim = P(w, "tess");
        var witness = P(w, "nia");
        foreach (var person in new[] { actor, victim, witness }) (person.X, person.Z) = (10, 0);
        Life.Remember(w, actor, "insult", "An insult", victim.Id, -0.7, 60,
            participants: new() { actor.Id, victim.Id });
        victim.Memory.Add(new Memory { Id = "unknown", Day = w.Clock.Day, Kind = "betrayed_secret",
            About = actor.Id, Slant = -0.8, Weight = 65, Text = "An old confidence" });
        victim.Memory.Add(new Memory { Id = "copy", Day = w.Clock.Day, Kind = "insult",
            About = actor.Id, Slant = -0.7, Weight = 60, Text = "An insult" });
        var loaded = SaveFormat.LoadWorld(SaveFormat.SaveWorld(w));
        var tess = P(loaded, "tess");
        Assert.Equal(("jonah", "tess"), SocialStories.Parties(tess.Memory.Single(m => m.Id == "copy"))!.Value);
        var unknown = tess.Memory.Single(m => m.Id == "unknown");
        Assert.Equal("An old confidence", unknown.Text);
        Assert.False(Life.Settles(unknown));
        Assert.DoesNotContain("secret", SocialOffers.AnswerOffer(loaded, P(loaded, "jonah"), tess, "favour").Line);
    }
}

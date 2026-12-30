using System.Linq;
using Hearth.Core.Sim;
using Xunit;

namespace Hearth.Core.Tests.Sim;

public class CourtshipTests
{
    static (World W, Agent Me, Agent Other) Lane(int seed = 12)
    {
        var w = Worlds.CreateLane(seed);
        Life.Ensure(w);
        w.Clock.Minute = 600;
        var me = w.Agents[0];
        var other = w.Agents.First(p => LifeStages.RomanceFits(w, p, me));
        foreach (var a in w.Agents)
        {
            Actions.CancelAction(w, a);
            (a.X, a.Z) = (a == me ? 9 : a == other ? 10 : 40, 0);
        }
        foreach (var (a, b) in new[] { (me, other), (other, me) })
        {
            var row = SocialModel.Feelings(w, a.Id, b.Id);
            row.Friendship = row.Attraction = row.Trust = row.Closeness = 75;
            row.Resentment = 0;
        }
        return (w, me, other);
    }

    [Fact]
    public void ProposalNamesOnlyTheReasonThatChangesTheAnswer()
    {
        for (int seed = 1; seed <= 300; seed++)
        {
            var (w, a, b) = Lane(seed);
            Life.Couple(w, a, b, "partners");
            var pair = Life.BondOf(w, a.Id, b.Id)!;
            pair.KeptDates = 2;
            var row = SocialModel.Feelings(w, b.Id, a.Id);
            row.Contributions = null;
            Assert.Null(new OfferPreview(w, a, b).Refusal("propose"));
            var cause = Life.Remember(w, b, seed % 2 == 0 ? "broken_promise" : "caught_lie", "A hurt", a.Id, -0.7, 60);
            if (seed % 2 != 0) SocialModel.NudgeFrom(w, b.Id, a.Id, cause, ("trust", -30));
            Life.Remember(w, b, "insult", "Unrelated", a.Id, -1, 95);
            var preview = new OfferPreview(w, a, b).Refusal("propose");
            var answer = SocialOffers.PerformSocial(w, a, b, "propose");
            Assert.True(answer.Refused);
            Assert.Equal(preview, answer.Line);
            var refusal = Assert.Single(w.Life!.RecentReactions!, r => r.Kind == "refuse");
            Assert.Equal(cause.Id, Assert.Single(refusal.Causes));
            Assert.Equal(answer.Line, refusal.Line);
        }
    }

    [Fact]
    public void IntroductionsRequireACommonFriendNotAPreviousRebuff()
    {
        var (w, a, b) = Lane();
        var c = w.Agents.First(p => p.Id == "hugo");
        c.X = 11;
        var id = $"introduce:{c.Id}";
        bool Offered() => SocialOffers.SocialMenuOf(w, a, b).Offers.Any(o => o.Id == id);
        Assert.False(Offered());
        SocialModel.Nudge(w, a.Id, c.Id, ("familiarity", 50));
        Assert.True(Offered());
        SocialModel.Feelings(w, c.Id, b.Id).Trust = 0;
        Assert.True(SocialOffers.PerformSocial(w, b, c, "tell_secret").Refused);
        Assert.False(Offered());
        w.Clock.Day += 4;
        Assert.True(SocialOffers.PerformSocial(w, a, b, id).Refused);
    }

    [Fact]
    public void ACombinationOfAgeAndEverydayMemoriesCannotEraseACaughtLie()
    {
        var (w, a, b) = Lane();
        Assert.False(SocialOffers.PerformSocial(w, a, b, "lie").Refused);
        Assert.False(SocialOffers.PerformSocial(w, b, a, "challenge_lie").Refused);
        for (int i = 0; i < 25; i++) Life.Remember(w, b, $"news-{i}", "News", null, 0.5, 70);
        w.Clock.Day += 45;
        Memories.FadeMemories(b, 45 * 1440);
        Assert.True(SocialOffers.PerformSocial(w, a, b, "lie").Refused);
    }

    [Fact]
    public void AnOrderCannotKissAcrossTheLane()
    {
        var (w, a, b) = Lane();
        b.X += 50;
        Assert.True(SocialOffers.PerformSocial(w, a, b, "kiss").Refused);
        Assert.False(Life.Together(w, a.Id, b.Id));
    }

    [Fact]
    public void TwoKeptDatesTimeAndRepairBeforeProposing()
    {
        var (w, a, b) = Lane();
        Life.Couple(w, a, b, "partners");
        var pair = Life.BondOf(w, a.Id, b.Id)!;
        pair.PartnersSince = Life.Now(w);
        Assert.Contains(SocialOffers.SocialMenuOf(w, a, b).Offers, o => o.Id == "propose");
        Assert.Equal("Two dates first.", new OfferPreview(w, a, b).Refusal("propose"));
        Assert.False(SocialStories.ReadyToPropose(w, a, b));
        pair.KeptDates = 2;
        Assert.Null(new OfferPreview(w, a, b).Refusal("propose"));
        Assert.True(SocialStories.ReadyToPropose(w, a, b));
        a.Role = "resident";
        Assert.False(SocialStories.ReadyToPropose(w, a, b));
        w.Clock.Day += 10;
        a.Life!.Traits = new() { "anxious" };
        Assert.False(SocialStories.ReadyToPropose(w, a, b));
        a.Life.Traits = new() { "romantic" };
        Assert.True(SocialStories.ReadyToPropose(w, a, b));
        Life.Remember(w, b, "broken_promise", "Never came", a.Id, -0.6, 55);
        Assert.False(SocialStories.ReadyToPropose(w, a, b));
        w.Clock.Day += 7;
        Assert.True(SocialStories.ReadyToPropose(w, a, b));
        pair.KeptDates = 1;
        Assert.True(SocialOffers.PerformSocial(w, a, b, "propose").Refused);
    }

    [Fact]
    public void IdenticalFavoursDiminishAcrossSaves()
    {
        var (w, a, b) = Lane();
        SocialModel.Feelings(w, b.Id, a.Id).Trust = 30;
        for (var day = 0; day < 10; day++)
        {
            Assert.False(SocialOffers.PerformSocial(w, a, b, "favour").Refused);
            w.Clock.Day++;
            w = SaveFormat.LoadWorld(SaveFormat.SaveWorld(w, "fixed"));
            a = w.Agents.Single(p => p.Id == a.Id);
            b = w.Agents.Single(p => p.Id == b.Id);
        }
        Assert.InRange(SocialModel.Feelings(w, b.Id, a.Id).Trust, 37, 46);
    }

    [Theory]
    [InlineData("favour")]
    [InlineData("tell_secret")]
    [InlineData("plan_date")]
    public void APersonalNoStingsAndGivesThePairSpace(string offer)
    {
        var (w, a, b) = Lane();
        Life.Couple(w, a, b, "dating");
        var row = SocialModel.Feelings(w, b.Id, a.Id);
        row.Attraction = row.Trust = 0;
        Assert.True(SocialOffers.PerformSocial(w, a, b, offer).Refused);
        Assert.Contains(a.Memory, m => m.Kind?.EndsWith("_refused") == true);
        Assert.Contains(a.Life!.Moodlets, m => m.Value < 0);
        Assert.True(Life.BondOf(w, a.Id, b.Id)!.SpaceUntil > Life.Now(w));
    }

    [Theory]
    [InlineData("invite")]
    [InlineData("favour")]
    [InlineData("fond")]
    [InlineData("plan_date")]
    public void AnInvitationNeedsAnAnswerAndCanBeResumed(string kind)
    {
        var (w, me, other) = Lane();
        var row = SocialModel.Feelings(w, other.Id, me.Id);
        row.Friendship = kind == "invite" ? 27 : 70;
        row.Attraction = kind == "fond" ? 40 : kind == "plan_date" ? 70 : 0;
        other.Needs.Purpose = 30;
        Live.Tick(w);
        var ask = SocialStories.Pending(w)!;
        Assert.Equal(kind, ask.Kind);
        Assert.Null(Life.BondOf(w, me.Id, other.Id)?.MeetingId);
        var saved = SaveFormat.SaveWorld(w, "fixed");
        var before = row.Resentment;
        w.Clock.Minute += 46;
        Live.Tick(w);
        Assert.Null(SocialStories.Pending(w));
        Assert.False(SocialStories.Reply(w, ask.Until, true));
        Assert.Equal(before, row.Resentment);
        w = SaveFormat.LoadWorld(saved);
        Assert.Equal(ask, SocialStories.Pending(w));
        Assert.True(SocialStories.Reply(w, ask.Until, true));
        Assert.Null(SocialStories.Pending(w));
        var pair = Life.BondOf(w, me.Id, other.Id)!;
        if (kind is "invite" or "plan_date") Assert.NotNull(pair.MeetingId);
        if (kind == "fond") Assert.Equal("flirting", pair.Romance);
        if (kind == "favour") Assert.Contains(w.Agents[0].Memory, m => m.Kind == "favour");
    }

    [Fact]
    public void BothPartnersLeaveOptionalActivitiesBeforeTheCeremonyEvenInSnow()
    {
        var (w, a, b) = Lane();
        a.Role = "resident";
        Life.Couple(w, a, b, "partners");
        var pair = Life.BondOf(w, a.Id, b.Id)!;
        pair.Union = "engaged";
        var day = Enumerable.Range(1, 365).First(i =>
            Weathers.WeatherAt(w.Seed, i, 1080, Seasons.SeasonDaysOf(w)).Kind == "snow");
        var ceremony = Happenings.HostGathering(w, a.Id, "wedding", "Winter wedding", day, 1080, 1260,
            "cinder-green", w.Agents.Select(p => p.Id))!;
        pair.MeetingId = ceremony.Id;
        w.Clock.Day = day;
        w.Clock.Minute = 1020;
        foreach (var p in new[] { a, b })
        {
            p.Action = new Hearth.Core.Sim.Action { Type = "use", Verb = "sit", Clip = "watch", Remaining = 200 };
            Channels.EnsureChannels(p);
        }
        Live.Tick(w);
        Assert.True(ceremony.Covered);
        foreach (var p in new[] { a, b })
        {
            Assert.Null(p.Action);
            Assert.Equal(ceremony.Id, Decisions.ChooseIntent(w, p).EventId);
        }
    }

    [Fact]
    public void UnattendedWeddingWithoutGuestsGetsANewDate()
    {
        var (w, a, b) = Lane();
        a.Role = "resident";
        Life.Couple(w, a, b, "partners");
        var pair = Life.BondOf(w, a.Id, b.Id)!;
        pair.Union = "engaged";
        Assert.False(SocialOffers.PerformSocial(w, a, b, "wedding").Refused);
        var first = Happenings.EventById(w, pair.MeetingId)!;
        first.Came.AddRange(new[] { a.Id, b.Id });
        first.State = "over";
        w.Clock.Day = first.Day;
        Live.Tick(w);
        Assert.Contains(a.Memory, m => m.Kind == "no_guests");
        Assert.DoesNotContain(a.Memory, m => m.Kind == "missed_meeting");
        Assert.InRange(Happenings.EventById(w, pair.MeetingId)!.Day - first.Day, 3, 5);
    }
}

using System.Linq;
using Hearth.Core.Sim;
using Xunit;

namespace Hearth.Core.Tests.Sim;

public class SocialStoriesTests
{
    internal static void Established(World w, Agent a, Agent b)
    {
        Life.SeedBackstory(w, a.Id, new Backstory { Ties = new[] { new BackstoryTie(b.Id, "partners") } });
        var pair = Life.BondOf(w, a.Id, b.Id)!;
        pair.KeptDates = 2;
        pair.PartnersSince = Life.Now(w) - 20 * 1440;
    }

    static (World W, Agent A, Agent B, Agent C, Agent D) Scene()
    {
        var w = Worlds.CreateLane(7);
        Life.Ensure(w);
        var a = w.Agents[0];
        var b = w.Agents.First(p => LifeStages.RomanceFits(w, a, p));
        var others = w.Agents.Where(p => p != a && p != b).ToList();
        var c = others[0];
        var d = others[1];
        foreach (var p in new[] { a, b, c, d })
        {
            Actions.CancelAction(w, p);
            (p.X, p.Z, p.Story) = (10, 0, 0);
            foreach (var q in new[] { a, b, c, d })
            {
                if (p == q) continue;
                SocialModel.Nudge(w, p.Id, q.Id, ("trust", 80), ("friendship", 80), ("closeness", 80), ("attraction", 70));
            }
        }
        d.X = 60;
        return (w, a, b, c, d);
    }

    internal static void Ask(World w, Agent a, Agent b, string id)
    {
        Assert.Contains(SocialOffers.SocialMenuOf(w, a, b).Offers, o => o.Id == id);
        Assert.Null(new OfferPreview(w, a, b).Refusal(id));
        var result = SocialOffers.PerformSocial(w, a, b, id);
        Assert.False(result.Refused, result.Line);
    }

    [Theory]
    [InlineData("tell_secret")]
    [InlineData("favour")]
    [InlineData("plan_date")]
    [InlineData("propose")]
    public void RefusedStoryUsesTheSameRuleInPreview(string id)
    {
        var (w, a, b, _, _) = Scene();
        Established(w, a, b);
        var row = SocialModel.Feelings(w, b.Id, a.Id);
        row.Trust = row.Friendship = row.Attraction = 5;
        var hurt = Life.Remember(w, b, "insult", "An insult", a.Id, -0.75, 70);
        var before = SaveFormat.SaveWorld(w, "fixed");
        var preview = new OfferPreview(w, a, b).Refusal(id);
        Assert.Equal(before, SaveFormat.SaveWorld(w, "fixed"));
        var answer = SocialOffers.PerformSocial(w, a, b, id);
        Assert.True(answer.Refused);
        Assert.Equal(answer.Line, preview);
        var refusal = ReactionHistory.Recent(w, a.Id).First(r => r.Kind == "refuse");
        Assert.Empty(refusal.Causes);
        if (id is "propose" or "plan_date") Assert.NotNull(refusal.Journal);
    }

    [Theory]
    [InlineData("tell_secret")]
    [InlineData("lie")]
    [InlineData("favour")]
    [InlineData("insult")]
    [InlineData("plan_date")]
    [InlineData("propose")]
    [InlineData("wedding")]
    [InlineData("keep_secret")]
    [InlineData("betray_secret")]
    [InlineData("challenge_lie")]
    [InlineData("apology_for")]
    [InlineData("warn")]
    [InlineData("introduce")]
    public void OffersAreWitnessedRetoldAndRememberedInChoices(string verb)
    {
        var (w, a, b, c, d) = Scene();
        var third = w.Agents.First(p => p != a && p != b && p != c && p != d);
        Actions.CancelAction(w, third);
        (third.X, third.Z, third.Story) = (11, 0, 0);
        Established(w, a, b);
        var id = verb;
        var kind = verb;
        switch (verb)
        {
            case "wedding": Ask(w, a, b, "propose"); break;
            case "keep_secret": Ask(w, b, a, "tell_secret"); kind = "kept_secret"; break;
            case "betray_secret":
                SocialModel.Nudge(w, a.Id, third.Id, ("trust", 80));
                Ask(w, third, a, "tell_secret");
                id += ":" + third.Id;
                kind = "betrayed_secret";
                break;
            case "challenge_lie": Ask(w, b, a, "lie"); kind = "caught_lie"; break;
            case "apology_for": Ask(w, a, b, "insult"); id += ":insult"; break;
            case "warn":
                Life.Remember(w, a, "argument", "A row", third.Id, -0.6, 60);
                id += ":" + third.Id;
                break;
            case "introduce":
                SocialModel.Nudge(w, a.Id, third.Id, ("familiarity", 60));
                id += ":" + third.Id;
                break;
        }
        w.Life!.Scenes = null;
        Ask(w, a, b, id);
        var thread = ReactionHistory.Recent(w, a.Id).First(r => r.Kind == kind);
        Assert.Equal(a.Id, thread.ActorId);
        Assert.Equal(b.Id, thread.TargetId);
        if (verb is "keep_secret" or "betray_secret" or "challenge_lie" or "apology_for" or "warn" or "wedding")
        {
            var link = Assert.Single(thread.Causes);
            Assert.False(link.Missing);
            Assert.Equal(verb == "apology_for" ? b.Id : a.Id, link.HolderId);
        }
        if (verb == "propose") Assert.NotNull(thread.Journal);
        Reactions.Tick(w);
        var seen = Assert.Single(c.Memory, m => m.Kind == kind);
        Assert.NotNull(seen.About);
        Assert.DoesNotContain(d.Memory, m => m.Kind == kind);
        var bystander = verb is "plan_date" or "propose" or "wedding";
        if (!bystander) Assert.NotNull(Topics.GossipMemory(w, c, new[] { c.Id, d.Id }));
        var before = Life.SeekBias(w, d, seen.About!);
        (d.X, d.Z) = (c.X + 1, c.Z);
        Chatter.Apply(w, c, d, new("gossip", "Pass it on", 1, seen.About, seen.Id), "lands", true);
        var heard = Assert.Single(d.Memory, m => m.From == seen.Id);
        Assert.Equal(kind, heard.Told);
        if (bystander)
        {
            Assert.Equal(0, seen.Slant);
            Assert.Equal(0, heard.Slant);
            Assert.Equal(before, Life.SeekBias(w, d, seen.About!));
            return;
        }
        Assert.NotEqual(before, Life.SeekBias(w, d, seen.About!));
        var seek = new Intent { Type = "seek", PartnerId = seen.About };
        Assert.Contains(heard.Text, Autonomy.Explain(w, d, seek, 60, 10, 0, 0, 0, 0));
        if (verb is "keep_secret" or "betray_secret" or "challenge_lie" or "apology_for")
            Assert.True(SocialOffers.PerformSocial(w, a, b, id).Refused);
        if (verb == "warn") Assert.True(SocialStories.Pull(b, third.Id) < 0);
        if (verb == "introduce") Assert.True(SocialStories.Pull(third, b.Id) > 0);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void InvitationsSurviveReloadAndOnlyResolveWithTheRightPeopleOnTheGreen(bool wedding)
    {
        var (w, a, b, c, _) = Scene();
        Established(w, a, b);
        if (wedding) Ask(w, a, b, "propose");
        Ask(w, a, b, wedding ? "wedding" : "plan_date");
        w = SaveFormat.LoadWorld(SaveFormat.SaveWorld(w, "2026-01-01T00:00:00.000Z"));
        a = w.Agents.Single(p => p.Id == a.Id);
        b = w.Agents.Single(p => p.Id == b.Id);
        c = w.Agents.Single(p => p.Id == c.Id);
        var bond = Life.BondOf(w, a.Id, b.Id)!;
        var item = Happenings.EventById(w, bond.MeetingId)!;
        Assert.Equal("cinder-green", item.Venue);
        Assert.Contains(b.Id, item.Invited!);
        w.Clock.Day = item.Day;
        w.Clock.Minute = item.Start;
        Happenings.Advance(w);
        var choice = Decisions.ChooseIntent(w, a);
        Assert.True(item.Id == choice.EventId, $"{choice.Type}: {a.Life!.Why}");
        Assert.Contains(item.Title, a.Life!.Why);
        (a.X, a.Z) = (item.X, item.Z);
        Live.Tick(w);
        Assert.NotNull(bond.MeetingId);
        (b.X, b.Z) = (item.X + 1, item.Z);
        Live.Tick(w);
        if (wedding)
        {
            Assert.Equal("engaged", bond.Union);
            (c.X, c.Z) = (item.X, item.Z + 1);
            Live.Tick(w);
            Assert.Equal("engaged", bond.Union);
            var lines = new System.Collections.Generic.List<string>();
            foreach (var minute in new[] { 2, 4, 6 })
            {
                w.Clock.Minute = item.Start + minute;
                Live.Tick(w);
                var speaker = minute == 6 ? c : w.Agents.Single(p => p.Id == (minute == 2 ? bond.A : bond.B));
                lines.Add(Moments.View(w, speaker)!.Value.Line);
                Assert.NotNull(speaker.Life!.React);
            }
            Assert.Equal(3, lines.Distinct().Count());
            Assert.Equal("Married", Life.PairLabel(w, a.Id, b.Id));
            Assert.Contains(c.Memory, m => m.Kind == "married");
            Assert.Contains(c.Id, item.Came);
        }
        Assert.Null(bond.MeetingId);
        Assert.Contains(a.Memory, m => m.Kind == (wedding ? "married" : "date_kept"));
    }

    [Fact]
    public void MovingInRetiresTheEmptyHouseholdsMealBudgetBeforeSaving()
    {
        var w = Worlds.CreateLane();
        Life.Ensure(w);
        var home = w.Households.First(h => h.Id != "ash" && h.MemberIds.Count == 1);
        var person = w.Agents.Single(p => p.Id == home.MemberIds[0]);
        Upkeep.SetTable(w, home.Id, "fine");
        Life.Relocate(w, person, "ash");
        Assert.DoesNotContain(home, w.Households);
        Assert.Equal("plain", Upkeep.TableOf(w, home.Id));
    }

    [Fact]
    public void FullAutonomyCarriesAnAcceptedWeddingThroughToTheVows()
    {
        var w = Worlds.CreateLane(7);
        Life.Ensure(w);
        var a = w.Agents[0];
        var b = w.Agents.First(p => LifeStages.RomanceFits(w, a, p));
        Actions.CancelAction(w, b);
        (b.X, b.Z, b.Story) = (a.X + 0.8, a.Z, a.Story);
        Established(w, a, b);
        Ask(w, a, b, "propose");
        Ask(w, a, b, "wedding");
        var bond = Life.BondOf(w, a.Id, b.Id)!;
        var item = Happenings.EventById(w, bond.MeetingId)!;
        Assert.InRange(item.Day - w.Clock.Day, 3, 5);
        w.Clock.TimeScale = 9;
        SimLoop.Simulate(w, (item.StartsAt - Life.Now(w) + 15) / w.Clock.TimeScale);
        Assert.True(bond.Union == "married", $"Guests: {string.Join(',', item.Came)}; {a.Life!.Why}; {b.Life!.Why}");
        Assert.True(item.Most >= 3);
    }

    [Fact]
    public void SpamCannotFarmTrustOrPushOutAWedding()
    {
        var (w, a, b, _, _) = Scene();
        var row = SocialModel.Feelings(w, b.Id, a.Id);
        row.Trust = 57;
        var wedding = Life.Remember(w, b, "married", "Our wedding on the Green", a.Id, 0.9, 65);
        foreach (var id in new[] { "lie", "tell_secret", "favour" })
        {
            var before = row.Trust;
            Ask(w, a, b, id);
            Assert.InRange(row.Trust - before, 0, id == "lie" ? 0 : 8);
            var after = row.Trust;
            for (var i = 1; i < 20; i++) Assert.True(SocialOffers.PerformSocial(w, a, b, id).Refused);
            Assert.Equal(after, row.Trust);
        }
        Ask(w, b, a, "challenge_lie");
        var trust = row.Trust;
        w.Clock.Day++;
        Assert.True(SocialOffers.PerformSocial(w, a, b, "lie").Refused);
        Assert.Equal(trust, row.Trust);
        for (int i = 0; i < 21; i++)
        {
            w.Clock.Day++;
            Ask(w, a, b, "favour");
            var favours = b.Memory.Where(m => m.Kind == "favour").ToList();
            Assert.Single(favours, m => m.Day == w.Clock.Day);
            Assert.Equal(favours.Count, favours.DistinctBy(m => m.Id).Count());
            Assert.Equal(favours.Count, favours.DistinctBy(m => m.Day).Count());
            Life.Remember(w, b, "good_talk", "Some everyday news", a.Id, 0.5, 80);
        }
        Assert.Contains(wedding, b.Memory);
    }

    [Fact]
    public void TheSecretOwnerOnlyLearnsThroughSightOrARealTeller()
    {
        var (w, a, b, c, d) = Scene();
        Ask(w, c, a, "tell_secret");
        c.X = 60;
        var before = SocialModel.Feelings(w, c.Id, a.Id).Trust;
        Ask(w, a, b, "betray_secret:" + c.Id);
        Reactions.Tick(w);
        Assert.DoesNotContain(c.Memory, m => m.Kind == "betrayed_secret");
        Assert.Equal(before, SocialModel.Feelings(w, c.Id, a.Id).Trust);
        Assert.True(SocialOffers.PerformSocial(w, a, d, "insult").Refused);
        var told = b.Memory.Single(m => m.Kind == "betrayed_secret");
        (b.X, c.X) = (60, 61);
        Chatter.Apply(w, b, c, new("gossip", "Pass it on", 1, a.Id, told.Id), "lands", true);
        Assert.True(SocialModel.Feelings(w, c.Id, a.Id).Trust < before);
        a.X = 60;
        Assert.True(SocialOffers.PerformSocial(w, a, c, "favour").Refused);
        Life.Remember(w, c, "favour", "They helped once", a.Id, 0.6, 70);
        Assert.True(SocialStories.Pull(c, a.Id) < 0);
        Assert.Equal("betrayed_secret", SocialStories.Reason(c, a.Id)?.Kind);
    }

    [Fact]
    public void APartnerOrSomeoneAlreadyIntroducedIsNotANewAcquaintance()
    {
        var (w, a, b, _, _) = Scene();
        var c = w.Agents.First(p => p.Id == "hugo");
        (c.X, c.Z) = (a.X + 1, a.Z);
        SocialModel.Nudge(w, a.Id, c.Id, ("familiarity", 60));
        SocialModel.Feelings(w, b.Id, c.Id).Familiarity = 0;
        Ask(w, a, b, "introduce:" + c.Id);
        var friendship = SocialModel.Feelings(w, b.Id, c.Id).Friendship;
        w.Clock.Day++;
        Assert.True(SocialOffers.PerformSocial(w, a, b, "introduce:" + c.Id).Refused);
        Assert.Equal(friendship, SocialModel.Feelings(w, b.Id, c.Id).Friendship);
        Life.Couple(w, a, b, "partners");
        SocialModel.Feelings(w, a.Id, b.Id).Familiarity = 0;
        Assert.True(SocialOffers.PerformSocial(w, c, a, "introduce:" + b.Id).Refused);
    }

    [Fact]
    public void RefusalAndBeingLeftAtTheAltarAreRemembered()
    {
        var (w, a, b, _, _) = Scene();
        Established(w, a, b);
        SocialModel.Feelings(w, b.Id, a.Id).Trust = 5;
        for (int n = 0; n < 5; n++) Assert.True(SocialOffers.PerformSocial(w, a, b, "propose").Refused);
        Assert.Single(a.Memory, m => m.Kind == "proposal_refused");
        w.Clock.Day++;
        SocialModel.Feelings(w, b.Id, a.Id).Trust = 85;
        Ask(w, a, b, "propose");
        Ask(w, a, b, "wedding");
        var meeting = Happenings.EventById(w, Life.BondOf(w, a.Id, b.Id)!.MeetingId)!;
        meeting.Came.Add(a.Id);
        meeting.State = "over";
        Live.Tick(w);
        Assert.True(a.Memory.Single(m => m.Kind == "missed_meeting").Slant <
            b.Memory.Single(m => m.Kind == "missed_meeting").Slant);
        Assert.Contains(a.Life!.Moodlets, m => m.Id == "stood-up");
    }

    [Fact]
    public void LosingTheInvitedPartnerCancelsTheWedding()
    {
        var (w, a, b, _, _) = Scene();
        Established(w, a, b);
        Ask(w, a, b, "propose");
        Ask(w, a, b, "wedding");
        var meeting = Happenings.EventById(w, Life.BondOf(w, a.Id, b.Id)!.MeetingId)!;
        Passing.Die(w, b);
        Assert.Equal("off", meeting.State);
    }

    [Fact]
    public void UnderageAndForgedCommandsDoNothing()
    {
        var (w, a, b, _, _) = Scene();
        a.AgeYears = 16;
        foreach (var id in new[] { "propose", "plan_date", "wedding", "introduce:missing", "warn:missing", "betray_secret:missing", "apology_for:insult" })
        {
            Assert.DoesNotContain(SocialOffers.SocialMenuOf(w, a, b).Offers, o => o.Id == id);
            Assert.True(SocialOffers.PerformSocial(w, a, b, id).Refused);
        }
        Assert.DoesNotContain(a.Memory, m => SocialStories.Known(m.Kind));
    }

    [Fact]
    public void AttractionAloneDoesNotBlameASlight()
    {
        var (w, a, b, _, _) = Scene();
        Life.SeedBackstory(w, a.Id, new Backstory { Ties = new[] { new BackstoryTie(b.Id, "partners") } });
        var row = SocialModel.Feelings(w, b.Id, a.Id);
        row.Friendship = 80;
        row.Attraction = 5;
        Life.Remember(w, b, "offended", "A slight", a.Id, -0.15, 20);
        Assert.True(SocialOffers.PerformSocial(w, a, b, "plan_date").Refused);
        Assert.Empty(ReactionHistory.Recent(w, a.Id).First().Causes);
    }

    [Fact]
    public void TheOneWhoBetrayedNeverBlamesTheirOwnMemoryForRefusingAFavour()
    {
        var (w, a, b, _, _) = Scene();
        Life.Remember(w, a, "betrayed_secret", "b told my secret", b.Id, -0.8, 80);
        Life.Remember(w, b, "insult", "an old slight", a.Id, -0.3, 40);
        var reply = SocialOffers.AnswerOffer(w, a, b, "favour");
        Assert.Equal("accept", reply.Kind);
        Assert.False(reply.FromBond);
        Life.Remember(w, b, "betrayed_secret", "a told my secret", a.Id, -0.8, 80);
        Assert.True(SocialOffers.AnswerOffer(w, a, b, "favour").FromBond);
    }

    [Fact]
    public void ADateRefusedForLackOfAttractionIsNotBlamedOnTheBondAndCannotBeAskedAgainToday()
    {
        var (w, a, b, _, _) = Scene();
        Life.SeedBackstory(w, a.Id, new Backstory { Ties = new[] { new BackstoryTie(b.Id, "partners") } });
        SocialModel.Feelings(w, b.Id, a.Id).Attraction = 5;
        var reply = SocialOffers.AnswerOffer(w, a, b, "plan_date");
        Assert.Equal("refuse", reply.Kind);
        Assert.False(reply.FromBond);
        Assert.True(SocialOffers.PerformSocial(w, a, b, "plan_date").Refused);
        Assert.DoesNotContain(SocialOffers.SocialMenuOf(w, a, b).Offers, o => o.Id == "plan_date");
    }

    [Theory]
    [InlineData("insult", "unreliable")]
    [InlineData("insult", "dressed")]
    [InlineData("insult", "a bore")]
    [InlineData("insult", "talking over everyone")]
    [InlineData("insult", "conceited")]
    [InlineData("missed_meeting", "left Mira East waiting")]
    [InlineData("betrayed_secret", "told Mira")]
    [InlineData("caught_lie", "caught Mira West lying")]
    public void SameFirstNameDoesNotReverseOrCrashAStory(string kind, string words)
    {
        var (w, a, b, c, _) = Scene();
        a.Name = "Mira West";
        b.Name = "Mira East";
        a.Life!.Traits = new();
        switch (kind)
        {
            case "insult":
                if (words == "unreliable") Life.Remember(w, a, "broken_promise", "No show", b.Id, -0.6, 60);
                else if (words == "dressed") a.Life.Traits.Add("vain");
                else if (words == "a bore") a.Life.Traits.Add("hot-headed");
                else w.Clock.Day = Enumerable.Range(1, 100).First(day =>
                    (Life.Hash(w, a.Id, "insult:" + b.Id, day) < 0.5) == (words == "talking over everyone"));
                Ask(w, a, b, "insult");
                break;
            case "missed_meeting":
                Established(w, a, b);
                Ask(w, a, b, "plan_date");
                var meeting = Happenings.EventById(w, Life.BondOf(w, a.Id, b.Id)!.MeetingId)!;
                meeting.Came.Add(b.Id);
                meeting.State = "over";
                SocialStories.Meetings(w);
                break;
            case "betrayed_secret":
                Ask(w, c, a, "tell_secret");
                Ask(w, a, b, "betray_secret:" + c.Id);
                break;
            case "caught_lie":
                Ask(w, a, b, "lie");
                Ask(w, b, a, "challenge_lie");
                break;
        }
        var received = Assert.Single(b.Memory, m => m.Kind == kind);
        Assert.Contains(words, received.Text);
        Assert.Equal(a.Id, received.Participants![0]);
        Assert.Equal(b.Id, received.Participants[1]);
        Assert.True(Life.Settles(received));
    }

    [Fact]
    public void ReceivingTheSameStoryRefreshesItsOriginalId()
    {
        var (w, a, b, _, _) = Scene();
        a.Life!.Traits = new() { "vain" };
        var old = Life.Remember(w, b, "insult", $"{Life.First(a)} mocked how {Life.First(b)} dressed",
            a.Id, -0.75, 40, participants: new() { a.Id, b.Id });
        w.Clock.Minute += 5;
        Ask(w, a, b, "insult");
        Assert.Same(old, Assert.Single(b.Memory, m => m.Kind == "insult"));
        Assert.Equal(w.Clock.Minute, old.Minute);
    }

    [Theory]
    [InlineData("Ann", "Ann West", "Ann East", false)]
    [InlineData("Mary Ann", "Mary Ann", "Ann East", true)]
    public void LegacyOwnerMustMatchUnambiguously(string owner, string first, string second, bool known)
    {
        var (w, a, b, c, d) = Scene();
        a.Name = first;
        b.Name = second;
        c.Memory.Add(new Memory { Id = "legacy", Kind = "betrayed_secret", About = d.Id,
            Participants = new() { c.Id, d.Id, b.Id }, Day = 1, Text = $"Saw: A told B a secret belonging to {owner}" });
        var loaded = LegacyStoryTests.LoadUnversioned(w);
        Memory Story(World world) => world.Agents.Single(x => x.Id == c.Id).Memory.Single(m => m.Id == "legacy");
        Assert.Equal(known ? a.Id : null, SocialStories.Parties(Story(loaded))?.Hurt);
        var saved = SaveFormat.SaveWorld(loaded, "fixed");
        var again = SaveFormat.LoadWorld(saved);
        Assert.Equal(saved, SaveFormat.SaveWorld(again, "fixed"));
    }

    [Fact]
    public void DuplicateActorNamesLeaveLegacyHurtUnattributed()
    {
        var (w, a, b, c, _) = Scene();
        a.Name = "Mira West";
        c.Name = "Mira East";
        b.Name = "Tess Lake";
        b.Memory.Add(new Memory { Id = "legacy", Kind = "insult", About = a.Id, Day = 1, Text = "Mira called Tess a bore" });
        var loaded = LegacyStoryTests.LoadUnversioned(w);
        Assert.Null(SocialStories.Parties(loaded.Agents.Single(x => x.Id == b.Id).Memory.Single(m => m.Id == "legacy")));
    }

    [Theory]
    [InlineData("Ann East")]
    [InlineData("Ann West")]
    public void SameDayNamesakeLeaksStaySeparateAcrossSave(string secondName)
    {
        var (initial, a, b, c, d) = Scene();
        // Normalize unrelated creator defaults before staging the new events.
        var w = SaveFormat.LoadWorld(SaveFormat.SaveWorld(initial, "fixed"));
        Agent Loaded(Agent person) => w.Agents.Single(x => x.Id == person.Id);
        var (actor, first, second, viewer) = (Loaded(a), Loaded(b), Loaded(c), Loaded(d));
        first.Name = "Ann West";
        second.Name = secondName;
        Ask(w, first, actor, "tell_secret");
        Ask(w, second, actor, "tell_secret");
        second.X = 60;
        viewer.X = 11;
        Ask(w, actor, first, "betray_secret:" + second.Id);
        SocialStories.Witness(w, viewer, actor, first, "betrayed_secret");
        (first.X, second.X) = (60, 10);
        w.Clock.Minute += 10;
        Ask(w, actor, second, "betray_secret:" + first.Id);
        SocialStories.Witness(w, viewer, actor, second, "betrayed_secret");
        var witnessed = viewer.Memory.Where(m => m.Kind == "betrayed_secret").ToArray();
        Assert.Equal(2, witnessed.Length);
        Assert.NotEqual(witnessed[0].StoryId, witnessed[1].StoryId);
        if (secondName != first.Name) Assert.Contains("Ann West", witnessed[0].Text);
        first.X = 10;
        foreach (var (from, to) in new[] { (first, second), (second, first) })
        {
            var fact = from.Memory.Single(m => m.Kind == "betrayed_secret" && m.Participants?.Count == 3);
            Chatter.Apply(w, from, to, new("gossip", "Gossip", 1, actor.Id, fact.Id), "lands", true);
            Assert.Single(to.Memory, m => m.Kind == "betrayed_secret" && m.From == fact.Id);
        }
        var saved = SaveFormat.SaveWorld(w, "fixed");
        var loaded = SaveFormat.LoadWorld(saved);
        Assert.Equal(saved, SaveFormat.SaveWorld(loaded, "fixed"));
        Assert.DoesNotContain(SocialOffers.SocialMenuOf(loaded, loaded.Agents.Single(p => p.Id == actor.Id),
            loaded.Agents.Single(p => p.Id == viewer.Id)).Offers, o => o.Id.StartsWith("betray_secret:"));
    }
}

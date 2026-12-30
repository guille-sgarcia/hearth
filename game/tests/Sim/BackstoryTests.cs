using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Creator;
using Hearth.Core.Sim;
using Xunit;
using Xunit.Abstractions;

namespace Hearth.Core.Tests.Sim;

/// <summary>The Story tab's backstories: seeded as life data, they set people's courses from the first minute.</summary>
public class BackstoryTests
{
    readonly ITestOutputHelper output;

    public BackstoryTests(ITestOutputHelper output) => this.output = output;

    static Agent P(World w, string id) => w.Agents.First((item) => item.Id == id);

    static World Lane(double seed)
    {
        var w = Worlds.CreateWorld(seed);
        foreach (var agent in w.Agents) agent.Role = "resident";
        Life.Ensure(w);
        return w;
    }

    /// <summary>Two grown residents of different homes who are not kin.</summary>
    static (string A, string B) Pair(World w)
    {
        var grown = w.Agents.Where((a) => !LifeStages.Young(LifeStages.StageOf(a)) && a.HouseholdId != "").ToList();
        foreach (var a in grown)
        {
            foreach (var b in grown)
            {
                if (string.CompareOrdinal(a.Id, b.Id) >= 0 || a.HouseholdId == b.HouseholdId || SocialModel.IsKin(w, a.Id, b.Id)) continue;
                if (LifeStages.RomanceFits(w, a, b)) return (a.Id, b.Id);
            }
        }
        throw new InvalidOperationException("no pair");
    }

    /// <summary>How hard a resident is drawn to go and find another (the seek option's social terms in Decisions).</summary>
    static double Pull(World w, string a, string b)
    {
        var affinity = Hearth.Core.Sim.Relationships.AffinityBetween(w, a, b);
        return Life.SeekBias(w, P(w, a), b) + SocialDay.SeekBias(w, a, b) + affinity * 0.35 + (affinity >= 55 ? 22 : 0);
    }

    static Backstory Tie(string with, string kind) => Backstory.EMPTY.WithTie(with, kind);

    /// <summary>
    /// A lonely, otherwise contented resident with the other standing close by, asked what to do at
    /// four times of day on thirty lanes: how often they go to find the other, with this tie between them.
    /// </summary>
    static (int Sought, int Asked) Seeks(string kind, bool reverse = false)
    {
        int sought = 0, asked = 0;
        foreach (var seed in Enumerable.Range(1, 30))
        {
            var w = Worlds.CreateWorld(seed);
            foreach (var agent in w.Agents)
            {
                agent.Role = "resident";
                agent.Action = null;
                agent.Channels = null;
                agent.Queue = new List<QueuedUse>();
                agent.SocialCooldown = 0;
            }
            foreach (var obj in w.Objects) obj.OccupantId = null;
            w.Society.Groups.Clear();
            Life.Ensure(w);
            var (a, b) = Pair(w);
            if (kind != "") Life.SeedBackstory(w, a, Tie(b, kind));
            if (reverse) (a, b) = (b, a);
            var me = P(w, a);
            me.NeedSet = "wellbeing";
            me.Needs.Hunger = me.Needs.Energy = me.Needs.Purpose = 90;
            me.Needs.Social = 15;
            me.Motives = new Motives { Fun = 90, Hygiene = 90, Comfort = 90 };
            P(w, b).X = me.X + 1.5;
            P(w, b).Z = me.Z;
            foreach (var hour in new[] { 10.0, 13, 17, 19 })
            {
                w.Clock.Minute = hour * 60;
                var intent = Decisions.ChooseIntent(w, me);
                asked++;
                if (intent.Type == "seek" && intent.PartnerId == b) sought++;
            }
        }
        return (sought, asked);
    }

    [Fact]
    public void SeededTiesSetFeelingsBondAndMemoriesOnBothSides()
    {
        var w = Lane(4);
        var (a, b) = Pair(w);
        Life.SeedBackstory(w, a, Tie(b, "old_friends"));
        var mine = SocialModel.Feelings(w, a, b);
        var theirs = SocialModel.Feelings(w, b, a);
        Assert.InRange(mine.Friendship, 71, 73);
        Assert.InRange(theirs.Friendship, 71, 73);
        Assert.Equal("good_friend", Life.BondOf(w, a, b)!.Stage);
        Assert.True(Hearth.Core.Sim.Relationships.AffinityBetween(w, a, b) >= 55);
        Assert.Contains(P(w, a).Memory, (m) => m.Kind == "friends" && m.About == b && m.Text.StartsWith("Known "));
        Assert.Contains(P(w, b).Memory, (m) => m.Kind == "friends" && m.About == a);
        // The stage holds when the bonds are next weighed.
        Life.Tick(w, 1);
        SimLoop.Simulate(w, 30);
        Assert.Equal("good_friend", Life.BondOf(w, a, b)!.Stage);
    }

    [Fact]
    public void SeededExesAvoidEachOther()
    {
        var w = Lane(4);
        var (a, b) = Pair(w);
        var neutral = Pull(w, a, b);
        Life.SeedBackstory(w, a, Tie(b, "exes"));
        Assert.Equal("ex", Life.RomanceOf(w, a, b));
        var after = Pull(w, a, b);
        output.WriteLine($"seek bias {neutral:0.0} -> {after:0.0}");
        Assert.True(after < neutral - 8, $"{after} vs {neutral}");
        Assert.True(Hearth.Core.Sim.Relationships.AffinityBetween(w, a, b) < 0);

        // Lonely and with the ex right there, they go looking for someone else; and so does the ex.
        var control = Seeks("");
        var exes = Seeks("exes");
        var back = Seeks("exes", reverse: true);
        output.WriteLine($"sought: no past {control.Sought}/{control.Asked}, exes {exes.Sought}, the ex back {back.Sought}");
        Assert.True(control.Sought > 0);
        Assert.True(exes.Sought < control.Sought / 4.0, $"exes {exes.Sought} vs {control.Sought}");
        Assert.True(back.Sought < control.Sought / 4.0, $"back {back.Sought} vs {control.Sought}");
    }

    [Fact]
    public void SeededOldFriendsSeekEachOtherOut()
    {
        var w = Lane(9);
        var (a, b) = Pair(w);
        var neutral = Pull(w, a, b);
        Life.SeedBackstory(w, a, Tie(b, "old_friends"));
        var after = Pull(w, a, b);
        output.WriteLine($"pull {neutral:0.0} -> {after:0.0}");
        Assert.True(after > neutral + 20, $"{after} vs {neutral}");
        // And the other way round: the tie is mutual.
        Assert.True(Pull(w, b, a) > neutral + 20);

        // Lonely, they go to their old friend far more often than to the same neighbour with no past.
        var control = Seeks("");
        var friends = Seeks("old_friends");
        var back = Seeks("old_friends", reverse: true);
        output.WriteLine($"sought: no past {control.Sought}/{control.Asked}, old friends {friends.Sought}, back {back.Sought}");
        Assert.True(friends.Sought > control.Sought * 3, $"friends {friends.Sought} vs {control.Sought}");
        Assert.True(back.Sought > control.Sought * 3, $"back {back.Sought} vs {control.Sought}");
    }

    [Fact]
    public void SeededMemoriesShowAsMoodCauses()
    {
        var w = Lane(4);
        var (a, b) = Pair(w);
        var story = Backstory.EMPTY with
        {
            Memories = new[]
            {
                new BackstoryMemory("kind", $"{Life.NameOf(w, b)} helped me move in", b, 3),
                new BackstoryMemory("lost_job", "Lost my last job", null, 10),
            },
        };
        Life.SeedBackstory(w, a, story);
        var agent = P(w, a);
        var helped = agent.Memory.Single((m) => m.Kind == "kind");
        Assert.Equal(b, helped.About);
        Assert.Equal(Life.STORY_FADE, helped.Fade);
        // Dated in the past.
        Assert.True(helped.Day * 1440 + helped.Minute <= Math.Max(0, Life.Now(w) - 3 * 1440) + 1e-6);
        Moods.Refresh(w, agent);
        Assert.Contains(agent.Life!.Shown, (m) => m.Source == "memory" && m.Label.EndsWith("helped me move in") && m.Value > 0);
        Assert.Contains(agent.Life!.Shown, (m) => m.Source == "memory" && m.Label == "Lost my last job" && m.Value < 0 && m.Emotion == "sad");
        // A warm memory of someone leans the person toward them.
        Assert.True(Life.FeelingAbout(agent, b) > 0);
    }

    [Fact]
    public void TraitsFearsAndAPinnedWantArriveWithThePerson()
    {
        var w = Lane(4);
        var (a, b) = Pair(w);
        var story = Backstory.EMPTY.WithTrait("shy", true).WithTrait("neat", true).WithFear("dark", true).WithFear("mess", true)
            with { Want = "talk", WantTarget = b };
        Life.SeedBackstory(w, a, story);
        var agent = P(w, a);
        Assert.Equal(0.2, agent.Traits.Sociability);
        Assert.Equal(0.85, agent.Traits.Neatness);
        Assert.Equal(new[] { "dark", "mess" }, agent.Life!.Fears);
        var want = agent.Life.Wants.Single((x) => x.Kind == "talk" && x.Target == b);
        Assert.True(want.Pinned);
        Assert.Equal($"Talk to {Life.NameOf(w, b)}", want.Label);
        Assert.True(Life.IntentBias(w, agent, new Intent { Type = "seek", PartnerId = b }) > 14);
    }

    [Fact]
    public void RomanceThatCannotBeIsToldAsFriendshipAndKinIsKept()
    {
        var w = Lane(4);
        var (a, b) = Pair(w);
        Life.SeedBackstory(w, a, Tie(b, "siblings"));
        Assert.True(SocialModel.IsKin(w, a, b, "sibling"));
        Life.SeedBackstory(w, a, Tie(b, "partners"));
        // Kin are never courted: the partners tie becomes an old friendship.
        Assert.Equal("", Life.RomanceOf(w, a, b));
        Assert.InRange(SocialModel.Feelings(w, a, b).Friendship, 71, 73);
    }

    [Fact]
    public void ASecretCrushIsOneSided()
    {
        var w = Lane(4);
        var (a, b) = Pair(w);
        Life.SeedBackstory(w, a, Tie(b, "secret_crush"));
        Assert.Equal(70, SocialModel.Feelings(w, a, b).Attraction);
        Assert.True(SocialModel.Feelings(w, b, a).Attraction < 50);
        Assert.Equal("attracted", Life.RomanceOf(w, a, b));
        Assert.Contains(P(w, a).Memory, (m) => m.Kind == "crush");
        Assert.DoesNotContain(P(w, b).Memory, (m) => m.Kind == "crush" && m.About == a);
    }

    [Fact]
    public void CleaningDropsWhatIsUnknownAndKeepsTheLimits()
    {
        var raw = new Backstory
        {
            Traits = new[] { "shy", "outgoing", "wizard" },
            Fears = new[] { "dark", "alone", "mess", "spiders" },
            Ties = new[] { new BackstoryTie("x", "friends"), new BackstoryTie("x", "rivals"), new BackstoryTie("me", "friends"), new BackstoryTie("y", "pals") },
            Memories = new[] { new BackstoryMemory("kind", "", "x"), new BackstoryMemory("gift", "A", "x"), new BackstoryMemory("argument", "B", "x"), new BackstoryMemory("nope", "C") },
            Want = "talk",
        };
        var clean = Life.CleanBackstory(raw, "me");
        Assert.Equal(new[] { "outgoing" }, clean.Traits);
        Assert.Equal(new[] { "alone", "mess" }, clean.Fears);
        Assert.Equal(new[] { new BackstoryTie("x", "rivals") }, clean.Ties);
        Assert.Equal(2, clean.Memories.Count);
        Assert.Equal("A kindness", clean.Memories[0].Label);
        // A want about someone needs the someone.
        Assert.Null(clean.Want);
    }

    [Fact]
    public void SuggestRollsTheSameStoryForTheSameNeighbourhood()
    {
        var w = Lane(4);
        var people = CreatorDraft.NeighboursOf(w, w.Households[0].Id);
        var self = new StoryPerson("member:3", "Ada", people[0].Family, "", 31, true);
        var a = Life.SuggestBackstory(self, people, 77);
        var b = Life.SuggestBackstory(self, people, 77);
        Assert.Equal(Describe(a), Describe(b));
        Assert.Equal(2, a.Traits.Count);
        Assert.NotEmpty(a.Fears);
        Assert.NotNull(a.Want);
        Assert.NotEmpty(a.Memories);
        // Everyone at home is someone they know.
        foreach (var p in people.Where((p) => p.SameHome)) Assert.NotNull(a.TieWith(p.Id));
        Assert.True(a.Ties.Count > people.Count((p) => p.SameHome));
        var c = Life.SuggestBackstory(self with { First = "Bea" }, people, 77);
        Assert.NotEqual(Describe(a), Describe(c));
        output.WriteLine(Describe(a));
        Assert.Equal(Describe(a), Describe(Life.CleanBackstory(a, self.Id)));
    }

    static string Describe(Backstory s) =>
        $"traits {string.Join(",", s.Traits)}; fears {string.Join(",", s.Fears)}; want {s.Want}:{s.WantTarget}; ties {string.Join(",", s.Ties.Select((t) => $"{t.With}={t.Kind}"))}; " +
        $"memories {string.Join(" | ", s.Memories.Select((m) => $"{m.Kind}:{m.Label}:{m.About}:{m.DaysAgo}"))}";

    [Fact]
    public void CommitSeedsTheStoriesOfNewAndOldMembersOnTheSimsTerms()
    {
        var w = Lane(4);
        var home = w.Households[0];
        var members = CreatorDraft.MembersOf(w, home.Id);
        var neighbour = w.Agents.First((a) => a.HouseholdId != home.Id && !LifeStages.Young(LifeStages.StageOf(a))).Id;
        var fresh = members[0] with { AgentId = null, First = "Hugo", Story = Tie(neighbour, "rivals").WithTie(CreatorDraft.MemberRef(0), "siblings") };
        var firstStory = Tie(CreatorDraft.MemberRef(members.Count), "old_friends") with
        {
            Memories = new[] { new BackstoryMemory("kind", "Hugo helped me move in", CreatorDraft.MemberRef(members.Count), 4) },
        };
        var all = members.Select((m, i) => i == 0 ? m with { Story = firstStory } : m).Append(fresh).ToList();
        var added = CreatorDraft.CommitMembers(w, home.Id, all);
        var hugo = Assert.Single(added);
        var first = members[0].AgentId!;
        Assert.Equal("rivals", Life.FeudOf(w, hugo.Id, neighbour));
        Assert.True(SocialModel.IsKin(w, hugo.Id, first, "sibling"));
        // Stories are seeded in member order: Hugo's (siblings) comes after the first member's (old friends) and has the last word.
        Assert.InRange(SocialModel.Feelings(w, first, hugo.Id).Friendship, 61, 63);
        Assert.Contains(P(w, first).Memory, (m) => m.Text == "Hugo helped me move in" && m.About == hugo.Id);
    }

    [Fact]
    public void AStoryIsAnUndoStepInTheCreator()
    {
        var w = Lane(4);
        var members = CreatorDraft.MembersOf(w, w.Households[0].Id);
        var session = new CreatorSession(members);
        var story = Backstory.EMPTY.WithTrait("playful", true);
        session.Dispatch(new Op.Story(story));
        Assert.Equal("Story", session.UndoLabel());
        Assert.Same(story, session.Draft().Members[0].Story);
        // The same story again is no step.
        session.Dispatch(new Op.Story(Backstory.EMPTY.WithTrait("playful", true)));
        Assert.Equal(1, Undos(session));
        session.Undo();
        Assert.Equal(members[0].Story!.Traits, session.Draft().Members[0].Story!.Traits);
    }

    static int Undos(CreatorSession s)
    {
        var n = 0;
        while (s.CanUndo()) { s.Undo(); n++; }
        for (var i = 0; i < n; i++) s.Redo();
        return n;
    }
}

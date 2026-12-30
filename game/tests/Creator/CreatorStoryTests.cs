using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Creator;
using Hearth.Core.Sim;
using Xunit;
using static Hearth.Core.Creator.Fakes;

namespace Hearth.Core.Tests.Creator;

/// <summary>The creator's Story zone: the viewmodel writes a backstory onto the member on show.</summary>
public class CreatorStoryTests
{
    static readonly List<StoryPerson> LANE = new()
    {
        new("agent-ada", "Ada", "Marsh", "Marsh house", 34, true),
        new("hugo", "Hugo", "Bell", "No. 4", 33, false),
        new("rosa", "Rosa", "Vance", "No. 7", 29, false),
        new("ines", "Ines", "Okafor", "No. 2", 70, false),
    };

    static FakeSession Household()
    {
        var ada = FakeMember("Ada", "Marsh") with { AgentId = "agent-ada" };
        var ben = FakeMember("Ben", "Marsh", "masculine");
        return new FakeSession(new[] { ada, ben });
    }

    static VMContext Ctx(ISession s) => Vm.Ctx(s.Draft().Members) with { Neighbours = LANE };

    static ShellVM Story(ISession s, string tab)
    {
        s.Dispatch(new Op.ViewOp(new ViewPatch { Zone = "story", Tab = tab }));
        return Vm.Of(s, null, Ctx(s));
    }

    static Backstory StoryOf(ISession s, int i = 0) => s.Draft().Members[i].Story ?? Backstory.EMPTY;

    [Fact]
    public void ANewcomerGetsTheirOwnTraitsAndCanEditThemLater()
    {
        var w = Worlds.CreateLane(7);
        Life.Ensure(w);
        var member = CreatorDraft.MemberOf(w.Agents[0]) with { AgentId = null, First = "Uma", Story = null };
        var a = CreatorDraft.AddAgent(w, w.Agents[0].HouseholdId, member)!;
        Assert.InRange(a.Life!.Traits!.Count, 1, 3);
        Assert.NotSame(w.Agents[0].Life, a.Life);
        Assert.Equal(a.Life.Traits, CreatorDraft.MemberOf(a).Story!.Traits);
    }

    [Fact]
    public void ThePickerKeepsThreeNamesIndependentlyOfTheSliders()
    {
        var s = Household();
        var self = Story(s, "self");
        Vm.Run(s, Vm.Find<Section.Segmented>(self, "trait:playfulness").Choose("serious"));
        foreach (var id in new[] { "loner", "bookish", "gossip", "playful" })
        {
            var picker = Vm.Find<Section.Segmented>(Story(s, "self"), "story:traits");
            Assert.Equal(16, picker.Options.Count);
            Vm.Run(s, picker.Choose(id));
        }
        Assert.Equal(new[] { "serious", "bookish", "gossip", "playful" }, StoryOf(s).Traits);
        Assert.Equal(3, Vm.Find<Section.Segmented>(Story(s, "self"), "story:traits").Options.Count(o => o.Selected));
    }

    [Fact]
    public void TheStoryZoneHasThreeTabsAndOffersEveryoneTheyCouldKnow()
    {
        var s = Household();
        var vm = Story(s, "ties");
        Assert.Contains(vm.Zones, (z) => z.Id == "story" && z.Key == "9");
        Assert.Equal(new[] { "self", "ties", "past" }, vm.Tabs.Select((t) => t.Id));
        var picks = vm.Drawer.Sections.OfType<Section.Pick>().ToList();
        // The other member (new, so by draft reference) and the lane; never Ada herself.
        Assert.Equal(new[] { "tie:member:1", "tie:hugo", "tie:rosa", "tie:ines" }, picks.Select((p) => p.Id));
        Assert.Equal("Strangers", picks[0].Options[0].Label);
        // Romance is offered only where it could happen: not with someone decades older.
        var ines = picks.Single((p) => p.Id == "tie:ines");
        Assert.DoesNotContain(ines.Options, (o) => o.Id == "exes");
        Assert.Contains(picks.Single((p) => p.Id == "tie:hugo").Options, (o) => o.Id == "exes");
    }

    [Fact]
    public void ChoosingATieATraitAFearAndAWantWritesTheStory()
    {
        var s = Household();
        var ties = Story(s, "ties");
        Vm.Run(s, Vm.Find<Section.Pick>(ties, "tie:hugo").Choose("exes"));
        Vm.Run(s, Vm.Find<Section.Pick>(Vm.Of(s, null, Ctx(s)), "tie:member:1").Choose("siblings"));
        Assert.Equal("exes", StoryOf(s).TieWith("hugo"));
        Assert.Equal("siblings", StoryOf(s).TieWith("member:1"));
        // Back to strangers drops the tie.
        Vm.Run(s, Vm.Find<Section.Pick>(Vm.Of(s, null, Ctx(s)), "tie:hugo").Choose(""));
        Assert.Null(StoryOf(s).TieWith("hugo"));

        var self = Story(s, "self");
        Vm.Run(s, Vm.Find<Section.Segmented>(self, "trait:sociability").Choose("shy"));
        Vm.Run(s, Vm.Find<Section.Segmented>(Vm.Of(s, null, Ctx(s)), "trait:sociability").Choose("outgoing"));
        Assert.Equal(new[] { "outgoing" }, StoryOf(s).Traits);
        foreach (var fear in new[] { "alone", "dark", "mess" }) Vm.Run(s, Vm.Find<Section.Segmented>(Vm.Of(s, null, Ctx(s)), "story:fears").Choose(fear));
        Assert.Equal(new[] { "dark", "mess" }, StoryOf(s).Fears);
        Vm.Run(s, Vm.Find<Section.Segmented>(Vm.Of(s, null, Ctx(s)), "story:want").Choose("talk"));
        Assert.Equal("talk", StoryOf(s).Want);
        Assert.Equal("member:1", StoryOf(s).WantTarget);
        Vm.Run(s, Vm.Find<Section.Pick>(Vm.Of(s, null, Ctx(s)), "story:want-who").Choose("rosa"));
        Assert.Equal("rosa", StoryOf(s).WantTarget);
        // The other member's story is untouched.
        Assert.Null(s.Draft().Members[1].Story);
    }

    [Fact]
    public void MemoriesAreAddedWordedAndLimited()
    {
        var s = Household();
        var past = Story(s, "past");
        Vm.Run(s, Vm.Find<Section.Buttons>(past, "memory:add").List[0].Act);
        var m = Assert.Single(StoryOf(s).Memories);
        Assert.Equal("kind", m.Kind);
        Assert.Equal("member:1", m.About);
        Assert.Equal("Ben helped me move in", m.Label);
        // Another person: the example words follow.
        Vm.Run(s, Vm.Find<Section.Pick>(Vm.Of(s, null, Ctx(s)), "memory:0:about").Choose("hugo"));
        Assert.Equal("Hugo helped me move in", StoryOf(s).Memories[0].Label);
        // The player's own words stay through a change of kind.
        Vm.Run(s, Vm.Find<Section.Words>(Vm.Of(s, null, Ctx(s)), "memory:0:words").Set("Hugo carried the piano up"));
        Vm.Run(s, Vm.Find<Section.Pick>(Vm.Of(s, null, Ctx(s)), "memory:0:kind").Choose("gift"));
        Assert.Equal(("gift", "Hugo carried the piano up"), (StoryOf(s).Memories[0].Kind, StoryOf(s).Memories[0].Label));
        Vm.Run(s, Vm.Find<Section.Segmented>(Vm.Of(s, null, Ctx(s)), "memory:0:when").Choose("60"));
        Assert.Equal(60, StoryOf(s).Memories[0].DaysAgo);
        Vm.Run(s, Vm.Find<Section.Buttons>(Vm.Of(s, null, Ctx(s)), "memory:add").List[0].Act);
        Assert.Equal(2, StoryOf(s).Memories.Count);
        Assert.DoesNotContain(Vm.Of(s, null, Ctx(s)).Drawer.Sections, (x) => x.Id == "memory:add");
        Vm.Run(s, Vm.Find<Section.Buttons>(Vm.Of(s, null, Ctx(s)), "memory:0:remove").List[0].Act);
        Assert.Single(StoryOf(s).Memories);
    }

    [Fact]
    public void SuggestIsTheSameForTheSameHouseholdAndTheDiceRerollIt()
    {
        var s = Household();
        var vm = Story(s, "self");
        var suggest = Vm.Find<Section.Buttons>(vm, "story:actions").List.Single((b) => b.Id == "suggest").Act;
        Vm.Run(s, suggest);
        var first = StoryOf(s);
        Assert.False(first.IsEmpty);
        Assert.Equal(2, first.Traits.Count);
        Assert.NotNull(first.TieWith("member:1"));
        Assert.All(first.Ties, (t) => Assert.Contains(t.With, new[] { "member:1", "hugo", "rosa", "ines" }));

        var again = Household();
        Story(again, "self");
        Vm.Run(again, Vm.Find<Section.Buttons>(Vm.Of(again, null, Ctx(again)), "story:actions").List.Single((b) => b.Id == "suggest").Act);
        Assert.Equal(Life.CleanBackstory(first), Life.CleanBackstory(StoryOf(again)), new StoryComparer());

        // The drawer's dice roll another story, keeping the traits chosen.
        var shuffled = Vm.Of(s, null, Ctx(s)).Drawer.Shuffle!(7);
        Vm.Run(s, shuffled);
        Assert.Equal(first.Traits, StoryOf(s).Traits);
        // Clear empties it.
        Vm.Run(s, Vm.Find<Section.Buttons>(Vm.Of(s, null, Ctx(s)), "story:actions").List.Single((b) => b.Id == "clear").Act);
        Assert.Null(s.Draft().Members[0].Story);
    }

    [Fact]
    public void WithoutANeighbourhoodTheStoryZoneStillWorks()
    {
        var s = new FakeSession(new[] { FakeMember() });
        s.Dispatch(new Op.ViewOp(new ViewPatch { Zone = "story", Tab = "ties" }));
        var vm = Vm.Of(s);
        Assert.Contains(vm.Drawer.Sections, (x) => x.Id == "story:none");
        s.Dispatch(new Op.ViewOp(new ViewPatch { Tab = "self" }));
        var self = Vm.Of(s);
        // No one to want to talk to: only the wants that need no one.
        Assert.All(Vm.Find<Section.Segmented>(self, "story:want").Options, (o) => Assert.False(Life.WantDef(o.Id)!.Targeted));
        Vm.Run(s, Vm.Find<Section.Buttons>(self, "story:actions").List.Single((b) => b.Id == "suggest").Act);
        Assert.NotEmpty(StoryOf(s).Traits);
    }

    sealed class StoryComparer : IEqualityComparer<Backstory>
    {
        static string Text(Backstory b) => Hearth.Core.Js.JsJson.Stringify(b);
        public bool Equals(Backstory? x, Backstory? y) => x != null && y != null && Text(x) == Text(y);
        public int GetHashCode(Backstory b) => Text(b).GetHashCode();
    }
}

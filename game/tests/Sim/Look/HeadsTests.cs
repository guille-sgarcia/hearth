using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Creator;
using Hearth.Core.Js;
using Hearth.Core.Sim;
using Hearth.Core.Sim.Look;
using Xunit;

namespace Hearth.Tests.Sim.Look;

/// <summary>Whose face each person has: everyone has one, keeps it, and hands it on.</summary>
public class HeadsTests
{
    [Fact]
    public void EveryoneNewHasAFaceOfTheirOwnAndAlwaysTheSame()
    {
        var made = Enumerable.Range(0, 200).Select((i) => Heads.Of($"p{i}", i % 2 == 0 ? "feminine" : "masculine")).ToList();
        Assert.True(made.Distinct().Count() > 170, $"only {made.Distinct().Count()} faces among 200");
        Assert.All(made, (one) => Assert.Equal(Heads.PARTS, Heads.Read(one)!.Length));
        Assert.DoesNotContain(made, Heads.FIRST.Contains);
        Assert.Equal(made[7], Heads.Of("p7", "masculine"));
        Assert.Null(Heads.Read("mira.nobody.nia.f1.f2")); Assert.Null(Heads.Read("mira.nia")); Assert.Null(Heads.Read(null));
    }

    [Fact]
    public void AChildTakesAfterBothParents()
    {
        int own = 0;
        for (var i = 0; i < 100; i++)
        {
            var child = Heads.Read(Heads.Child("mira", "jonah", $"kid{i}", "feminine"))!;
            Assert.Contains(child, (part) => part is "mira" or "jonah");
            if (child.Any((part) => part is not ("mira" or "jonah"))) { own++; Assert.True(child.Count((part) => part is "mira" or "jonah") >= Heads.PARTS - 1); }
            else { Assert.Contains("mira", child); Assert.Contains("jonah", child); }
        }
        Assert.InRange(own, 10, 60);
    }

    [Fact]
    public void AMadePersonKeepsTheirFaceThroughTheCreatorASaveAndAnOldSave()
    {
        var world = Worlds.CreateLane(7);
        var home = world.Households[0].Id;
        var session = new CreatorSession(CreatorDraft.MembersOf(world, home));
        session.Dispatch(new Op.MemberOp("add", null, null));
        session.Dispatch(new Op.Name("Wren", "Ash"));
        string? Face() => session.Draft().Members[(int)session.Draft().View.Member].Look.Person.Head;
        var first = Face(); Assert.NotNull(Heads.Read(first));
        session.Dispatch(new Op.Randomize(new[] { "face" }, 4242, null));
        var second = Face(); Assert.NotNull(Heads.Read(second)); Assert.NotEqual(first, second);
        session.Undo(); Assert.Equal(first, Face()); session.Redo(); Assert.Equal(second, Face());
        session.Dispatch(new Op.Randomize(new[] { "face" }, 99, new[] { "face" }));
        Assert.Equal(second, Face());
        var added = CreatorDraft.CommitMembers(world, home, session.Draft().Members.Select((m) => CreatorDraft.Validated(m)).ToList());
        var wren = Assert.Single(added);
        Assert.Equal(second, wren.Look.Person.Head);
        Assert.Equal(second, wren.Appearance.ToRender()[Heads.KEY]);
        var text = SaveFormat.SaveWorld(world);
        var back = SaveFormat.LoadWorld(text).Agents.First((a) => a.Id == wren.Id);
        Assert.Equal(second, back.Look.Person.Head);
        // From before faces were kept: the same one each time it is opened, and seen in what is drawn.
        var old = text.Replace($",\"head\":\"{second}\"", "");
        Assert.NotEqual(text, old);
        var (one, two) = (SaveFormat.LoadWorld(old).Agents.First((a) => a.Id == wren.Id), SaveFormat.LoadWorld(old).Agents.First((a) => a.Id == wren.Id));
        Assert.NotNull(Heads.Read(one.Look.Person.Head)); Assert.Equal(one.Look.Person.Head, two.Look.Person.Head);
        Assert.Equal(one.Look.Person.Head, one.Appearance.ToRender()[Heads.KEY]);
        // The first residents' is their name's, and their save says nothing of it.
        Assert.All(SaveFormat.LoadWorld(text).Agents.Where((a) => Heads.FIRST.Contains(a.Id) && a.HouseholdId != home), (a) => Assert.Null(a.Look.Person.Head));
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Hearth.Core.Creator;
using Hearth.Core.Js;
using Hearth.Core.Sim;
using Hearth.Core.Sim.Look;
using Xunit;
using static Hearth.Core.Creator.Fakes;

namespace Hearth.Core.Tests.Creator;

/// <summary>test/creator-session.test.ts.</summary>
public class CreatorSessionTests
{
    static Wearing At(string occasion, string outfit) => new() { Occasion = occasion, Outfit = outfit };

    static void ExpectValid(Draft d)
    {
        Assert.NotEmpty(d.Members);
        Assert.InRange(d.View.Member, 0, d.Members.Count - 1);
        var m = d.Members[(int)d.View.Member];
        Assert.Contains(m.Look.Outfits[d.View.Occasion], (o) => o.Id == d.View.Outfit);
        foreach (var member in d.Members)
        {
            Assert.Equal(2, member.Look.V);
            foreach (var key in ShapeKeys.SHAPE_KEYS) Assert.InRange(member.Look.Person.Shape[key], 0, 1);
            foreach (var o in LookSlots.OCCASIONS) Assert.NotEmpty(member.Look.Outfits[o]);
        }
    }

    static OrderedMap<double> Patch(params (string, double)[] kv)
    {
        var map = new OrderedMap<double>();
        foreach (var (k, v) in kv) map[k] = v;
        return map;
    }

    static readonly Op[] OPS =
    {
        Ops.Shape("weight", 1.7),
        new Op.Edit(new LookEdit.Shapes(Patch(("jaw", 0.2), ("chin", 0.9)), "face")),
        new Op.Edit(new LookEdit.Skin(Tone: "#6f432b")),
        new Op.Edit(new LookEdit.Eyes(Iris: "#3f7f6a")),
        new Op.Edit(new LookEdit.Hair(null, new Pick { Id = "hair.bob" })),
        new Op.Edit(new LookEdit.HairColor(Base: "#c9416b")),
        new Op.Edit(new LookEdit.Wear(At("everyday", "everyday-1"), "top", new Pick { Id = "top.hoodie" })),
        new Op.Edit(new LookEdit.Colour(new SlotAddress("top", At("everyday", "everyday-1")), "primary", "#2c3e6b")),
        new Op.Edit(new LookEdit.OutfitAdd("party", "copy", () => 0.5, "party-1")),
        Ops.View(occasion: "party", outfit: "party-2"),
        new Op.Edit(new LookEdit.OutfitRemove("party", "party-2")),
        new Op.Randomize(new[] { "body", "face", "hair" }, 42),
        new Op.MemberOp("add"),
        new Op.Name("Pell", "Marsh"),
        new Op.MemberOp("duplicate", 0),
        new Op.MemberOp("remove"),
        Ops.View(member: 0, zone: "face", tab: "eyes"),
    };

    static CreatorSession Two(int? focus = null) => new(new[] { FakeMember(), FakeMember("Ben", "Marsh", "masculine") }, focus);

    [Fact]
    public void EachOpGivesAValidDraft()
    {
        var s = Two();
        ExpectValid(s.Draft());
        foreach (var op in OPS)
        {
            s.Dispatch(op);
            ExpectValid(s.Draft());
        }
        Assert.Equal("head", s.Draft().View.Framing);
        while (s.CanUndo())
        {
            s.Undo();
            ExpectValid(s.Draft());
        }
        Assert.Equal(2, s.Draft().Members.Count);
        Assert.False(s.Dirty());
    }

    [Fact]
    public void EditsApplyToTheCurrentMemberOnly()
    {
        var s = Two(1);
        Assert.Equal(1, s.Draft().View.Member);
        s.Dispatch(Ops.Shape("muscle", 0.95));
        Assert.Equal(0.95, Ops.ShapeOf(s.Draft().Members[1], "muscle"));
        Assert.Equal(Ops.ShapeOf(FakeMember(), "muscle"), Ops.ShapeOf(s.Draft().Members[0], "muscle"));
        Assert.Equal(0.95, s.Current().Render.Muscle);
        Assert.Equal("masculine", s.Current().Render.Frame);
    }

    [Fact]
    public void PreviewNeverEntersHistoryAndIsWhatCurrentShows()
    {
        var s = new CreatorSession(new[] { FakeMember() });
        var b = s.Current();
        var look = JsJson.CloneExact(b.Look);
        look.Person.Shape["height"] = 0.9;
        var calls = 0;
        var off = s.Subscribe((_) => calls++);
        s.Preview(look);
        Assert.Equal(1, calls);
        Assert.False(s.CanUndo());
        Assert.False(s.Dirty());
        Assert.Same(look, s.Current().Look);
        Assert.Equal(0.9, s.Current().Render.Height);
        s.Preview(null);
        Assert.Equal(b.Render.Height, s.Current().Render.Height);
        s.Preview(look);
        s.Dispatch(Ops.Shape("weight", 0.2));
        Assert.Equal(b.Render.Height, s.Current().Render.Height);
        off();
        s.Preview(null);
        Assert.Equal(4, calls);
    }

    [Fact]
    public void RandomizeWithTheSameSeedGivesTheSameDraft()
    {
        string Run(double seed)
        {
            var s = new CreatorSession(new[] { FakeMember() });
            s.Dispatch(new Op.Randomize(LookRandom.RANDOM_PARTS.ToList(), seed));
            return JsJson.Stringify(s.Draft().Members);
        }
        Assert.Equal(Run(7), Run(7));
        Assert.NotEqual(Run(7), Run(8));
        var r = new CreatorSession(new[] { FakeMember() });
        r.Dispatch(new Op.Randomize(new[] { "body", "face" }, 99));
        var after = JsJson.Stringify(r.Draft().Members);
        r.Undo();
        r.Redo();
        Assert.Equal(after, JsJson.Stringify(r.Draft().Members));
    }

    [Fact]
    public void RandomizeLeavesUnchosenPartsAlone()
    {
        var s = new CreatorSession(new[] { FakeMember() });
        var before = s.Draft().Members[0].Look;
        s.Dispatch(new Op.Randomize(new[] { "body" }, 3));
        var after = s.Draft().Members[0].Look;
        Assert.Equal(JsJson.Stringify(before.Person.Hair), JsJson.Stringify(after.Person.Hair));
        Assert.Equal(before.Person.Shape["noseSize"], after.Person.Shape["noseSize"]);
    }

    [Fact]
    public void CommitValidatesAndReturnsCopies()
    {
        var s = new CreatorSession(new[] { FakeMember() });
        s.Dispatch(Ops.Shape("hips", 0.8));
        s.Dispatch(new Op.MemberOp("add"));
        s.Dispatch(new Op.Name(First: "Tam"));
        var output = s.Commit();
        Assert.Equal(2, output.Count);
        Assert.Equal(0.8, Ops.ShapeOf(output[0], "hips"));
        Assert.Null(output[1].AgentId);
        Assert.Equal("Tam", output[1].First);
        foreach (var m in output) Assert.Contains(m.Look.Outfits[m.Wearing.Occasion], (o) => o.Id == m.Wearing.Outfit);
        output[0].Look.Person.Shape["hips"] = 0.1;
        Assert.Equal(0.8, Ops.ShapeOf(s.Draft().Members[0], "hips"));
    }

    [Fact]
    public void TracksTouchedKeysAndTheDirtyFlag()
    {
        var s = new CreatorSession(new[] { FakeMember() });
        Assert.False(s.Dirty());
        s.Dispatch(Ops.View(zone: "hair"));
        Assert.False(s.Dirty());
        s.Dispatch(Ops.Shape("chin", 0.3));
        s.Dispatch(new Op.Edit(new LookEdit.Wear(At("formal", "formal-1"), "shoes", new Pick { Id = "shoe.boots" })));
        Assert.True(s.Dirty());
        var t = s.Touched();
        Assert.Contains("chin", t);
        Assert.Contains("occasion:formal", t);
        Assert.DoesNotContain("occasion:everyday", t);
        s.Undo();
        s.Undo();
        Assert.False(s.Dirty());
    }

    [Fact]
    public void DragsCoalesceIntoOneStepPerGroup()
    {
        var s = new CreatorSession(new[] { FakeMember() });
        foreach (var v in new[] { 0.6, 0.7, 0.8 }) s.Dispatch(Ops.Shape("weight", v), "drag:weight");
        s.EndGroup();
        s.Dispatch(Ops.Shape("weight", 0.2), "drag:weight");
        Assert.Equal("Shape", s.UndoLabel());
        s.Undo();
        Assert.Equal(0.8, Ops.ShapeOf(s.Draft().Members[0], "weight"));
        s.Undo();
        Assert.False(s.CanUndo());
    }

    [Fact]
    public void PeopleAlreadyInTheWorldCannotBeRemovedNewOnesCan()
    {
        var s = new CreatorSession(new[] { FakeMember() with { AgentId = "mira" } });
        s.Dispatch(new Op.MemberOp("remove"));
        Assert.Single(s.Draft().Members);
        Assert.False(s.CanUndo());
        s.Dispatch(new Op.MemberOp("add"));
        Assert.Equal(1, s.Draft().View.Member);
        s.Dispatch(new Op.MemberOp("remove"));
        Assert.Single(s.Draft().Members);
        Assert.Equal(0, s.Draft().View.Member);
    }

    [Fact]
    public void PreviewAllowedOnlyForPreviewableStagesWithAFastPath()
    {
        Appearance With(string key, object value)
        {
            var a = Appearance.FromRender(LookData.DEFAULT_RENDER);
            a.Set(key, value);
            return a;
        }
        var d = Appearance.FromRender(LookData.DEFAULT_RENDER);
        Assert.True(CreatorSession.PreviewAllowed(d, With("top", "#000000")));
        Assert.False(CreatorSession.PreviewAllowed(d, With("weight", 0.9)));
        Assert.True(CreatorSession.PreviewAllowed(d, d));
    }
}

/// <summary>test/creator-draft.test.ts.</summary>
public class CreatorDraftTests
{
    static string V1(Appearance a) => a.ToV1Json().GetRawText();

    [Fact]
    public void TakesTheHouseholdsMembersAsDeepCopiesInOrder()
    {
        var world = Worlds.CreateWorld(1);
        var members = CreatorDraft.MembersOf(world, "ash");
        var home = world.Households.First((h) => h.Id == "ash");
        Assert.Equal(home.MemberIds, members.Select((m) => m.AgentId));
        var mira = members.First((m) => m.AgentId == "mira");
        Assert.Equal("Mira", mira.First);
        Assert.Equal("Ellison", mira.Family);
        Assert.Equal("everyday", mira.Wearing.Occasion);
        mira.Look.Person.Shape["weight"] = 0.99;
        Assert.NotEqual(0.99, world.Agents.First((a) => a.Id == "mira").Appearance.Weight);
    }

    [Fact]
    public void AnUntouchedMemberProjectsToTheLookThePersonHasNow()
    {
        var world = Worlds.CreateWorld(1);
        foreach (var m in CreatorDraft.MembersOf(world, "ash"))
        {
            var agent = world.Agents.First((a) => a.Id == m.AgentId);
            Assert.Equal(V1(Appearances.NormalizeAppearance(agent.Appearance.ToV1Json())), V1(CreatorDraft.Project(m.Look, m.Wearing)));
        }
    }

    [Fact]
    public void TheCreatorsProjectionRoundTripsV1Looks()
    {
        var rng = new RngStream(11);
        for (var i = 0; i < 60; i++)
        {
            var a = Appearances.NormalizeAppearance(Appearances.RandomAppearance(rng.Next).ToV1Json());
            var look = LookMigrate.LookFromV1(a, LookData.CATALOGUE, rng.Next);
            Assert.Equal(V1(a), V1(CreatorDraft.Project(look, new Wearing { Occasion = "everyday", Outfit = "everyday-1" })));
        }
    }

    [Fact]
    public void DoneWritesLooksAndNamesBackAndAddsNewPeopleWhoThenLiveInTheWorld()
    {
        var world = Worlds.CreateWorld(1);
        var session = new CreatorSession(CreatorDraft.MembersOf(world, "ash"));
        session.Dispatch(Ops.Shape("muscle", 0.93));
        session.Dispatch(new Op.Name(Family: "Ellison-Moor"));
        session.Dispatch(new Op.MemberOp("add"));
        session.Dispatch(new Op.Name(First: "Wren"));
        var before = world.Agents.Count;
        var added = CreatorDraft.CommitMembers(world, "ash", session.Commit());
        Assert.Single(added);
        Assert.Equal(before + 1, world.Agents.Count);
        var mira = world.Agents.First((a) => a.Id == "mira");
        Assert.Equal(0.93, mira.Appearance.Muscle);
        Assert.Equal("Mira Ellison-Moor", mira.Name);
        var wren = added[0];
        Assert.StartsWith("Wren", wren.Name);
        Assert.Equal("resident", wren.Role);
        Assert.Contains(wren.Id, world.Households.First((h) => h.Id == "ash").MemberIds);
        for (var i = 0; i < 200; i++) SimLoop.Simulate(world, 0.05);
        Assert.Contains(world.Agents, (a) => a.Id == wren.Id);
    }

    [Fact]
    public void ANewResidentJoinsTheBondGraphSurvivesSaveLoadAndStartsWithNoDressLock()
    {
        var world = Worlds.CreateWorld(1);
        var player = world.Agents.FirstOrDefault((a) => a.Role == "player") ?? world.Agents[0];
        player.DressLock = 3444;
        player.LastWorn = new OrderedMap<string> { ["party"] = "party-1" };
        var session = new CreatorSession(CreatorDraft.MembersOf(world, "ash"));
        session.Dispatch(new Op.MemberOp("add"));
        session.Dispatch(new Op.Name(First: "Sam"));
        var sam = CreatorDraft.CommitMembers(world, "ash", session.Commit())[0];
        Assert.Null(sam.DressLock);
        Assert.Null(sam.LastWorn);
        Link.BondTitle(world, player.Id, sam.Id);
        Link.NoteMeeting(world, sam.Id, player.Id);
        var text = SaveFormat.SaveWorld(world, "2026-01-01T00:00:00.000Z");
        var loaded = SaveFormat.LoadWorld(text);
        Link.BondTitle(loaded, player.Id, sam.Id);
        // A save made before the fix (the resident missing from the graph) is repaired on load.
        var node = System.Text.Json.Nodes.JsonNode.Parse(text)!;
        var people = node["world"]!["bondCity"]!["people"]!.AsArray();
        var drop = people.First((p) => (string)p!["id"]! == sam.Id);
        people.Remove(drop);
        var repaired = SaveFormat.LoadWorld(node.ToJsonString());
        Assert.Contains(repaired.BondCity.People, (p) => p.Id == sam.Id);
    }

    [Fact]
    public void SwitchingFrameKeepsTheOutfitsOfOccasionsAStyledLookChanged()
    {
        var world = Worlds.CreateWorld(1);
        var session = new CreatorSession(CreatorDraft.MembersOf(world, "ash"));
        var wedding = LookData.STYLED_LOOKS.First((s) => s.Id == "styled.wedding-guest");
        session.Dispatch(new Op.Edit(new LookEdit.Styled(wedding, null)));
        var before = session.Draft().Members[(int)session.Draft().View.Member].Look;
        var frame = before.Person.Frame == "feminine" ? "masculine" : "feminine";
        session.Dispatch(new Op.Edit(new LookEdit.Frame(frame, session.Touched())));
        var after = session.Draft().Members[(int)session.Draft().View.Member].Look;
        string O(LookV2 l, string o) => JsJson.Stringify(l.Outfits[o]);
        Assert.Equal(O(before, "formal"), O(after, "formal"));
        Assert.Equal(O(before, "party"), O(after, "party"));
        Assert.NotEqual(O(before, "everyday"), O(after, "everyday"));
    }

    [Fact]
    public void CancelLeavesTheWorldUntouched()
    {
        var world = Worlds.CreateWorld(1);
        string Snap() => string.Join("|", world.Agents.Select((a) => a.Name + JsJson.Stringify(a.Appearance)));
        var snapshot = Snap();
        var session = new CreatorSession(CreatorDraft.MembersOf(world, "ash"));
        session.Dispatch(Ops.Shape("height", 0.1));
        session.Dispatch(new Op.MemberOp("add"));
        Assert.Equal(snapshot, Snap());
    }
}

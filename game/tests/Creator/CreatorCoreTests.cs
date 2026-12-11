using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Creator;
using Hearth.Core.Js;
using Hearth.Core.Sim.Look;
using Xunit;
using static Hearth.Core.Creator.Fakes;

namespace Hearth.Core.Tests.Creator;

static class Ops
{
    public static Op.ViewOp View(double? member = null, string? zone = null, string? tab = null, string? occasion = null, string? outfit = null) =>
        new(new ViewPatch { Member = member, Zone = zone, Tab = tab, Occasion = occasion, Outfit = outfit });

    public static Op.Edit Shape(string key, double value) => new(new LookEdit.Shape(key, value));

    public static double ShapeOf(Member m, string key) => m.Look.Person.Shape[key];
}

/// <summary>test/creator-history.test.ts.</summary>
public class CreatorHistoryTests
{
    [Fact]
    public void CommitsUndoesAndRedoes()
    {
        var h = new History<double>(0);
        h.Push("a", 1);
        h.Push("b", 2);
        Assert.Equal(2, h.Present());
        Assert.Equal("b", h.UndoLabel());
        Assert.True(h.Undo());
        Assert.Equal(1, h.Present());
        Assert.Equal("b", h.RedoLabel());
        Assert.True(h.Redo());
        Assert.Equal(2, h.Present());
        Assert.False(h.Redo());
        h.Undo();
        h.Undo();
        Assert.Equal(0, h.Present());
        Assert.False(h.CanUndo());
        Assert.False(h.Undo());
    }

    [Fact]
    public void ANewCommitClearsTheFuture()
    {
        var h = new History<string>("x");
        h.Push("1", "y");
        h.Push("2", "z");
        h.Undo();
        Assert.True(h.CanRedo());
        h.Push("3", "w");
        Assert.False(h.CanRedo());
        h.Undo();
        Assert.Equal("y", h.Present());
    }

    [Fact]
    public void CoalescesAGroupIntoOneStepUntilTheGroupEnds()
    {
        var h = new History<double>(0);
        h.Push("drag", 1, "drag:weight");
        h.Push("drag", 2, "drag:weight");
        h.Push("drag", 3, "drag:weight");
        Assert.Equal(1, h.Depth());
        h.EndGroup();
        h.Push("drag", 4, "drag:weight");
        Assert.Equal(2, h.Depth());
        h.Push("other", 5, "drag:height");
        Assert.Equal(3, h.Depth());
        h.Undo();
        h.Undo();
        Assert.Equal(3, h.Present());
        h.Undo();
        Assert.Equal(0, h.Present());
    }

    [Fact]
    public void KeepsAtMostTheLimit()
    {
        var h = new History<double>(0);
        for (var i = 1; i <= 250; i++) h.Push($"s{i}", i);
        Assert.Equal(200, h.Depth());
        Assert.True(h.Trimmed());
        while (h.Undo()) { }
        Assert.Equal(50, h.Present());
        var small = new History<double>(0, 3);
        for (var i = 1; i <= 5; i++) small.Push("s", i);
        Assert.Equal(3, small.Depth());
    }

    [Fact]
    public void SetChangesThePresentWithoutAStep()
    {
        var h = new History<(double N, string View)>((0, "a"));
        h.Set((0, "b"));
        Assert.False(h.CanUndo());
        h.Push("edit", (1, "b"));
        h.Set((1, "c"));
        h.Undo();
        Assert.Equal((0.0, "b"), h.Present());
    }

    [Fact]
    public void InASessionViewOpsAreNotStepsAndUndoRestoresTheView()
    {
        var s = new CreatorSession(new[] { FakeMember(), FakeMember("Ben", "Marsh", "masculine") });
        s.Dispatch(Ops.View(zone: "face", tab: "nose"));
        Assert.False(s.CanUndo());
        s.Dispatch(Ops.Shape("noseSize", 0.8));
        s.Dispatch(Ops.View(member: 1, zone: "clothes", tab: "top", occasion: "party"));
        Assert.True(s.CanUndo());
        s.Dispatch(Ops.Shape("weight", 0.9));
        Assert.Equal(1, s.Draft().View.Member);
        s.Undo();
        Assert.Equal(1, s.Draft().View.Member);
        Assert.Equal("clothes", s.Draft().View.Zone);
        Assert.Equal("party", s.Draft().View.Occasion);
        Assert.Equal(Ops.ShapeOf(FakeMember(), "weight"), Ops.ShapeOf(s.Draft().Members[1], "weight"));
        s.Undo();
        Assert.Equal(0, s.Draft().View.Member);
        Assert.Equal("face", s.Draft().View.Zone);
        Assert.Equal("nose", s.Draft().View.Tab);
        Assert.Equal(0.5, Ops.ShapeOf(s.Draft().Members[0], "noseSize"));
        s.Redo();
        Assert.Equal(0.8, Ops.ShapeOf(s.Draft().Members[0], "noseSize"));
    }
}

/// <summary>test/creator-framing.test.ts.</summary>
public class CreatorFramingTests
{
    static readonly ICollection<string> IDS = Framings.FRAMINGS.Keys.ToList();

    [Fact]
    public void EverySlotMapsToAFraming()
    {
        foreach (var slot in SlotRules.SLOTS) Assert.Contains(Framings.FramingForSlot(slot), IDS);
    }

    [Fact]
    public void EveryShapeGroupMapsToAFraming()
    {
        var groups = ShapeKeys.BODY_GROUPS.Concat(ShapeKeys.FACE_GROUPS).ToList();
        foreach (var group in groups) Assert.Contains(Framings.FramingForGroup(group), IDS);
        Assert.Equal(groups.OrderBy((g) => g, StringComparer.Ordinal), Framings.GROUP_FRAMING.Keys.OrderBy((g) => g, StringComparer.Ordinal));
    }

    [Fact]
    public void EveryZoneHasAFramingAndAnyTabResolves()
    {
        foreach (var zone in Zones.ZONES)
        {
            Assert.Contains(Framings.ZONE_FRAMING[zone], IDS);
            Assert.Contains(Framings.FramingFor(zone, "anything"), IDS);
            foreach (var slot in SlotRules.SLOTS) Assert.Contains(Framings.FramingFor(zone, slot), IDS);
        }
    }

    [Fact]
    public void FollowsThePlansTable()
    {
        Assert.Equal("head", Framings.FramingFor("face", "nose"));
        Assert.Equal("upper", Framings.FramingFor("hair", "hair"));
        Assert.Equal("head", Framings.FramingFor("hair", "brows"));
        Assert.Equal("ear", Framings.FramingFor("extras", "earL"));
        Assert.Equal("head", Framings.FramingFor("makeup", "lips"));
        Assert.Equal("feet", Framings.FramingFor("clothes", "shoes"));
        Assert.Equal("hands", Framings.FramingFor("extras", "ringL"));
        Assert.Equal("legs", Framings.FramingFor("body", "legs"));
        Assert.Equal("full", Framings.FramingFor("body", "build"));
        Assert.Equal(("hips", 0.92, 4.6), (Framings.FRAMINGS["full"].Aim, Framings.FRAMINGS["full"].Height, Framings.FRAMINGS["full"].Distance));
        Assert.Equal(1.1, Framings.FRAMINGS["head"].Distance);
        Assert.True(Math.Abs(Framings.FRAMINGS["ear"].Yaw) > 0.5);
        Assert.Equal(Math.PI, Framings.FRAMINGS["back"].Yaw, 2);
    }

    [Fact]
    public void EasesAndZoomsWithinLimits()
    {
        Assert.Equal(0, Framings.Ease(0));
        Assert.Equal(1, Framings.Ease(1));
        Assert.Equal(0.5, Framings.Ease(0.5), 2);
        double z = 1;
        for (var i = 0; i < 100; i++) z = Framings.ZoomBy(z, 100);
        Assert.Equal(Framings.ZOOM_MAX, z);
        for (var i = 0; i < 100; i++) z = Framings.ZoomBy(z, -100);
        Assert.Equal(Framings.ZOOM_MIN, z);
    }
}

/// <summary>test/creator-regions.test.ts.</summary>
public class CreatorRegionsTests
{
    static readonly HashSet<string> BONES = new() { "hips", "spine", "chest", "neck", "head", "armL", "foreL", "handL", "armR", "foreR", "handR", "legL", "shinL", "footL", "legR", "shinR", "footR" };

    static (double, double) Dir(double deg, double len = 50) => (Math.Cos((deg * Math.PI) / 180) * len, -Math.Sin((deg * Math.PI) / 180) * len);

    [Fact]
    public void EveryRegionAxisIsAShapeKeyAndEveryPlaceNamesRealBones()
    {
        var ids = new HashSet<string>();
        foreach (var r in Regions.REGIONS)
        {
            Assert.True(ids.Add(r.Id));
            foreach (var axes in new[] { r.Front, r.Profile })
            {
                if (axes.H != null) Assert.True(ShapeKeys.IsShapeKey(axes.H), axes.H);
                if (axes.V != null) Assert.True(ShapeKeys.IsShapeKey(axes.V), axes.V);
                Assert.True(axes.H != null || axes.V != null);
            }
            var bones = r.At.Kind == "segment" ? new[] { r.At.From!, r.At.To! } : new[] { r.At.Bone! };
            foreach (var b in bones) Assert.Contains(b, BONES);
            Assert.NotEmpty(Regions.HOTSPOT_CHIPS[r.Hot]);
        }
        foreach (var p in Regions.HOT_PLACES) Assert.NotEmpty(Regions.HOTSPOT_CHIPS[p.Hot]);
    }

    [Fact]
    public void DropsAxesThatAreNotLive()
    {
        Func<string, bool> live = (key) => key == "upperArmFat";
        Assert.Equal(new Axes("upperArmFat"), Regions.RegionAxes("upperArm", false, "feminine", live));
        Assert.Null(Regions.RegionAxes("calf", false, "feminine", live));
        Assert.Null(Regions.RegionAxes("nope", false));
        Assert.False(Support.ShapeLive("neckLength"));
        Assert.Equal(new Axes("waist", "waistHeight"), Regions.RegionAxes("waist", false));
        Assert.NotNull(Regions.RegionAxes("thigh", false));
        Assert.Equal(new Axes("neckWidth"), Regions.RegionAxes("neck", false));
        Assert.Contains("nose", Regions.LiveRegions("face").Select((r) => r.Id));
        Assert.Empty(Regions.LiveRegions("face", "feminine", (_) => false));
        Assert.Contains("thigh", Regions.LiveRegions("body", "feminine", (_) => true).Select((r) => r.Id));
    }

    [Fact]
    public void DragToDeltaOutwardAndUpArePositiveMirroredBySide()
    {
        Assert.Equal(0.1, Regions.DragToDelta(32, 0, 1).H, 6);
        Assert.Equal(-0.1, Regions.DragToDelta(32, 0, -1).H, 6);
        Assert.Equal(0.1, Regions.DragToDelta(-32, 0, -1).H, 6);
        Assert.Equal(0.2, Regions.DragToDelta(0, -64, 1).V, 6);
        Assert.Equal(-0.2, Regions.DragToDelta(0, 64, -1).V, 6);
    }

    [Fact]
    public void AxisForFlatBelow35SteepAbove60HysteresisBetween()
    {
        string A((double, double) d, string? prev = null) => Regions.AxisFor(d.Item1, d.Item2, prev);
        Assert.Equal("h", A(Dir(Regions.AXIS_FLAT - 5)));
        Assert.Equal("v", A(Dir(Regions.AXIS_STEEP + 5)));
        Assert.Equal("both", A(Dir(47)));
        Assert.Equal("h", A(Dir(50), "h"));
        Assert.Equal("v", A(Dir(Regions.AXIS_STEEP + 2), "h"));
        Assert.Equal("v", A(Dir(40), "v"));
        Assert.Equal("h", A(Dir(Regions.AXIS_FLAT - 2), "v"));
        Assert.Equal("h", Regions.AxisFor(-50, 5));
        Assert.Equal("v", Regions.AxisFor(-5, 50));
        Assert.Equal("v", Regions.AxisFor(0, 0, "v"));
    }

    [Fact]
    public void SculptPatchMovesOnlyTheLockedAxisAndClamps()
    {
        var start = new Dictionary<string, double> { ["waist"] = 0.5, ["waistHeight"] = 0.5 };
        string J(OrderedMap<double> m) => string.Join(",", m.Select((kv) => $"{kv.Key}={JsNumber.Format(kv.Value)}"));
        Assert.Equal("waist=0.7", J(Regions.SculptPatch(start, new Axes("waist", "waistHeight"), (0.2, 0.1), "h")));
        Assert.Equal("waist=0.7,waistHeight=1", J(Regions.SculptPatch(start, new Axes("waist", "waistHeight"), (0.2, 0.9), "both")));
        Assert.Equal("waist=0", J(Regions.SculptPatch(start, new Axes("waist"), (-0.9, 0))));
    }
}

/// <summary>test/creator-pump.test.ts: the stage pump and the turntable.</summary>
public class CreatorPumpTests
{
    static IEnumerator<BuildStep<string>> Build(string look, int stages, List<string> log)
    {
        for (var i = 0; i < stages; i++)
        {
            log.Add($"{look}:{i}");
            yield return BuildStep<string>.Step($"s{i}");
        }
        yield return BuildStep<string>.Finish($"fig({look})");
    }

    [Fact]
    public void RunsOneBuildKeepsOneWaitingNewestWins()
    {
        var log = new List<string>();
        var ready = new List<string>();
        double clock = 0;
        var pump = new Pump<string, string>((l) => Build(l, 3, log), (f, _) => ready.Add(f), () => 0, () => clock);
        pump.Request("a");
        pump.Request("b");
        pump.Request("c");
        Assert.Equal(("a", "c"), pump.Queue());
        Assert.Equal(0, pump.BusySince());
        clock = 5;
        while (pump.Step()) clock++;
        Assert.Equal(new[] { "fig(a)", "fig(c)" }, ready);
        Assert.DoesNotContain(log, (l) => l.StartsWith("b"));
        Assert.Null(pump.BusySince());
    }

    [Fact]
    public void AWaitingStepLetsTheFrameGoOn()
    {
        var waits = 2;
        IEnumerator<BuildStep<string>> Slow()
        {
            while (waits-- > 0) yield return BuildStep<string>.Step("wait");
            yield return BuildStep<string>.Finish("done");
        }
        var ready = new List<string>();
        var pump = new Pump<string, string>((_) => Slow(), (f, _) => ready.Add(f), () => 1000);
        pump.Request("x");
        Assert.True(pump.Step());
        Assert.Empty(ready);
        pump.Step();
        pump.Step();
        Assert.Equal(new[] { "done" }, ready);
    }

    [Fact]
    public void DisposeStopsIt()
    {
        var ready = new List<string>();
        var pump = new Pump<string, string>((l) => Build(l, 2, new List<string>()), (f, _) => ready.Add(f));
        pump.Request("a");
        pump.Dispose();
        Assert.False(pump.Step());
        pump.Request("b");
        Assert.Empty(ready);
    }

    [Fact]
    public void TurntableEasesToTheFramingTurnsByDragAndComesBackToTheFront()
    {
        var t = new Turntable("full");
        var aim = (0.0, 0.92, 0.0);
        var pose = t.Snap(aim);
        Assert.True(pose.Position.Z > 4);
        t.SetFraming("head");
        for (var i = 0; i < 60; i++) pose = t.Step(1.0 / 60, (0, 1.65, 0));
        Assert.Equal(1.65, pose.Target.Y, 2);
        Assert.Equal(Framings.FRAMINGS["head"].Distance, Math.Round(JsMath.Hypot(pose.Position.Y - pose.Target.Y, pose.Position.Z - pose.Target.Z), 1), 1);
        t.Drag(100);
        for (var i = 0; i < 60; i++) pose = t.Step(1.0 / 60, (0, 1.65, 0));
        Assert.True(pose.Yaw > 0.9);
        t.Front();
        for (var i = 0; i < 60; i++) pose = t.Step(1.0 / 60, (0, 1.65, 0));
        Assert.True(Math.Abs(pose.Yaw) < 0.02);
        t.SetFraming("full", true);
        for (var i = 0; i < 60; i++) pose = t.Step(1.0 / 60, aim);
        Assert.Equal(Math.PI / 2, pose.Yaw, 1);
    }
}

/// <summary>test/creator-fakes.test.ts.</summary>
public class CreatorFakesTests
{
    [Fact]
    public void FakeLookIsComplete()
    {
        var look = FakeLook("masculine");
        foreach (var key in ShapeKeys.SHAPE_KEYS) Assert.True(look.Person.Shape.ContainsKey(key));
        foreach (var o in LookSlots.OCCASIONS) Assert.NotEmpty(look.Outfits[o]);
        Assert.Equal("shoe.bare", look.Outfits["sleep"][0].Wear.Get("shoes")?.Id);
    }

    [Fact]
    public void FakeSessionUndoesRedoesGroupsDragsAndKeepsViewOpsOutOfHistory()
    {
        var s = new FakeSession(new[] { FakeMember() });
        s.Dispatch(Ops.View(zone: "face"));
        Assert.False(s.CanUndo());
        Assert.Equal("face", s.Draft().View.Zone);
        s.Dispatch(Ops.Shape("weight", 0.7), "drag:weight");
        s.Dispatch(Ops.Shape("weight", 0.9), "drag:weight");
        s.EndGroup();
        Assert.Equal(0.9, s.Current().Render.Weight);
        Assert.Contains("weight", s.Touched());
        s.Undo();
        Assert.False(s.CanUndo());
        Assert.Equal(FakeLook().Person.Shape["weight"], s.Current().Render.Weight);
        s.Redo();
        Assert.Equal(0.9, s.Current().Render.Weight);
        Assert.True(s.Dirty());
        var seen = 0;
        var off = s.Subscribe((_) => seen++);
        s.Dispatch(new Op.Name(First: "Bea"));
        off();
        Assert.Equal(1, seen);
        Assert.Equal("Bea", s.Commit()[0].First);
    }

    [Fact]
    public void FakeStageRecordsCallsWithoutADom()
    {
        var stage = new FakeStage();
        stage.Frame("head");
        stage.Dispose();
        Assert.Equal(new[] { "frame", "dispose" }, stage.Calls.Select((c) => (string)c[0]!));
        Assert.True(stage.Disposed);
    }
}

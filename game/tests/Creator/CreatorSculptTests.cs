using System.Linq;
using Hearth.Core.Creator;
using Hearth.Core.Sim.Look;
using Xunit;
using static Hearth.Core.Creator.Fakes;

namespace Hearth.Core.Tests.Creator;

/// <summary>Shaping by hand: a drag on a region moves one of its keys at a time; the release is one edit.</summary>
public class CreatorSculptTests
{
    [Fact]
    public void ADragOutwardOnTheWaistWidensItAndTheReleaseIsOneEdit()
    {
        var look = FakeMember().Look;
        var axes = Regions.RegionAxes("waist", false)!;
        var drag = new SculptDrag(look, "waist", axes, -1);
        var start = drag.Start["waist"];
        // On the figure's left of the screen, outward is to the left.
        var preview = drag.Move(-64, 4);
        Assert.Equal("h", drag.Axis);
        Assert.Equal(start + 64 / Regions.DRAG_SPAN, preview.Person.Shape["waist"], 6);
        Assert.Equal(new[] { "waist" }, drag.Patch.Keys);
        // A diagonal keeps the axis it started on, so the figure can morph one key live.
        drag.Move(-70, -50);
        Assert.Equal("h", drag.Axis);
        var commit = drag.Commit();
        var edit = Assert.IsType<LookEdit.Shapes>(Assert.IsType<Op.Edit>(Assert.Single(commit.Ops!)).Value);
        Assert.Equal(new[] { "waist" }, edit.Patch.Keys);
        // The look it started from is untouched.
        Assert.Equal(start, look.Person.Shape.TryGetValue("waist", out var w) ? w : ShapeKeys.ShapeDefault("waist"));
    }

    [Fact]
    public void AnUpwardDragMovesTheSecondKeyAndNoMoveIsNoEdit()
    {
        var look = FakeMember().Look;
        var axes = Regions.RegionAxes("nose", false)!;
        var drag = new SculptDrag(look, "nose", axes, 1);
        Assert.True(drag.Commit().IsEmpty);
        drag.Move(2, -80);
        Assert.Equal("v", drag.Axis);
        Assert.Equal(new[] { axes.V }, drag.Patch.Keys.ToArray());
        Assert.Equal("v", SculptDrag.OneAxis(10, 10, "v"));
        Assert.Equal("h", SculptDrag.OneAxis(30, 20, null));
        var reset = SculptDrag.Reset(axes);
        var patch = Assert.IsType<LookEdit.Shapes>(Assert.IsType<Op.Edit>(Assert.Single(reset.Ops!)).Value).Patch;
        Assert.All(patch, (kv) => Assert.Equal(ShapeKeys.ShapeDefault(kv.Key), kv.Value));
    }
}

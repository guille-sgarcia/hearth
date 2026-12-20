using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Js;
using Hearth.Core.Sim.Look;

namespace Hearth.Core.Creator;

/// <summary>
/// Shaping by hand on the stage (the Godot side finds the regions on screen): a drag on a region moves
/// its shape keys through <see cref="Regions.SculptPatch"/>. While the drag runs the look is a preview;
/// the release is one edit. A drag follows one key at a time, so the figure can morph live.
/// </summary>
public sealed class SculptDrag
{
    public readonly string Region;
    public readonly Axes Axes;
    public readonly double Side;
    readonly LookV2 _look;
    readonly OrderedMap<double> _start = new();
    string? _axis;

    /// <summary>The keys as they are now, for the drag to start from.</summary>
    public IReadOnlyDictionary<string, double> Start => _start;

    /// <summary>The patch the drag has made so far (empty before it moves).</summary>
    public OrderedMap<double> Patch { get; private set; } = new();

    /// <summary>"h" or "v" once the drag has a direction.</summary>
    public string? Axis => _axis;

    /// <param name="side">+1 on the figure's side to the right of the middle of the screen, -1 to the left (outward is more).</param>
    public SculptDrag(LookV2 look, string region, Axes axes, double side)
    {
        _look = look;
        Region = region;
        Axes = axes;
        Side = side >= 0 ? 1 : -1;
        foreach (var key in new[] { axes.H, axes.V })
            if (key != null) _start[key] = look.Person.Shape.TryGetValue(key, out var v) ? v : ShapeKeys.ShapeDefault(key);
    }

    /// <summary>One axis for a drag (with the regions' hysteresis): a diagonal follows the larger move.</summary>
    public static string OneAxis(double dx, double dy, string? prev)
    {
        var axis = Regions.AxisFor(dx, dy, prev);
        if (axis != "both") return axis;
        return prev ?? (Math.Abs(dx) >= Math.Abs(dy) ? "h" : "v");
    }

    /// <summary>The look with the drag so far (screen pixels from where it started, y down).</summary>
    public LookV2 Move(double dx, double dy)
    {
        _axis = OneAxis(dx, dy, _axis);
        // (A region with one live axis takes any drag on it.)
        if (_axis == "h" && Axes.H == null) _axis = "v";
        else if (_axis == "v" && Axes.V == null) _axis = "h";
        Patch = Regions.SculptPatch(_start, Axes, Regions.DragToDelta(dx, dy, Side), _axis);
        return CreatorVM.LookWithShapes(_look, Patch);
    }

    /// <summary>The release: one edit (nothing when the drag did not change a key).</summary>
    public VmAction Commit()
    {
        var changed = new OrderedMap<double>();
        foreach (var (key, value) in Patch) if (!_start.TryGetValue(key, out var was) || Math.Abs(was - value) > 1e-9) changed[key] = value;
        return changed.Count == 0 ? VmAction.NONE : VmAction.Of(new Op.Edit(new LookEdit.Shapes(changed)));
    }

    /// <summary>Alt-click: the region's keys back to their defaults.</summary>
    public static VmAction Reset(Axes axes)
    {
        var patch = new OrderedMap<double>();
        foreach (var key in new[] { axes.H, axes.V }) if (key != null) patch[key] = ShapeKeys.ShapeDefault(key);
        return patch.Count == 0 ? VmAction.NONE : VmAction.Of(new Op.Edit(new LookEdit.Shapes(patch)));
    }
}

public static partial class CreatorVM
{
    /// <summary>A look with some shape keys set (a sculpt drag's preview).</summary>
    public static LookV2 LookWithShapes(LookV2 look, IReadOnlyDictionary<string, double> patch) =>
        WithShape(look, patch.Select((kv) => (kv.Key, Math.Clamp(kv.Value, 0, 1))).ToArray());
}

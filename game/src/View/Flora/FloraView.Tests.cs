#if DEBUG || HOUSEHOLD_TESTS
// Run the editor build with --new --check-climbers.
using System;
using System.Linq;
using Godot;

namespace Hearth.View.Flora;

public sealed partial class FloraView
{
    static readonly bool Checking = OS.GetCmdlineUserArgs().Contains("--check-climbers");
    int _hung;

    /// <summary>Planted while the camera has its wall down to the stub, a climber must be as tall as its wall once that is up again.</summary>
    void Check(Climber spec, FoliageMesh mesh, FloraPalette palette)
    {
        var (wall, scale, at) = (spec.Wall, spec.Wall.Scale, spec.Wall.Position);
        wall.Transform = new Transform3D(wall.Basis.Scaled(new Vector3(1, 0.02f, 1)), at + Vector3.Down);
        var node = Hang(spec, mesh, palette);
        wall.Transform = wall.GetParentNode3D().GlobalTransform.AffineInverse() * spec.Rest;
        if (!wall.Scale.IsEqualApprox(scale) || !wall.Position.IsEqualApprox(at)) GD.Print($"(the wall of {node.GetPath()} had moved since it was measured)");
        var box = LaneIndex.WorldBox(node);
        // (A leaf reaches a little over the edge it grows along.)
        if (box.End.Y > spec.Top + 0.5f || box.Position.Y < -0.5f || box.Size.Y < 0.3f)
            GD.PrintErr($"FAIL climber on {wall.Name}: from {box.Position.Y:0.0} to {box.End.Y:0.0} m, its wall ends at {spec.Top:0.0}");
        else _hung++;
        if (_growing!.Result.Climbers.Count((c) => !c.Item2.Empty) == _hung) GD.Print($"PASS climbers: {_hung} planted on lowered walls");
    }
}
#endif

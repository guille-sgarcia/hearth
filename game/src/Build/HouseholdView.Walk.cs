using Godot;
using Hearth.Core.Building;
using Hearth.Core.Sim;

namespace Hearth.Build;

public partial class HouseholdView
{
    // This is the plot's free landscaping. It follows the door and gives way to a path or hedge
    // the player lays. Build a single mesh for the stonework, with one surface per material.
    void AddFrontWalk(Node3D yard, HouseholdModel model, Structure lot, PlotDoor door)
    {
        var inside = new Vector3((float)door.Inside.X, 0, (float)door.Inside.Z);
        var outside = new Vector3((float)door.Outside.X, 0, (float)door.Outside.Z);
        var outward = (outside - inside).Normalized();
        var side = new Vector3(outward.Z, 0, -outward.X);
        var sill = inside + .75f * outward;
        var bottom = -(float)(model.Foundation?.Height ?? 0);
        var stone = Plain("step", Color.FromHtml("#bcab92"));
        var light = Plain("flagstone", Color.FromHtml("#d6c6b0"));
        var shapes = new Shapes();
        void Block(Vector3 center, Vector3 size, float top, Material finish)
        {
            var half = size.Abs() / 2;
            shapes.Box(center - half + Vector3.Up * bottom, center + half + Vector3.Up * top, _ => finish);
        }
        var rise = (float)Stories.FinishedFloorY(0);
        Block(sill + outward * .29f, side.Abs() * 1.85f + outward.Abs() * .63f, rise - .025f, light);
        Block(sill + outward * .76f, side.Abs() * 2.04f + outward.Abs() * .33f, (bottom + rise) / 2, stone);
        if (!(model.Yard?.Paths.Count > 0))
        {
            var start = sill + outward * .94f;
            void Pave(Vector3 end)
            {
                var length = start.DistanceTo(end);
                if (length < .15f) return;
                var dir = (end - start).Normalized();
                var count = Mathf.Max(1, Mathf.RoundToInt(length / .55f));
                var run = length / count;
                var width = new Vector3(dir.Z, 0, -dir.X);
                for (var i = 0; i < count; i++)
                {
                    var mid = start + dir * ((i + .5f) * run);
                    var size = dir.Abs() * (run - .033f) + width.Abs() * .61f;
                    Block(mid - width * .32f, size, bottom + .045f, i % 3 == 0 ? stone : light);
                    Block(mid + width * .32f, size, bottom + .045f, i % 3 == 1 ? stone : light);
                }
                start = end;
            }
            // A side or rear door goes round the house before turning towards the lane.
            if (outward.Z < .5f)
            {
                var west = outward.X < -.5f || (outward.X < .5f && start.X < (lot.MinX + lot.MaxX) / 2);
                Pave(new Vector3((float)(west ? lot.MinX + .65 : lot.MaxX - .65), 0, start.Z));
            }
            Pave(new Vector3(start.X, 0, -10.8f));
        }
        yard.AddChild(new MeshInstance3D { Name = "Doorstep", Mesh = shapes.Commit() });
        if (model.Yard?.Hedges?.Count > 0) return;
        foreach (var sign in new[] { -1, 1 })
        {
            var p = sill + side * (2.12f * sign) + outward * .53f;
            if (p.X < lot.MinX + 1 || p.X > lot.MaxX - 1 || p.Z < lot.MinZ || p.Z > lot.MaxZ) continue;
            if (Kit.Make("flower-bed") is not { } planter) continue;
            planter.Position = p + Vector3.Up * bottom;
            planter.Rotation = new Vector3(0, Mathf.Atan2(-side.Z, side.X), 0);
            planter.Scale = new Vector3(1.14f, 1.18f, 1.37f);
            yard.AddChild(planter);
        }
    }
}

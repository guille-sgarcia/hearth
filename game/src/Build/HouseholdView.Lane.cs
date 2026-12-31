using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.Core.Building;
using Hearth.Core.Sim;
using Hearth.View;

namespace Hearth.Build;

public partial class HouseholdView
{
    // One imported run has a solid, lining, sash and glass. Its number and lamps
    // are children of the solid. Only a change to the cuts retires the run.
    sealed record Recut(Material? Skin, Material? Lining, int Side, List<MeshInstance3D> Trim,
        Material Casing, Material Pane);
    readonly Dictionary<string, Recut> _recut = new();
    public List<Node3D> Replaced { get; } = new();

    public void ClearLane()
    {
        Draws = null;
        Replaced.Clear();
        _recut.Clear();
        _recutTurn++;
    }

    /// <summary>Choose the original parts for both Build and Play. A closed house still shows its outside paint.</summary>
    public (bool Walls, bool Roof) UseOriginal(LaneView view, HouseholdModel model, bool bath, Action<MeshInstance3D, bool> add)
    {
        ClearLane();
        var (walls, roof) = BuildLife.OriginalShell(model, bath);
        var original = new HashSet<string>();
        if (model.AdoptedStructureId is { } lot && view.Lane.Structures.TryGetValue(lot, out var lane) &&
            (walls || model.LaneFacade != null && !(model.Foundation?.Height > 0)))
        {
            foreach (var wall in model.Walls)
                if ((wall.Story ?? 0) == 0 && (wall.Id.StartsWith($"kept-{lot}-") || wall.Id == $"entry-{lot}"))
                    original.Add(wall.Id);
            if (!walls)
                foreach (var change in BuildLife.ChangedRuns(model, bath))
                    ChangeRun(view, lane, model, change, original, add);
            PaintOriginal(view, model, original, paint => add(paint, false));
            foreach (var opening in model.Openings)
                if (original.Contains(opening.WallId)) original.Add(opening.Id);
            walls = true;
        }
        if (roof) foreach (var span in model.Roofs) original.Add(span.Id);
        Draws = id => !original.Contains(id);
        return (walls, roof);
    }

    void ChangeRun(LaneView view, LaneStructure lane, HouseholdModel model, BuildLife.LaneChange change,
        HashSet<string> original, Action<MeshInstance3D, bool> add)
    {
        var old = change.Original;
        var entry = old.Id == $"entry-{lane.Id}";
        var alongX = old.A.Z == old.B.Z;
        var centre = lane.Plan.GetCenter();
        var side = alongX ? Math.Sign(old.A.Z - centre.Y) : Math.Sign(centre.X - old.A.X);
        var outward = alongX ? Vector3.Back * side : Vector3.Left * side;
        var wall = model.Walls.Find(w => w.Id == old.Id);
        var run = lane.Runs.GetValueOrDefault(old.Id) ?? [];
        var solid = run.Find(m => m.Name.ToString().EndsWith("_solid"));
        if (change.PaintOnly && wall != null && (solid != null || entry))
        {
            foreach (var mesh in run)
                if (mesh == solid || entry && !mesh.Name.ToString().EndsWith("_frame_lintel"))
                    PaintStreet(mesh, outward, Skin(wall.Exterior), add);
            return;
        }

        original.Remove(old.Id);
        Replaced.AddRange(run);
        if (entry) Replaced.AddRange(lane.Doors);
        if (solid != null)
        {
            foreach (var dressing in view.Lane.Dressings)
            {
                var name = dressing.Name.ToString();
                if (!name.Contains("_curtain_") && !name.StartsWith("WindowBox")) continue;
                var p = dressing.GlobalPosition;
                if (Geom.DistToSegment(old.A, old.B, new(p.X, p.Z)) < .5 && !Kept(p)) Replaced.Add(dressing);
            }
        }
        if (wall == null || old.Exterior == null) return;
        var lining = run.Find(m => m.Name.ToString().EndsWith("_inside"));
        // A door is cut between two runs of the same outer material.
        solid ??= lane.Walls.Find(m => m.Name.ToString().EndsWith("_solid"));
        var trim = new List<MeshInstance3D>();
        var sash = run.Find(m => m.Name.ToString().EndsWith("_trim")) ??
            lane.Walls.Find(m => m.Name.ToString().EndsWith("_trim"));
        _recut[wall.Id] = new(solid?.Mesh.SurfaceGetMaterial(0), lining?.Mesh.SurfaceGetMaterial(0), side, trim,
            sash?.Mesh.SurfaceGetMaterial(0) ?? Trim, view.Materials.Glass.Pane);

        bool Kept(Vector3 point)
        {
            var along = alongX ? point.X - old.A.X : point.Z - old.A.Z;
            // The sill projects 14 cm beyond its opening on either side.
            return change.WindowsKept.Any(o => along > o.Along - .15 && along < o.Along + o.Width + .15);
        }
        if (change.WindowsKept.Length == 0 || model.LaneFacade == "spaced") return;
        foreach (var pane in change.WindowsKept) original.Add(pane.Id);
        foreach (var mesh in run)
        {
            var name = mesh.Name.ToString();
            if (!name.EndsWith("_trim") && !name.EndsWith("_glass")) continue;
            var at = lane.Standing[mesh];
            var filtered = KeepWindows(mesh.Mesh, p => Kept(at * p));
            if (filtered.GetSurfaceCount() == 0) continue;
            trim.Add(new MeshInstance3D { Mesh = filtered, Name = name, Transform = at, CastShadow = mesh.CastShadow });
        }
    }

    // The lane groups several sashes in one surface. Keep the original vertices,
    // normals, UVs and material, selecting just the triangles of surviving windows.
    static ArrayMesh KeepWindows(Mesh mesh, Func<Vector3, bool> kept)
    {
        var result = new ArrayMesh();
        for (var s = 0; s < mesh.GetSurfaceCount(); s++)
        {
            var arrays = mesh.SurfaceGetArrays(s);
            var points = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            var indices = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
            if (indices.Length == 0) indices = Enumerable.Range(0, points.Length).ToArray();
            var keep = new List<int>();
            for (var i = 0; i < indices.Length; i += 3)
            {
                var a = indices[i]; var b = indices[i + 1]; var c = indices[i + 2];
                if (!kept((points[a] + points[b] + points[c]) / 3)) continue;
                keep.Add(a); keep.Add(b); keep.Add(c);
            }
            if (keep.Count == 0) continue;
            arrays[(int)Mesh.ArrayType.Index] = keep.ToArray();
            result.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
            result.SurfaceSetMaterial(result.GetSurfaceCount() - 1, mesh.SurfaceGetMaterial(s));
        }
        return result;
    }

    // Keep the chosen sash layout, the kit's hardware and its interior detail.
    // The lane's glass uses world position for occupancy and curtain light. Share
    // its material directly so there is no second clock or per-window registration.
    static void FitLaneWindow(Node3D piece, Opening window, WallSegment wall, Recut run)
    {
        foreach (var mesh in BuildKit.Meshes(piece))
        {
            var name = mesh.Name.ToString();
            if (name == "SashDetail") continue;
            mesh.MaterialOverride = name.Contains("glass", StringComparison.OrdinalIgnoreCase) ? run.Pane : run.Casing;
        }

        // The lane casings are 9 cm wide. The stool projects 15 cm from the boards
        // and the apron finishes 14 cm below the opening. These measures are fixed
        // even for the wide and tall kits, which scale to the size of the opening.
        var width = (float)window.Width;
        var height = (float)window.Height;
        var face = run.Side * (float)wall.Thickness / 2;
        var shapes = new Shapes();
        void Board(float x0, float y0, float x1, float y1, float projection)
        {
            var back = face - run.Side * .02f;
            var front = face + run.Side * projection;
            shapes.Box(new(x0, y0, Mathf.Min(back, front)), new(x1, y1, Mathf.Max(back, front)), _ => run.Casing);
        }
        Board(-.09f, 0, 0, height, .047f);
        Board(width, 0, width + .09f, height, .047f);
        Board(-.09f, height, width + .09f, height + .09f, .052f);
        Board(-.14f, -.07f, width + .14f, 0, .15f);
        Board(-.09f, -.14f, width + .09f, -.07f, .047f);
        piece.AddChild(new MeshInstance3D { Name = "LaneCasing", Mesh = shapes.Commit(), Scale = Vector3.One / piece.Scale });
    }

    // Ash alone has physical overlapping boards. Match the measured slope,
    // stagger and 38 mm overlap of AshLap, clipping at the new window edges.
    static void LapBoards(Shapes shapes, Material skin, int side, float a, float b, float low, float high, float height)
    {
        for (int row = 0; .15f * (row + 1) < high; row++)
        {
            var foot = .15f * (row + 1);
            var top = Mathf.Min(foot + .188f, height);
            var y0 = Mathf.Max(foot, low);
            var y1 = Mathf.Min(top, high);
            if (y1 <= y0) continue;
            float Z(float y) => side * Mathf.Lerp(.13f, .098f, (y - foot) / (top - foot));
            var normal = new Vector3(0, .032f / (top - foot), side).Normalized();
            for (float start = row % 2 == 0 ? 0 : -.75f; start < b; start += 1.5f)
            {
                var x0 = Mathf.Max(start, a);
                var x1 = Mathf.Min(start + 1.49f, b);
                if (x1 <= x0) continue;
                Shapes.Quad(shapes.On(skin), new(x0, y0, Z(y0)), new(x1, y0, Z(y0)),
                    new(x1, y1, Z(y1)), new(x0, y1, Z(y1)), normal);
                if (y0 == foot) Shapes.Quad(shapes.On(skin), new(x0, y0, Z(y0)), new(x1, y0, Z(y0)),
                    new(x1, y0, side * .098f), new(x0, y0, side * .098f), Vector3.Down);
            }
        }
    }

    static void PaintStreet(MeshInstance3D mesh, Vector3 outward, Material finish, Action<MeshInstance3D, bool> add)
    {
        var faces = mesh.Mesh.GetFaces();
        var shapes = new Shapes();
        var lift = outward * .003f;
        Vector2 Uv(Vector3 p) => new(outward.X == 0 ? p.X : p.Z, p.Y);
        for (int i = 0; i < faces.Length; i += 3)
        {
            var a = faces[i]; var b = faces[i + 1]; var c = faces[i + 2];
            var normal = (c - a).Cross(b - a).Normalized();
            if (normal.Dot(outward) < .5f) continue;
            Shapes.Tri(shapes.On(finish), a + lift, b + lift, c + lift, normal, Uv(a), Uv(b), Uv(c));
        }
        if (shapes.Empty) return;
        var paint = new MeshInstance3D { Name = "OutsidePaint", Mesh = shapes.Commit(), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        mesh.AddChild(paint);
        add(paint, true);
    }
}

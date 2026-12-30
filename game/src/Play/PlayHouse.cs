using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.Build;
using Hearth.Core.Building;
using Hearth.View;

namespace Hearth.Play;

/// <summary>
/// The household's house in play, as build mode left it (main.ts draws the edited house through
/// <c>syncHouseholdView</c> once build mode closes). Whenever the sim's <c>buildRevision</c> or world
/// changes (an edit, a load, a switched home, a replaced world) it takes a copy of
/// <c>world.Buildings</c> between substeps and draws it with <see cref="HouseholdView"/>; the lane's
/// own drawing of an adopted house is retired (<see cref="LaneView.Retire"/>) so it does not come back.
/// Each frame it cuts the house for play as <see cref="WallCutaway"/> cuts the lane's: while the person
/// is inside, the walls the camera looks in through and every partition of their floor come down to a
/// stub, the stories above them and the roof go; out in the yard, a wall between the camera and the
/// person comes down. <c>--walls=up|down</c> (the HUD's Walls button) stand them all or stub them all.
/// </summary>
public partial class PlayHouse : Node3D
{
    readonly PlaySession _session;
    readonly LaneView _view;
    readonly PlayBuild _build;
    readonly LaneState _state;
    readonly HashSet<string> _active = new();
    readonly BuildingViews<DrawnHouse> _shells = new();
    readonly List<(DrawnHouse House, MeshInstance3D Mesh)> _paint = new();
    double _revision = double.NaN;
    long _version = -1;
    bool _fetching;
    bool _dirty = true;
    bool _detached;
    /// <summary>What the lane's drawing of an unedited Ash House lacks.</summary>
    DrawnHouse _ash = null!;
    bool? _ashBath;

    public PlayHouse(PlaySession session, LaneView view, PlayBuild build, LaneState state)
    {
        _session = session;
        _view = view;
        _build = build;
        _state = state;
        Name = "PlayHouse";
        // After the lane (its cutaway and camera ignore list), before the camera.
        ProcessPriority = -5;
    }

    public override void _Ready()
    {
        var parts = new HouseholdView { Name = "AshParts", SkipGroundFloors = true, Draws = AshParts.Draws };
        AddChild(parts);
        _ash = new DrawnHouse(_view, _state, parts) { OverLane = true };
        _build.Changed += (open) =>
        {
            if (open) Detach();
            else _dirty = true;
        };
        BuiltinDrawing.Reapplied += RefreshBuiltins;
        _session.WorldReplaced += () => _dirty = true;
        _session.ControlledChanged += (_) => _dirty = true;
    }

    public override void _ExitTree() => BuiltinDrawing.Reapplied -= RefreshBuiltins;

    void RefreshBuiltins()
    {
        if (_detached) return;
        foreach (var shell in _shells.Views) shell.RefreshBuiltins();
    }

    /// <summary>Build mode draws the house while it is open: put ours away and give the lane back.</summary>
    void Detach()
    {
        _detached = true;
        foreach (var shell in _shells.Views) shell.Present(false);
        // (Build mode opens on a copy of the lane's Ash House with its loft and bathroom in it, when that is the house.)
        _ash.Present(false);
        foreach (var paint in _paint) paint.Mesh.Visible = false;
        _view.Unretire();
    }

    public override void _Process(double delta)
    {
        if (_build.Active) return;
        var snap = _session.Snapshot;
        if ((_dirty || snap.BuildRevision != _revision || snap.WorldVersion != _version) && !_fetching) Fetch(snap.BuildRevision, snap.WorldVersion);
        if (_detached) return;
        _active.Clear();
        foreach (var person in snap.Agents)
            if (person.Action == "use" && person.ObjectId is { } id) _active.Add(id);
        foreach (var shell in _shells.Views) shell.Step((float)delta, _active);
        foreach (var (house, paint) in _paint)
            if (paint.Visible == house.Closed) paint.Visible = !house.Closed;
        _ash.Step((float)delta, _active);
    }

    async void Fetch(double revision, long version)
    {
        _fetching = true;
        _dirty = false;
        try
        {
            var (models, bath) = await _session.Sim.Ask((world) =>
                (world.Buildings.Values.Where(Occupy.Placed).Select(Hearth.Core.Building.Model.CloneModel).ToList(), Hearth.Core.Sim.BuildLife.AshBathOn(world)));
            _revision = revision;
            _version = version;
            if (!_build.Active) Show(models, bath);
        }
        catch (Exception error)
        {
            GD.PushWarning($"Could not read the house: {error.Message}");
        }
        finally
        {
            _fetching = false;
        }
    }

    // The lane's windows and door surrounds are cut into its own meshes. Reuse their
    // exact triangles, including window holes, and inherit the parent's cutaway.
    void PaintOriginal(HouseholdModel model, HashSet<string> original, DrawnHouse house)
    {
        var painted = model.Walls.Where(w => original.Contains(w.Id) && w.Interior is not (null or "plaster")).ToArray();
        if (painted.Length == 0 || !_view.Lane.Structures.TryGetValue(model.ResidencePlaceId, out var lane) ||
            Hearth.Core.Sim.Layout.StructureById(model.ResidencePlaceId) is not { } lot) return;
        var center = new Vector3((float)(lot.MinX + lot.MaxX) / 2, 0, (float)(lot.MinZ + lot.MaxZ) / 2);
        foreach (var mesh in lane.Walls)
        {
            // The lane indexes glass, sash, crown mouldings and siding as walls too.
            // Exterior walls have a separate lining. Partitions are single numbered meshes.
            var name = mesh.Name.ToString();
            if (!name.EndsWith("_inside") && !(name.Contains("_wall_") && char.IsDigit(name[^1]))) continue;
            var shapes = new Shapes();
            var transform = mesh.GlobalTransform;
            var local = transform.AffineInverse();
            var faces = mesh.Mesh.GetFaces();
            for (int i = 0; i < faces.Length; i += 3)
            {
                var a = transform * faces[i];
                var b = transform * faces[i + 1];
                var c = transform * faces[i + 2];
                var normal = (c - a).Cross(b - a).Normalized();
                if (Mathf.Abs(normal.Y) > .01f) continue;
                var mid = (a + b + c) / 3;
                foreach (var wall in painted)
                {
                    var alongX = wall.A.Z == wall.B.Z;
                    if (Mathf.Abs(alongX ? normal.Z : normal.X) < .99f ||
                        Geom.DistToSegment(wall.A, wall.B, new(mid.X, mid.Z)) > wall.Thickness / 2 + .04 ||
                        wall.Exterior != null && normal.Dot(center - mid) < 0) continue;
                    var lift = normal * .003f;
                    Vector2 Uv(Vector3 p) => new(alongX ? p.X : p.Z, p.Y);
                    Shapes.Tri(shapes.On(HouseholdView.Inside(wall.Interior)),
                        local * (a + lift), local * (b + lift), local * (c + lift),
                        (transform.Basis.Transposed() * normal).Normalized(), Uv(a), Uv(b), Uv(c));
                    break;
                }
            }
            if (shapes.Empty) continue;
            var paint = new MeshInstance3D { Mesh = shapes.Commit(), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            mesh.AddChild(paint);
            _paint.Add((house, paint));
        }
    }

    void Show(List<HouseholdModel> models, bool ashBath)
    {
        var probeTime = System.Diagnostics.Stopwatch.StartNew();

        _view.Unretire();
        _detached = false;
        BuiltinDrawing.ApplyAll(_view.Lane, models);

        void ClearPaint(DrawnHouse shell)
        {
            _paint.RemoveAll(p =>
            {
                if (p.House != shell) return false;
                p.Mesh.Visible = false;
                p.Mesh.QueueFree();
                return true;
            });
        }

        DrawnHouse Create()
        {
            var house = new HouseholdView { Name = "PlayHousehold" };
            AddChild(house, true);
            return new DrawnHouse(_view, _state, house);
        }

        void Rebuild(DrawnHouse shell, HouseholdModel model)
        {
            ClearPaint(shell);
            shell.Retired.Clear();
            var covered = model.FloorFinishes.Count > 0;
            shell.House.SkipGroundFloors = model.AdoptedStructureId != null && Hearth.Core.Sim.HomePlots.Find(model.AdoptedStructureId) == null && !covered;
            var (walls, roof) = Hearth.Core.Sim.BuildLife.OriginalShell(model, ashBath);
            var original = new HashSet<string>();
            if (walls)
            {
                foreach (var wall in model.Walls)
                    if ((wall.Story ?? 0) == 0 && wall.Id != AshBath.WALL_ID && !Hearth.Core.Sim.BuildLife.InteriorPartition(wall.Id)) original.Add(wall.Id);
                PaintOriginal(model, original, shell);
                foreach (var opening in model.Openings)
                    if (original.Contains(opening.WallId)) original.Add(opening.Id);
            }
            if (roof) foreach (var span in model.Roofs) original.Add(span.Id);
            shell.House.Draws = id => !original.Contains(id);
            shell.OverLane = roof;
            shell.Show(model);
            if (walls && model.AdoptedStructureId == AshBath.HOUSE)
                AshParts.Match(shell.House, _view.City, ashBath, model.Walls.Any(w =>
                    w.Id == AshBath.WALL_ID && w.Interior is not (null or "plaster")));
            GD.Print($"House: {model.Walls.Count} walls, {shell.Solids} street walls, {shell.Doors} doors drawn in play ({model.ResidencePlaceId})");
            if (model.AdoptedStructureId is not { } adopted || (walls && roof && !covered)) return;
            var hidden = HouseholdView.HideAdopted(_view.City, adopted, covered, walls, roof);
            foreach (var (node, was) in hidden) node.Visible = was;
            shell.Retired.AddRange(hidden.Select(h => h.Node));
        }

        _shells.Sync(models, ashBath, Create, Rebuild, shell =>
        {
            ClearPaint(shell);
            shell.Present(false);
            shell.House.QueueFree();
        });
        foreach (var shell in _shells.Views)
        {
            shell.Present(true);
            shell.RefreshBuiltins();
            _view.Retire(shell.Retired);
        }
        ShowAsh(!models.Any(m => m.AdoptedStructureId == AshBath.HOUSE), ashBath);
        GD.Print($"TIMER game/src/Play/PlayHouse.cs {probeTime.Elapsed.TotalMilliseconds:F2} ms");
    }

    void ShowAsh(bool standing, bool bath)
    {
        if (standing && _ashBath != bath)
        {
            _ash.Show(AshParts.Model(bath));
            AshParts.Match(_ash.House, _view.City, bath);
            _ashBath = bath;
        }
        _ash.Present(standing);
    }
}

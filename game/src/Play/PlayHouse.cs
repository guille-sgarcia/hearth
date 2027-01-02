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
    internal const int Turn = -5;
    readonly PlaySession _session;
    readonly LaneView _view;
    readonly PlayBuild _build;
    readonly LaneState _state;
    readonly BedFinder _beds;
    readonly BuildingViews<DrawnHouse> _shells = new();
    readonly List<(DrawnHouse House, MeshInstance3D Mesh, bool Outside)> _paint = new();
    double _revision = double.NaN;
    long _version = -1;
    bool _fetching;
    (List<HouseholdModel> Models, bool Bath)? _pending;
    bool _dirty = true;
    bool _detached;
    /// <summary>What the lane's drawing of an unedited Ash House lacks.</summary>
    DrawnHouse _ash = null!;
    bool? _ashBath;

    public PlayHouse(PlaySession session, LaneView view, PlayBuild build, LaneState state, BedFinder beds)
    {
        _session = session;
        _view = view;
        _build = build;
        _state = state;
        _beds = beds;
        Name = "PlayHouse";
        // After the lane (its cutaway and camera ignore list), before the camera.
        ProcessPriority = Turn;
    }

    public override void _Ready()
    {
        DrawnHouse.PrepareFurnishings();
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
        _pending = null;
        _detached = true;
        foreach (var shell in _shells.Views) shell.Present(false);
        // (Build mode opens on a copy of the lane's Ash House with its loft and bathroom in it, when that is the house.)
        _ash.Present(false);
        foreach (var paint in _paint) paint.Mesh.Visible = false;
        _view.Unretire();
    }

    internal static bool CanPresent(bool dirty, long fetchedWorld, double fetchedRevision, long world, double revision) =>
        !dirty && world == fetchedWorld && revision == fetchedRevision;

    public override void _Process(double delta)
    {
        if (_build.Active) return;
        var snap = _session.Snapshot;
        if (_pending is { } pending)
        {
            _pending = null;
            if (CanPresent(_dirty, _version, _revision, snap.WorldVersion, snap.BuildRevision))
                Show(pending.Models, pending.Bath);
        }
        if ((_dirty || snap.BuildRevision != _revision || snap.WorldVersion != _version) && !_fetching) Fetch();
        if (_detached) return;
        foreach (var shell in _shells.Views) shell.Step((float)delta);
        foreach (var (house, paint, outside) in _paint)
        {
            var shown = outside || !house.Closed;
            if (paint.Visible != shown) paint.Visible = shown;
        }
        _ash.Step((float)delta);
    }

    async void Fetch()
    {
        _fetching = true;
        _dirty = false;
        try
        {
            var (models, bath, version, revision) = await _session.Sim.Ask((world) =>
                (world.Buildings.Values.Where(Occupy.Placed).Select(Hearth.Core.Building.Model.CloneModel).ToList(), Hearth.Core.Sim.BuildLife.AshBathOn(world),
                    _session.Sim.CommandWorldVersion, world.BuildRevision));
            var snap = _session.Snapshot;
            var result = HouseFetch.Judge(_build.Active, _shells.Views.Length == 0 || _detached, _dirty,
                version, revision, snap.WorldVersion, snap.BuildRevision);
            if (result == FetchResult.Retry)
            {
                _dirty = true;
                return;
            }
            _revision = revision;
            _version = version;
            // The sim can reply after drawing, in the frame that also received
            // the new household. Apply the complete edit before the next cut.
            if (result == FetchResult.Present) Show(models, bath);
            else _pending = (models, bath);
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

    void Show(List<HouseholdModel> models, bool ashBath)
    {
        _view.Unretire();
        _detached = false;
        BuiltinDrawing.ApplyAll(_view.Lane, models);
        var lawn = FieldTerrain.All(models);
        var built = 0;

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
            var others = YardGround.Others(models, model);
            if (shell.Others == others && shell.TryFurniture(model, ashBath)) return;
            shell.Others = others;
            shell.Bath = ashBath;
            ClearPaint(shell);
            shell.Retired.Clear();
            shell.House.Lawn = lawn;
            var covered = model.FloorFinishes.Count > 0;
            shell.House.SkipGroundFloors = model.AdoptedStructureId != null && Hearth.Core.Sim.HomePlots.Find(model.AdoptedStructureId) == null && !covered;
            var (walls, roof) = shell.House.UseOriginal(_view, model, ashBath, (paint, outside) => _paint.Add((shell, paint, outside)));
            shell.Retired.AddRange(shell.House.Replaced);
            shell.OverLane = roof;
            shell.Show(model);
#if DEBUG || HOUSEHOLD_TESTS
            if (model.ResidencePlaceId == "ash-house" && OS.GetCmdlineUserArgs().Contains("--check-furniture")) shell.CheckFurniture();
#endif
            if (!walls || shell.House.Replaced.Count != 0) shell.House.MountFront(_view, model);
            if (walls && model.AdoptedStructureId == AshBath.HOUSE && Hearth.Core.Sim.BuildLife.OriginalBath(model))
                AshParts.Match(shell.House, _view.City, ashBath, model.Walls.Any(w =>
                    w.Id == AshBath.WALL_ID && w.Interior is not (null or "plaster")));
            GD.Print($"House: {model.Walls.Count} walls, {shell.Solids} street walls, {shell.Doors} doors drawn in play ({model.ResidencePlaceId})");
            Preparing.Step($"Building the houses: {++built} of {models.Count}");
            if (model.AdoptedStructureId is not { } adopted || (walls && roof && !covered)) return;
            var hidden = HouseholdView.HideAdopted(_view, adopted, covered, walls, roof);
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
        RefreshPieces();
        if (built > 0) Preparing.CatchUp(_view.Batches);
#if DEBUG || HOUSEHOLD_TESTS
        if (OS.GetCmdlineUserArgs().Contains("--check-headroom")) Headroom.Check(this, _view, _shells.Views, models);
#endif
    }

    internal void RefreshPieces() => _beds.Refresh(_shells.Views, _ash);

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

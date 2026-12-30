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
    readonly List<DrawnHouse> _shells = new();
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
        _session.WorldReplaced += () => _dirty = true;
        _session.ControlledChanged += (_) => _dirty = true;
    }

    /// <summary>Build mode draws the house while it is open: put ours away and give the lane back.</summary>
    void Detach()
    {
        _detached = true;
        foreach (var shell in _shells) shell.Present(false);
        // (Build mode opens on a copy of the lane's Ash House with its loft and bathroom in it, when that is the house.)
        _ash.Present(false);
        _view.Unretire();
    }

    public override void _Process(double delta)
    {
        if (_build.Active) return;
        var snap = _session.Snapshot;
        if ((_dirty || snap.BuildRevision != _revision || snap.WorldVersion != _version) && !_fetching) Fetch(snap.BuildRevision, snap.WorldVersion);
        if (_detached) return;
        foreach (var shell in _shells) shell.Step((float)delta);
        _ash.Step((float)delta);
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

    void Show(List<HouseholdModel> models, bool ashBath)
    {
        _view.Unretire();
        _detached = false;
        BuiltinDrawing.ApplyAll(_view.Lane, models);
        while (_shells.Count > models.Count)
        {
            _shells[^1].Present(false);
            _shells[^1].House.QueueFree();
            _shells.RemoveAt(_shells.Count - 1);
        }
        for (var i = 0; i < models.Count; i++)
        {
            var model = models[i];
            if (i == _shells.Count)
            {
                var house = new HouseholdView { Name = $"PlayHousehold{i}" };
                AddChild(house);
                _shells.Add(new DrawnHouse(_view, _state, house));
            }
            var shell = _shells[i];
            var covered = model.FloorFinishes.Count > 0;
            shell.House.SkipGroundFloors = model.AdoptedStructureId != null && Hearth.Core.Sim.HomePlots.Find(model.AdoptedStructureId) == null && !covered;
            var (walls, roof) = Hearth.Core.Sim.BuildLife.OriginalShell(model, ashBath);
            var original = new HashSet<string>();
            if (walls)
            {
                foreach (var wall in model.Walls)
                    if ((wall.Story ?? 0) == 0 && wall.Id != AshBath.WALL_ID) original.Add(wall.Id);
                foreach (var opening in model.Openings)
                    if (original.Contains(opening.WallId)) original.Add(opening.Id);
            }
            if (roof) foreach (var span in model.Roofs) original.Add(span.Id);
            shell.House.Draws = id => !original.Contains(id);
            shell.OverLane = roof;
            shell.Show(model);
            if (walls && model.AdoptedStructureId == AshBath.HOUSE) AshParts.Match(shell.House, _view.City, ashBath);
            GD.Print($"House: {model.Walls.Count} walls, {shell.Solids} street walls, {shell.Doors} doors drawn in play ({model.ResidencePlaceId})");
            if (model.AdoptedStructureId is not { } adopted || (walls && roof && !covered)) continue;
            var hidden = HouseholdView.HideAdopted(_view.City, adopted, covered, walls, roof);
            foreach (var (node, was) in hidden) node.Visible = was;
            _view.Retire(hidden.Select(h => h.Node));
        }
        ShowAsh(!models.Any(m => m.AdoptedStructureId == AshBath.HOUSE), ashBath);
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

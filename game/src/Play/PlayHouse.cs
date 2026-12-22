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
/// <c>world.Building</c> between substeps and draws it with <see cref="HouseholdView"/>; the lane's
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
    HouseholdModel? _model;
    double _revision = double.NaN;
    long _version = -1;
    bool _fetching;
    bool _dirty = true;
    bool _detached;
    /// <summary>The household's edited shell.</summary>
    DrawnHouse _shell = null!;
    /// <summary>What the lane's drawing of an unedited Ash House lacks.</summary>
    DrawnHouse _ash = null!;
    bool? _ashBath;

    /// <summary>The household view drawing the house in play.</summary>
    public HouseholdView House => _shell.House;
    /// <summary>The model drawn now (a copy of the sim's), or null.</summary>
    public HouseholdModel? Model => _model;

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
        var house = new HouseholdView { Name = "PlayHousehold" };
        AddChild(house);
        _shell = new DrawnHouse(_view, _state, house);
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
        _shell.Present(false);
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
        _shell.Step((float)delta);
        _ash.Step((float)delta);
    }

    async void Fetch(double revision, long version)
    {
        _fetching = true;
        _dirty = false;
        try
        {
            var (model, bath) = await _session.Sim.Ask((world) =>
                (world.Building == null ? null : Hearth.Core.Building.Model.CloneModel(world.Building), Hearth.Core.Sim.BuildLife.AshBathOn(world)));
            _revision = revision;
            _version = version;
            if (!_build.Active) Show(model, bath);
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

    /// <summary>
    /// Draw <paramref name="model"/> (null or an empty lot: nothing) and retire the lane's drawing of its adopted house.
    /// Unless that is Ash House, what the lane's Ash House lacks is drawn too, with its bathroom when this world has one.
    /// </summary>
    public void Show(HouseholdModel? model, bool ashBath = false)
    {
        _view.Unretire();
        _model = model;
        _detached = false;
        BuiltinDrawing.Apply(_view.Lane, model);
        var covered = model != null && model.FloorFinishes.Count > 0;
        _shell.House.SkipGroundFloors = model?.AdoptedStructureId != null && !covered;
        _shell.Show(model);
        ShowAsh(model?.AdoptedStructureId != AshBath.HOUSE, ashBath);
        if (model == null) return;
        GD.Print($"House: {model.Walls.Count} walls, {_shell.Solids} street walls, {_shell.Doors} doors drawn in play");
        if (model.AdoptedStructureId is { } adopted)
        {
            var hidden = HouseholdView.HideAdopted(_view.City, adopted, covered);
            foreach (var (node, was) in hidden) node.Visible = was;
            _view.Retire(hidden.Select((h) => h.Node));
        }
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

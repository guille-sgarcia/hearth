using System;
using System.Linq;
using System.Collections.Generic;
using Godot;
using Hearth.Core.Sim;
using Hearth.View;
using CabStage = Hearth.People.CabStage;
using ICabs = Hearth.People.ICabs;
using Time = Hearth.Core.Sim.Time;

namespace Hearth.Play;

/// <summary>
/// The living street, drawn from the snapshot: the season on leaves and lawns and the snow lying
/// (<see cref="SeasonLook"/>), snow falling (<see cref="Snowfall"/>), the cab under each rider
/// (<see cref="StreetRides"/>), what a happening puts on the Green (<see cref="HappeningProps"/>), the
/// houses' front steps, people passing through (<see cref="Townsfolk"/>, through a second
/// <see cref="PeopleView"/> with a fixed pool of figures).
/// It only draws; the sim decides.
/// </summary>
public partial class TownLife : Node3D
{
    readonly PlaySession _session;
    readonly LaneView _view;
    readonly LaneState _state;
    SeasonLook _season = null!;
    Snowfall _snow = null!;
    StreetRides _rides = null!;
    HappeningProps _props = null!;
    PeopleView _passers = null!;
    /// <summary>Start a driver pool and its builder only when occupants are enabled.</summary>
    PeopleView? _drivers;
    readonly LaneState _driverState = new();
    readonly SimSnapshot _driverSnap = new();
    readonly LaneState _passerState = new();
    readonly SimSnapshot _passerSnap = new();
    /// <summary>Which passer walks in which pool slot (a slot's figure keeps its look, so none is rebuilt).</summary>
    string?[] _slots = new string?[Townsfolk.CAP];
    readonly List<Rider> _riders = new();
    readonly List<HappeningSpot> _spots = new();
    (long World, double Minute) _lastMinute = (-1, double.NaN);
    float _cover;
    float _snowing;
    double _passersAt = double.NaN;
    List<Passer> _passing = new();
    /// <summary>--passers=off: no townsfolk (a still of the residents alone).</summary>
    public bool Passers { get; init; } = true;
    /// <summary>At most this many passer figures (--max-passers=; a memory cap for stills).</summary>
    public int MaxPassers { get; init; } = Townsfolk.CAP;
    /// <summary>The figures of those passing through, for whoever must keep clear of them.</summary>
    public PeopleView Walking => _passers;
    /// <summary>A still's forced snow on the ground, 0..1 (--snow=).</summary>
    public float? ForceCover { get; init; }

    public TownLife(PlaySession session, LaneView view, LaneState state)
    {
        _session = session;
        _view = view;
        _state = state;
        Name = "TownLife";
    }

    public override void _Ready()
    {
        _season = new SeasonLook(_view.Materials);
        _snow = new Snowfall { Name = "Snowfall" };
        AddChild(_snow);
        _snow.Shelter(_view.Lane);
        _rides = new StreetRides { Name = "StreetRides" };
        AddChild(_rides);
        _props = new HappeningProps { Name = "Happenings", Grass = _view.Materials.Tufts };
        AddChild(_props);
        _view.Batches.Also(FrontSteps.Mount(_view.City, this));
        PlaceFurnishings(_session.Snapshot);
        _slots = new string?[Math.Clamp(MaxPassers, 0, Townsfolk.CAP)];
        _passers = new PeopleView { MaxFigures = _slots.Length + 1, KeepsShapes = false };
        _passers.Name = "Passers";
        AddChild(_passers);
    }

    void DrawDrivers(Vector3 eye)
    {
        if (!PictureSettings.ShowCabOccupants)
        {
            // Drain any builds already in flight when the preset changed.
            if (_drivers == null || _drivers.Agents == 0 && _drivers.BuildQueue == 0) return;
            _driverSnap.Agents.Clear();
        }
        else if (_driverSnap.Agents.Count == 0)
        {
            if (_drivers == null)
            {
                _drivers = new PeopleView { Name = "Drivers", MaxFigures = StreetRides.Drivers, KeepsShapes = false, Cabs = _rides };
                AddChild(_drivers);
            }
            for (var i = 0; i < StreetRides.Drivers; i++)
                _driverSnap.Agents.Add(new AgentSnapshot(StreetRides.DriverIds[i], "Driver", "passer", Townsfolk.WEST - 20, StreetMap.LANE_Z, 0, 0,
                    "ride", null, null, null, 80, 80, 80, 60, 70, 80, 80, 0, "content", null, null, StreetRides.DriverLook(i)) { Posture = "ride" });
        }
        _drivers!.Sync(_driverSnap, null, eye, _driverState);
    }

    /// <summary>The snapshot's pieces when the furnishings were last stood: how many, and of which world.</summary>
    (int Count, long World) _furnished = (-1, -1);
    internal event System.Action? Furnished;

    /// <summary>The houses' own extra pieces, and the beds of anyone who has moved in since.</summary>
    void PlaceFurnishings(SimSnapshot snap)
    {
        var now = (snap.Objects.Count, snap.WorldVersion);
        if (now == _furnished) return;
        var pieces = new HashSet<string>();
        foreach (var obj in snap.Objects) pieces.Add(obj.Id);
        FurnishProps.Place(_view.Lane, this, pieces, _furnished.World >= 0 && _furnished.World != now.WorldVersion);
        _furnished = now;
        Furnished?.Invoke();
    }

    public override void _Process(double delta)
    {
        var dt = (float)delta;
        var snap = _session.Snapshot;
        PlaceFurnishings(snap);
        var town = snap.Town;
        var seasonDays = town.SeasonDays;
        var eye = _view.Camera.GlobalPosition;

        // The season: the year's share gone, and the snow lying (worked out once a sim minute).
        var year = (float)Seasons.YearFraction(snap.Day, snap.Minute, seasonDays);
        var minute = (snap.WorldVersion, Math.Floor(snap.Day * 1440 + snap.Minute));
        if (minute != _lastMinute)
        {
            _lastMinute = minute;
            _view.Materials.Glass.Occupancy(snap);
            _cover = ForceCover ?? (float)Seasons.SnowCover(snap.Seed, snap.Day, snap.Minute, seasonDays, town.FairStart);
        }
        _season.Apply(year, _cover);
        _view.Air.SnowLying = _cover;
        var snowing = _state.Weather == WeatherKind.Snow ? 1f : 0f;
        _snowing += (snowing - _snowing) * Mathf.Min(1f, dt * 0.3f);
        _snow.Open(_view.Opened);
        _snow.Stir(eye, Wind.Now, _snowing);

        // The happenings on now.
        _spots.Clear();
        var busy = false;
        foreach (var item in town.Events)
        {
            if (item.State != "on") continue;
            _spots.Add(new HappeningSpot(item.Id, item.Kind, (float)item.X, (float)item.Z, (float)item.Radius, item.Covered));
            if (item.Place is "Cinder Green" or "the pavilion") busy = true;
        }
        _props.Sync(_spots);

        if (Passers) DrawPassers(snap, busy, eye);
    }

    /// <summary>The cars, for whoever draws the people in them.</summary>
    public ICabs Cabs => _rides;

    /// <summary>The cabs under the riders, and who drives them: before the people are put in their places, or those in a car would be a frame behind it.</summary>
    public void Drive(double delta)
    {
        var eye = _view.Camera.GlobalPosition;
        _riders.Clear();
        foreach (var agent in _session.Snapshot.Agents)
            if (agent.Action == "ride" || agent.Posture == "ride")
            {
                _riders.Add(new Rider(agent.Id, (float)agent.X, (float)agent.Z, (float)agent.Yaw,
                    agent.Stage switch { Actions.GETTING_IN => CabStage.In, Actions.GETTING_OUT => CabStage.Out, _ => CabStage.Drives }, (float)agent.StageTime));
                _rides.SetPolice(agent.Id, agent.Action == "shift", false);
            }
        _rides.Sync(_riders, (float)delta, LampClock.Darkness(_state.Hour) > 0.4f, eye);
        DrawDrivers(eye);
    }

    void DrawPassers(SimSnapshot snap, bool busy, Vector3 eye)
    {
        var at = Math.Floor((snap.Day * 1440 + snap.Minute) * 20) / 20;
        if (at != _passersAt || Math.Abs(eye.X - _passersEye.X) + Math.Abs(eye.Z - _passersEye.Z) > 1)
        {
            if (at != _passersAt) _passing = Townsfolk.At(snap.Seed, snap.Day, snap.Minute, snap.Town.SeasonDays, busy,
                snap.TimeScale > 0 ? snap.TimeScale : Time.DEFAULT_TIMESCALE, snap.Town.FairStart);
            _passersAt = at;
            _passersEye = eye;
            PlacePassers(eye);
            if (_view.Materials.Flora is { } flora)
            {
                // (The birds mind them too.)
                flora.Others.Clear();
                foreach (var p in _passing) flora.Others.Add((p.X, p.Z));
            }
        }
        _passers.Sync(_passerSnap, null, eye, _passerState);
    }

    Vector3 _passersEye;
    readonly HashSet<string> _live = new();
    readonly Dictionary<int, Passer> _placed = new();

    /// <summary>The pool's figures for the passers there are now (as often as they are worked out, not every frame).</summary>
    void PlacePassers(Vector3 eye)
    {
        // Keep each passer in the slot they had; give newcomers a free slot whose look is theirs if one is.
        _live.Clear();
        foreach (var p in _passing) _live.Add(p.Id);
        for (var i = 0; i < _slots.Length; i++) if (_slots[i] is { } id && !_live.Contains(id)) _slots[i] = null;
        var looks = Townsfolk.Looks;
        _passerSnap.Agents.Clear();
        _placed.Clear();
        foreach (var p in _passing)
        {
            var slot = Array.IndexOf(_slots, p.Id);
            if (slot < 0)
            {
                for (var i = 0; i < _slots.Length && slot < 0; i++) if (_slots[i] == null && i % looks.Count == p.Look % looks.Count) slot = i;
                for (var i = 0; i < _slots.Length && slot < 0; i++) if (_slots[i] == null) slot = i;
                if (slot < 0) continue;
                _slots[slot] = p.Id;
            }
            _placed[slot] = p;
        }
        Mind(eye, looks[1 % looks.Count]);
        for (var i = 0; i < _slots.Length; i++)
        {
            var look = looks[i % looks.Count];
            if (_placed.TryGetValue(i, out var p) && new Vector2((float)p.X - eye.X, (float)p.Z - eye.Z).Length() < 70)
            {
                _passerSnap.Agents.Add(new AgentSnapshot(Pool[i], "Passer-by", "passer", p.X, p.Z, p.Yaw, 0,
                    p.Pausing ? null : "go", null, null, null, 80, 80, 80, 60, 70, 80, 80, 0, "content", null, null, look)
                { Posture = p.Pausing ? null : "go", Mood = "Steady" });
            }
            else
            {
                // An empty slot keeps its figure, hidden (the people view hides anyone riding).
                _passerSnap.Agents.Add(new AgentSnapshot(Pool[i], "Passer-by", "passer", Townsfolk.WEST - 20, StreetMap.LANE_Z, 0, 0,
                    "ride", null, null, null, 80, 80, 80, 60, 70, 80, 80, 0, "content", null, null, look) { Posture = "ride" });
            }
        }
    }

    /// <summary>Whoever minds the desk at the Bellows while it is open: drawn there, and nobody the sim knows.</summary>
    void Mind(Vector3 eye, Appearance look)
    {
        var snap = _session.Snapshot;
        var (opens, closes) = Club.Hours(snap.Day);
        var here = snap.Minute >= opens - 10 && snap.Minute < closes + 10 && snap.Objects.Exists((obj) => obj.Id == "club-desk") &&
            new Vector2((float)ClubPlan.Minder.X - eye.X, (float)ClubPlan.Minder.Z - eye.Z).Length() < (_view.Opened == Club.ID ? ClubShell.RoomsFrom : ClubShell.MinderFrom);
        _passerSnap.Agents.Add(new AgentSnapshot("club-minder", Club.MINDER, "passer", here ? ClubPlan.Minder.X : Townsfolk.WEST - 20, here ? ClubPlan.Minder.Z : StreetMap.LANE_Z, -Math.PI / 2, 0,
            here ? null : "ride", null, null, null, 80, 80, 80, 60, 70, 80, 80, 0, "content", null, null, look) { Posture = here ? null : "ride", Mood = "Steady" });
    }

    static readonly string[] Pool = Enumerable.Range(0, Townsfolk.CAP).Select((i) => $"pool-{i}").ToArray();
}

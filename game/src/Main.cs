using System.Collections.Generic;
using System.Globalization;
using Godot;
using Hearth.Audio;
using Hearth.Build;
using Hearth.Core.Building;
using Hearth.Core.Sim;
using Hearth.Hud;
using Hearth.Menu;
using Hearth.People;
using Hearth.Play;
using Hearth.View;

namespace Hearth;

/// <summary>
/// Hearth's root: starts the sim (<see cref="PlaySession"/>: <c>createWorld(7)</c>, or the save slot),
/// lights the lane, loads Cinder Lane and hands it to the world view (<see cref="LaneView"/>), draws
/// the people (<see cref="PeopleView"/>) and takes play's input (<see cref="PlayInput"/>).
/// Each frame the newest sim snapshot fills the <see cref="LaneState"/>: the hour, the weather,
/// the lamp switches, where the people are.
/// Command line: <c>--shot=PATH</c> renders once the people are built and the picture settles, saves
/// a PNG and quits; <c>--frames=N</c> how many frames a shot settles for (90); <c>--hour=H</c> sets the
/// sim's clock at the start; <c>--sim-minutes=N</c> runs the sim N minutes ahead before the first frame;
/// With none of the flags that say what to play it opens on the title screen (<see cref="GameMenus"/>); <c>--title</c> asks for it anyway;
/// <c>--load[=SLOT]</c> opens that saved game (the newest); <c>--autosave=SECONDS</c> autosaves in a scripted run too;
/// <c>--new</c> ignores the save slot (a shot does too, unless <c>--saved</c>); <c>--seed=S</c> (7);
/// <c>--play=ID</c> plays that person; <c>--weather=clear|cloudy|fog|rain|storm</c> overrides the sim's
/// sky; <c>--overcast=0..1</c> extra grey; <c>--picture=low|medium|high</c> the picture preset (kept in
/// <c>user://picture.json</c>); <c>--walls=cut|down|up</c> play mode's walls; <c>--at=x,z</c> looks at
/// that point instead of following; <c>--yaw</c>, <c>--pitch</c>, <c>--distance</c> the camera;
/// <c>--sync-builds</c> builds figures on the main thread; <c>--debug</c> shows the F3 overlay;
/// <c>--use=OBJECT</c> the played person takes that piece's first offer; <c>--then-walk=x,z</c> walks them there once build mode has closed, printing the path
/// against the footprints of what stands in the house; <c>--build=OPS</c> a still
/// opens build mode and runs those <see cref="BuildScript"/> ops; <c>--hud=off</c> a still without the HUD;
/// <c>--views=NAME@x,z[,y[,yaw[,pitch[,distance]]]];...</c> more stills of the same run from other cameras;
/// <c>--bench[=OUT.json]</c> measures the game at fixed stops and quits (<see cref="Bench"/>);
/// <c>--day=N</c> starts on that day; <c>--season-days=N</c> the season's length; <c>--snow=0..1</c> snow lying
/// (a still); <c>--passers=off</c> no passers-by; <c>--max-people=N</c> draws only N of the lane's people, the
/// played one first, then <c>--faces=ID,ID</c>, then the nearest; <c>--script=FILE</c> a scripted player (<see cref="PlayScript"/>).
/// </summary>
public partial class Main : Node3D
{
    Atmosphere _air = null!;
    OrbitCamera _camera = null!;
    LaneView _view = null!;
    PeopleView _people = null!;
    LittleOnes _little = null!;
    DebugOverlay _overlay = null!;
    PlaySession _session = null!;
    GameHud _hud = null!;
    FaceStudio _faces = null!;
    PlayBuild _build = null!;
    PlayInput _input = null!;
    Soundscape _sound = null!;
    float _indoors;
    readonly LaneState _state = new();
    readonly Dictionary<string, bool> _lit = new();
    internal readonly List<LampView> Lamps = new();
    internal readonly List<TelevisionView> Televisions = new();
    string? _shot;
    /// <summary>--build[=OPS]: a still opens build mode once the figures are cut and runs these ops (BuildScript).</summary>
    string? _buildOps;
    BuildScript? _buildScript;
    /// <summary>--pick=raised: at the still, check every piece placed in build mode is picked by a click on it.</summary>
    string? _pick;
    /// <summary>--views=NAME@x,z[,y[,yaw[,pitch[,distance]]]];...: more stills of the same run, each from its own camera (NAME goes on the end of the file name; one that opens with a sky, "rain-street", forces it).</summary>
    readonly Queue<(string Name, float[] At)> _views = new();
    const int ViewSettle = 24;
    /// <summary>--hud=off: a still without the HUD (to compare the picture under it).</summary>
    bool _hudOff;
    int _frames;
    int _settle = 90;
    int _waited;
    float? _yaw, _pitch, _distance;
    Vector3? _lookAt;
    WeatherKind? _weather;
    long _litFrame = -1;
    /// <summary>A still's sim pace while it settles (slow, so the moment asked for holds).</summary>
    double _shotPace = 0.25;

    /// <summary>All of it is put together behind a page that says what is being done (<see cref="Preparing"/>).</summary>
    public override async void _Ready()
    {
        // (Without a screen the window is a stamp: the checks that aim at the screen need one of a size.)
        if (DisplayServer.GetName() == "headless") GetTree().Root.Size = new Vector2I(1280, 720);
        NoScreen.MakeRoom();
        WayOut.Heed();
        LogOff.Heed();
        StillOpening.Begin(GetTree(), LeaveOpening);
        ProcessPriority = -20;
        // (A play session is watched whatever flags it has for its picture; stills, scripts and the bench are often ended from outside.)
        Faults.Begin(watchTheEnd: System.Array.TrueForAll(OS.GetCmdlineUserArgs(), (arg) => System.Array.IndexOf(BESIDE_THE_TITLE, arg.Split('=')[0]) >= 0 || arg.Split('=')[0] is "--load" or "--new") || System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--watch") >= 0);
        var picture = PictureSettings.Load();
        var pictureChanged = false;
        _air = new Atmosphere { Name = "Atmosphere" };
        double? hour = null;
        double simMinutes = 0;
        double seed = 7;
        var fresh = false;
        var saved = false;
        string? slot = null;
        double? autosave = null;
        var title = !System.Array.Exists(OS.GetCmdlineUserArgs(), (arg) => System.Array.IndexOf(BESIDE_THE_TITLE, arg.Split('=')[0]) < 0);
        var syncBuilds = false;
        var debug = false;
        var maxPeople = int.MaxValue;
        var faces = System.Array.Empty<string>();
        string? play = null;
        string? social = null;
        string? walk = null;
        string? use = null;
        double? day = null, seasonDays = null;
        float? snowCover = null;
        var passers = true;
        var maxPassers = Townsfolk.CAP;
        double memEvery = 0;
        var benchEffects = false;
        string? bench = null, benchShots = null, benchStops = null;
        var (benchTries, benchMoves) = ("", 0);
        int? castSeed = null;
        var benchFrames = (Settle: 90, Sample: 300);
        foreach (var arg in OS.GetCmdlineUserArgs())
        {
            var (key, value) = arg.Contains('=') ? (arg[..arg.IndexOf('=')], arg[(arg.IndexOf('=') + 1)..]) : (arg, "");
            switch (key)
            {
                case "--shot": _shot = value; break;
                case "--build": _buildOps = value; break;
                case "--faces" when value != "sculpt": faces = value.Split(','); break;
                case "--script": _script = value; break;
                // (The script does not wait for the lane to be there: a player in a hurry.)
                case "--at-once": _atOnce = true; break;
                case "--pick": _pick = value; break;
                case "--views":
                    foreach (var one in value.Split(';', System.StringSplitOptions.RemoveEmptyEntries))
                    {
                        if (one.Split('@') is not [var viewName, var numbers]) continue;
                        var list = new List<float>();
                        foreach (var number in numbers.Split(',')) if (float.TryParse(number, CultureInfo.InvariantCulture, out var n)) list.Add(n);
                        if (list.Count >= 2) _views.Enqueue((viewName, list.ToArray()));
                    }
                    break;
                case "--hud" when value == "off": _hudOff = true; break;
                case "--frames" when int.TryParse(value, out var f): _settle = f; break;
                case "--hour" when double.TryParse(value, CultureInfo.InvariantCulture, out var h): hour = h; break;
                case "--sim-minutes" when double.TryParse(value, CultureInfo.InvariantCulture, out var m): simMinutes = m; break;
                case "--seed" when double.TryParse(value, CultureInfo.InvariantCulture, out var s): seed = s; break;
                case "--new": fresh = true; break;
                case "--saved": saved = true; break;
                case "--load": slot = value; break;
                case "--title": title = true; break;
                case "--hang-at-end": WayOut.Hang = true; break;
                case "--full-end": WayOut.Full = int.TryParse(value, out var allowed) && allowed > 0 ? allowed : 4; break;
                case "--autosave" when double.TryParse(value, CultureInfo.InvariantCulture, out var au): autosave = au; break;
                case "--sync-builds": syncBuilds = true; break;
                case "--debug": debug = true; break;
                case "--census": _census = true; break;
                case "--bench": bench = value; break;
                case "--bench-cast" when int.TryParse(value, out var cast): castSeed = cast; break;
                case "--bench-effects": benchEffects = true; break;
                case "--bench-shots": benchShots = value; break;
                case "--bench-stops": benchStops = value; break;
                case "--bench-moves": int.TryParse(value, out benchMoves); break;
                case "--bench-tries": benchTries = value; break;
                case "--bench-frames" when value.Split(',') is [var bf, var bs] && int.TryParse(bf, out var settleFor) && int.TryParse(bs, out var sampleFor): benchFrames = (settleFor, sampleFor); break;
                case "--figure-cache" when value == "off": FigureCache.Off = true; break;
                case "--strain": Strain.Begin(); break;
                case "--say-figures": FigureCache.Say = true; break;
                case "--timings": PeopleView.Timings = Field.Check = FrameKeeper.Say = true; break;
                case "--batches" when value == "off": LaneBatches.Off = true; break;
                case "--figure-lods" when value == "off": FigureMesh.NoLods = true; break;
                case "--mem": memEvery = double.TryParse(value, CultureInfo.InvariantCulture, out var me) && me > 0 ? me : 1; break;
                case "--max-people" when int.TryParse(value, out var most): maxPeople = most; break;
                case "--play": play = value; break;
                case "--social": social = value; break;
                case "--walk": walk = value; break;
                case "--then-walk": _thenWalk = value; break;
                case "--use": use = value; break;
                case "--day" when double.TryParse(value, CultureInfo.InvariantCulture, out var dd): day = dd; break;
                case "--season-days" when double.TryParse(value, CultureInfo.InvariantCulture, out var sd): seasonDays = sd; break;
                case "--snow" when float.TryParse(value, CultureInfo.InvariantCulture, out var sc): snowCover = sc; break;
                case "--passers" when value == "off": passers = false; break;
                case "--max-passers" when int.TryParse(value, out var mp): maxPassers = mp; break;
                case "--shot-pace" when double.TryParse(value, CultureInfo.InvariantCulture, out var sp): _shotPace = sp; break;
                case "--overcast" when float.TryParse(value, CultureInfo.InvariantCulture, out var o): _air.Overcast = o; break;
                case "--weather" when WeatherLook.TryParse(value, out var w): _weather = w; break;
                case "--picture" when PictureSettings.TryParse(value, out var q):
                    picture.Quality = q;
                    pictureChanged = true;
                    break;
                case "--yaw" when float.TryParse(value, CultureInfo.InvariantCulture, out var yaw): _yaw = yaw; break;
                case "--pitch" when float.TryParse(value, CultureInfo.InvariantCulture, out var pitch): _pitch = pitch; break;
                case "--distance" when float.TryParse(value, CultureInfo.InvariantCulture, out var d): _distance = d; break;
                case "--walls":
                    _state.Walls = value switch { "down" => WallMode.Down, "up" => WallMode.Up, _ => WallMode.Cut };
                    break;
                case "--at":
                    var parts = value.Split(',');
                    if (parts.Length == 2 && float.TryParse(parts[0], CultureInfo.InvariantCulture, out var x) && float.TryParse(parts[1], CultureInfo.InvariantCulture, out var z))
                        _lookAt = new Vector3(x, 0, z);
                    break;
            }
        }

        // The bench looks at the same world, people and picture every time.
        if (bench != null)
        {
            (fresh, seed, hour) = (!saved, 7, 12);
            if (benchStops == "morning") hour = null;
            Person.Seed = 7;
            if (!pictureChanged) picture.Quality = PictureQuality.High;
            pictureChanged = false;
        }

        picture.Announce();

        // The sim first: the world it opens decides the hour the sky starts at.
        var saves = ProjectSettings.GlobalizePath("user://");
        // (A scripted player saves too: beside the player's own day, not over it.)
        if (_script != null && !saved) saves = System.IO.Path.Combine(saves, "scripted");
        // (And neither it nor a still or the bench goes by the player's own interface settings, or changes them.)
        if (_script != null || _shot != null || bench != null) Prefs.Apart(System.IO.Path.Combine(ProjectSettings.GlobalizePath("user://"), "scripted"));
        else MenuLayer.ApplyWindow();
        // (From here on the player sees what is being done. A still and the bench have nobody to tell.)
        var preparing = Preparing.Needed || Preparing.Screen && _shot == null && bench == null ? new Preparing(this) : null;
        string? opened = null;
        void Warn(string line) => GD.PushWarning(opened = line);
        var world = title || slot != null ? OpenSlot(new Hearth.Core.Menu.SaveSlots(saves), slot, Warn) : null;
        var ofSave = world != null;
        if (slot != null && world == null)
        {
            // (Asked for by name: never a new game in its place.)
            GD.PrintErr($"Opened: nothing. There is no saved game to open{(slot.Length > 0 ? $" called {slot}" : "")} in {saves}");
            Faults.End();
            WayOut.End(1);
            return;
        }
        world ??= PlaySession.OpenWorld(saves, seed, fresh || title || slot != null || ((_shot != null || _script != null) && !saved), Warn);
        if (bench != null && !saved && !title && slot == null && castSeed is int draw) Bench.DrawCast(world, draw);
        if (hour is { } startHour) world.Clock.Minute = startHour * 60;
        if (day is { } startDay && startDay >= 1) world.Clock.Day = System.Math.Floor(startDay);
        if (seasonDays is { } length) Town.SetSeasonDays(world, length);
        _stationReview = _shot != null && slot == null && !saved && System.Array.Exists(OS.GetCmdlineUserArgs(), arg => arg == "--station-review");
        if (_stationReview)
        {
            StationReview.Seat(world);
            _shotPace = 0;
        }
        if (_shot != null && !saved && slot == null && System.Array.Exists(OS.GetCmdlineUserArgs(), arg => arg == "--case-slope"))
        {
            world.Building ??= Hearth.Core.Building.Sample.CreateHousehold("review", "cinder-green");
            world.Building.Terrain = [new TerrainPatch { Id = "review", Kind = "rise", X = 10, Z = 16, Radius = 3, Height = .65 }];
            BuildLife.PublishHousehold(world);
        }
        _session = new PlaySession(world, saves);
        // (A save that could not be read is said to the player too, once there are menus: Tell.)
        if (play != null) _session.Control(play);
        // --use=OBJECT: the played person takes that piece's first offer (a seat for a still).
        if (use != null) _session.UseDefault(use);
        // --social=ID:OFFER: the played person offers that to someone (a conversation for a still; OFFER may be "topic:joke").
        if (social?.Split(':', 2) is [var target, var offer]) _session.Social(target, offer, (line) => GD.Print($"Social {target}:{offer}: {line}"));
        // --walk=x,z: the played person walks there (a walker for a still).
        if (walk?.Split(',') is [var wx, var wz] && double.TryParse(wx, CultureInfo.InvariantCulture, out var walkX) && double.TryParse(wz, CultureInfo.InvariantCulture, out var walkZ)) _session.Walk(walkX, walkZ, 0);
        if (simMinutes > 0)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            _session.FastForward(simMinutes);
            GD.Print($"Sim: ran {simMinutes} minutes ahead in {clock.ElapsedMilliseconds} ms");
        }
        else if (play != null || social != null || walk != null || use != null) _session.Sim.Advance(0);
        _session.Notice += (line) => GD.Print($"Notice: {line}");
        ReadSim();
        _air.Hour = _state.Hour;
        _air.Weather = _state.Weather;
        AddChild(_air);
        if (preparing != null)
        {
            // (Nothing here runs until there is a street to run on.)
            SetProcess(false);
            picture.Apply(GetViewport(), _air.Env, _air.Sun);
            try { await preparing.Make(_air); }
            catch (System.Exception error) { GD.PushError($"The graphics could not be prepared: {error}"); }
            _preparing = preparing;
        }
        // Even a save at the same hour can bring different weather and lamps.
        _session.WorldReplaced += () =>
        {
            _litFrame = -1;
            ReadSim();
            _air.Hour = _state.Hour;
            _air.Weather = _state.Weather;
            _air.Settle();
        };

        // Fewer distinct material shaders, so fewer pipelines to compile and keep (MaterialVariants).
        MaterialVariants.Watch(GetTree());
        var city = StillOpening.Load<PackedScene>("res://models/cinder-lane.glb").Instantiate<Node3D>();
        city.Name = "CinderLane";
        AddChild(city);
        Preparing.Step();
        // The clinic and the reading room stand past the end of the baked lane.
        var shells = new Node3D { Name = "WorkplaceShells" };
        AddChild(shells);
        WorkplaceShells.Place(shells);
        Preparing.Step();

        _camera = new OrbitCamera { Name = "Camera" };
        _view = new LaneView(_state, city, _air, _camera) { ProcessPriority = -10 };
        AddChild(_view);
        Preparing.Step();
        _view.Batches.Also(shells);
        AddChild(new StationShell { Name = "PoliceStation", Lane = _view, Session = _session });
        AddChild(_camera);
        _people = new PeopleView(!syncBuilds) { MaxFigures = maxPeople };
        _people.Faces.UnionWith(faces);
        _people.Beds = new BedFinder(_view.Lane);
        AddChild(_people);
        Preparing.Step();
        AddChild(_little = new LittleOnes { Grown = _people });
        _sound = new Soundscape { Name = "Sound" };
        AddChild(_sound);
        Preparing.Step();
        _people.Footfall += (id, at) => _sound.Step(at, SurfaceAt(at), id == _session.ControlledId);
        LaneDoors.Moved += OnDoor;
        _session.Notice += (_) => _sound.Notice();
        var memory = _memory = new MemoryProbe { Name = "Memory", Every = memEvery, Stage = () => $"people {_people.Built}/{_people.Agents} queue {_people.BuildQueue} frame {_frames}" };
        AddChild(memory);
        if (OS.IsStdOutVerbose()) AddChild(new LongPictures());
        if (memEvery > 0) GD.Print($"Mem: lane loaded  {memory.Line()}");
        _overlay = new DebugOverlay(_session, _people, memory) { Visible = debug };
        AddChild(_overlay);
        _input = new PlayInput(_session, _view, _people, _overlay);
        AddChild(_input);
        _input.Edges = _script == null && _shot == null;
        _input.Panned += (by) =>
        {
            var to = (_lookAt ?? _state.Player ?? Vector3.Zero) + by;
            LookAt(new Vector3(Mathf.Clamp(to.X, -70, 70), to.Y, Mathf.Clamp(to.Z, -45, 45)));
        };
        _input.Followed += () => LookAt((Vector3?)null);
        // The pictures in the HUD's hoops.
        _faces = new FaceStudio(Sitter, () => _people.BuildQueue > 0 && !_menus.OnTitle && !_opening) { Name = "Faces", First = () => _session.ControlledId };
        AddChild(_faces);
        Hearth.Hud.Glass.Faces.Source = _faces;
        AddHud(picture);
        Preparing.Step();
        if (_hudOff) _hud.Visible = false;
        // Build mode (B, or the HUD's Build): the sim holds and play's input, HUD and camera rest.
        _build = new PlayBuild(_session, _view, _camera, () => new Node[] { _input, _hud, _camera });
        AddChild(_build);
        Preparing.Step();
        // The household's house as build mode left it, drawn over the lane's.
        var house = new PlayHouse(_session, _view, _build, _state, _people.Beds);
        AddChild(house);
        // The living street: seasons, snow, cabs, happenings, passers-by.
        _street = new TownLife(_session, _view, _state) { Passers = passers, MaxPassers = maxPassers, ForceCover = snowCover };
        _street.Furnished += house.RefreshPieces;
        AddChild(_street);
        _people.Cabs = _street.Cabs;
        Preparing.Step();

        var playWalls = _state.Walls;
        _menus = new GameMenus(new GameMenus.Hooks
        {
            Session = _session, Hud = _hud, Build = _build, Input = _input, Camera = _camera, Look = LookAt, Picture = ApplyPicture, Shown = Shown, Share = () => _opening ? Ready.Share : null, Seed = seed, OfSave = ofSave,
            AutosaveSeconds = autosave ?? (_script != null || _shot != null || bench != null ? 0 : null),
            LeftTitle = () => _state.Walls = playWalls,
        });
        AddChild(_menus);
        Preparing.Step();

        var focus = _lookAt ?? (_session.Controlled is { } c ? new Vector3((float)c.X, 0, (float)c.Z) : Vector3.Zero);
        _camera.Focus = focus + new Vector3(0, LaneView.LifeHeight, 0);
        _camera.Current = true;
        if (_yaw is { } y) _camera.Yaw = y;
        if (_pitch is { } p) _camera.Pitch = p;
        if (_distance is { } dist) _camera.TargetDistance = dist;

        if (bench != null)
        {
            _bench = new Bench(new Bench.Hooks { Session = _session, People = _people, Camera = _camera, View = _view, Air = _air, Look = (at) => _lookAt = at }, bench, benchShots, benchStops, benchFrames) { EffectCosts = benchEffects, Tries = benchTries, Moves = benchMoves };
            AddChild(_bench);
        }
        // Preparing already applied this picture before the first draw. Setting the
        // shadow filters again would clear pipelines the workers have just made.
        if (preparing == null) ApplyPicture(picture);
        else Hearth.Hud.Glass.Pane.Follow();
        Preparing.CatchUp();
        if (WayOut.Told) { StillOpening.Leave(); return; }
        bool Loading() => !_view.Batches.Done || _view.Materials.Flora is { Done: false } || PeopleView.Pending > 0 || _people.BuildQueue > 0;
        _hud.Loading = Loading;
        _hud.Unseen = () => _preparing != null || _waitingForDay;
        // (A still and the bench want the same picture every time.)
        if (_shot == null && bench == null) AddChild(new FrameKeeper { Loading = () => _preparing != null || Loading() });
        if (PeopleView.Timings) AddChild(new LongFrames());
        // (Nothing kept and nothing asked for: the card itself is asked.)
        if (_shot == null && bench == null && _script == null && !pictureChanged && picture.WantsTest(GetViewport())) AddChild(new FirstPicture(picture, () => _preparing == null && _view.Batches.Done && _view.Materials.Flora is not { Done: false }, ApplyPicture));
        // A still's --picture is for that still: it does not change the player's saved choice.
        if (pictureChanged && _shot == null) picture.Save();

        if (title)
        {
            _menus.Title();
            _menus.TickTitle(0, _state);
            _air.Hour = _state.Hour;
            _air.Weather = _state.Weather;
            _air.Settle();
            _view.Settle();
            focus = _camera.Focus;
        }
        _people.Sync(Drawn, _session.ControlledId, focus, _state);
        Preparing.Step();
        // A still holds the day until its figures are cut (see _Process).
        if (_shot != null || _script != null) _session.Sim.Pace = 0;
        _session.Start();
        // (Nobody is there yet, and no face in the hoop: a cover over it until they are.)
        var openingDay = !title && _shot == null && bench == null && !_hudOff;
        if (openingDay) Ready.Begin();
        // Headless scripts need the same readiness check without a visual cover.
        if (openingDay && _preparing == null)
        {
            // (The day stands still under it: nothing happens that nobody sees.)
            _session.Sim.Pace = 0;
            _waitingForDay = true;
            _menus.Covered = () => _waitingForDay;
        }
        if (opened != null) _menus.Tell(opened);
        Faults.Listen(OnFault);
        if (memEvery > 0 || _census) CallDeferred(nameof(PrintCensus));
        GD.Print($"Binding: {Binding()}");
        GD.Print($"Sim: {_session.Snapshot.Agents.Count} agents, day {_session.Snapshot.Day}, {_session.Snapshot.Minute / 60:0.00} h, playing {_session.Controlled?.Name ?? "nobody"}");
        if (_preparing is { } done)
        {
            SetProcess(true);
            // (The first pictures of the street are the slow ones: the bar's page stays until they are through, and the day waits for the player.)
            var pace = _session.Sim.Pace;
            _session.Sim.Pace = 0;
            await done.Look(_air, () => _view.Batches.Done && _people.BuildQueue == 0 && _people.Built >= _people.Agents, openingDay ? Ready : null);
            if (WayOut.Told) { StillOpening.Leave(); return; }
            if (_session.Sim.Pace == 0) _session.Sim.Pace = pace;
            done.Leave();
            _preparing = null;
        }
    }

    public override void _Notification(int what)
    {
        if (what == NotificationWMCloseRequest && StillOpening.Building) StillOpening.Leave();
        else if (what == NotificationApplicationFocusOut) _away = true;
        else if (what == NotificationApplicationFocusIn) _away = false;
    }

    /// <summary>The window had the keyboard and lost it: the player looks at something else.</summary>
    bool _away;
    bool _elsewhere;

    /// <summary>The shaders' file costs one long picture each time it is written: only when nobody can see it.</summary>
    void KeepShaders(double delta)
    {
        // (The building tools and the creator take a moment to open themselves.)
        var elsewhere = _build.Active || Hearth.Creator.CreatorMode.IsOpen;
        if (elsewhere && !_elsewhere) Hearth.View.ShaderKeep.Moment();
        _elsewhere = elsewhere;
        Hearth.View.ShaderKeep.Play(delta, _away || _menus.Paused);
    }

    /// <summary>
    /// The game is to go before it was in front of the player. Nothing was played, so there is no day to save; what an earlier one still has to write is waited for. (A test of the engine's
    /// own end has it take its time.)
    /// </summary>
    void LeaveOpening()
    {
        if (WayOut.Full > 0) { WayOut.Tell(); GetTree().Quit(); return; }
        _session?.FinishSaving();
        LogOff.Unheed();
        GD.Print("Closed: nothing is left to save (the game was still being opened)");
        Faults.Closed();
        WayOut.Begin();
        WayOut.Hide();
        Faults.End();
        Strain.End();
        Hearth.View.ShaderKeep.Close();
        WayOut.Still();
    }

    /// <summary>
    /// What this game has of GodotSharp. An export's is optimised, and must have been through tools/keep-alive; what the editor and
    /// <c>godot --path game</c> load is another file, unoptimised, where nothing is let go of before a call is over.
    /// </summary>
    static string Binding()
    {
        var own = typeof(GodotObject).Assembly;
        if (own.GetType("Godot.HearthKeptAlive") != null) return "kept alive";
        if (System.Reflection.CustomAttributeExtensions.GetCustomAttribute<System.Diagnostics.DebuggableAttribute>(own) is { IsJITOptimizerDisabled: true }) return "unoptimised";
        GD.PushWarning("GodotSharp.dll is as it comes: this game can crash now and then. See tools/keep-alive");
        return "raw";
    }

    /// <summary>Flags that change how the game runs but not what is played: with only these the title screen still opens.</summary>
    static readonly string[] BESIDE_THE_TITLE = { "--title", "--picture", "--debug", "--timings", "--mem", "--batches", "--figure-lods", "--figure-cache", "--sync-builds", "--max-people", "--passers", "--max-passers", "--weather", "--overcast", "--autosave", "--seed" };

    GameMenus _menus = null!;

    /// <summary>The world of a saved game (none named: the newest that opens), or null when there is none.</summary>
    static World? OpenSlot(Hearth.Core.Menu.SaveSlots slots, string? id, System.Action<string> say)
    {
        var all = slots.List(out var trouble);
        if (trouble != null) say($"{trouble}.");
        foreach (var one in all)
        {
            if (one.Damaged || (id is { Length: > 0 } && one.Id != id)) continue;
            try
            {
                if (slots.Open(one, say) is { } world)
                {
                    PlaySession.SayOpened(one, world);
                    return world;
                }
            }
            catch (System.Exception error) { say($"{one.Label} could not be opened. ({error.Message})"); }
        }
        return null;
    }

    /// <summary>The camera looks at this place, or (null) follows the played person again.</summary>
    void LookAt(Vector3? at)
    {
        _watch = null;
        _follow = at == null;
        _hud.SetFollow(_follow);
        _lookAt = at;
    }

    /// <summary>What someone's picture is made from: as they are drawn on the lane.</summary>
    FaceStudio.Sitter? Sitter(string id) => _session.Agent(id) is { } agent ? new(agent.Appearance, agent.DrawnStage, agent.Emotion)
        : Hearth.Hud.Glass.Faces.GuestOf(id) is { } guest ? new(guest.Look, guest.Stage, "content", guest.Id) : null;

    bool _waitingForDay;
    bool _atOnce;

    /// <summary>When a day just put in may be seen: all of its conditions.</summary>
    internal Readiness Ready => _ready ??= new Readiness(new Readiness.Hooks
    {
        Met = Met,
        Light = () => !Preparing.Screen || _air.LightThere,
        // (Those who pass by are cut in the same workshop.)
        People = () => (_people.Built, _people.Agents, _people.BuildQueue == 0 && PeopleView.Pending == 0),
        Lane = () => _view.Batches.Done && _view.Materials.Flora is not { Done: false },
        Hud = () => _hudOff || Nobody || _hud.Ahead && _hud.PaintedFor == _session.ControlledId,
    });
    Readiness? _ready;

    /// <summary>The day is there, and there is nobody left in it to play: nobody to wait for either.</summary>
    bool Nobody => _session.Snapshot.Frame > 0 && _session.ControlledId == null;

    (bool There, bool Face) Met()
    {
        if (_session.ControlledId is not { } id) return (Nobody, Nobody);
        bool face = _faces.Settled(id), there = _people.Has(id);
        if (face && !_metFace) GD.Print($"Start: the face at {Godot.Time.GetTicksMsec() / 1000.0:0.0} s");
        if (there && !_metThere) GD.Print($"Start: the person at {Godot.Time.GetTicksMsec() / 1000.0:0.0} s");
        (_metFace, _metThere) = (face, there);
        return (there, face);
    }
    /// <summary>Something rang while nobody could see what: it rings when they can.</summary>
    bool _alert;
    bool _metFace, _metThere, _opening;

    /// <summary>A day was put in from a menu, which stays over it until this is done.</summary>
    async System.Threading.Tasks.Task Shown()
    {
        _faces.Forget();
        await _session.CaptureDay();
        _hud.Another();
        _alert = false;
        Ready.Begin();
        _opening = true;
        try { while (!Ready.Done()) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
        finally { _opening = false; }
    }

    void ApplyPicture(PictureSettings settings)
    {
        settings.Apply(GetViewport(), _air.Env, _air.Sun);
        Hearth.Hud.Glass.Pane.Follow();
    }

    Preparing? _preparing;
    Bench? _bench;
    /// <summary>The people drawn: the sim's snapshot, or the bench's cast.</summary>
    readonly CaseViews _cases = new();
    CrimeScene[]? _reviewCase;
    SimSnapshot Drawn => _bench?.People(_session.Snapshot) ?? _session.Snapshot;

    /// <summary>--census: print what the renderer will compile (see <see cref="MemoryProbe.Census"/>) and quit.</summary>
    bool _census;
    MemoryProbe? _memory;

    void PrintCensus()
    {
        GD.Print($"Mem: census {MemoryProbe.Census(this)}");
        if (_census) GetTree().Quit();
    }

    /// <summary>Everybody in the picture: residents, passers-by and small children on their feet.</summary>
    IEnumerable<(string Id, Vector3 Face, Vector3 Feet)> Bodies()
    {
        foreach (var view in new[] { _people, _street?.Walking, _little.Walkers })
        {
            if (view == null) continue;
            foreach (var (id, body) in view.People()) yield return (id, body.HeadWorld, body.GlobalPosition);
        }
    }

    /// <summary>The play HUD on the session: cards from clicks, the view's commands.</summary>
    void AddHud(PictureSettings picture)
    {
        _hud = new GameHud { Name = "Hud" };
        AddChild(_hud);
        var haze = Hearth.Hud.Glass.Haze.On(_air.World, GetViewport());
        if (haze != null) _hud.TreeExiting += haze.Leave;
        _hud.Attach(_session);
        _hud.Project = (p) => _camera.IsPositionBehind(p) ? null : _camera.UnprojectPosition(p);
        _hud.Anchor = (id) => _people.DrawnAt(id);
        _hud.FaceAt = _people.FaceAt;
        _hud.Bodies = Bodies;
        _hud.PictureChanged += ApplyPicture;
        _hud.TopOf = _people.Beds!.TopOf;
        _hud.PersonAt = _input.PersonAt;
        _hud.Near = _input.Near;
        _hud.HouseInView = HouseInView;
        _hud.ViewedFloor = () => _state.Player?.Y > 1.8f ? 1 : 0;
        _hud.UseReach = () => _session.Sim.SetControl(0, 0, interact: true);
        _hud.pops.Sounded += (sound) => _sound.Pop(sound);
        _hud.aside.Alerted += () => _alert = true;
        // main.ts: a click on a piece, a person or the floor opens its card; on nothing, closes it.
        _session.Click += (click) =>
        {
            click.Handled = true;
            if (click.PersonId is { } person) _hud.OpenCard($"{SocialOffers.PERSON_TARGET}{person}");
            else if (click.ObjectId is { } piece) _hud.OpenCard(piece);
            else if (click.Ground is { } ground) _hud.OpenCard("", click.GroundPoint, (int)ground.Story);
            else _hud.CloseCard();
        };
        _session.ViewCommand += (command) =>
        {
            switch (command)
            {
                case HudCommand.Follow follow:
                    _follow = follow.On;
                    _watch = null;
                    _lookAt = follow.On ? null : _state.Player;
                    if (follow.Near && _session.Controlled is { } near) _camera.Approach((float)near.Yaw, near.Verb == "sleep" && near.Action == "use");
                    break;
                case HudCommand.Focus focus:
                    // A journal entry pressed: watch that person until told otherwise.
                    _follow = false;
                    _hud.SetFollow(false);
                    _ = Seek(focus.AgentId);
                    break;
                case HudCommand.Floor floor:
                    _watch = null;
                    // hud.onFloor: watch Ash House's ground or upper floor.
                    _follow = false;
                    _hud.SetFollow(false);
                    var y = floor.Story > 0 ? (float)AshLoft.AshSlabTop() : (float)Stories.FINISHED_FLOOR;
                    // (Already looking into it: the same spot, a floor up or down.)
                    _lookAt = HouseInView() is { Upper: true } && _state.Player is { } spot ? new Vector3(spot.X, y, spot.Z) : new Vector3(10, y, 8);
                    break;
                case HudCommand.Walls walls:
                    _state.Walls = walls.Mode switch { "down" => WallMode.Down, "up" => WallMode.Up, _ => WallMode.Cut };
                    break;
                case HudCommand.Look look:
                    // An alert: the camera goes to whoever it is about.
                    _follow = false;
                    _hud.SetFollow(false);
                    _lookAt = new Vector3((float)look.X, look.Story > 0 ? 2.8f : 0, (float)look.Z);
                    break;
                case HudCommand.Build:
                    _build.Open();
                    break;
                case HudCommand.MakeOver:
                    Hearth.Creator.CreatorMode.Open(this, _session, _hud);
                    break;
            }
        };
        _session.ControlledChanged += (_) =>
        {
            if (_follow) _lookAt = null;
        };
    }

    /// <summary>The house the camera looks into, from near enough to see in; null on the street.</summary>
    Hearth.Hud.Rest.HouseSeen? HouseInView()
    {
        if (_state.Player is not { } at || _camera.TargetDistance > 34) return null;
        foreach (var s in Hearth.Core.Sim.Layout.STRUCTURES)
            if (s.Kind == "house" && at.X > s.MinX - 0.6 && at.X < s.MaxX + 0.6 && at.Z > s.MinZ - 0.6 && at.Z < s.MaxZ + 0.6)
                return new Hearth.Hud.Rest.HouseSeen(s.Id, s.Id == "ash-house", at.Y > 1.5f ? 1 : 0);
        return null;
    }

    bool _follow = true;
    /// <summary>Someone the camera stays with instead of the played person (<see cref="HudCommand.Focus"/>).</summary>
    string? _watch;

    /// <summary>To them, where they are before somebody's eyes; else to where the house would look for them, and it is said why there.</summary>
    async System.Threading.Tasks.Task Seek(string id)
    {
        _watch = null;
        if (await _session.Sim.Ask((world) => Hearth.Core.Sim.Believed.Seek(world, id)) is not { } at) return;
        if (_follow) return;
        if (at.Line == null) { _watch = id; return; }
        _lookAt = new Vector3((float)at.X, at.Story > 0 ? 2.8f : 0, (float)at.Z);
        _session.Say(at.Line);
    }

    Vector3? Watched()
    {
        if (_watch is not { } id) return null;
        if (_people.DrawnAt(id) is { } drawn) return drawn;
        foreach (var agent in _session.Snapshot.Agents) if (agent.Id == id) return new Vector3((float)agent.X, 0, (float)agent.Z);
        return null;
    }

    float _yawAtStart = float.NaN, _zoomAtStart;

    /// <summary>For the first-day guide: the player turned the camera or came closer themselves.</summary>
    void WatchLook()
    {
        if (_hud.State?.Guide is not { } guide || guide.Steps.Exists((step) => step.Step.Id == "look" && step.Done)) return;
        if (float.IsNaN(_yawAtStart))
        {
            (_yawAtStart, _zoomAtStart) = (_camera.Yaw, _camera.TargetDistance);
            return;
        }
        if (Mathf.Abs(_camera.Yaw - _yawAtStart) < 0.25f && Mathf.Abs(_camera.TargetDistance - _zoomAtStart) < 1.5f) return;
        _yawAtStart = float.NaN;
        _session.Post(new HudCommand.Tried("look"));
    }

    /// <summary>The snapshot into the view's state: the clock, the weather and the lamp switches.</summary>
    void ReadSim()
    {
        var snap = _session.Snapshot;
        var minute = ((snap.Minute % 1440) + 1440) % 1440;
        // The sky keeps the season's hours: the sun rises and sets with the date (Seasons.SolarMinute).
        _state.Hour = (float)(Seasons.SolarMinute(snap.Day, minute, snap.Town.SeasonDays) / 60);
        if (_weather is { } forced) _state.Weather = forced;
        else _state.Weather = WeatherLook.TryParse(snap.Sky, out var kind) ? kind : WeatherKind.Clear;
        if (snap.Frame != _litFrame)
        {
            _litFrame = snap.Frame;
            _lit.Clear();
            foreach (var obj in snap.Objects) if (obj.Lit is { } lit) _lit[obj.Id] = lit;
            // lampLit: a piece is lit unless its switch says otherwise.
            _state.LampSwitch = (id) => id == "" || !_lit.TryGetValue(id, out var on) || on;
        }
    }

    public override void _Process(double delta)
    {
        // (Play runs, and nothing is behind a page: whatever became of the start, from here on there is a day.)
        if (StillOpening.Building && _preparing == null) StillOpening.Stands(() => _people.BuildQueue == 0 && _people.Built >= _people.Agents);
        Preparing.CollectTasks();
        StillOpening.Look();
        var eye = _camera.GlobalPosition;
        _session.Refresh(delta, eye.X, eye.Z);
        KeepShaders(delta);
        ReadSim();
        _bench?.Direct(_state);
        foreach (var tv in Televisions)
            if (tv.IsVisibleInTree()) tv.Update(_session.Snapshot, _state.Hour, delta);
        foreach (var lamp in Lamps)
            if (lamp.IsVisibleInTree()) lamp.Update(_state);
        View.LampView.Share(Lamps);
        // (The HUD gets ready while the title is up, and what is left of it while the day is opened.)
        if (_opening || _menus.OnTitle) _hud.GetReady(_opening);
        if (_alert && !_hud.Muted && _hud.Unseen?.Invoke() != true)
        {
            _alert = false;
            _sound.Pop("alert");
        }
        if (_menus.OnTitle)
        {
            _menus.TickTitle((float)delta, _state);
        }
        else
        {
            if (Watched() is { } watched) _lookAt = watched;
            // (Someone on the doorstep: the door leaf must not press the camera into their knees.)
            _camera.Nearest = _follow ? OrbitCamera.MinPull : 4.2f;
        }
        var near = _menus.OnTitle ? _camera.Focus : (_lookAt ?? _state.Player ?? Vector3.Zero);
        _street?.Drive(delta);
        _people.Sync(Drawn, _session.ControlledId, near, _state);
        _little.Sync(_session.Snapshot, near);
        Preparing.Between();
        Listen(delta);
        if (!_menus.OnTitle)
        {
            FrameTalk();
            WatchLook();
            // (While a ring of choices is open the view rests, or the ring would leave what it is round.)
            if (_hud.CardOpen && _state.Player != null) { }
            else if (_lookAt is { } look) _state.Player = look;
            else if (_session.ControlledId is { } id)
                _state.Player = _people.DrawnAt(id) ?? (_session.Controlled is { } c ? new Vector3((float)c.X, 0, (float)c.Z) : null);
        }

        _cases.Sync(this, _reviewCase ?? Drawn.Scenes, _state, Drawn.BuildRevision, delta);
        // --script: a scripted player takes over once everyone is drawn (PlayScript).
        if (_waitingForDay && Ready.Done())
        {
            _waitingForDay = false;
            if (_script == null) _session.Sim.Pace = 1;
        }
        if (_script is { } script && _preparing == null && !_waitingForDay && (_atOnce || _people.BuildQueue == 0 && _people.Built >= _people.Agents))
        {
            _script = null;
            _session.Sim.Pace = 1;
            var player = new PlayScript(script, _session, _input, _build, _hud, _people, _camera, LookAt, Snap);
            AddChild(player);
            player.Run();
        }
        // (Not of the page that is up at a first start.)
        if (_shot is null || _preparing != null) return;
        // A still waits for every figure to be built, then for the picture to settle.
        // (The day is held while they are cut, so the still shows the hour it was asked for.)
        if ((_people.BuildQueue > 0 || _people.Built < _people.Agents) && _waited++ < 20000)
        {
            _session.Sim.Pace = 0;
            return;
        }
        if (_buildOps != null && _buildScript == null)
        {
            // A still of build mode: open it on the settled street, then run its ops a frame at a time.
            _buildScript = new BuildScript(_build.Build, GetViewport, _buildOps);
            _build.Open();
            return;
        }
        if (_buildScript != null && (_build.Active && !_build.Build.Active || _buildScript.Step())) return;
        if (!_build.Active) _session.Sim.Pace = _shotPace;
        Trace();
        _frames++;
        // SDFGI, the probes and the sky's radiance converge over a few frames.
        if (_frames < _settle) return;
        if (_frames == _settle)
        {
            GD.Print($"Shot at {_state.Hour:0.00} h, {_session.Snapshot.Agents.Count} agents, {Engine.GetFramesPerSecond():0} fps, sim {_session.Sim.SubstepMs:0.00} ms/substep");
            foreach (var agent in _session.Snapshot.Agents)
                GD.Print($"  {agent.Id} {agent.Role} at {agent.X:0.0},{agent.Z:0.0} s{agent.Story} {agent.Action}/{agent.Clip ?? agent.Verb}/{agent.ObjectId} {agent.Stage} partner={agent.PartnerId} talk={agent.Attention ?? ""}{(agent.Speaking ? "+" : "")} mood={agent.Mood}{(agent.TalkTopic is { Length: > 0 } topic ? $" topic={topic} \"{agent.TalkLine}\" {agent.TalkReaction}" : "")}");
            if (_pick != null) PickCheck();
            if (_memory is { Every: > 0 } probe) GD.Print($"Mem: at the shot  {probe.Line()}\nMem: census {MemoryProbe.Census(this)}");
            Snap(_shot);
            NextView();
        }
        else if (_frames < _viewAt) return;
        else if (_viewName != null)
        {
            if (_pick != null) PickCheck();
            Snap(_shot.Replace(".png", $"-{_viewName}.png"));
            NextView();
        }
        if (_viewName == null && !_ended)
        {
            // A short capture can finish while workers still own ImporterMesh
            // resources. Let the lane collect them before the renderer exits.
            if (!_view.Batches.Done && _exitWait++ < 240) return;
            _ended = true;
            _session.Dispose();
            var tree = GetTree();
            QueueFree();
            FinishCapture(tree);
            // (Software Vulkan sometimes hangs on the way out after a still: the picture is saved, so end it.)
            WayOut.EndIn(20);
        }
    }

    // ---- The walked path (--then-walk) ---------------------------------------------------------

    string? _thenWalk;
    bool _tracing;
    int _traced;
    Vector2 _tracedAt = new(1e6f, 0);
    /// <summary>The nearest the walked body's centre came to each footprint (metres; 0 is on it).</summary>
    readonly Dictionary<string, double> _nearest = new();

    /// <summary>What stands on the lane: the edited house's own pieces (its rugs too), and the sim's pieces elsewhere.</summary>
    List<(string Id, double X, double Z, double Yaw, double Width, double Depth, double Story)> _footprints = new();

    async void TraceTo(double x, double z)
    {
        _footprints = await _session.Sim.Ask((world) =>
        {
            var list = new List<(string, double, double, double, double, double, double)>();
            var shell = world.Building;
            foreach (var piece in shell?.Furniture ?? new())
            {
                var at = Hearth.Core.Building.Geom.LocalToCity(shell!.CityAnchor, piece.Position);
                list.Add((piece.Id, at.X, at.Z, piece.Rotation + shell.CityAnchor.Yaw, piece.Footprint.Width, piece.Footprint.Depth, piece.Story ?? 0));
            }
            foreach (var obj in world.Objects)
                if (obj.Block is { } block && obj.ChunkId != shell?.AdoptedStructureId) list.Add((obj.Id, obj.X, obj.Z, 0, block.Sx, block.Sz, obj.Story ?? 0));
            return list;
        });
        _session.Walk(x, z, 0);
        _tracing = true;
    }

    /// <summary>Print where the played person has walked to, frame by frame, and how near each piece's footprint they came.</summary>
    void Trace()
    {
        if (_thenWalk != null)
        {
            var parts = _thenWalk.Split(',');
            _thenWalk = null;
            if (parts.Length < 2 || !double.TryParse(parts[0], CultureInfo.InvariantCulture, out var x) || !double.TryParse(parts[1], CultureInfo.InvariantCulture, out var z)) return;
            TraceTo(x, z);
        }
        if (!_tracing || _session.Controlled is not { } who) return;
        var at = new Vector2((float)who.X, (float)who.Z);
        if (at.DistanceTo(_tracedAt) > 0.02f)
        {
            _traced = 0;
            _tracedAt = at;
            GD.Print($"Walk {at.X:0.00},{at.Y:0.00}");
            foreach (var obj in _footprints)
            {
                if (obj.Story != who.Story) continue;
                // Into the piece's own frame: how far outside its sides the body's centre is.
                var (c, sn) = (System.Math.Cos(obj.Yaw), System.Math.Sin(obj.Yaw));
                var (ox, oz) = (who.X - obj.X, who.Z - obj.Z);
                var dx = System.Math.Max(0, System.Math.Abs(ox * c - oz * sn) - obj.Width / 2);
                var dz = System.Math.Max(0, System.Math.Abs(ox * sn + oz * c) - obj.Depth / 2);
                var gap = System.Math.Sqrt(dx * dx + dz * dz);
                if (gap < 1.5) _nearest[obj.Id] = System.Math.Min(gap, _nearest.GetValueOrDefault(obj.Id, 99));
            }
        }
        else if (++_traced == 12)
        {
            _tracing = false;
            GD.Print($"Walked to {at.X:0.00},{at.Y:0.00}; nearest to each footprint: {string.Join(", ", System.Linq.Enumerable.Select(System.Linq.Enumerable.OrderBy(_nearest, (n) => n.Value), (n) => $"{n.Key} {n.Value:0.00} m"))}");
        }
    }

    string? _script;
    TownLife? _street;
    string? _viewName;
    int _viewAt;
    // Let the renderer drain the freed scene before the engine tears down its
    // device. Only --shot uses this path. Await the tree since the captured
    // node itself is queued for deletion.
    static async void FinishCapture(SceneTree tree)
    {
        for (int frame = 0; frame < 3; frame++)
            await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
        tree.Quit();
    }

    int _exitWait;
    bool _ended;

    bool _stationReview;

    void Snap(string path)
    {
        if (_reviewCase != null && System.Array.Exists(OS.GetCmdlineUserArgs(), a => a == "--case-timing"))
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < 5000; i++) _cases.Sync(this, _reviewCase, _state, Drawn.BuildRevision, 0);
            GD.Print($"Case sync {_reviewCase[0].Kind} {watch.Elapsed.TotalMilliseconds / 5000:F6} ms");
        }
        if (_stationReview) StationReview.Count(GetNode<Node3D>("PoliceStation"));
        var image = GetViewport().GetTexture()?.GetImage();
        if (image != null) image.SavePng(path);
        else GD.PushWarning("No picture to save (headless?)");
    }

    /// <summary>Move the camera to the next of <c>--views</c> and give it a few frames, or say there is none.</summary>
    void NextView()
    {
        _viewName = null;
        if (_views.Count == 0) return;
        var (name, at) = _views.Dequeue();
        _viewName = name;
        // A name that opens with a sky ("rain-street") forces it, as --weather does.
        if (WeatherLook.TryParse(name.Split('-')[0], out var sky)) _weather = sky;
        _viewAt = _frames + ViewSettle;
        _lookAt = new Vector3(at[0], at.Length > 2 ? at[2] : 0, at[1]);
        if (System.Array.Exists(OS.GetCmdlineUserArgs(), arg => arg == "--case-review"))
        {
            var kind = name.Split('-')[0];
            _reviewCase = kind is "dust" or "sheet" or "outline"
                ? [new CrimeScene("review", kind, "", at[0], at[1], name.Contains("upper") ? 1 : 0, 0)] : null;
        }
        if (at.Length > 3) _camera.Yaw = at[3];
        if (at.Length > 4) _camera.Pitch = at[4];
        if (at.Length > 5) _camera.TargetDistance = at[5];
    }

    /// <summary>
    /// Play's picking of pieces placed in build mode: each one's middle, projected to the screen, is
    /// aimed at as a click would be, and what play would act on is printed ("Pick raised-bed-1: raised-bed-1").
    /// </summary>
    void PickCheck()
    {
        var camera = _view.Camera;
        var size = GetViewport().GetVisibleRect().Size;
        int seen = 0, hit = 0, placed = 0;
        foreach (var obj in _session.Snapshot.Objects)
        {
            // What the adopted house came with keeps its own sim id (Builtins); the rest are raised-ID.
            if (!obj.Id.StartsWith("raised-") && !(Builtins.ById(obj.Id) is { } own && BuiltinDrawing.Governs(own.Id))) continue;
            placed++;
            // Aim at the middle of what is drawn for it (a plant is shorter than a fixed 0.75 m), else there.
            var drawn = DrawnMiddle(obj.Id, out var hidden);
            if (hidden)
            {
                // (Upstairs while the player is down: cut away, so nobody could click it.)
                GD.Print($"Pick {obj.Id} ({obj.Kind}) at {obj.X:0.0},{obj.Z:0.0}: not showing");
                continue;
            }
            var at = drawn ?? new Vector3((float)obj.X, 0.75f + (float)obj.Story * 2.7f, (float)obj.Z);
            var screen = camera.UnprojectPosition(at);
            if (camera.IsPositionBehind(at) || screen.X < 0 || screen.Y < 0 || screen.X > size.X || screen.Y > size.Y)
            {
                GD.Print($"Pick {obj.Id} ({obj.Kind}) at {obj.X:0.0},{obj.Z:0.0}: off screen");
                continue;
            }
            seen++;
            var click = _input.Aim(screen);
            {
                var from = camera.ProjectRayOrigin(screen);
                using var ray = LanePick.Ray(camera, screen);
                if (ray.Count > 0 && ray["collider"].AsGodotObject() is Node c) GD.Print($"  ray hits {c.GetPath()} at {(Vector3)ray["position"]} (aimed {at})");
            }
            if (click.ObjectId == obj.Id) hit++;
            GD.Print($"Pick {obj.Id} ({obj.Kind}) at {screen.X:0},{screen.Y:0}: {click.ObjectId ?? click.PersonId ?? (click.Ground != null ? "floor" : "nothing")}");
        }
        GD.Print($"Picked {hit} of {seen} placed pieces on screen ({placed} placed in all, of {_session.Snapshot.Objects.Count} objects)");
    }

    /// <summary>A point high in the drawn bounds of the node carrying this sim id as <c>hearth_use</c>, or null.</summary>
    Vector3? DrawnMiddle(string id, out bool hidden)
    {
        // (Several nodes may carry one id: the lane's own, hidden, beside the one drawn in its place.)
        var found = false;
        Godot.Aabb? box = null;
        void Add(VisualInstance3D v)
        {
            if (!v.IsVisibleInTree()) return;
            var b = v.GlobalTransform * v.GetAabb();
            box = box is { } have ? have.Merge(b) : b;
        }
        var stack = new Stack<Node>();
        stack.Push(GetTree().Root);
        while (stack.Count > 0)
        {
            var node = stack.Pop();
            if (node is Node3D n3 && n3.HasMeta("hearth_use") && n3.GetMeta("hearth_use").AsString() == id)
            {
                found = true;
                foreach (var child in n3.FindChildren("*", "VisualInstance3D", true, false)) if (child is VisualInstance3D v) Add(v);
                if (n3 is VisualInstance3D self) Add(self);
                continue;
            }
            foreach (var child in node.GetChildren()) stack.Push(child);
        }
        hidden = found && box == null;
        // Seven tenths up its height: the middle of a pot plant is at the floor.
        return box is { } bounds ? new Vector3(bounds.GetCenter().X, bounds.Position.Y + bounds.Size.Y * 0.7f, bounds.GetCenter().Z) : null;
    }

    public override void _ExitTree()
    {
        LaneDoors.Moved -= OnDoor;
        Faults.Listen(null);
        // (The day is written first, however long that takes; only then may a hung end be cut short.)
        _session?.FinishSaving();
        LogOff.Unheed();
        if (WayOut.LastSave is { IsCompleted: true } told && (told.Exception?.Message ?? told.Result) is { } wrong)
        {
            GD.PushError($"Told to end, and the day was not saved: {wrong}");
            GD.Print("Closed: the day could not be saved");
            WayOut.Quit(GetTree(), WayOut.NOT_SAVED);
        }
        else GD.Print("Closed: nothing is left to save");
        Faults.Closed();
        WayOut.Begin();
        WayOut.Hide();
        _session?.Dispose();
        WayOut.Settle(() => PeopleView.Idle && Preparing.Idle);
        PeopleView.DropWaiting();
        WayOut.HandBack();
        Faults.End();
        Strain.End();
        // (Last: whoever starts the game again meanwhile finds the day saved and no mark of a game that is still there.)
        if (WayOut.Full <= 0) Hearth.View.ShaderKeep.Close();
        WayOut.Still();
    }

    string? _talkingWith;

    /// <summary>When the played person starts a talk, the camera leans to frame the pair for a few seconds.</summary>
    void FrameTalk()
    {
        var me = _session.Controlled;
        var partner = me is { } m && (m.Attention == "talk" || m.Action == "talk" || m.Speaking) ? m.PartnerId : null;
        if (partner != null && partner != _talkingWith && me is { } self && _people.DrawnAt(partner) is { } them && _people.DrawnAt(self.Id) is { } us)
            _camera.Pull((them + us) / 2);
        _talkingWith = partner;
    }

    /// <summary>The player is told once that something broke and where it is written down (from any thread: a notice waits its turn).</summary>
    void OnFault(string file, bool lastRun)
    {
        if (!lastRun && System.Threading.Interlocked.Exchange(ref _faulted, 1) != 0) return;
        var line = $"{(lastRun ? "Hearth stopped last time without closing" : "Something went wrong")}. A report is in the game's folder, under problems: {System.IO.Path.GetFileName(file)}";
        Callable.From(() => _menus.Tell(line)).CallDeferred();
    }
    int _faulted;

    void OnDoor(Vector3 at, bool opening) => _sound?.Door(at, opening);

    /// <summary>What a step at <paramref name="at"/> lands on: a floor indoors or upstairs, else the ground's material under it.</summary>
    string SurfaceAt(Vector3 at)
    {
        bool indoors = at.Y > 1.5f || Hearth.Core.Sim.Layout.InsideClosedHouse(at.X, at.Z) != null;
        if (indoors) return SoundRules.Surface(true, null);
        var space = GetWorld3D()?.DirectSpaceState;
        string? material = null;
        if (space != null)
        {
            var hit = space.IntersectRay(PhysicsRayQueryParameters3D.Create(at + new Vector3(0, 0.4f, 0), at - new Vector3(0, 0.6f, 0), LaneCollision.WorldLayer));
            if (hit.Count > 0 && hit["collider"].AsGodotObject() is Node body && body.GetParent() is MeshInstance3D mesh)
                material = mesh.GetActiveMaterial(0)?.ResourceName is { Length: > 0 } named ? named : mesh.Name;
        }
        return SoundRules.Surface(false, material);
    }

    /// <summary>The sound follows the camera's focus: in or out, the hour, the weather, mood, voices and activities.</summary>
    void Listen(double delta)
    {
        var focus = _camera.Focus;
        var inside = (_session.Controlled is { } c && c.Story > 0) || Hearth.Core.Sim.Layout.InsideClosedHouse(focus.X, focus.Z) != null;
        _indoors += ((inside ? 1 : 0) - _indoors) * Mathf.Min(1, (float)delta * 2.5f);
        var weather = _state.Weather.ToString().ToLowerInvariant();
        var (trouble, tenderness) = ActivityRules.SceneMood(Drawn.Agents, Drawn.Infants, _session.ControlledId, weather, focus.X, focus.Z);
        _sound.Listen(_state.Hour, weather, Hearth.View.Wind.Now.Length(), _indoors, focus, (float)delta, trouble, tenderness);
        _sound.Sync(Drawn, _people, _session.ControlledId, focus, (float)delta, _session.Sim.Pace);
    }
}

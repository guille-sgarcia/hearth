using Godot;
using Hearth.Sim;

namespace Hearth;

/// <summary>
/// Godot view for the C# simulation. Homes come from cinder-lane.glb when it loads.
/// People are markers. person.glb is not loaded and is not edited.
/// </summary>
public partial class Main : Node3D
{
    World _world = Lane.Create();
    bool _buildMode;
    bool _creator;
    int _buildStory;
    string _buildHouse = "ash";
    Camera3D _camera = null!;
    Label _readout = null!;
    DirectionalLight3D _sun = null!;
    readonly Dictionary<string, MeshInstance3D> _people = [];
    readonly List<MeshInstance3D> _built = [];
    HouseOpen? _house;
    Godot.Environment _sky = null!;
    int _builtRevision = -1;
    double _yaw = 0.8;
    double _pitch = 0.55;
    double _distance = 14;
    bool _dragging;
    bool _wallDrag;
    Vector3 _wallFrom;
    MeshInstance3D? _wallGhost;

    public override void _Ready()
    {
        _camera = new Camera3D { Current = true };
        AddChild(_camera);
        _sun = new DirectionalLight3D { ShadowEnabled = true };
        AddChild(_sun);
        var fill = new WorldEnvironment();
        var env = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Color,
            BackgroundColor = new Color("8eafc6"),
            AmbientLightSource = Godot.Environment.AmbientSource.Color,
            AmbientLightColor = new Color("f4efe6"),
            AmbientLightEnergy = 0.45f,
        };
        fill.Environment = env;
        _sky = env;
        AddChild(fill);

        var ground = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(220, 0.02f, 80) },
            Position = new Vector3(40, -0.01f, -4),
        };
        ground.MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color("7d9a62") };
        AddChild(ground);

        if (!LoadCity()) DrawHouses();
        else _house = HouseOpen.Bind(GetNode<Node3D>("CinderLane"), this);
        PlaceShells();
        PlaceLoft();
        PlaceStair();
        DrawPeople();
        BuildHud();
        PlaceCamera();
    }

    public override void _Process(double delta)
    {
        Lane.Simulate(_world, delta);
        var player = Player();
        if (player != null && !_dragging)
        {
            // The camera follows. Dragging looks around that person.
        }
        SyncPeople();
        SyncBuilt();
        AimSun();
        PlaceCamera();
        _house?.Picture(_world, _camera);
        HouseOpen.Tint(_sky, _world);
        LoftCeiling.Apply(this, ViewingLoft());
        _readout.Text = Readout();
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventMouseButton mouse)
        {
            if (mouse.ButtonIndex == MouseButton.Right || mouse.ButtonIndex == MouseButton.Middle)
                _dragging = mouse.Pressed;
            if (mouse.ButtonIndex == MouseButton.WheelUp && mouse.Pressed) _distance = Math.Max(4, _distance - 1);
            if (mouse.ButtonIndex == MouseButton.WheelDown && mouse.Pressed) _distance = Math.Min(40, _distance + 1);
            if (mouse.ButtonIndex == MouseButton.Left)
            {
                if (mouse.Pressed)
                {
                    if (_buildMode) BeginWall(mouse.Position);
                    else Click(mouse.Position);
                }
                else if (_buildMode) EndWall(mouse.Position);
            }
        }
        else if (@event is InputEventMouseMotion motion)
        {
            if (_dragging)
            {
                _yaw -= motion.Relative.X * 0.005;
                _pitch = Math.Clamp(_pitch - motion.Relative.Y * 0.005, 0.15, 1.2);
            }
            if (_wallDrag) PreviewWall(motion.Position);
        }
        else if (@event is InputEventKey key && key.Pressed && !key.Echo)
        {
            switch (key.Keycode)
            {
                case Key.Space:
                    _world.Clock.TimeScale = _world.Clock.TimeScale <= 0 ? Rules.DefaultTimescale : 0;
                    break;
                case Key.Key1: _world.Clock.TimeScale = Rules.PaceScale[1]; break;
                case Key.Key2: _world.Clock.TimeScale = Rules.PaceScale[2]; break;
                case Key.Key3: _world.Clock.TimeScale = Rules.PaceScale[3]; break;
                case Key.E: _world.Control.Interact = true; break;
                case Key.Bracketleft: Lane.CycleOffer(_world, -1); break;
                case Key.Bracketright: Lane.CycleOffer(_world, 1); break;
                case Key.Tab:
                    Lane.SwitchPlayed(_world);
                    GetViewport().SetInputAsHandled();
                    break;
                case Key.B:
                    _buildMode = !_buildMode;
                    if (!_buildMode) CancelWall();
                    break;
                case Key.U: _buildStory = _buildStory == 0 ? 1 : 0; break;
                case Key.Z when key.CtrlPressed: Lane.UndoBuild(_world); break;
                case Key.Y when key.CtrlPressed: Lane.RedoBuild(_world); break;
                case Key.F5: Save(); break;
                case Key.F9: Load(); break;
                case Key.C: _creator = !_creator; break;
                case Key.D: NextDuty(); break;
                case Key.Minus: NudgeHeight(-0.05); break;
                case Key.Equal: NudgeHeight(0.05); break;
                case Key.H: CycleHair(); break;
            }
        }
    }

    void Click(Vector2 screen)
    {
        var player = Player();
        if (player == null) return;
        var upstairs = ViewingLoft();
        var plane = upstairs ? Rules.UpperSlabTop : Rules.ExteriorGround;
        if (!TryHit(screen, plane, out var hit)) return;
        var story = Loft.ClickStory(upstairs, hit.X, hit.Z);
        if (story == 1 && !upstairs)
            hit = new Vector3((float)Loft.HeadX, (float)Rules.UpperSlabTop, (float)Loft.HeadZ);
        else if (story == 0 && upstairs && !TryHit(screen, Rules.ExteriorGround, out hit))
            return;
        foreach (var site in Catalog.Sites)
        {
            if (hit.X < site.MinX || hit.X > site.MaxX || hit.Z < site.MinZ || hit.Z > site.MaxZ) continue;
            _world.Control.Notice = "";
            Lane.StartCommute(_world, player, site);
            return;
        }
        _world.Control.Notice = "";
        _world.Control.WishX = hit.X;
        _world.Control.WishZ = hit.Z;
        _world.Control.WishStory = story;
        _world.Control.HasWish = true;
    }

    void BeginWall(Vector2 screen)
    {
        var y = _buildStory <= 0 ? Rules.FinishedFloor : Rules.UpperSlabTop;
        if (!TryHit(screen, y, out var hit)) return;
        _wallDrag = true;
        _wallFrom = hit;
        _buildHouse = NearestHouse(hit.X, hit.Z);
        ShowWallGhost(_wallFrom, hit);
    }

    void PreviewWall(Vector2 screen)
    {
        var y = _buildStory <= 0 ? Rules.FinishedFloor : Rules.UpperSlabTop;
        if (!TryHit(screen, y, out var hit)) return;
        ShowWallGhost(_wallFrom, hit);
    }

    void EndWall(Vector2 screen)
    {
        if (!_wallDrag) return;
        _wallDrag = false;
        ClearWallGhost();
        if (!_buildMode) return;
        var y = _buildStory <= 0 ? Rules.FinishedFloor : Rules.UpperSlabTop;
        if (!TryHit(screen, y, out var hit)) return;
        var a = Rules.Snap(_wallFrom.X, _wallFrom.Z);
        var b = Rules.Snap(hit.X, hit.Z);
        _buildHouse = NearestHouse((a.X + b.X) / 2, (a.Z + b.Z) / 2);
        if (Math.Abs(a.X - b.X) < 1e-6 && Math.Abs(a.Z - b.Z) < 1e-6)
            Lane.AddFloor(_world, _buildHouse, a.X, a.Z, _buildStory);
        else
            Lane.AddWall(_world, _buildHouse, a.X, a.Z, b.X, b.Z, _buildStory);
    }

    void CancelWall()
    {
        _wallDrag = false;
        ClearWallGhost();
    }

    bool TryHit(Vector2 screen, double y, out Vector3 hit)
    {
        hit = default;
        var from = _camera.ProjectRayOrigin(screen);
        var dir = _camera.ProjectRayNormal(screen);
        if (Math.Abs(dir.Y) < 1e-6) return false;
        var t = (y - from.Y) / dir.Y;
        if (t < 0) return false;
        hit = from + dir * (float)t;
        return true;
    }

    bool ViewingLoft()
    {
        var player = Player();
        if (player != null && player.Story > 0) return true;
        return _buildStory > 0;
    }

    bool LoadCity()
    {
        var path = ProjectSettings.GlobalizePath("res://");
        var glb = Path.GetFullPath(Path.Combine(path, "..", "public", "models", "cinder-lane.glb"));
        if (!File.Exists(glb)) return false;
        var doc = new GltfDocument();
        var state = new GltfState();
        if (doc.AppendFromFile(glb, state) != Error.Ok) return false;
        var scene = doc.GenerateScene(state);
        if (scene == null) return false;
        scene.Name = "CinderLane";
        AddChild(scene);
        return true;
    }

    void PlaceShells()
    {
        PlaceShell(Catalog.SiteById("clinic"));
        PlaceShell(Catalog.SiteById("reading-room"));
    }

    void PlaceShell(WorkSite? site)
    {
        if (site == null) return;
        var path = ProjectSettings.GlobalizePath("res://");
        var glb = Path.GetFullPath(Path.Combine(path, "..", "public", "models", "shells", site.Id + ".glb"));
        if (!File.Exists(glb)) return;
        var doc = new GltfDocument();
        var state = new GltfState();
        if (doc.AppendFromFile(glb, state) != Error.Ok) return;
        if (doc.GenerateScene(state) is not Node3D node) return;
        node.Name = site.Id;
        node.Position = new Vector3((float)((site.MinX + site.MaxX) / 2), 0, (float)((site.MinZ + site.MaxZ) / 2));
        AddChild(node);
    }

    void DrawHouses()
    {
        foreach (var house in Catalog.Houses)
        {
            var width = (float)(house.MaxX - house.MinX);
            var depth = (float)(house.MaxZ - house.MinZ);
            var floor = new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(width, (float)Rules.FinishedFloor, depth) },
                Position = new Vector3((float)((house.MinX + house.MaxX) / 2), (float)(Rules.FinishedFloor / 2), (float)((house.MinZ + house.MaxZ) / 2)),
            };
            floor.MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(house.Floor) };
            AddChild(floor);
            if (house.Kind != "house") continue;
            var walls = new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(width, (float)Rules.GroundWallTop, depth) },
                Position = new Vector3(floor.Position.X, (float)(Rules.GroundWallTop / 2), floor.Position.Z),
            };
            var material = new StandardMaterial3D { AlbedoColor = new Color(house.Plaster), Transparency = BaseMaterial3D.TransparencyEnum.Alpha };
            material.AlbedoColor = new Color(material.AlbedoColor, 0.28f);
            walls.MaterialOverride = material;
            AddChild(walls);
        }
    }

    void PlaceLoft()
    {
        var loft = Catalog.HouseById("ash-house");
        if (loft == null) return;
        var slab = new MeshInstance3D
        {
            Name = "AshLoftSlab",
            Mesh = new BoxMesh
            {
                Size = new Vector3((float)(loft.MaxX - loft.MinX - 0.64), (float)Rules.SlabThickness, (float)(loft.MaxZ - loft.MinZ - 0.64)),
            },
            Position = new Vector3(
                (float)((loft.MinX + loft.MaxX) / 2),
                (float)(Rules.UpperSlabTop - Rules.SlabThickness / 2),
                (float)((loft.MinZ + loft.MaxZ) / 2)),
        };
        slab.MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(loft.Floor) };
        AddChild(slab);
    }

    void PlaceStair()
    {
        var path = ProjectSettings.GlobalizePath("res://");
        var glb = Path.GetFullPath(Path.Combine(path, "..", "public", "models", "props", "ash-stair.glb"));
        Node3D? stair = null;
        if (File.Exists(glb))
        {
            var doc = new GltfDocument();
            var state = new GltfState();
            if (doc.AppendFromFile(glb, state) == Error.Ok)
                stair = doc.GenerateScene(state) as Node3D;
        }
        stair ??= FallbackStair();
        stair.Name = "AshStair";
        stair.Position = new Vector3((float)Loft.CenterX, (float)Rules.FinishedFloor, (float)Loft.CenterZ);
        stair.Rotation = new Vector3(0, -(float)Math.PI / 2, 0);
        AddChild(stair);
    }

    static Node3D FallbackStair()
    {
        var root = new Node3D();
        const int steps = 14;
        var tread = (float)(Loft.Run / steps);
        var riser = (float)((Rules.UpperSlabTop - Rules.FinishedFloor) / steps);
        var material = new StandardMaterial3D { AlbedoColor = new Color("9a7048") };
        for (var i = 0; i < steps; i++)
        {
            var step = new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(tread, riser, (float)Loft.Width) },
                Position = new Vector3((float)(-Loft.Run / 2 + tread / 2 + i * tread), riser / 2 + i * riser, 0),
                MaterialOverride = material,
            };
            root.AddChild(step);
        }
        return root;
    }

    void DrawPeople()
    {
        foreach (var person in _world.Agents)
        {
            var body = new MeshInstance3D { Mesh = new CapsuleMesh { Radius = 0.22f, Height = 1.15f } };
            body.MaterialOverride = new StandardMaterial3D { AlbedoColor = PersonColor(person.Id) };
            AddChild(body);
            _people[person.Id] = body;
        }
    }

    void SyncPeople()
    {
        foreach (var person in _world.Agents)
        {
            if (!_people.TryGetValue(person.Id, out var body)) continue;
            var pose = HouseOpen.PoseOf(_world, person);
            var y = Rules.StandingY(_world, person) + 0.72 - pose.Drop;
            var height = 0.85f + (float)person.Look.Height * 0.4f;
            body.Scale = new Vector3(height, height * pose.HeightScale, height);
            body.Position = new Vector3((float)person.X, (float)y, (float)person.Z);
            if (body.MaterialOverride is StandardMaterial3D material)
                material.AlbedoColor = new Color(person.Look.Top);
            body.Rotation = new Vector3(0, (float)pose.Yaw, 0);
        }
    }

    void SyncBuilt()
    {
        if (_builtRevision == _world.Building.Revision) return;
        _builtRevision = _world.Building.Revision;
        foreach (var mesh in _built) mesh.QueueFree();
        _built.Clear();
        foreach (var floor in _world.Building.Floors)
        {
            var house = Catalog.HouseById(floor.HouseholdId == "ash" ? "ash-house" : floor.HouseholdId.EndsWith("-house") ? floor.HouseholdId : floor.HouseholdId + "-house");
            var top = Lane.FloorTop(floor);
            var mesh = new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(2, top <= Rules.FinishedFloor ? (float)Rules.FinishedFloor : (float)Rules.SlabThickness, 2) },
                Position = new Vector3((float)((floor.Ax + floor.Bx) / 2), (float)(top <= Rules.FinishedFloor ? top / 2 : top - Rules.SlabThickness / 2), (float)((floor.Az + floor.Bz) / 2)),
            };
            mesh.MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(house?.Floor ?? "#c4a27a") };
            AddChild(mesh);
            _built.Add(mesh);
        }
        foreach (var wall in _world.Building.Walls) DrawWall(wall);
    }

    void DrawWall(WallSpan wall)
    {
        var dx = wall.Bx - wall.Ax;
        var dz = wall.Bz - wall.Az;
        var length = Math.Sqrt(dx * dx + dz * dz);
        if (length < 0.05) return;
        var houseId = wall.HouseholdId.EndsWith("-house", StringComparison.Ordinal) ? wall.HouseholdId : wall.HouseholdId + "-house";
        var house = Catalog.HouseById(houseId);
        var baseY = wall.Story <= 0 ? 0 : Rules.UpperSlabTop;
        var mesh = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3((float)Nav.WallThickness, (float)wall.Height, (float)length) },
            Position = new Vector3((float)((wall.Ax + wall.Bx) / 2), (float)(baseY + wall.Height / 2), (float)((wall.Az + wall.Bz) / 2)),
            Rotation = new Vector3(0, (float)Math.Atan2(dx, dz), 0),
        };
        mesh.MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(house?.Plaster ?? "#e4d0bc") };
        AddChild(mesh);
        _built.Add(mesh);
    }

    void ShowWallGhost(Vector3 a, Vector3 b)
    {
        var dx = b.X - a.X;
        var dz = b.Z - a.Z;
        var length = Math.Sqrt(dx * dx + dz * dz);
        if (_wallGhost == null)
        {
            _wallGhost = new MeshInstance3D { Name = "WallGhost" };
            var material = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.89f, 0.82f, 0.74f, 0.45f),
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            };
            _wallGhost.MaterialOverride = material;
            AddChild(_wallGhost);
        }
        var height = _buildStory <= 0 ? (float)Rules.GroundWallTop : (float)Rules.StoryHeight;
        var baseY = _buildStory <= 0 ? 0f : (float)Rules.UpperSlabTop;
        _wallGhost.Mesh = new BoxMesh { Size = new Vector3((float)Nav.WallThickness, height, Math.Max((float)length, 0.05f)) };
        _wallGhost.Position = new Vector3((a.X + b.X) / 2, baseY + height / 2, (a.Z + b.Z) / 2);
        _wallGhost.Rotation = new Vector3(0, (float)Math.Atan2(dx, dz), 0);
    }

    void ClearWallGhost()
    {
        if (_wallGhost == null) return;
        _wallGhost.QueueFree();
        _wallGhost = null;
    }

    void AimSun()
    {
        var sun = Rules.SunDirection(_world.Clock.Minute);
        var dir = new Vector3((float)sun.X, (float)sun.Y, (float)sun.Z);
        if (dir.LengthSquared() < 1e-6) dir = Vector3.Down;
        _sun.Rotation = Basis.LookingAt(dir, Vector3.Up).GetEuler();
        _sun.LightEnergy = sun.Y > 0 ? 1.1f : 0.15f;
    }

    void PlaceCamera()
    {
        var player = Player();
        var focus = player == null
            ? new Vector3(12.9f, 1.2f, 6.45f)
            : new Vector3((float)player.X, (float)(Rules.StandingY(_world, player) + 1.2), (float)player.Z);
        var yaw = (float)_yaw;
        var pitch = (float)_pitch;
        var offset = new Vector3(
            (float)(Math.Sin(yaw) * Math.Cos(pitch) * _distance),
            (float)(Math.Sin(pitch) * _distance),
            (float)(Math.Cos(yaw) * Math.Cos(pitch) * _distance));
        _camera.Position = focus + offset;
        _camera.LookAt(focus, Vector3.Up);
    }

    void BuildHud()
    {
        var layer = new CanvasLayer();
        AddChild(layer);
        var panel = new PanelContainer();
        panel.SetAnchorsPreset(Godot.Control.LayoutPreset.BottomWide);
        panel.OffsetTop = -220;
        panel.OffsetBottom = -8;
        panel.OffsetLeft = 12;
        panel.OffsetRight = -12;
        layer.AddChild(panel);
        _readout = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
        _readout.AddThemeColorOverride("font_color", new Color("2a211c"));
        _readout.AddThemeFontSizeOverride("font_size", 16);
        panel.AddChild(_readout);
    }

    string Readout()
    {
        var player = Player();
        if (player == null) return "Hearth";
        var home = _world.Households.First(item => item.Id == player.HouseholdId);
        var bonds = string.Join("  ", _world.Agents.Where(agent => agent.Id != player.Id).Select(agent =>
        {
            var affinity = Lane.Affinity(_world, player.Id, agent.Id);
            var feeling = Bonds.Between(_world, player.Id, agent.Id);
            var line = $"{agent.Name.Split(' ')[0]} {Bonds.Label(feeling)} {Rules.BondLabel(affinity)}";
            var block = Lane.TalkBlock(_world, player, agent);
            return block == null ? line : $"{line} - {block}";
        }));
        var memory = player.Memory.LastOrDefault();
        var memoryLine = memory == null || memory.Text.Length == 0 ? "" : $"\n{memory.Text}";
        var sky = Weather.At(_world.Seed, _world.Clock.Day, _world.Clock.Minute);
        var duty = NearestDuty();
        var dutyLine = duty == null ? "" : $"\n{duty.Name}: {duty.Demand}  [{string.Join(" / ", duty.Choices.Select(choice => choice.Label))}]  D to choose";
        var creator = _creator
            ? $"\nCreator  height {player.Look.Height:0.00}  hair {player.Look.Hair}  skin {player.Look.Skin}  - = height  H hair"
            : "";
        var mode = _buildMode ? $"Build {_buildHouse} story {_buildStory} (drag a wall, click a floor, U story, Ctrl+Z undo)" : _creator ? "Creator" : "Play";
        var bar = Lane.ActionBar(_world);
        var barLine = bar.Length == 0 ? "" : $"\n{bar}";
        return $"{player.Name}  {home.Name}  {Rules.MoodLabel(player)}  {Rules.FormatClock(_world.Clock.Minute)} {Rules.PhaseLabel(Rules.PhaseOf(_world.Clock.Minute))}  {Weather.Label(sky)}  day {_world.Clock.Day} {Rules.WeekdayName(_world.Clock.Day)}\n" +
            $"Hunger {player.Needs.Hunger:0}   Energy {player.Needs.Energy:0}   Fun {player.Motives.Fun:0}   Hygiene {player.Motives.Hygiene:0}   Marks {player.Money:0}\n" +
            $"{bonds}{memoryLine}{dutyLine}{barLine}{creator}\n{mode}    Click walks the grid    U upstairs    [ ] choose    E use    Tab switch    Space pause    1 2 3 pace    B build    C creator    F5 save    F9 load";
    }

    void NextDuty()
    {
        var card = NearestDuty();
        if (card == null || card.Choices.Count == 0) return;
        var index = card.Choices.FindIndex(choice => choice.Id == card.Choice);
        Duty.Choose(_world, card.WorkplaceId, card.Choices[(index + 1) % card.Choices.Count].Id);
    }

    DutyCard? NearestDuty()
    {
        var player = Player();
        if (player == null) return null;
        DutyCard? best = null;
        var distance = 30.0;
        foreach (var site in Catalog.Sites)
        {
            var card = Duty.View(_world, site.Id);
            if (card == null || !card.Open) continue;
            var d = Rules.Hypot(site.UseX - player.X, site.UseZ - player.Z);
            if (d < distance) { distance = d; best = card; }
        }
        return best;
    }

    void NudgeHeight(double delta)
    {
        var player = Player();
        if (player == null) return;
        player.Look.Height = Math.Clamp(player.Look.Height + delta, 0, 1);
    }

    void CycleHair()
    {
        var player = Player();
        if (player == null) return;
        string[] styles = ["long", "bob", "waves", "bun", "sidepart"];
        var index = Array.IndexOf(styles, player.Look.Hair);
        player.Look.Hair = styles[(index + 1) % styles.Length];
    }

    void Save()
    {
        var path = Path.Combine(OS.GetUserDataDir(), "hearth-save.json");
        File.WriteAllText(path, Lane.Serialize(_world, DateTime.UtcNow.ToString("o")));
    }

    void Load()
    {
        var path = Path.Combine(OS.GetUserDataDir(), "hearth-save.json");
        if (!File.Exists(path)) return;
        try
        {
            _world = Lane.Deserialize(File.ReadAllText(path));
            _builtRevision = -1;
        }
        catch (InvalidDataException)
        {
            return;
        }
    }

    Person? Player() => _world.Agents.FirstOrDefault(agent => agent.Role == "player");

    static string NearestHouse(double x, double z)
    {
        House? best = null;
        var distance = double.PositiveInfinity;
        foreach (var house in Catalog.Houses)
        {
            if (house.Kind != "house") continue;
            var cx = (house.MinX + house.MaxX) / 2;
            var cz = (house.MinZ + house.MaxZ) / 2;
            var d = (cx - x) * (cx - x) + (cz - z) * (cz - z);
            if (d < distance) { distance = d; best = house; }
        }
        return best?.Id.Replace("-house", "", StringComparison.Ordinal) ?? "ash";
    }

    static Color PersonColor(string id) => id switch
    {
        "mira" => new Color("c8202c"),
        "jonah" => new Color("2f6f8f"),
        "adele" => new Color("2c3e6b"),
        "ren" => new Color("f0c94a"),
        "soren" => new Color("6a8f4a"),
        "maren" => new Color("c47a52"),
        "tess" => new Color("5e8a84"),
        "hugo" => new Color("3e4c66"),
        _ => new Color("6e8f72"),
    };
}

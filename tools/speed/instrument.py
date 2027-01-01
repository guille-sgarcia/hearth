from pathlib import Path

path = Path('src/Play/Bench.cs')
code = path.read_text()
def inject(anchor, text):
    global code
    assert code.count(anchor) == 1, anchor
    code = code.replace(anchor, text + '\n' + anchor)

inject('    int _at =', '''    readonly List<double> _pauses = new();
    readonly List<int> _compiles = new();
    readonly List<int> _landings = new();
    readonly List<float> _scales = new();
    readonly string[] _tour = (System.Environment.GetEnvironmentVariable("SPEED_PRESETS") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries);
    int _lastCompiled;
    int _tourSize;''')
inject('        (_settle, _sample) =', '''        if (_tour.Length > 0)
        {
            var selected = _stops.OrderBy(s => Array.IndexOf(wanted!, s.Name)).ToArray();
            _tourSize = selected.Length;
            _stops = _tour.SelectMany(_ => selected).ToArray();
        }''')
inject('        _at = stop;', '''        _pauses.Clear();
        _compiles.Clear();
        _landings.Clear();
        _scales.Clear();
        if (_tour.Length > 0 && stop % _tourSize == 0)
        {
            var q = Enum.Parse<PictureQuality>(_tour[stop / _tourSize], true);
            new PictureSettings { Quality = q }.Apply(GetViewport(), _game.Air.Env, _game.Air.Sun);
            _scale = GetViewport().Scaling3DScale;
        }''')
inject('            _wall.Add(wall);', '''            _pauses.Add((GC.GetTotalPauseDuration() - _beginPause).TotalMilliseconds);
            var compiled = (int)Performance.GetMonitor(Performance.Monitor.PipelineCompilationsDraw);
            _compiles.Add(_wall.Count == 0 ? 0 : compiled - _lastCompiled);
            _lastCompiled = compiled;
            _landings.Add(_builds.Count - _beginBuilds);
            _scales.Add(GetViewport().Scaling3DScale);''')
inject('        _rows.Add(row);', '''        if (_tour.Length > 0)
        {
            row["preset"] = _tour[_at / _tourSize];
            row["scale"] = _scales.Last();
            row["over30"] = _wall.Count(x => x > 30);
            row["over100"] = _wall.Count(x => x > 100);
            row["worst"] = R(_wall.Max());
            using var frames = File.CreateText($"{_out}.{_tour[_at / _tourSize]}.{_stops[_at].Name}.csv");
            frames.WriteLine("frame,wall,script,gpu,gc,compiles,builds");
            for (int i = 0; i < _wall.Count; i++)
                frames.WriteLine(FormattableString.Invariant($"{i},{_wall[i]:F3},{_script[i]:F3},{_gpu[i]:F3},{_pauses[i]:F3},{_compiles[i]},{_landings[i]}"));
        }''')
path.write_text(code)

# Only compile diagnostic hooks into the Linux test exports that request them.
if Path('src/StageTrace.cs').exists():
    def patch(file, before, after):
        p = Path('src') / file
        s = p.read_text()
        assert s.count(before) == 1, (file, before)
        p.write_text(s.replace(before, after))
    def scope(file, name, method='public override void _Process(double delta)'):
        start = method + '\n    {'
        patch(file, start, start + f'\n        using var stageTimer = new global::Hearth.StageTrace.Scope("{name}");')
    for file, name in [('Hud/GameHud.cs','HUD'), ('Menu/GameMenus.cs','save'), ('Atmosphere.cs','atmosphere'),
                       ('People/Person.cs','animation'), ('Play/FaceStudio.cs','portrait'),
                       ('View/LaneView.cs','lane'), ('Main.cs','main')]:
        scope(file, name)
    scope('Audio/Soundscape.cs', 'audio_load', 'static AudioStream? Load(string name)')
    for file, calls in [('Main.cs', [('snapshot','_session.Refresh(delta, eye.X, eye.Z);'),
                                    ('read_sim','ReadSim();\n        _bench?.Direct(_state);'),
                                    ('people','_people.Sync(Drawn, _session.ControlledId, near, _state);'),
                                    ('children','_little.Sync(_session.Snapshot, near);'),
                                    ('sound','Listen(delta);'),('talk','FrameTalk();')]),
                        ('View/LaneView.cs', [('doors','Doors.Update(State.Bodies, inside, eye, dt);'),
                                             ('lights','Lights.Update(State, dark, viewed ?? inside);'),
                                             ('rain','Rain.Stir(eye, Wind.Now, look.Wet, look.Storm);'),
                                             ('flora','Materials.Flora?.Follow(State, eye, dt, dark, _wet);'),
                                             ('batches','Batches.Update(eye, viewed, inside ?? beside);'),
                                             ('probes','if (_lastDark >= 0) Probes.Refresh();')])]:
        for name, call in calls:
            patch(file, call, 'using (new global::Hearth.StageTrace.Scope("' + name + '")) { ' + call + ' }')
    file = 'Play/Bench.cs'
    patch(file, '        _game.Session.Sim.Pace = 0;', '        StageTrace.Begin();\n        _game.Session.Sim.Pace = 0;')
    patch(file, '        _lastFrameAt = now;', '''        _lastFrameAt = now;
        StageTrace.Boundary(_at >= 0 && _frame > _settle && _frame <= _settle + _sample ? Now?.Name : null, _frame - _settle - 1);''')
    patch(file, '        _begin = Stopwatch.GetTimestamp();','        StageTrace.Mark("other_scripts", true);\n        _begin = Stopwatch.GetTimestamp();')
    patch(file, '        var ms = Stopwatch.GetElapsedTime(_begin).TotalMilliseconds;', '        StageTrace.Mark("before_draw", true);\n        var ms = Stopwatch.GetElapsedTime(_begin).TotalMilliseconds;')
    patch(file, '    void Finish()\n    {','    void Finish()\n    {\n        StageTrace.Finish(_out);')
    patch(file, '        StageTrace.Finish(_out);', '        StageTrace.Finish(_out);')
    patch(file, '            _wall.Add(wall);', '''            StageTrace.Resources();
            _wall.Add(wall);''')

code = path.read_text().replace('        var s = _stops[stop];', '''        ConfigureCut();
        var s = _stops[stop];''')
code = code.replace('if (_frame == _settle + _sample + 1) GetViewport()', 'if (Variant != "auto" && _frame == _settle + _sample + 1) GetViewport()')
code = code.replace('row["scale"] = _scales.Last();', '''row["scale"] = _scales.Last();
            row["variant"] = Variant;
            row["min_scale"] = _scales.Min();
            row["max_scale"] = _scales.Max();''')
code = code.replace('if (_shots != null)', 'if (_shots != null && (_cuts.Length == 0 || _at == 0 || Variant == "auto"))')
code = code.replace('$"{_stops[_at].Name}.png"', '$"{_stops[_at].Name}{Variant}.png"')
code = code.replace('$"{_out}.{_tour[_at / _tourSize]}.{_stops[_at].Name}.csv"', '$"{_out}.{_tour[_at / _tourSize]}.{_stops[_at].Name}{(_cuts.Length == 0 ? "" : "." + _at)}.csv"')
path.write_text(code)

p = Path('src/View/Flora/FloraView.cs')
s = p.read_text()
s = s.replace('    void Detail()', '''    bool _lighter;
    public void TrialDetail(bool lighter)
    {
        _lighter = lighter;
        _quality = null;
        Detail();
        foreach (var (node, shadow, tree) in _plants)
            if (shadow && !tree) node.Visible = !lighter;
    }

    void Detail()''')
s = s.replace('_detail = FloraDetail.Of((int)quality);', '''_detail = FloraDetail.Of((int)quality);
        if (_lighter) _detail = _detail with { Near = 8, Mid = 29, Small = 11 };''')
p.write_text(s)
code = path.read_text().replace('        _frame++;', '        _frame++;\n        TrialFrame(wall);')
code = code.replace('(_cuts.Length == 0 || _at == 0 || Variant == "auto")', '(_cuts.Length == 0 || _at == 0 || Variant == "auto" || (_proof && Array.IndexOf(_cuts, Variant) == _at))')
path.write_text(code)

# Keep the same geometry and wind math when testing leaf rasterization separately.
p = Path('src/View/Flora/FloraShaders.cs')
s = p.read_text().replace('varying flat int cell;', '''uniform bool trial_flat = false;
uniform bool trial_skip = false;
varying flat int cell;''', 1)
s = s.replace('float tree = fract(root.x', '''if (trial_skip && out_of_reach) {
        VERTEX = root;
    } else {
    float tree = fract(root.x''', 1)
s = s.replace('if (gone > 0.5 || out_of_reach) VERTEX = root;', '''if (gone > 0.5 || out_of_reach || (trial_flat && !IN_SHADOW_PASS)) VERTEX = root;
    }''', 1)
p.write_text(s)
p = Path('src/View/Flora/FloraView.cs')
s = p.read_text().replace('    bool _lighter;', '''    public void TrialPlant(string group)
    {
        GetNode<MeshInstance3D>("Afar").Visible = group != "afar";
        foreach (var (node, shadow, tree) in _plants)
            node.Visible = shadow ? group != "cast" : group != (tree ? "canopy" : "gardens");
        foreach (var (node, _, _) in _beds)
            node.Layers = group == "beds" ? 0u : 1u;
        _palette!.Leaf.SetShaderParameter("trial_flat", group == "flat");
        _palette.Leaf.SetShaderParameter("trial_skip", group == "skip");
    }

    bool _lighter;''')
p.write_text(s)

# Repeat the complete same set of viewpoints for each candidate.
code = path.read_text().replace('Array.IndexOf(_cuts, Variant) == _at', 'Array.IndexOf(_cuts, Variant) == _at / _tourSize')
path.write_text(code)
p = Path('src/Play/Bench.Looks.cs')
s = p.read_text().replace('        new("kitchen",', '''        new("lane-low", new(8, 1.2f, -6), -1.15f, .34f, 34, 18.75f, WeatherKind.Clear, Cast.All, "Low sun"),
        new("porch", new(10, 1.5f, 2), 3.14f, .18f, 6, 12, WeatherKind.Clear, Cast.Sim, "Porch"),
        new("shade", new(22, 1.2f, -6), .32f, .25f, 10, 12, WeatherKind.Clear, Cast.Wardrobe, "Tree shade"),
        new("kitchen",''')
p.write_text(s)

p = Path('src/View/Flora/FloraView.cs')
s = p.read_text().replace('    public void TrialPlant(string group)', '''    public void TrialCoverage(string mode)
    {
        var code = FloraShaders.Leaf;
        if (mode == "depth") code = code.Replace("depth_draw_opaque,", "depth_draw_opaque, depth_prepass_alpha,");
        if (mode == "clip") code = code.Replace("float light = s.r", "if (s.a <= 0.0) discard; float light = s.r");
        if (mode == "scissor")
            code = code.Replace(", alpha_to_coverage;", ";")
                .Replace("ALPHA_ANTIALIASING_EDGE = 0.3;", "")
                .Replace("ALPHA_TEXTURE_COORDINATE = UV * 256.0;", "");
        if (_palette!.Leaf.Shader.Code != code) _palette.Leaf.Shader.Code = code;
    }

    public void TrialPlant(string group)''')
p.write_text(s)

p = Path('src/View/LaneLights.cs')
s = p.read_text().replace('    sealed class Lamp', '''    public static string Trial = "";
    public static bool ListLamps;
    sealed class Lamp''')
old = 'if (lamp.Kind is "" or "bed") lamp.Light.ShadowEnabled = viewed is not null && lamp.Structure == viewed && energy > 0.2f;'
s = s.replace(old, '''if (lamp.Kind is "" or "bed")
            {
                bool shadows = viewed is not null && lamp.Structure == viewed && energy > 0.2f;
                if (!Trial.Contains("guard") || lamp.Light.ShadowEnabled != shadows) lamp.Light.ShadowEnabled = shadows;
            }''')
needle = '        }\n        var glow = 0.08f + dark * 7f;'

assert needle in s
s = s.replace(needle, '''
            if (Trial.Length > 0)
            {
                if (lamp.Kind == "street" && lamp.Light.ShadowEnabled == (Trial.EndsWith("-street") || Trial.StartsWith("still-guard-") || Trial == "street")) lamp.Light.ShadowEnabled = !lamp.Light.ShadowEnabled;
                if (lamp.Kind is "" or "bed")
                {
                    var at = lamp.Light.GlobalPosition;
                    float d = new Vector2(at.X - 7, at.Z - 5.8f).Length();
                    if (Trial.EndsWith("-room") || Trial == "room" || (Trial == "remote" && d > 5f)) lamp.Light.ShadowEnabled = false;
                }
                if (ListLamps && lamp.Light.ShadowEnabled && lamp.Light.IsVisibleInTree())
                    GD.Print($"LAMP {Trial} {lamp.Kind} {lamp.Structure} {lamp.Light.GlobalPosition}");
            }
''' + needle)
p.write_text(s)
p = Path('src/Atmosphere.cs')
s = p.read_text().replace('Moon.DirectionalShadowMode = Sun.', 'Moon.DirectionalShadowMode = Hearth.View.LaneLights.Trial.Contains("single") ? DirectionalLight3D.ShadowMode.Orthogonal : Sun.')
p.write_text(s)

p = Path('src/Play/Bench.Looks.cs')
s = p.read_text().replace('bool moving = Now?.Name == "walking";', '''bool moving = Now?.Name == "walking" || (room && LaneLights.Trial.StartsWith("walk"));''')
if 'bool moving =' in s:
    s = s.replace('front = j < 3 ? 0.26 : j < 6 ? -0.65 : -15;', '''front = j < 3 ? 0.26 : j < 6 ? -0.65 : -15;
                if (moving && j < 6)
                {
                    double t = _frame * .035 + i;
                    side += .34 * Math.Sin(t);
                    front += .32 * Math.Cos(t);
                    yaw = turn + Math.Atan2(Math.Cos(t), -Math.Sin(t));
                }''')
p.write_text(s)

# Also support combined builds before the lighting studies were added.
p = Path('src/Play/Bench.Looks.cs')
s = p.read_text()
if 'new("ash-night",' not in s:
    s = s.replace('        new("kitchen",', '''        new("ash-night", new(7, 1.25f, 5.8f), 1.3f, PlayPitch, 6.2f, 23, WeatherKind.Clear, Cast.Kitchen, "Ash at night"),
        new("porch", new(10, 1.5f, 2), 3.14f, .18f, 6, 12, WeatherKind.Clear, Cast.Sim, "Porch"),
        new("kitchen",''')
    p.write_text(s)

p = Path('src/Play/Bench.Looks.cs')
s = p.read_text().replace('        new("kitchen",', '''        new("lamp-face", new(7, 1.53f, 5.8f), 1.3f, .16f, 2.9f, 23, WeatherKind.Clear, Cast.Kitchen, "Lit face and hair"),
        new("kitchen",''')
p.write_text(s)

p = Path('src/Play/Bench.Looks.cs')
s = p.read_text().replace('        new("kitchen",', '''        new("porch-dusk", new(10, 1.5f, 2), 3.14f, .18f, 6, 18.75f, WeatherKind.Clear, Cast.Sim, "Porch dusk"),
        new("dawn", new(8, 1.2f, -6), -1.15f, .34f, 34, 6.3f, WeatherKind.Clear, Cast.All, "Dawn"),
        new("kitchen",''')
p.write_text(s)

p = Path('src/Play/Bench.Looks.cs')
s = p.read_text().replace('        new("kitchen",', '''        new("solo-wall", new(7.5f, 1.15f, 4.05f), .13f, .12f, 3.6f, 23, WeatherKind.Clear, Cast.Kitchen, "Wall"),
        new("solo-side", new(7.5f, 1.1f, 4.05f), .13f, .15f, 3.6f, 23, WeatherKind.Clear, Cast.Kitchen, "Skirt profile"),
        new("solo-face", new(7.5f, 1.51f, 4.05f), .23f, .09f, 1.7f, 23, WeatherKind.Clear, Cast.Kitchen, "Face"),
        new("solo-sun", new(22, 1.15f, -6), .52f, .4f, 4.2f, 12, WeatherKind.Clear, Cast.Wardrobe, "Long hair at noon"),
        new("kitchen",''')
s = s.replace('        var room = cast == Cast.Kitchen;', '''        var room = cast == Cast.Kitchen;
        bool solo = _stops[0].Name.StartsWith("solo-");''')
s = s.replace('            var original = sim.Agents[i % sim.Agents.Count];', '''            if (solo && i != 10) continue;
            var original = sim.Agents[i % sim.Agents.Count];''')
s = s.replace('PlayWardrobe.Collection[i].Dress(look);', 'PlayWardrobe.Collection[solo ? 6 : i].Dress(look);')
s = s.replace('X = (room ? 7 : 22)', 'X = solo ? (room ? 7.5 : 22) : (room ? 7 : 22)').replace('Z = (room ? 5.8 : -6)', 'Z = solo ? (room ? 4.05 : -6) : (room ? 5.8 : -6)')
s = s.replace('Yaw = turn + (i % 2 == 0 ? 0.47 : -0.48),', 'Yaw = solo ? (Now?.Name is "solo-side" or "solo-sun" ? 1.69 : .1) : turn + (i % 2 == 0 ? 0.47 : -0.48),')
p.write_text(s)

# Hold the camera still while two residents cross the room.
if 'Yaw = solo ?' in s:
    s = s.replace('        new("kitchen",', '''        new("gi-walk", new(7, 1.25f, 5.8f), 1.3f, PlayPitch, 6.2f, 12, WeatherKind.Clear, Cast.Kitchen, "Moving under lamps"),
        new("kitchen",''')
    s = s.replace('            _cast.Agents.Add(original with', '''            bool crossing = Now?.Name == "gi-walk" && (i == 1 || i == 4);
            double phase = (_frame - 90) * Math.PI / 150 + (i == 1 ? 0 : Math.PI);
            if (crossing)
            {
                side = .84 * Math.Sin(phase);
                front = (i == 1 ? .67 : -.46) + .23 * Math.Cos(phase);
            }
            _cast.Agents.Add(original with''')
    s = s.replace('Yaw = solo ?', 'Yaw = crossing ? turn + Math.Atan2(.84 * Math.Cos(phase), -.23 * Math.Sin(phase)) : solo ?').replace('Action = null, ObjectId', 'Action = crossing ? "go" : null, ObjectId').replace('Clip = null, Posture = null', 'Clip = null, Posture = crossing ? "go" : null')
    p.write_text(s)

# Compare the same first visits against a short pre-roll, including settle frames.
code = path.read_text()
inject('    void Tick(double wall)', '''    readonly int _previewFrames = int.Parse(System.Environment.GetEnvironmentVariable("SPEED_PREROLL") ?? "0");
    bool _previewing;
    ulong _previewStart;
    readonly double[] _openingWall = new double[180];''')
inject('            Go(0);', '''            _previewStart = Godot.Time.GetTicksMsec();
            _previewing = _previewFrames > 0;''')
inject('        TrialFrame(wall);', '''        if (_previewing)
        {
            if (_frame == _previewFrames)
            {
                int next = (_at + 1) % _stops.Length;
                _previewing = next != 0;
                Go(next);
            }
            return;
        }
        if (_firstLook && _frame <= _openingWall.Length)
        {
            _openingWall[_frame - 1] = wall;
            if (_at == 0 && _frame == 1) GD.Print($"READY {Godot.Time.GetTicksMsec()} {Godot.Time.GetTicksMsec() - _previewStart}");
            if (_frame == _openingWall.Length) GD.Print($"OPENING {_stops[_at].Name} " + string.Join(" ", _openingWall.Select(t => t.ToString("F2", System.Globalization.CultureInfo.InvariantCulture))));
        }''')
path.write_text(code)

p = Path('src/Play/Bench.Looks.cs')
s = p.read_text().replace('        new("kitchen",', '''        new("maple-play", new(11.72f,1.39f,-22.92f), 1.09f, .54f, 5.8f, 12, WeatherKind.Clear, Cast.Sim, "Maple wall"),
        new("kitchen",''')
p.write_text(s)
assert all(f'new("{stop}",' in s for stop in ("lane-low", "maple-play", "dawn"))

# Separate specular aliasing from the red tile's repeated albedo.
p = Path('src/View/Look/Finish.cs')
s = p.read_text().replace('uniform float detail = 2.0;', 'uniform float detail = 2.0;\nuniform int tile_trial = 0;')
s = s.replace('n = normalize(n + along * sin(roll)', 'if (tile_trial != 1 && tile_trial != 3) n = normalize(n + along * sin(roll)')
s = s.replace('col *= 1.0 - (0.5 - 0.5 * cos(roll', 'if (tile_trial != 2 && tile_trial != 3) col *= 1.0 - (0.5 - 0.5 * cos(roll')
p.write_text(s)

# Never invalidate GI on camera arrival in the Maple A/B. Set the test value before first draw.
p = Path('src/View/PictureSettings.cs')
s = p.read_text()
needle = 'env.SdfgiCascades = q == PictureQuality.High ? 4 : 3;'
if Path('src/View/PictureRecipe.cs').exists() and 'FourRays' in Path('src/View/PictureRecipe.cs').read_text():
    pass
elif Path('src/View/PictureRecipe.cs').exists():
    p = Path('src/View/PictureRecipe.cs')
    s = p.read_text()
    needle = 'env.SdfgiCascades = Cascades;'
    assert s.count(needle) == 1
    p.write_text(s.replace(needle, '''bool shortGi = System.Environment.GetEnvironmentVariable("SPEED_GI4") == "1" && Bounce && Cascades == 3;
        env.SdfgiCascades = shortGi ? 2 : Cascades;
        RenderingServer.EnvironmentSetSdfgiRayCount(shortGi ? RenderingServer.EnvironmentSdfgiRayCount.Count4 : RenderingServer.EnvironmentSdfgiRayCount.Count16);'''))
else:
    assert s.count(needle) == 1
    p.write_text(s.replace(needle, '''bool shortGi = System.Environment.GetEnvironmentVariable("SPEED_CUTS") == "lamp-guard4two" && q == PictureQuality.Medium;
            env.SdfgiCascades = q == PictureQuality.High ? 4 : shortGi ? 2 : 3;
            if (shortGi) RenderingServer.EnvironmentSetSdfgiRayCount(RenderingServer.EnvironmentSdfgiRayCount.Count4);'''))

# On a normal title launch there is no Bench node. Timestamp entry and the first actual draws.
p = Path('src/Main.cs')
s = p.read_text()
start = '    public override void _Ready()\n    {'
assert s.count(start) == 1
s = s.replace(start, '''    static readonly bool BootTrace = System.Environment.GetEnvironmentVariable("SPEED_BOOT") == "1";
    static void BootPoint(string name)
    {
        if (!BootTrace) return;
        static int P(Performance.Monitor m) => (int)Performance.GetMonitor(m);
        GD.Print($"BOOT {Godot.Time.GetTicksMsec()} {name} {P(Performance.Monitor.PipelineCompilationsDraw)} {P(Performance.Monitor.PipelineCompilationsMesh)} {P(Performance.Monitor.PipelineCompilationsSurface)} {P(Performance.Monitor.PipelineCompilationsSpecialization)}");
    }
    int _bootFrames;
    void BootDraw()
    {
        if (++_bootFrames <= 10 || _bootFrames % 10 == 0) BootPoint($"draw-{_bootFrames}");
        if (_bootFrames == 90) RenderingServer.FramePostDraw -= BootDraw;
    }

''' + start + '''
        BootPoint("main");
        if (BootTrace) RenderingServer.FramePostDraw += BootDraw;''')
for anchor, label in [
    ('        _session = new PlaySession(world, saves);','world'),
    ('        AddChild(_air);','air'),
    ('        AddChild(city);','city'),
    ('        AddChild(_view);','view'),
    ('        AddChild(_people);','people'),
    ('        AddChild(_sound);','sound'),
    ('        AddChild(_menus);','menus'),
    ('        picture.Apply(GetViewport(), _air.Env, _air.Sun);','picture'),
    ('        _people.Sync(Drawn, _session.ControlledId, focus, _state);','sync'),
    ('        if (title) _menus.Title();','title')]:
    assert anchor in s, anchor
    s = s.replace(anchor, anchor + f'\n        BootPoint("{label}");', 1)
p.write_text(s)

p = Path('src/View/Rain.cs')
s = p.read_text()
if 'GroundUnder' in s:
    s = s.replace('    const int Drops =', '''    static readonly string? RainTrial = System.Environment.GetEnvironmentVariable("SPEED_RAIN");
    const int Drops =''')
    s = s.replace('Code = StreakShader', '''Code = RainTrial == "depth" ? StreakShader.Replace("uniform sampler2D depth_texture : hint_depth_texture, filter_linear;", "").Replace("texture(depth_texture, SCREEN_UV).r", "0.00001") : StreakShader''')
    s = s.replace('        _drops.SubEmitter =', '''        if (RainTrial == "splash")
        {
            _fall.SubEmitterMode = ParticleProcessMaterial.SubEmitterModeEnum.Disabled;
            _splash.Visible = false;
        }
        else _drops.SubEmitter =''')
    s = s.replace('        AddChild(_ground);', '''        AddChild(_ground);
        if (RainTrial == "field") _ground.Visible = false;
        if (RainTrial == "follow") { _ground.TopLevel = false; _ground.FollowCameraEnabled = true; }''')
    s = s.replace('        Visible = wet;', '''        if (RainTrial == "particles") wet = false;
        Visible = wet;''')
    s = s.replace('        _ground.Follow(GlobalPosition);','''        if (RainTrial != "follow" && RainTrial != "field") _ground.Follow(GlobalPosition);''')
    p.write_text(s)
    p = Path('src/View/LaneView.cs')
    s = p.read_text().replace('    public override void _Process(double delta)', '''    static readonly bool TrialDry = System.Environment.GetEnvironmentVariable("SPEED_RAIN") == "dry";
    public override void _Process(double delta)''').replace('Materials.SetWetness(_wet);', 'Materials.SetWetness(TrialDry ? 0 : _wet);')
    p.write_text(s)

p = Path('src/Play/Bench.Looks.cs')
p.write_text(p.read_text().replace('        new("kitchen",', '''        new("sill", new(6.8f, 1.28f, 3.6f), .12f, .25f, 4, 12, WeatherKind.Clear, Cast.Sim, "North window"),
        new("rail", new(15.22f, 1.45f, 6.15f), -1.32f, .5f, 5.2f, 12, WeatherKind.Clear, Cast.Sim, "Ash stair"),
        new("kitchen",'''))

p = Path('src/Play/Bench.Looks.cs')
p.write_text(p.read_text().replace('        new("kitchen",', '''        new("loft-rail", new(14.7f, 4.1f, 6.15f), -1.2f, .40f, 4.4f, 12, WeatherKind.Clear, Cast.Sim, "Ash landing"),
        new("kitchen",'''))

if Path('src/StageTrace.cs').exists():
    p = Path('src/Main.cs')
    s = p.read_text().replace('        BootPoint("main");', '''        if (LiveFile != null) StageTrace.Begin();
        BootPoint("main");''')
    s = s.replace('    int _bootFrames;', '''    static readonly string? LiveFile = System.Environment.GetEnvironmentVariable("SPEED_LIVE");
    int _liveFrame;
    int _bootFrames;''')
    s = s.replace('        using var stageTimer = new global::Hearth.StageTrace.Scope("main");', '''        if (LiveFile != null)
        {
            StageTrace.Boundary("play", _liveFrame++);
            if (_liveFrame == 390 && System.Environment.GetEnvironmentVariable("SPEED_SAVE") == "1") _session.QuickSave();
        }
        using var stageTimer = new global::Hearth.StageTrace.Scope("main");''')
    s = s.replace('        LaneDoors.Moved -= OnDoor;', '''        if (LiveFile != null) StageTrace.Finish(LiveFile);
        LaneDoors.Moved -= OnDoor;''')
    p.write_text(s)
    p = Path('src/Play/PeopleView.cs')
    s = p.read_text().replace('            using (Prof.Lap("arrive")) AddChild(person);', '''            using (new global::Hearth.StageTrace.Scope(old == null ? "arrive" : "replace"))
            using (Prof.Lap("arrive")) AddChild(person);''')
    s = s.replace('        rig.Queued = true;', '''        using var timer = new global::Hearth.StageTrace.Scope("queue_figure");
        rig.Queued = true;''')
    p.write_text(s)

# Bench.Variant is the instrumented preset name. Keep the engine enum explicit.
p = Path('src/Play/Bench.Looks.cs')
p.write_text(p.read_text().replace('== Variant.Type.Color', '== Godot.Variant.Type.Color'))

# Stills: the plants sway by the wind's clock, which runs while the game still loads. Begin the tour when it says the same in every run.
p = Path('src/Play/Bench.cs')
s = p.read_text()
anchor = '            _report["all_figures_ms"] = '
if s.count(anchor) == 1:
    p.write_text(s.replace(anchor, '''            if (float.TryParse(System.Environment.GetEnvironmentVariable("SPEED_ALIGN"), System.Globalization.CultureInfo.InvariantCulture, out var align) && global::Hearth.View.Wind.Time < align) return;
            Print($"the tour begins at {(global::Hearth.View.Wind.Time).ToString("F4")} s of wind");
''' + anchor))

# SPEED_CLOSER=0.75: every stop from three quarters of its distance.
p = Path('src/Play/Bench.cs')
s = p.read_text()
import re
found = re.findall(r'_game\.Camera\.TargetDistance = ([^;]+);', s)
if len(found) == 1:
    p.write_text(s.replace('_game.Camera.TargetDistance = ' + found[0] + ';', '_game.Camera.TargetDistance = (' + found[0] + ') * (float.TryParse(System.Environment.GetEnvironmentVariable("SPEED_CLOSER"), System.Globalization.CultureInfo.InvariantCulture, out var closer) ? closer : 1f);'))

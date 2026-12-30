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

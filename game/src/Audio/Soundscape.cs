using System;
using System.Collections.Generic;
using Godot;

namespace Hearth.Audio;

/// <summary>
/// Hearth's sound: ambient beds (birds by day, crickets by night, the wind, the rain, a room's hush
/// indoors with the street muffled through the walls), footsteps by surface, doors, interface clicks,
/// and a calm music loop with a day and a night tune that crossfade with the light. Every sound is
/// synthesized by <c>tools/make-audio.py</c> into <c>res://audio</c>. The mix follows
/// <see cref="SoundRules"/>; the volumes are <see cref="SoundSettings"/> on five buses.
/// <code>
/// var sound = new Soundscape(); AddChild(sound);
/// sound.Listen(hour, weather, wind, indoors, listener);   // every frame
/// sound.Step(at, surface, own);  sound.Door(at, opening);  sound.Click();
/// </code>
/// </summary>
public partial class Soundscape : Node
{
    public const string Music = "Music", Ambience = "Ambience", Outside = "Outside", Effects = "Effects", Interface = "Interface";
    public const string SettingsPath = "user://sound.json";

    /// <summary>The live settings; <see cref="Apply"/> after changing them (the Picture panel does).</summary>
    public static SoundSettings Settings { get; private set; } = Load();
    /// <summary>The one soundscape in the scene, for the HUD's clicks (null when there is none).</summary>
    public static Soundscape? Current { get; private set; }

    readonly Dictionary<string, AudioStreamPlayer> _beds = new();
    readonly Dictionary<string, AudioStream[]> _steps = new();
    readonly List<AudioStreamPlayer3D> _pool = new();
    int _next;
    AudioStream? _doorOpen, _doorClose, _click, _notice;
    AudioStreamPlayer? _ui, _chime;
    AudioEffectLowPassFilter? _muffle;
    readonly RandomNumberGenerator _rng = new();
    float _fadeIn;
    /// <summary>Where the listener is (the camera's focus), for distances.</summary>
    public Vector3 Listener;

    public override void _Ready()
    {
        Current = this;
        ProcessMode = ProcessModeEnum.Always;
        Buses();
        foreach (var bed in new[] { "birds", "crickets", "wind", "rain" }) Bed(bed, Outside);
        Bed("room", Ambience);
        Bed("music-day", Music);
        Bed("music-night", Music);
        foreach (var surface in new[] { "floor", "street", "grass" })
        {
            var list = new List<AudioStream>();
            for (int i = 0; i < 4; i++) if (Load($"step-{surface}-{i}") is { } s) list.Add(s);
            _steps[surface] = list.ToArray();
        }
        _doorOpen = Load("door-open");
        _doorClose = Load("door-close");
        _click = Load("ui-click");
        _notice = Load("ui-notice");
        _ui = new AudioStreamPlayer { Name = "Ui", Bus = Interface };
        AddChild(_ui);
        _chime = new AudioStreamPlayer { Name = "Chime", Bus = Interface };
        AddChild(_chime);
        for (int i = 0; i < 12; i++)
        {
            var p = new AudioStreamPlayer3D { Name = $"Spot{i}", Bus = Effects, UnitSize = 4, MaxDistance = 30, AttenuationModel = AudioStreamPlayer3D.AttenuationModelEnum.InverseDistance };
            AddChild(p);
            _pool.Add(p);
        }
        Apply();
        // Every button the interface makes clicks (the HUD, build mode, the creator).
        GetTree().NodeAdded += OnNodeAdded;
    }

    public override void _ExitTree()
    {
        if (Current == this) Current = null;
        GetTree().NodeAdded -= OnNodeAdded;
    }

    static readonly StringName ClickMeta = "hearth_click";

    void OnNodeAdded(Node node)
    {
        // (Once per button: a button moved to another parent, as the HUD's folding shelf does, enters again.)
        if (node is not BaseButton b || (b.HasMeta(ClickMeta) && b.GetMeta(ClickMeta).AsUInt64() == GetInstanceId())) return;
        b.SetMeta(ClickMeta, GetInstanceId());
        b.Pressed += Click;
    }

    static AudioStream? Load(string name)
    {
        var path = $"res://audio/{name}.ogg";
        if (!ResourceLoader.Exists(path)) return null;
        return GD.Load<AudioStream>(path);
    }

    void Bed(string name, string bus)
    {
        if (Load(name) is not AudioStreamOggVorbis stream) return;
        stream.Loop = true;
        var p = new AudioStreamPlayer { Name = name, Stream = stream, Bus = bus, VolumeDb = -80 };
        AddChild(p);
        _beds[name] = p;
    }

    void Buses()
    {
        int Ensure(string name, string send)
        {
            int at = AudioServer.GetBusIndex(name);
            if (at < 0)
            {
                AudioServer.AddBus();
                at = AudioServer.BusCount - 1;
                AudioServer.SetBusName(at, name);
            }
            AudioServer.SetBusSend(at, send);
            return at;
        }
        Ensure(Music, "Master");
        Ensure(Ambience, "Master");
        int outside = Ensure(Outside, Ambience);
        Ensure(Effects, "Master");
        Ensure(Interface, "Master");
        if (AudioServer.GetBusEffectCount(outside) == 0)
        {
            _muffle = new AudioEffectLowPassFilter { CutoffHz = 20000, Resonance = 0.5f };
            AudioServer.AddBusEffect(outside, _muffle);
        }
        else _muffle = AudioServer.GetBusEffect(outside, 0) as AudioEffectLowPassFilter;
    }

    static SoundSettings Load()
    {
        if (!FileAccess.FileExists(SettingsPath)) return new SoundSettings();
        using var file = FileAccess.Open(SettingsPath, FileAccess.ModeFlags.Read);
        return SoundSettings.FromJson(file?.GetAsText());
    }

    /// <summary>Save the settings and set the buses from them.</summary>
    public static void Save()
    {
        using (var file = FileAccess.Open(SettingsPath, FileAccess.ModeFlags.Write)) file?.StoreString(Settings.ToJson());
        Apply();
    }

    public static void Apply()
    {
        void Set(string bus, float v)
        {
            int at = AudioServer.GetBusIndex(bus);
            if (at >= 0) AudioServer.SetBusVolumeDb(at, SoundSettings.BusDb(v));
        }
        Set("Master", Settings.Master);
        Set(Music, Settings.Music);
        Set(Ambience, Settings.Ambience);
        Set(Effects, Settings.Effects);
        Set(Interface, Settings.Interface);
    }

    /// <summary>
    /// The moment to sound: the hour, the weather by its sim name, the wind (m/s), how far inside a closed
    /// house the listener is (0..1) and where they are.
    /// </summary>
    public void Listen(float hour, string weather, float wind, float indoors, Vector3 listener, float dt)
    {
        Listener = listener;
        // Everything fades up over the first seconds instead of starting at full.
        _fadeIn = MathF.Min(1, _fadeIn + dt / 3f);
        var mix = SoundRules.Mix(hour, SoundRules.RainOf(weather), wind, indoors);
        Level("birds", mix.Birds, dt);
        Level("crickets", mix.Crickets * 0.8f, dt);
        Level("wind", mix.Wind * 0.7f, dt);
        Level("rain", mix.Rain * 0.85f, dt);
        Level("room", mix.Room * 0.5f, dt);
        Level("music-day", mix.MusicDay * 0.8f, dt, 0.25f);
        Level("music-night", mix.MusicNight * 0.8f, dt, 0.25f);
        if (_muffle is not null) _muffle.CutoffHz += (mix.MuffleHz - _muffle.CutoffHz) * MathF.Min(1, dt * 3);
    }

    void Level(string bed, float gain, float dt, float rate = 0.6f)
    {
        if (!_beds.TryGetValue(bed, out var p)) return;
        float want = SoundRules.Db(gain * _fadeIn);
        float now = p.VolumeDb;
        p.VolumeDb = now + (want - now) * MathF.Min(1, dt * rate * 4);
        bool audible = p.VolumeDb > -60;
        if (audible && !p.Playing) p.Play((float)_rng.RandfRange(0, 8));
        else if (!audible && p.Playing && want <= -79) p.Stop();
    }

    /// <summary>A footstep at <paramref name="at"/> on a surface ("floor", "street", "grass"); <paramref name="own"/>: the played person's.</summary>
    public void Step(Vector3 at, string surface, bool own)
    {
        float gain = SoundRules.StepGain(at.DistanceTo(Listener), own);
        if (gain <= 0.01f || !_steps.TryGetValue(surface, out var set) || set.Length == 0) return;
        Spot(set[_rng.RandiRange(0, set.Length - 1)], at, SoundRules.Db(gain) - (surface == "grass" ? 4 : 2), _rng.RandfRange(0.9f, 1.1f));
    }

    /// <summary>A door opening or falling shut at <paramref name="at"/>.</summary>
    public void Door(Vector3 at, bool opening)
    {
        if (at.DistanceTo(Listener) > 20) return;
        var s = opening ? _doorOpen : _doorClose;
        if (s is not null) Spot(s, at, -6, _rng.RandfRange(0.94f, 1.06f));
    }

    void Spot(AudioStream stream, Vector3 at, float db, float pitch)
    {
        if (!IsInsideTree() || _pool.Count == 0) return;
        var p = _pool[_next];
        _next = (_next + 1) % _pool.Count;
        p.Stream = stream;
        p.GlobalPosition = at;
        p.VolumeDb = db;
        p.PitchScale = pitch;
        p.Play();
    }

    /// <summary>An interface click.</summary>
    public void Click()
    {
        if (_ui is null || _click is null) return;
        _ui.Stream = _click;
        _ui.PitchScale = _rng.RandfRange(0.96f, 1.04f);
        _ui.VolumeDb = -4;
        _ui.Play();
    }

    readonly Dictionary<string, AudioStream?> _pops = new();
    AudioStreamPlayer? _pop;
    ulong _popAt;

    /// <summary>The short sound of a line over someone ("up", "down", "coin", "goal") or of an alert ("alert"): quiet, and never two on top of each other.</summary>
    public void Pop(string kind)
    {
        var now = Godot.Time.GetTicksMsec();
        if (now - _popAt < 300 && kind is not ("goal" or "alert")) return;
        _popAt = now;
        if (!_pops.TryGetValue(kind, out var stream)) _pops[kind] = stream = Load($"ui-{kind}");
        if (stream is null) return;
        if (_pop is null) AddChild(_pop = new AudioStreamPlayer { Name = "Pop", Bus = Interface });
        _pop.Stream = stream;
        _pop.VolumeDb = kind switch { "goal" => -8, "alert" => -9, _ => -14 };
        _pop.Play();
    }

    /// <summary>A soft chime for a notice.</summary>
    public void Notice()
    {
        if (_chime is null || _notice is null) return;
        _chime.Stream = _notice;
        _chime.VolumeDb = -8;
        _chime.Play();
    }
}

using System;
using System.Collections.Generic;
using Godot;
using Hearth.Anim;
using Hearth.Core.Sim;
using Hearth.People;
using Hearth.Play;

namespace Hearth.Audio;

/// <summary>
/// Hearth's sound: ambient beds (birds by day, crickets by night, the wind, the rain, a room's hush
/// indoors with the street muffled through the walls), footsteps by surface, doors, interface clicks,
/// a 3-voice formant speech &amp; reaction chorus synthesized on one bounded background worker with
/// live mouth loudness sync, 30 clip-length-aware tracked activity sounds with crowd mixing and
/// visitor door knocks, and an 8-layer phase-locked dynamic day-and-mood score with drift correction.
/// </summary>
public partial class Soundscape : Node
{
    public const string Music = "Music", Ambience = "Ambience", Outside = "Outside", Voice = "Voice", Activity = "Activity", Effects = "Effects", Interface = "Interface";
    public const string SettingsPath = "user://sound.json";

    /// <summary>The live settings; <see cref="Apply"/> after changing them.</summary>
    public static SoundSettings Settings { get; private set; } = Load();
    /// <summary>The one soundscape in the scene, for the HUD's clicks (null when there is none).</summary>
    public static Soundscape? Current { get; private set; }

    static readonly HashSet<string> MusicBedNames = new()
    {
        "music-morning-bed", "music-morning-melody",
        "music-evening-bed", "music-evening-melody",
        "music-night-bed", "music-night-melody",
        "music-trouble", "music-tenderness",
        "music-day", "music-night",
    };

    readonly Dictionary<string, AudioStreamPlayer> _beds = new();
    readonly Dictionary<string, AudioStream[]> _steps = new();
    readonly Dictionary<string, AudioStream?> _activities = new();
    readonly List<AudioStreamPlayer3D> _pool = new();
    int _next;
    AudioStream? _doorOpen, _doorClose, _click, _notice;
    AudioStreamPlayer? _ui, _chime;
    AudioEffectLowPassFilter? _muffle;
    readonly RandomNumberGenerator _rng = new();
    float _fadeIn;
    double _musicClock;
    double _musicDriftTimer;
    double _simClock;
    double _lastSimMinutes = double.NaN;
    long _worldVersion = long.MinValue;
    double _lastKnockStamp = -1;
    float _troubleSmooth, _tenderSmooth;
    bool _hasLayeredMusic;
    /// <summary>Where the listener is (the camera's focus), for distances.</summary>
    public Vector3 Listener;

    // ---- Background formant synthesis worker (zero main-thread synthesis stalls) -----------------

    VoiceWorker? _voiceWorker;

    // ---- Tracked 3-slot voice chorus (capped at SoundRules.MaxSimultaneousVoices) ----------------

    sealed class VoiceSlot
    {
        public required AudioStreamPlayer3D Player;
        public string? AgentId;
        public string? PartnerId;
        public double ConversationStamp = -1;
        public SynthesizedVoice? Data;
        public float Elapsed;
        public float BaseDb;
        public float FadeGain = 1f;
        public float Priority;
        public bool FadingOut;
        public bool IsReaction;
        public bool IsBackchannel;
        public bool IsVip;

        public float Remaining => Data != null ? MathF.Max(0f, Data.DurationSec - Elapsed) : 0f;
        public bool Active => AgentId != null && Data != null;
    }

    // ---- Tracked activity slots (4 ongoing + 2 transient one-shots, fade on exit/pause) ----------

    sealed class ActivitySlot
    {
        public required AudioStreamPlayer3D Player;
        public string? AgentId;
        public string? Sound;
        public string? ActKey;
        public float BaseDb;
        public float FadeGain = 1f;
        public float Elapsed;
        public float Duration;
        public bool FadingOut;
        public bool OneShot;

        public bool Active => Sound != null;
    }

    sealed class AgentAudioState
    {
        public VoiceProfile Profile;
        public string ProfileKey = "";
        public double LastTalkStamp = -1;
        public (string? Kind, double At) LastReact = (null, -1);
        public double LastMemoryStamp = -1;
        public bool WasSpeaking;
        public float NextSpeakAt;
        public float PendingReactionAt = -1f;
        public VoiceReactionKind? PendingReaction;
        public string? PendingReactionPartner;
        public float ReactionCooldown;
        public float AmbientReactionAt = 6f;
        public string? LastStage;
        public string? LastActId;
        public string? LastActFace;
        public float NextActivityAt = 0.6f;
        public uint UtteranceSeq;
    }

    readonly List<VoiceSlot> _voiceSlots = new();
    readonly List<ActivitySlot> _actSlots = new();
    readonly List<ActivitySlot> _oneShotActSlots = new();
    readonly Dictionary<string, AgentAudioState> _agentState = new();
    readonly Dictionary<string, float> _infantNextAt = new();
    readonly Dictionary<string, ObjectSnapshot> _objCache = new();
    readonly Dictionary<string, Person> _personLookup = new();
    readonly Dictionary<string, AgentSnapshot> _agentLookup = new();
    readonly HashSet<string> _presentAgents = new();
    readonly HashSet<string> _presentInfants = new();
    readonly List<string> _pruneBuf = new();
    readonly ActiveVoiceSlotInfo[] _voiceSlotScratch = new ActiveVoiceSlotInfo[SoundRules.MaxSimultaneousVoices];
    readonly ActiveOneShotInfo[] _oneShotScratch = new ActiveOneShotInfo[2];
    long _objFrame = -1;

    // Optional runtime frame/sync probe enabled only when HEARTH_SOUND_PROBE=1 (zero overhead otherwise).
    readonly bool _probe = System.Environment.GetEnvironmentVariable("HEARTH_SOUND_PROBE") == "1";
    readonly List<double> _probeFrameMs = new();
    readonly List<double> _probeSyncMs = new();
    int _probeVoicesStarted, _probePeakVoices, _probeActsStarted, _probeTalkingMax, _probeWorldResets, _probePauseFrames;

    const float FadeOutSec = 0.16f;

    public override void _Ready()
    {
        Current = this;
        ProcessMode = ProcessModeEnum.Always;
        _voiceWorker = new VoiceWorker();
        Buses();
        foreach (var bed in new[] { "birds", "crickets", "wind", "rain" }) Bed(bed, Outside);
        Bed("room", Ambience);

        foreach (var layer in new[]
        {
            "music-morning-bed", "music-morning-melody",
            "music-evening-bed", "music-evening-melody",
            "music-night-bed", "music-night-melody",
            "music-trouble", "music-tenderness",
        })
        {
            Bed(layer, Music);
        }
        _hasLayeredMusic = _beds.ContainsKey("music-morning-bed") && _beds.ContainsKey("music-night-bed");
        if (!_hasLayeredMusic)
        {
            Bed("music-day", Music);
            Bed("music-night", Music);
        }

        foreach (var surface in new[] { "floor", "street", "grass" })
        {
            var list = new List<AudioStream>();
            for (int i = 0; i < 4; i++) if (Load($"step-{surface}-{i}") is { } s) list.Add(s);
            _steps[surface] = list.ToArray();
        }
        foreach (var act in ActivityRules.AllActivities) _activities[act] = Load(act);

        _doorOpen = Load("door-open");
        _doorClose = Load("door-close");
        _click = Load("ui-click");
        _notice = Load("ui-notice");
        // Keep feedback clips beside the other UI sounds so the first goal or alert
        // never has to open a resource while a frame is being drawn.
        foreach (var kind in new[] { "up", "down", "coin", "goal", "alert" })
            _pops[kind] = Load($"ui-{kind}");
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
        for (int i = 0; i < SoundRules.MaxSimultaneousActivities; i++)
        {
            var p = new AudioStreamPlayer3D { Name = $"Act{i}", Bus = Activity, UnitSize = 3.5f, MaxDistance = 20, AttenuationModel = AudioStreamPlayer3D.AttenuationModelEnum.InverseDistance };
            AddChild(p);
            _actSlots.Add(new ActivitySlot { Player = p });
        }
        for (int i = 0; i < 2; i++)
        {
            var p = new AudioStreamPlayer3D { Name = $"ActOne{i}", Bus = Activity, UnitSize = 3.5f, MaxDistance = 20, AttenuationModel = AudioStreamPlayer3D.AttenuationModelEnum.InverseDistance };
            AddChild(p);
            _oneShotActSlots.Add(new ActivitySlot { Player = p, OneShot = true });
        }
        for (int i = 0; i < SoundRules.MaxSimultaneousVoices; i++)
        {
            var p = new AudioStreamPlayer3D { Name = $"Voice{i}", Bus = Voice, UnitSize = 3.5f, MaxDistance = 20, AttenuationModel = AudioStreamPlayer3D.AttenuationModelEnum.InverseDistance };
            AddChild(p);
            _voiceSlots.Add(new VoiceSlot { Player = p });
        }

        Apply();
        WarmUp();
        GetTree().NodeAdded += OnNodeAdded;
    }

    /// <summary>
    /// Pre-JIT all main-thread voice planning, slot selection, and AudioStreamWav creation at scene load
    /// so the very first spoken phrase never incurs a multi-millisecond JIT spike during gameplay.
    /// </summary>
    void WarmUp()
    {
        var key = VoiceIdentity.KeyOf("adult", "feminine", 0.5, 0.4, 0.4, 0.5, 0.5);
        var vp = VoiceIdentity.For("warmup", "adult", "feminine");
        var pros = SpeechLanguage.ClassifyProsody("small_talk", "chat", "content", 0.3, "", true, 1u);
        var plan = SpeechLanguage.Plan(pros, 1u, shortBackchannel: true);
        _ = ActivityRules.SelectActiveVoices(new[] { new VoiceCandidate("warmup", 2f, true, true, false, false, "p", false, false) });
        _ = ActivityRules.SelectActiveActivities(new[] { new ActivityCandidate("warmup", "act-pan", "cook", 2f, true) });
        _ = ActivityRules.PickVoiceSlot(_voiceSlotScratch, 1f, true);
        _ = ActivityRules.PickOneShotSlot(_oneShotScratch, "warmup", "act-chair", -6f);
        _ = ActivityRules.IsVoiceStillValid(true, false, false, true, "p", "p", 0.5f);
        _ = SoundRules.MusicDriftPitchScale(0.0, 0.0, 67.2, out _);
        _ = new AudioStreamWav { Format = AudioStreamWav.FormatEnum.Format16Bits, MixRate = VoiceSynth.DefaultSampleRate, Stereo = false, Data = new byte[64] };
        _ = key;
        if (_voiceWorker != null)
        {
            _voiceWorker.TryEnqueue("warmup", vp, plan, null, 1u, 0, 0, 0, -80f, false, false, null, 0f);
            _voiceWorker.ResetWorld();
        }
    }

    public override void _ExitTree()
    {
        if (_probe && _probeSyncMs.Count > 0)
        {
            static double Pct(List<double> xs, double p)
            {
                if (xs.Count == 0) return 0;
                xs.Sort();
                return xs[Math.Clamp((int)Math.Floor((xs.Count - 1) * p), 0, xs.Count - 1)];
            }
            GD.Print($"SoundProbe: driver={AudioServer.GetDriverName()} buses={AudioServer.BusCount} frames={_probeFrameMs.Count} "
                + $"frame_ms(p50={Pct(_probeFrameMs, 0.5):F2},p99={Pct(_probeFrameMs, 0.99):F2}) "
                + $"sync_ms(p50={Pct(_probeSyncMs, 0.5):F3},p99={Pct(_probeSyncMs, 0.99):F3},max={Pct(_probeSyncMs, 1.0):F3}) "
                + $"talking_max={_probeTalkingMax} voices_started={_probeVoicesStarted} peak_voices={_probePeakVoices} acts_started={_probeActsStarted} "
                + $"world_resets={_probeWorldResets} pause_frames={_probePauseFrames}");
        }
        if (Current == this) Current = null;
        GetTree().NodeAdded -= OnNodeAdded;
        _voiceWorker?.Dispose();
        _voiceWorker = null;
    }

    static readonly StringName ClickMeta = "hearth_click";

    void OnNodeAdded(Node node)
    {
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
        Ensure(Voice, "Master");
        Ensure(Activity, "Master");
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
        Set(Voice, Settings.Voice);
        Set(Activity, Settings.Activity);
        Set(Effects, Settings.Effects);
        Set(Interface, Settings.Interface);
    }

    /// <summary>Reset all transient voice, activity, knock, and per-agent state on save load / new world.</summary>
    void ResetWorldState(SimSnapshot snap)
    {
        _voiceWorker?.ResetWorld();
        foreach (var s in _voiceSlots) ClearVoiceSlot(s);
        foreach (var s in _actSlots) ClearActivitySlot(s);
        foreach (var s in _oneShotActSlots) ClearActivitySlot(s);
        _agentState.Clear();
        _infantNextAt.Clear();
        _objCache.Clear();
        _objFrame = -1;
        _simClock = 0;
        _lastSimMinutes = snap.Day * 1440.0 + snap.Minute;
        _lastKnockStamp = snap.DoorKnocks.Count > 0 ? snap.DoorKnocks[^1].Stamp : _lastSimMinutes;
        _troubleSmooth = 0f;
        _tenderSmooth = 0f;
        if (_probe) _probeWorldResets++;
    }

    /// <summary>
    /// The moment to sound: the hour, the weather by its sim name, the wind (m/s), how far inside a closed
    /// house the listener is (0..1), where they are, and optional mood overlays (<paramref name="trouble"/>,
    /// <paramref name="tenderness"/>, 0..1 each).
    /// </summary>
    public void Listen(float hour, string weather, float wind, float indoors, Vector3 listener, float dt, float trouble = 0f, float tenderness = 0f)
    {
        Listener = listener;
        _musicClock += Math.Max(0, dt);
        _fadeIn = MathF.Min(1, _fadeIn + dt / 3f);
        var mix = SoundRules.Mix(hour, SoundRules.RainOf(weather), wind, indoors);
        Level("birds", mix.Birds, dt);
        Level("crickets", mix.Crickets * 0.8f, dt);
        Level("wind", mix.Wind * 0.7f, dt);
        Level("rain", mix.Rain * 0.85f, dt);
        Level("room", mix.Room * 0.5f, dt);

        float moodEase = MathF.Min(1f, dt * 0.18f);
        _troubleSmooth += (Math.Clamp(trouble, 0f, 1f) - _troubleSmooth) * moodEase;
        _tenderSmooth += (Math.Clamp(tenderness, 0f, 1f) - _tenderSmooth) * moodEase;

        if (_hasLayeredMusic)
        {
            var m = SoundRules.MusicLayers(hour, _troubleSmooth, _tenderSmooth, _musicClock);
            Level("music-morning-bed", m.MorningBed * 0.72f, dt, 0.16f);
            Level("music-morning-melody", m.MorningMelody * 0.68f, dt, 0.14f);
            Level("music-evening-bed", m.EveningBed * 0.72f, dt, 0.16f);
            Level("music-evening-melody", m.EveningMelody * 0.68f, dt, 0.14f);
            Level("music-night-bed", m.NightBed * 0.72f, dt, 0.16f);
            Level("music-night-melody", m.NightMelody * 0.68f, dt, 0.14f);
            Level("music-trouble", m.Trouble * 0.68f, dt, 0.18f);
            Level("music-tenderness", m.Tenderness * 0.70f, dt, 0.16f);

            // Periodically check real playback positions of playing music layers and gently servo out drift.
            _musicDriftTimer += dt;
            if (_musicDriftTimer >= 2.0)
            {
                _musicDriftTimer = 0;
                CorrectMusicDrift();
            }
        }
        else
        {
            Level("music-day", mix.MusicDay * 0.8f, dt, 0.25f);
            Level("music-night", mix.MusicNight * 0.8f, dt, 0.25f);
        }

        if (_muffle is not null) _muffle.CutoffHz += (mix.MuffleHz - _muffle.CutoffHz) * MathF.Min(1, dt * 3);
    }

    void CorrectMusicDrift()
    {
        foreach (var name in MusicBedNames)
        {
            if (!_beds.TryGetValue(name, out var p) || !p.Playing || p.Stream == null) continue;
            double len = p.Stream.GetLength();
            if (len <= 0.1) continue;
            double expected = SoundRules.SharedMusicOffset(_musicClock, len);
            double actual = p.GetPlaybackPosition();
            float pitch = SoundRules.MusicDriftPitchScale(actual, expected, len, out bool shouldSeek);
            if (shouldSeek)
            {
                p.Seek((float)expected);
                p.PitchScale = 1.0f;
            }
            else
            {
                p.PitchScale = pitch;
            }
        }
    }

    /// <summary>
    /// Synchronize voices, voice reactions, babies, activity sounds, door knocks, and live mouth loudness
    /// with the current simulation snapshot. Never synthesizes audio on the main thread.
    /// </summary>
    public void Sync(SimSnapshot snap, PeopleView people, string? controlledId, Vector3 listener, float dt, double? livePace = null)
    {
        if (dt <= 0f || !IsInsideTree()) return;
        long probeT0 = _probe ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
        Listener = listener;

        // 0. WorldVersion reset on save load / new game.
        if (snap.WorldVersion != _worldVersion)
        {
            _worldVersion = snap.WorldVersion;
            ResetWorldState(snap);
        }

        double simNow = snap.Day * 1440.0 + snap.Minute;
        double simDelta = double.IsNaN(_lastSimMinutes) ? 0.0 : simNow - _lastSimMinutes;
        _lastSimMinutes = simNow;
        double effectivePace = livePace ?? snap.Pace;
        var paceMode = SoundRules.ClassifyPace(snap.TimeScale, effectivePace, simDelta, Hearth.Core.Sim.Time.DEFAULT_TIMESCALE);

        // Cache objects & people lookups.
        if (snap.Frame != _objFrame)
        {
            _objFrame = snap.Frame;
            _objCache.Clear();
            foreach (var obj in snap.Objects) _objCache[obj.Id] = obj;
        }
        _personLookup.Clear();
        foreach (var (id, p) in people.People()) _personLookup[id] = p;
        _agentLookup.Clear();
        _presentAgents.Clear();
        string? controlledPartnerId = null;
        foreach (var a in snap.Agents)
        {
            _agentLookup[a.Id] = a;
            _presentAgents.Add(a.Id);
            if (a.Id == controlledId) controlledPartnerId = a.PartnerId;
        }
        _presentInfants.Clear();
        foreach (var b in snap.Infants) _presentInfants.Add(b.Id);

        PruneDeparted();

        // 1. Handle Pause / Fast / Skip modes cleanly.
        if (paceMode != SoundRules.PlaybackPace.Normal)
        {
            if (_probe && paceMode == SoundRules.PlaybackPace.Paused) _probePauseFrames++;
            _voiceWorker?.CancelAll();
            FadeAllVoices();
            FadeAllActivities(includeOneShots: paceMode == SoundRules.PlaybackPace.Paused || paceMode == SoundRules.PlaybackPace.Skip);
            StepVoiceSlots(dt, controlledId, listener, fadeObsolete: false);
            StepActivitySlots(dt, listener, allowOngoing: false);

            if (paceMode is SoundRules.PlaybackPace.Fast or SoundRules.PlaybackPace.Skip)
                AbsorbSkippedEvents(snap);
            RecordProbe(probeT0, dt);
            return;
        }

        // Normal pace: scale timers by sim pace speed.
        float speed = (float)Math.Clamp((snap.TimeScale * effectivePace) / Hearth.Core.Sim.Time.DEFAULT_TIMESCALE, 0.2, 1.8);
        float simDt = dt * speed;
        _simClock += simDt;

        // 2. Drain background-synthesized voices onto free/fading/preempted slots (< 0.05 ms main-thread work).
        DrainReadyVoices(controlledId, listener);

        // 3. Step active voice & activity slots (drive mouth loudness, track positions, fade obsolete ones).
        StepVoiceSlots(dt, controlledId, listener, fadeObsolete: true);
        StepActivitySlots(dt, listener, allowOngoing: true);

        // 4. Visitor door knocks: pick nearest fresh audible knock (never lose a close knock to a distant one at the same stamp).
        if (ActivityRules.PickNearestFreshKnock(snap.DoorKnocks, _lastKnockStamp, listener.X, listener.Z, out var nextKnockStamp) is { } nearKnock)
        {
            _lastKnockStamp = nextKnockStamp;
            Knock(new Vector3((float)nearKnock.X, 1.2f + (float)nearKnock.Story * 2.7f, (float)nearKnock.Z), nearKnock.AgentId);
        }
        else if (nextKnockStamp > _lastKnockStamp)
        {
            _lastKnockStamp = nextKnockStamp;
        }

        // 5. Gather deduplicated voice requests (at most one per agent) and ongoing activity candidates.
        var voiceCandidates = new List<VoiceCandidate>();
        var voiceJobsByAgent = new Dictionary<string, (float Priority, bool IsVip, System.Action Enqueue)>();
        var activityCandidates = new List<ActivityCandidate>();
        var activityTriggers = new Dictionary<string, (ActivityCue Cue, Vector3 Pos, float Dist, AgentAudioState State)>();

        void ProposeVoice(VoiceCandidate c, float priority, bool isVip, System.Action enqueue)
        {
            if (voiceJobsByAgent.TryGetValue(c.AgentId, out var existing) && existing.Priority >= priority) return;
            voiceJobsByAgent[c.AgentId] = (priority, isVip, enqueue);
            voiceCandidates.Add(c);
        }

        foreach (var agent in snap.Agents)
        {
            var st = GetOrInitState(agent);
            st.ReactionCooldown = MathF.Max(0f, st.ReactionCooldown - simDt);
            st.NextSpeakAt = MathF.Max(0f, st.NextSpeakAt - simDt);
            st.NextActivityAt = MathF.Max(0f, st.NextActivityAt - simDt);
            st.AmbientReactionAt = MathF.Max(0f, st.AmbientReactionAt - simDt);

            _personLookup.TryGetValue(agent.Id, out var person);
            var pos = person != null ? person.HeadWorld : new Vector3((float)agent.X, 1.55f + (float)agent.Story * 2.7f, (float)agent.Z);
            float dist = pos.DistanceTo(listener);
            bool own = agent.Id == controlledId;
            bool isPartnerOfControlled = controlledPartnerId != null && agent.Id == controlledPartnerId;
            bool isVip = own || isPartnerOfControlled;
            float voiceGain = SoundRules.VoiceGain(dist, own);
            bool audible = voiceGain > 0.01f;
            bool asleep = IsAgentAsleep(agent, person);
            bool talking = !asleep && IsAgentTalking(agent, person);
            bool speaking = talking && (person != null ? person.Speaking : (agent.TalkTopic != null ? agent.TalkSpeaker : Turns.Speaks(agent.Id, agent.PartnerId ?? "", _simClock)));
            bool agentBusy = IsAgentVocalizingOrPending(agent.Id);

            float partnerRemaining = 0f;
            bool partnerBusy = !string.IsNullOrEmpty(agent.PartnerId) && IsPartnerHoldingFloor(agent.PartnerId!, out partnerRemaining);

            // ---- A. Conversation speech & turn-respecting listener reactions ----
            if (agent.TalkStamp >= 0 && agent.TalkStamp != st.LastTalkStamp)
            {
                bool fresh = st.LastTalkStamp >= 0;
                st.LastTalkStamp = agent.TalkStamp;
                if (fresh && audible && !asleep)
                {
                    if (agent.TalkSpeaker && !agentBusy)
                    {
                        if (ActivityRules.MayTakeConversationTurn(partnerBusy, partnerRemaining, isBackchannel: false))
                        {
                            var capAgent = agent;
                            var capSt = st;
                            var capPos = pos;
                            ProposeVoice(
                                new VoiceCandidate(agent.Id, dist, own, IsSpeaking: true, IsReaction: false, IsBaby: false,
                                    PartnerId: agent.PartnerId, IsBackchannel: false, IsPartnerOfControlled: isPartnerOfControlled),
                                priority: voiceGain + (own ? 2.5f : isPartnerOfControlled ? 1.8f : 0.8f),
                                isVip: isVip,
                                () => EnqueueUtterance(capAgent, capSt, capPos, dist, own, isVip, shortBackchannel: false));
                        }
                        else
                        {
                            st.NextSpeakAt = partnerRemaining + ActivityRules.TurnGapSec;
                        }
                    }
                    else if (!agent.TalkSpeaker && !string.IsNullOrEmpty(agent.TalkReaction))
                    {
                        var react = ActivityRules.ReactionForTalk(agent.TalkTopic, agent.TalkReaction, agent.Emotion, st.Profile.Seed ^ ++st.UtteranceSeq);
                        if (react is { } rk)
                        {
                            st.PendingReaction = rk;
                            st.PendingReactionPartner = agent.PartnerId;
                            st.PendingReactionAt = MathF.Max(0.25f, partnerRemaining + 0.10f);
                        }
                        else if (agent.TalkReaction is "lands" or "offends" or "awkward")
                        {
                            st.NextSpeakAt = MathF.Max(0.35f, partnerRemaining + ActivityRules.TurnGapSec);
                        }
                    }
                }
            }
            else if (talking && speaking && (!st.WasSpeaking || st.NextSpeakAt <= 0f) && audible && !asleep && !agentBusy)
            {
                if (ActivityRules.MayTakeConversationTurn(partnerBusy, partnerRemaining, isBackchannel: false))
                {
                    // Note: st.NextSpeakAt is advanced ONLY inside EnqueueUtterance once actually admitted!
                    var capAgent = agent;
                    var capSt = st;
                    var capPos = pos;
                    ProposeVoice(
                        new VoiceCandidate(agent.Id, dist, own, IsSpeaking: true, IsReaction: false, IsBaby: false,
                            PartnerId: agent.PartnerId, IsBackchannel: false, IsPartnerOfControlled: isPartnerOfControlled),
                        priority: voiceGain + (own ? 2.2f : isPartnerOfControlled ? 1.6f : 0.6f),
                        isVip: isVip,
                        () => EnqueueUtterance(capAgent, capSt, capPos, dist, own, isVip, shortBackchannel: false));
                }
                else
                {
                    st.NextSpeakAt = MathF.Max(0.15f, partnerRemaining + ActivityRules.TurnGapSec);
                }
            }
            st.WasSpeaking = talking && speaking;

            // ---- B. Pending listener backchannel reactions ----
            if (st.PendingReactionAt > 0f && st.PendingReaction is { } pr)
            {
                st.PendingReactionAt -= simDt;
                if (st.PendingReactionAt <= 0f)
                {
                    float pRemaining = 0f;
                    bool pBusy = !string.IsNullOrEmpty(st.PendingReactionPartner) && IsPartnerHoldingFloor(st.PendingReactionPartner!, out pRemaining);
                    bool samePartner = string.IsNullOrEmpty(st.PendingReactionPartner) || st.PendingReactionPartner == agent.PartnerId;
                    if (!talking || asleep || !audible || !samePartner)
                    {
                        st.PendingReaction = null;
                        st.PendingReactionPartner = null;
                    }
                    else if (!agentBusy && ActivityRules.MayTakeConversationTurn(pBusy, pRemaining, isBackchannel: true))
                    {
                        string? pId = st.PendingReactionPartner;
                        var capId = agent.Id;
                        var capSt = st;
                        var capPos = pos;
                        ProposeVoice(
                            new VoiceCandidate(agent.Id, dist, own, IsSpeaking: false, IsReaction: true, IsBaby: false,
                                PartnerId: pId, IsBackchannel: true, IsPartnerOfControlled: isPartnerOfControlled),
                            priority: voiceGain + (own ? 1.6f : isPartnerOfControlled ? 1.2f : 0.45f),
                            isVip: isVip,
                            () =>
                            {
                                capSt.PendingReaction = null;
                                capSt.PendingReactionPartner = null;
                                EnqueueReaction(capId, capSt, pr, capPos, dist, own, isVip, isBackchannel: true, partnerId: pId);
                            });
                    }
                    else
                    {
                        st.PendingReactionAt = 0.15f;
                    }
                }
            }

            if (agent.ReactKind is { } rKind && st.LastReact != (rKind, agent.ReactStamp))
            {
                bool fresh = st.LastReact.At >= 0;
                st.LastReact = (rKind, agent.ReactStamp);
                if (fresh && audible && !asleep && !agentBusy && st.ReactionCooldown <= 0f && ActivityRules.ReactionForSight(rKind) is { } sr)
                {
                    var capId = agent.Id;
                    var capSt = st;
                    var capPos = pos;
                    ProposeVoice(
                        new VoiceCandidate(agent.Id, dist, own, IsSpeaking: false, IsReaction: true, IsBaby: false, IsPartnerOfControlled: isPartnerOfControlled),
                        priority: voiceGain + (own ? 1.3f : 0.35f),
                        isVip: isVip,
                        () => EnqueueReaction(capId, capSt, sr, capPos, dist, own, isVip, isBackchannel: false, partnerId: null));
                }
            }

            if (agent.MemoryStamp > st.LastMemoryStamp)
            {
                bool fresh = st.LastMemoryStamp >= 0;
                st.LastMemoryStamp = agent.MemoryStamp;
                if (fresh && audible && !asleep && !agentBusy && st.ReactionCooldown <= 0f && ActivityRules.ReactionForMemory(agent.MemorySlant, agent.Emotion) is { } mr)
                {
                    var capId = agent.Id;
                    var capSt = st;
                    var capPos = pos;
                    ProposeVoice(
                        new VoiceCandidate(agent.Id, dist, own, IsSpeaking: false, IsReaction: true, IsBaby: false, IsPartnerOfControlled: isPartnerOfControlled),
                        priority: voiceGain + (own ? 1.3f : 0.35f),
                        isVip: isVip,
                        () => EnqueueReaction(capId, capSt, mr, capPos, dist, own, isVip, isBackchannel: false, partnerId: null));
                }
            }

            // Ambient act / emotion voice reactions.
            string? actId = person?.Anim?.Acts.Act?.Id;
            string? actFace = person?.Anim?.Acts.Face;
            if (audible && !talking && !asleep)
            {
                bool faceChanged = !string.IsNullOrEmpty(actFace) && actFace != st.LastActFace;
                st.LastActFace = actFace;
                if ((faceChanged || st.AmbientReactionAt <= 0f) && st.ReactionCooldown <= 0f && !agentBusy)
                {
                    var emoReact = ActivityRules.ReactionForActAndEmotion(actId, actFace, agent.Emotion, agent.EmotionStrength, st.Profile.Seed ^ ++st.UtteranceSeq);
                    if (emoReact is { } er)
                    {
                        var capId = agent.Id;
                        var capSt = st;
                        var capPos = pos;
                        ProposeVoice(
                            new VoiceCandidate(agent.Id, dist, own, IsSpeaking: false, IsReaction: true, IsBaby: false, IsPartnerOfControlled: isPartnerOfControlled),
                            priority: voiceGain + (own ? 1.1f : 0.25f),
                            isVip: isVip,
                            () =>
                            {
                                capSt.AmbientReactionAt = _rng.RandfRange(7.5f, 15.0f);
                                EnqueueReaction(capId, capSt, er, capPos, dist, own, isVip, isBackchannel: false, partnerId: null);
                            });
                    }
                    else if (st.AmbientReactionAt <= 0f)
                    {
                        st.AmbientReactionAt = _rng.RandfRange(6.0f, 11.0f);
                    }
                }
            }

            // ---- C. Tracked activity sounds ----
            string? fixture = agent.ObjectId != null && _objCache.TryGetValue(agent.ObjectId, out var obj) ? obj.Fixture : null;
            string? tool = person?.Anim?.Acts.With is { Length: > 0 } w ? w[0] : null;
            string actKey = $"{actId ?? ""}|{fixture ?? ""}|{agent.Clip ?? ""}";
            bool stageChanged = agent.Stage != st.LastStage || actId != st.LastActId;
            st.LastStage = agent.Stage;
            st.LastActId = actId;

            if (SoundRules.ActivityGain(dist) > 0.01f && person?.Kind != PoseKind.Walk)
            {
                var cue = ActivityRules.CueFor(actId, tool, fixture, agent.Clip, agent.Stage, st.Profile.Seed ^ ++st.UtteranceSeq);
                if (cue is { } ac)
                {
                    if ((ac.OnEnterOnly || ac.OnExitOnly) && stageChanged)
                    {
                        PlayOneShotActivity(agent.Id, ac.Sound, pos, ac.GainDb + SoundRules.Db(SoundRules.ActivityGain(dist)));
                    }
                    else if (!ac.OnEnterOnly && !ac.OnExitOnly && st.NextActivityAt <= 0f && !IsAgentPlayingActivity(agent.Id))
                    {
                        activityCandidates.Add(new ActivityCandidate(agent.Id, ac.Sound, actKey, dist, own));
                        activityTriggers[agent.Id] = (ac, pos, dist, st);
                    }
                }
            }
        }

        // 6. Babies: cry & coo.
        foreach (var baby in snap.Infants)
        {
            if (!_infantNextAt.TryGetValue(baby.Id, out float next)) next = _rng.RandfRange(2f, 5f);
            next -= simDt;
            if (next <= 0f)
            {
                var reaction = ActivityRules.ReactionForInfant(baby.Crying, baby.Asleep);
                next = baby.Crying ? _rng.RandfRange(3.6f, 5.6f) : _rng.RandfRange(8.5f, 15.0f);
                if (reaction is { } br)
                {
                    Vector3 bPos = new((float)baby.X, 1.0f, (float)baby.Z);
                    if (baby.HeldBy != null && _personLookup.TryGetValue(baby.HeldBy, out var holder))
                        bPos = holder.HeadWorld - new Vector3(0, 0.35f, 0);
                    else if (baby.CotId != null && _objCache.TryGetValue(baby.CotId, out var cot))
                        bPos = new Vector3((float)cot.X, 0.9f + (float)cot.Story * 2.7f, (float)cot.Z);

                    float dist = bPos.DistanceTo(listener);
                    float gain = SoundRules.VoiceGain(dist);
                    if (gain > 0.01f && !IsAgentVocalizingOrPending(baby.Id))
                    {
                        var capBaby = baby;
                        var capPos = bPos;
                        ProposeVoice(
                            new VoiceCandidate(baby.Id, dist, IsControlled: false, IsSpeaking: false, IsReaction: true, IsBaby: true),
                            priority: gain + 0.3f,
                            isVip: false,
                            () => EnqueueBaby(capBaby, br, capPos, dist));
                    }
                }
            }
            _infantNextAt[baby.Id] = next;
        }

        // 7. Enforce simultaneous voice limit & deduplication; allow VIP (played person & partner) to preempt non-VIP slots!
        if (voiceCandidates.Count > 0)
        {
            int nonFadingActive = ActiveVoiceCount();
            int pending = _voiceWorker?.PendingCount ?? 0;
            int free = Math.Max(0, SoundRules.MaxSimultaneousVoices - (nonFadingActive + pending));

            // Count non-VIP active slots that a VIP candidate may preempt.
            int preemptableForVip = 0;
            foreach (var s in _voiceSlots)
                if (s.Active && !s.FadingOut && !s.IsVip) preemptableForVip++;

            bool hasVipCandidate = false;
            foreach (var kv in voiceJobsByAgent) if (kv.Value.IsVip) { hasVipCandidate = true; break; }

            int budget = Math.Min(SoundRules.MaxSimultaneousVoices, free + (hasVipCandidate ? preemptableForVip : 0));
            if (budget > 0)
            {
                var allowed = ActivityRules.SelectActiveVoices(voiceCandidates, budget);
                int regularLeft = free;
                for (int i = 0; i < allowed.Count; i++)
                {
                    if (!voiceJobsByAgent.TryGetValue(allowed[i], out var req)) continue;
                    if (regularLeft > 0)
                    {
                        regularLeft--;
                        req.Enqueue();
                    }
                    else if (req.IsVip && preemptableForVip > 0)
                    {
                        preemptableForVip--;
                        req.Enqueue();
                    }
                }
            }
        }

        // 8. Enforce simultaneous activity crowd cap (nearest + controlled first) with crowd mixing.
        if (activityCandidates.Count > 0)
        {
            int activeActs = ActiveActivityCount();
            int freeActs = Math.Max(0, SoundRules.MaxSimultaneousActivities - activeActs);
            if (freeActs > 0)
            {
                var allowedActs = ActivityRules.SelectActiveActivities(activityCandidates, freeActs);
                float crowdDuck = SoundRules.CrowdDuckDb(activeActs + allowedActs.Count);
                for (int i = 0; i < allowedActs.Count; i++)
                {
                    if (!activityTriggers.TryGetValue(allowedActs[i], out var info)) continue;
                    string actKey = CurrentActKeyFor(allowedActs[i]);
                    StartOngoingActivity(allowedActs[i], info.Cue.Sound, actKey, info.Pos, info.Cue.GainDb + SoundRules.Db(SoundRules.ActivityGain(info.Dist)) + crowdDuck);
                    float minWait = MathF.Max(info.Cue.MinEverySec, ActivityRules.ClipDurationSec(info.Cue.Sound) + 0.05f);
                    float maxWait = MathF.Max(minWait + 0.25f, info.Cue.MaxEverySec);
                    info.State.NextActivityAt = _rng.RandfRange(minWait, maxWait);
                }
            }
        }

        RecordProbe(probeT0, dt);
    }

    void RecordProbe(long probeT0, float dt)
    {
        if (!_probe) return;
        double syncMs = System.Diagnostics.Stopwatch.GetElapsedTime(probeT0).TotalMilliseconds;
        _probeFrameMs.Add(dt * 1000.0);
        _probeSyncMs.Add(syncMs);
        int activeV = ActiveVoiceCount();
        if (activeV > _probePeakVoices) _probePeakVoices = activeV;
        int talkingNow = 0;
        foreach (var p in _personLookup.Values) if (p.Talking) talkingNow++;
        if (talkingNow > _probeTalkingMax) _probeTalkingMax = talkingNow;
    }

    // ---- Voice slot & worker management ----------------------------------------------------------

    static bool IsAgentAsleep(in AgentSnapshot agent, Person? person) =>
        (person != null && person.Kind is PoseKind.Sleep or PoseKind.Lie) || agent.Clip is "sleep" or "nap";

    static bool IsAgentTalking(in AgentSnapshot agent, Person? person) =>
        person != null ? person.Talking : (agent.Attention == "talk" || agent.Action == "talk" || agent.Speaking);

    void FillVoiceSlotScratch()
    {
        for (int i = 0; i < _voiceSlots.Count && i < _voiceSlotScratch.Length; i++)
        {
            var s = _voiceSlots[i];
            _voiceSlotScratch[i] = new ActiveVoiceSlotInfo(s.Active, s.FadingOut, s.FadeGain, s.Priority, s.IsVip);
        }
    }

    void DrainReadyVoices(string? controlledId, Vector3 listener)
    {
        if (_voiceWorker == null) return;
        while (_voiceWorker.TryDequeueReady(out var ready))
        {
            if (IsAgentVocalizing(ready.Job.AgentId)) continue;

            // Validate against snapshot directly (NEVER skip when Person view is missing!) AND verify partner hasn't changed.
            bool isInfant = _presentInfants.Contains(ready.Job.AgentId);
            bool hasAgent = _agentLookup.TryGetValue(ready.Job.AgentId, out var agentSnap);
            _personLookup.TryGetValue(ready.Job.AgentId, out var person);

            Vector3 at = new(ready.Job.X, ready.Job.Y, ready.Job.Z);
            if (person != null) at = person.HeadWorld;
            else if (hasAgent) at = new Vector3((float)agentSnap.X, 1.55f + (float)agentSnap.Story * 2.7f, (float)agentSnap.Z);

            float dist = at.DistanceTo(listener);
            bool own = ready.Job.AgentId == controlledId;
            float gain = SoundRules.VoiceGain(dist, own);

            bool valid = isInfant
                ? gain > 0.01f
                : ActivityRules.IsVoiceStillValid(
                    presentInSnapshot: hasAgent,
                    asleep: hasAgent && IsAgentAsleep(agentSnap, person),
                    isReaction: ready.Job.IsReaction,
                    talkingNow: hasAgent && IsAgentTalking(agentSnap, person),
                    currentPartnerId: hasAgent ? agentSnap.PartnerId : null,
                    jobPartnerId: ready.Job.PartnerId,
                    voiceGain: gain);
            if (!valid) continue;

            // Claim empty slot, quietest fading slot, or preempt least-important non-VIP slot for VIP.
            FillVoiceSlotScratch();
            int slotIdx = ActivityRules.PickVoiceSlot(_voiceSlotScratch, ready.Job.Priority, ready.Job.IsVip);
            if (slotIdx < 0) continue;

            var slot = _voiceSlots[slotIdx];
            if (slot.Active) ClearVoiceSlot(slot);

            float db = SoundRules.Db(gain) + (ready.Job.IsReaction ? -3f : -2f) + (ready.Job.IsBackchannel ? ActivityRules.BackchannelDuckDb : 0f);
            StartVoiceSlot(slot, ready.Job, ready.Voice, at, db);
            if (_probe) _probeVoicesStarted++;
        }
    }

    void StepVoiceSlots(float dt, string? controlledId, Vector3 listener, bool fadeObsolete)
    {
        foreach (var slot in _voiceSlots)
        {
            if (!slot.Active) continue;
            slot.Elapsed += dt;

            if (!slot.Player.Playing || slot.Elapsed >= slot.Data!.DurationSec)
            {
                ClearVoiceSlot(slot);
                continue;
            }

            if (fadeObsolete && !slot.FadingOut)
            {
                bool isInfant = _presentInfants.Contains(slot.AgentId!);
                if (!isInfant)
                {
                    bool hasAgent = _agentLookup.TryGetValue(slot.AgentId!, out var agentSnap);
                    _personLookup.TryGetValue(slot.AgentId!, out var person);
                    Vector3 pos = person != null ? person.HeadWorld : (hasAgent ? new Vector3((float)agentSnap.X, 1.55f + (float)agentSnap.Story * 2.7f, (float)agentSnap.Z) : slot.Player.GlobalPosition);
                    float gain = SoundRules.VoiceGain(pos.DistanceTo(listener), slot.AgentId == controlledId);

                    if (!ActivityRules.IsVoiceStillValid(
                        presentInSnapshot: hasAgent,
                        asleep: hasAgent && IsAgentAsleep(agentSnap, person),
                        isReaction: slot.IsReaction,
                        talkingNow: hasAgent && IsAgentTalking(agentSnap, person),
                        currentPartnerId: hasAgent ? agentSnap.PartnerId : null,
                        jobPartnerId: slot.PartnerId,
                        voiceGain: gain))
                    {
                        slot.FadingOut = true;
                    }
                }
            }

            if (slot.FadingOut)
            {
                slot.FadeGain = MathF.Max(0f, slot.FadeGain - dt / FadeOutSec);
                if (slot.FadeGain <= 0.01f)
                {
                    ClearVoiceSlot(slot);
                    continue;
                }
                slot.Player.VolumeDb = slot.BaseDb + SoundRules.Db(slot.FadeGain);
            }
            else if (_personLookup.TryGetValue(slot.AgentId!, out var person))
            {
                slot.Player.GlobalPosition = person.HeadWorld;
                float gain = SoundRules.VoiceGain(person.HeadWorld.DistanceTo(listener), slot.AgentId == controlledId);
                slot.BaseDb = SoundRules.Db(gain) + (slot.IsReaction ? -3f : -2f) + (slot.IsBackchannel ? ActivityRules.BackchannelDuckDb : 0f);
                slot.Player.VolumeDb = slot.BaseDb;

                float t = slot.Player.GetPlaybackPosition();
                if (t <= 0f && slot.Elapsed > 0.04f) t = slot.Elapsed;
                var (loud, round, wide) = slot.Data!.SampleMouth(t);
                person.DriveMouth(loud, round, wide);
            }
        }
    }

    static void StartVoiceSlot(VoiceSlot slot, in VoiceJob job, SynthesizedVoice synth, Vector3 at, float db)
    {
        var wav = new AudioStreamWav
        {
            Format = AudioStreamWav.FormatEnum.Format16Bits,
            MixRate = synth.SampleRate,
            Stereo = false,
            Data = synth.Bytes,
        };
        slot.AgentId = job.AgentId;
        slot.PartnerId = job.PartnerId;
        slot.ConversationStamp = job.ConversationStamp;
        slot.Data = synth;
        slot.Elapsed = 0f;
        slot.BaseDb = db;
        slot.FadeGain = 1f;
        slot.Priority = job.Priority;
        slot.FadingOut = false;
        slot.IsReaction = job.IsReaction;
        slot.IsBackchannel = job.IsBackchannel;
        slot.IsVip = job.IsVip;
        slot.Player.Stream = wav;
        slot.Player.GlobalPosition = at;
        slot.Player.VolumeDb = db;
        slot.Player.PitchScale = 1.0f;
        slot.Player.Play();
    }

    static void ClearVoiceSlot(VoiceSlot slot)
    {
        if (slot.Player.Playing) slot.Player.Stop();
        slot.AgentId = null;
        slot.PartnerId = null;
        slot.ConversationStamp = -1;
        slot.Data = null;
        slot.Elapsed = 0f;
        slot.FadeGain = 1f;
        slot.Priority = 0f;
        slot.FadingOut = false;
        slot.IsVip = false;
    }

    void FadeAllVoices()
    {
        foreach (var s in _voiceSlots) if (s.Active) s.FadingOut = true;
    }

    // ---- Tracked activity slot management --------------------------------------------------------

    void StepActivitySlots(float dt, Vector3 listener, bool allowOngoing)
    {
        int activeCount = ActiveActivityCount();
        float crowdDuck = SoundRules.CrowdDuckDb(activeCount);

        void StepList(List<ActivitySlot> list)
        {
            foreach (var slot in list)
            {
                if (!slot.Active) continue;
                slot.Elapsed += dt;
                if (!slot.Player.Playing || slot.Elapsed >= slot.Duration + 0.15f)
                {
                    ClearActivitySlot(slot);
                    continue;
                }

                if (!slot.OneShot && allowOngoing && !slot.FadingOut && slot.AgentId != null)
                {
                    if (!_presentAgents.Contains(slot.AgentId)) slot.FadingOut = true;
                    else if (CurrentActKeyFor(slot.AgentId) != slot.ActKey) slot.FadingOut = true;
                    else if (_personLookup.TryGetValue(slot.AgentId, out var p))
                    {
                        if (p.Kind == PoseKind.Walk || SoundRules.ActivityGain(p.HeadWorld.DistanceTo(listener)) <= 0.01f)
                            slot.FadingOut = true;
                        else
                        {
                            slot.Player.GlobalPosition = p.HeadWorld;
                            slot.Player.VolumeDb = slot.BaseDb + crowdDuck;
                        }
                    }
                }

                if (slot.FadingOut)
                {
                    slot.FadeGain = MathF.Max(0f, slot.FadeGain - dt / FadeOutSec);
                    if (slot.FadeGain <= 0.01f)
                    {
                        ClearActivitySlot(slot);
                        continue;
                    }
                    slot.Player.VolumeDb = slot.BaseDb + crowdDuck + SoundRules.Db(slot.FadeGain);
                }
            }
        }
        StepList(_actSlots);
        StepList(_oneShotActSlots);
    }

    void StartOngoingActivity(string agentId, string sound, string actKey, Vector3 at, float db)
    {
        if (!_activities.TryGetValue(sound, out var stream) || stream is null) return;
        ActivitySlot? free = null;
        foreach (var s in _actSlots) if (!s.Active) { free = s; break; }
        if (free == null) return;
        free.AgentId = agentId;
        free.Sound = sound;
        free.ActKey = actKey;
        free.BaseDb = db;
        free.FadeGain = 1f;
        free.Elapsed = 0f;
        free.Duration = ActivityRules.ClipDurationSec(sound);
        free.FadingOut = false;
        free.Player.Stream = stream;
        free.Player.GlobalPosition = at;
        free.Player.VolumeDb = db;
        free.Player.PitchScale = _rng.RandfRange(0.96f, 1.04f);
        free.Player.Play();
        if (_probe) _probeActsStarted++;
    }

    void PlayOneShotActivity(string? agentId, string sound, Vector3 at, float db)
    {
        if (!IsInsideTree() || _oneShotActSlots.Count == 0) return;
        if (!_activities.TryGetValue(sound, out var stream) || stream is null) return;

        for (int i = 0; i < _oneShotActSlots.Count && i < _oneShotScratch.Length; i++)
        {
            var s = _oneShotActSlots[i];
            _oneShotScratch[i] = new ActiveOneShotInfo(s.Active, s.AgentId, s.Sound, s.BaseDb, s.Elapsed, s.Duration);
        }
        int idx = ActivityRules.PickOneShotSlot(_oneShotScratch, agentId, sound, db);
        if (idx < 0) return;

        var target = _oneShotActSlots[idx];
        target.AgentId = agentId;
        target.Sound = sound;
        target.ActKey = null;
        target.BaseDb = db;
        target.FadeGain = 1f;
        target.Elapsed = 0f;
        target.Duration = ActivityRules.ClipDurationSec(sound);
        target.FadingOut = false;
        target.Player.Stream = stream;
        target.Player.GlobalPosition = at;
        target.Player.VolumeDb = db;
        target.Player.PitchScale = _rng.RandfRange(0.95f, 1.05f);
        target.Player.Play();
    }

    static void ClearActivitySlot(ActivitySlot slot)
    {
        if (slot.Player.Playing) slot.Player.Stop();
        slot.AgentId = null;
        slot.Sound = null;
        slot.ActKey = null;
        slot.Elapsed = 0f;
        slot.FadeGain = 1f;
        slot.FadingOut = false;
    }

    void FadeAllActivities(bool includeOneShots)
    {
        foreach (var s in _actSlots) if (s.Active) s.FadingOut = true;
        if (includeOneShots) foreach (var s in _oneShotActSlots) if (s.Active) s.FadingOut = true;
    }

    string CurrentActKeyFor(string agentId)
    {
        if (!_agentLookup.TryGetValue(agentId, out var a)) return "";
        _personLookup.TryGetValue(agentId, out var p);
        string? actId = p?.Anim?.Acts.Act?.Id;
        string? fixture = a.ObjectId != null && _objCache.TryGetValue(a.ObjectId, out var obj) ? obj.Fixture : null;
        return $"{actId ?? ""}|{fixture ?? ""}|{a.Clip ?? ""}";
    }

    bool IsAgentPlayingActivity(string agentId)
    {
        foreach (var s in _actSlots) if (s.Active && !s.FadingOut && s.AgentId == agentId) return true;
        return false;
    }

    int ActiveActivityCount()
    {
        int n = 0;
        foreach (var s in _actSlots) if (s.Active && !s.FadingOut) n++;
        return n;
    }

    // ---- Helpers ---------------------------------------------------------------------------------

    void PruneDeparted()
    {
        _pruneBuf.Clear();
        foreach (var id in _agentState.Keys) if (!_presentAgents.Contains(id)) _pruneBuf.Add(id);
        foreach (var id in _pruneBuf)
        {
            _agentState.Remove(id);
            _voiceWorker?.PruneAgent(id);
        }
        _pruneBuf.Clear();
        foreach (var id in _infantNextAt.Keys) if (!_presentInfants.Contains(id)) _pruneBuf.Add(id);
        foreach (var id in _pruneBuf)
        {
            _infantNextAt.Remove(id);
            _voiceWorker?.PruneAgent(id);
        }
    }

    void AbsorbSkippedEvents(SimSnapshot snap)
    {
        foreach (var agent in snap.Agents)
        {
            var st = GetOrInitState(agent);
            if (agent.TalkStamp >= 0) st.LastTalkStamp = agent.TalkStamp;
            if (agent.ReactKind is { } rk) st.LastReact = (rk, agent.ReactStamp);
            if (agent.MemoryStamp > st.LastMemoryStamp) st.LastMemoryStamp = agent.MemoryStamp;
            st.PendingReaction = null;
            st.PendingReactionPartner = null;
            st.PendingReactionAt = -1f;
            st.LastStage = agent.Stage;
        }
        if (snap.DoorKnocks.Count > 0) _lastKnockStamp = Math.Max(_lastKnockStamp, snap.DoorKnocks[^1].Stamp);
    }

    AgentAudioState GetOrInitState(in AgentSnapshot agent)
    {
        if (!_agentState.TryGetValue(agent.Id, out var st))
            _agentState[agent.Id] = st = new AgentAudioState { AmbientReactionAt = _rng.RandfRange(4f, 12f) };

        string key = VoiceIdentity.KeyOf(
            agent.LifeStage, agent.Appearance.Frame,
            agent.Appearance.Height, agent.Appearance.Weight, agent.Appearance.Muscle,
            agent.Appearance.Chest, agent.Appearance.Shoulders);
        if (st.ProfileKey != key)
        {
            st.ProfileKey = key;
            st.Profile = VoiceIdentity.For(
                agent.Id, agent.LifeStage, agent.Appearance.Frame,
                agent.Appearance.Height, agent.Appearance.Weight, agent.Appearance.Muscle,
                agent.Appearance.Chest, agent.Appearance.Shoulders);
        }
        return st;
    }

    bool IsAgentVocalizing(string agentId)
    {
        foreach (var s in _voiceSlots) if (s.Active && !s.FadingOut && s.AgentId == agentId) return true;
        return false;
    }

    bool IsAgentVocalizingOrPending(string agentId) =>
        IsAgentVocalizing(agentId) || (_voiceWorker?.IsAgentBusy(agentId) ?? false);

    bool IsPartnerHoldingFloor(string partnerId, out float remaining)
    {
        foreach (var s in _voiceSlots)
        {
            if (s.Active && !s.FadingOut && s.AgentId == partnerId && !s.IsBackchannel)
            {
                remaining = s.Remaining;
                return true;
            }
        }
        if (_voiceWorker?.IsAgentBusy(partnerId) == true)
        {
            remaining = 1.2f;
            return true;
        }
        remaining = 0f;
        return false;
    }

    int ActiveVoiceCount()
    {
        int n = 0;
        foreach (var s in _voiceSlots) if (s.Active && !s.FadingOut) n++;
        return n;
    }

    void EnqueueUtterance(in AgentSnapshot agent, AgentAudioState st, Vector3 at, float dist, bool own, bool isVip, bool shortBackchannel)
    {
        if (_voiceWorker == null) return;
        uint seed = st.Profile.Seed ^ (++st.UtteranceSeq * 2654435761u) ^ (uint)(Math.Max(0, agent.TalkStamp) * 31);
        var prosody = SpeechLanguage.ClassifyProsody(agent.TalkTopic, agent.TalkTone, agent.Emotion, agent.EmotionStrength, agent.TalkReaction, agent.TalkSpeaker, seed);
        var plan = SpeechLanguage.Plan(prosody, seed, shortBackchannel);
        float gain = SoundRules.VoiceGain(dist, own);
        float pri = gain + (own ? 2.5f : isVip ? 1.8f : 0.6f);
        if (_voiceWorker.TryEnqueue(
            agent.Id, st.Profile, plan, reaction: null, seed,
            at.X, at.Y, at.Z, SoundRules.Db(gain) - 2f,
            isReaction: false, isBackchannel: shortBackchannel, partnerId: agent.PartnerId,
            priority: pri, isVip: isVip, conversationStamp: agent.TalkStamp))
        {
            // Advance retry timer strictly on admission so rejected phrases retry immediately!
            st.NextSpeakAt = _rng.RandfRange(2.8f, 4.2f);
        }
    }

    void EnqueueReaction(string agentId, AgentAudioState st, VoiceReactionKind kind, Vector3 at, float dist, bool own, bool isVip, bool isBackchannel, string? partnerId)
    {
        if (_voiceWorker == null) return;
        uint seed = st.Profile.Seed ^ (++st.UtteranceSeq * 1597334677u);
        float gain = SoundRules.VoiceGain(dist, own);
        float pri = gain + (own ? 1.6f : isVip ? 1.2f : 0.35f);
        if (_voiceWorker.TryEnqueue(
            agentId, st.Profile, plan: null, reaction: kind, seed,
            at.X, at.Y, at.Z, SoundRules.Db(gain) - 3f + (isBackchannel ? ActivityRules.BackchannelDuckDb : 0f),
            isReaction: true, isBackchannel: isBackchannel, partnerId: partnerId,
            priority: pri, isVip: isVip, conversationStamp: -1))
        {
            st.ReactionCooldown = _rng.RandfRange(3.2f, 5.5f);
        }
    }

    void EnqueueBaby(in InfantSnapshot baby, VoiceReactionKind kind, Vector3 at, float dist)
    {
        if (_voiceWorker == null) return;
        var profile = VoiceIdentity.For(baby.Id, "infant", "feminine");
        uint seed = profile.Seed ^ (uint)(_simClock * 13);
        float gain = SoundRules.VoiceGain(dist);
        _voiceWorker.TryEnqueue(
            baby.Id, profile, plan: null, reaction: kind, seed,
            at.X, at.Y, at.Z, SoundRules.Db(gain) - 3f,
            isReaction: true, isBackchannel: false, partnerId: null,
            priority: gain + 0.3f, isVip: false, conversationStamp: -1);
    }

    /// <summary>Play one of the 30 spatial activity sounds at <paramref name="at"/>.</summary>
    public void PlayActivity(string name, Vector3 at, float db = -5f) => PlayOneShotActivity(null, name, at, db);

    /// <summary>Play a warm wooden door knock at <paramref name="at"/>.</summary>
    public void Knock(Vector3 at, string? agentId = null)
    {
        float gain = SoundRules.ActivityGain(at.DistanceTo(Listener));
        if (gain > 0.01f) PlayOneShotActivity(agentId, "act-knock", at, SoundRules.Db(gain) - 4f);
    }

    void Level(string bed, float gain, float dt, float rate = 0.6f)
    {
        if (!_beds.TryGetValue(bed, out var p)) return;
        float want = SoundRules.Db(gain * _fadeIn);
        float now = p.VolumeDb;
        p.VolumeDb = now + (want - now) * MathF.Min(1, dt * rate * 4);
        bool audible = p.VolumeDb > -60;
        if (audible && !p.Playing)
        {
            if (MusicBedNames.Contains(bed))
            {
                double len = p.Stream != null ? p.Stream.GetLength() : 0.0;
                p.PitchScale = 1.0f;
                p.Play(SoundRules.SharedMusicOffset(_musicClock, len));
            }
            else
            {
                p.Play((float)_rng.RandfRange(0, 8));
            }
        }
        else if (!audible && p.Playing && want <= -79)
        {
            p.Stop();
            p.PitchScale = 1.0f;
        }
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
        if (!_pops.TryGetValue(kind, out var stream) || stream is null) return;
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

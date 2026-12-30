using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Godot;
using Hearth.Anim;
using Hearth.Core.Sim;
using Hearth.People;
using Hearth.Play;

namespace Hearth.Audio;

/// <summary>
/// Hearth's sound: ambient beds (birds by day, crickets by night, the wind, the rain, a room's hush
/// indoors with the street muffled through the walls), footsteps by surface, doors, interface clicks,
/// a 3-voice formant speech &amp; reaction chorus driven by conversations/moods/acts with live mouth
/// loudness sync, 30 spatial activity sounds, and an 8-layer dynamic day-and-mood score (morning,
/// evening, night, trouble, tenderness). Every sound is synthesized by our own code: <see cref="VoiceSynth"/>
/// at runtime and <c>tools/make-audio.py</c> into <c>res://audio</c>.
/// </summary>
public partial class Soundscape : Node
{
    public const string Music = "Music", Ambience = "Ambience", Outside = "Outside", Voice = "Voice", Activity = "Activity", Effects = "Effects", Interface = "Interface";
    public const string SettingsPath = "user://sound.json";

    /// <summary>The live settings; <see cref="Apply"/> after changing them (the Picture panel does).</summary>
    public static SoundSettings Settings { get; private set; } = Load();
    /// <summary>The one soundscape in the scene, for the HUD's clicks (null when there is none).</summary>
    public static Soundscape? Current { get; private set; }

    readonly Dictionary<string, AudioStreamPlayer> _beds = new();
    readonly Dictionary<string, AudioStream[]> _steps = new();
    readonly Dictionary<string, AudioStream?> _activities = new();
    readonly List<AudioStreamPlayer3D> _pool = new();
    readonly List<AudioStreamPlayer3D> _actPool = new();
    int _next, _actNext;
    AudioStream? _doorOpen, _doorClose, _click, _notice;
    AudioStreamPlayer? _ui, _chime;
    AudioEffectLowPassFilter? _muffle;
    readonly RandomNumberGenerator _rng = new();
    float _fadeIn;
    double _clock;
    float _troubleSmooth, _tenderSmooth;
    bool _hasLayeredMusic;
    /// <summary>Where the listener is (the camera's focus), for distances.</summary>
    public Vector3 Listener;

    // ---- Voice chorus (capped at SoundRules.MaxSimultaneousVoices) -------------------------------

    sealed class VoiceSlot
    {
        public required AudioStreamPlayer3D Player;
        public string? AgentId;
        public SynthesizedVoice? Data;
        public float Elapsed;
        public bool IsReaction;
    }

    sealed class AgentAudioState
    {
        public VoiceProfile Profile;
        public string StageKey = "";
        public double LastTalkStamp = -1;
        public (string? Kind, double At) LastReact = (null, -1);
        public double LastMemoryStamp = -1;
        public bool WasSpeaking;
        public float NextSpeakAt;
        public float PendingReactionAt = -1f;
        public VoiceReactionKind? PendingReaction;
        public float ReactionCooldown;
        public float AmbientReactionAt = 6f;
        public string? LastStage;
        public string? LastActId;
        public string? LastActFace;
        public float NextActivityAt = 1.2f;
        public uint UtteranceSeq;
    }

    readonly List<VoiceSlot> _voiceSlots = new();
    readonly Dictionary<string, AgentAudioState> _agentState = new();
    readonly Dictionary<string, float> _infantNextAt = new();
    readonly Dictionary<string, ObjectSnapshot> _objCache = new();
    readonly Dictionary<string, Person> _personLookup = new();
    long _objFrame = -1;

    public override void _Ready()
    {
        Current = this;
        ProcessMode = ProcessModeEnum.Always;
        Buses();
        foreach (var bed in new[] { "birds", "crickets", "wind", "rain" }) Bed(bed, Outside);
        Bed("room", Ambience);

        // Load layered day & mood music tracks; fall back to legacy music-day / music-night if missing.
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
        for (int i = 0; i < 10; i++)
        {
            var p = new AudioStreamPlayer3D { Name = $"Act{i}", Bus = Activity, UnitSize = 3.5f, MaxDistance = 20, AttenuationModel = AudioStreamPlayer3D.AttenuationModelEnum.InverseDistance };
            AddChild(p);
            _actPool.Add(p);
        }
        for (int i = 0; i < SoundRules.MaxSimultaneousVoices; i++)
        {
            var p = new AudioStreamPlayer3D { Name = $"Voice{i}", Bus = Voice, UnitSize = 3.5f, MaxDistance = 20, AttenuationModel = AudioStreamPlayer3D.AttenuationModelEnum.InverseDistance };
            AddChild(p);
            _voiceSlots.Add(new VoiceSlot { Player = p });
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

    /// <summary>
    /// The moment to sound: the hour, the weather by its sim name, the wind (m/s), how far inside a closed
    /// house the listener is (0..1), where they are, and optional mood overlays (<paramref name="trouble"/>,
    /// <paramref name="tenderness"/>, 0..1 each).
    /// </summary>
    public void Listen(float hour, string weather, float wind, float indoors, Vector3 listener, float dt, float trouble = 0f, float tenderness = 0f)
    {
        Listener = listener;
        _clock += Math.Max(0, dt);
        // Everything fades up over the first seconds instead of starting at full.
        _fadeIn = MathF.Min(1, _fadeIn + dt / 3f);
        var mix = SoundRules.Mix(hour, SoundRules.RainOf(weather), wind, indoors);
        Level("birds", mix.Birds, dt);
        Level("crickets", mix.Crickets * 0.8f, dt);
        Level("wind", mix.Wind * 0.7f, dt);
        Level("rain", mix.Rain * 0.85f, dt);
        Level("room", mix.Room * 0.5f, dt);

        // Smooth mood overlays slowly (5-7 s time constant) so music glides without sudden jumps.
        float moodEase = MathF.Min(1f, dt * 0.18f);
        _troubleSmooth += (Math.Clamp(trouble, 0f, 1f) - _troubleSmooth) * moodEase;
        _tenderSmooth += (Math.Clamp(tenderness, 0f, 1f) - _tenderSmooth) * moodEase;

        if (_hasLayeredMusic)
        {
            var m = SoundRules.MusicLayers(hour, _troubleSmooth, _tenderSmooth, _clock);
            Level("music-morning-bed", m.MorningBed * 0.72f, dt, 0.16f);
            Level("music-morning-melody", m.MorningMelody * 0.68f, dt, 0.14f);
            Level("music-evening-bed", m.EveningBed * 0.72f, dt, 0.16f);
            Level("music-evening-melody", m.EveningMelody * 0.68f, dt, 0.14f);
            Level("music-night-bed", m.NightBed * 0.72f, dt, 0.16f);
            Level("music-night-melody", m.NightMelody * 0.68f, dt, 0.14f);
            Level("music-trouble", m.Trouble * 0.68f, dt, 0.18f);
            Level("music-tenderness", m.Tenderness * 0.70f, dt, 0.16f);
        }
        else
        {
            Level("music-day", mix.MusicDay * 0.8f, dt, 0.25f);
            Level("music-night", mix.MusicNight * 0.8f, dt, 0.25f);
        }

        if (_muffle is not null) _muffle.CutoffHz += (mix.MuffleHz - _muffle.CutoffHz) * MathF.Min(1, dt * 3);
    }

    /// <summary>
    /// Synchronize voices, voice reactions, babies, activity sounds, and live mouth loudness with the
    /// current simulation snapshot and drawn figures.
    /// </summary>
    public void Sync(SimSnapshot snap, PeopleView people, string? controlledId, Vector3 listener, float dt)
    {
        if (dt <= 0f || !IsInsideTree()) return;
        Listener = listener;

        // Cache objects by id once per snapshot frame.
        if (snap.Frame != _objFrame)
        {
            _objFrame = snap.Frame;
            _objCache.Clear();
            foreach (var obj in snap.Objects) _objCache[obj.Id] = obj;
        }

        _personLookup.Clear();
        foreach (var (id, p) in people.People()) _personLookup[id] = p;

        // 1. Advance active voice slots & drive each speaking/reacting person's mouth from actual audio loudness!
        foreach (var slot in _voiceSlots)
        {
            if (slot.AgentId == null || slot.Data == null) continue;
            slot.Elapsed += dt;
            if (!slot.Player.Playing || slot.Elapsed >= slot.Data.DurationSec)
            {
                slot.AgentId = null;
                slot.Data = null;
                continue;
            }
            if (_personLookup.TryGetValue(slot.AgentId, out var person))
            {
                slot.Player.GlobalPosition = person.HeadWorld;
                float t = slot.Player.GetPlaybackPosition();
                if (t <= 0f && slot.Elapsed > 0.04f) t = slot.Elapsed;
                var (loud, round, wide) = slot.Data.SampleMouth(t);
                person.DriveMouth(loud, round, wide);
            }
        }

        // 2. Gather voice & activity cues from every resident in the snapshot.
        var voiceRequests = new List<(VoiceCandidate Candidate, System.Action Trigger)>();

        foreach (var agent in snap.Agents)
        {
            var st = GetOrInitState(agent);
            st.ReactionCooldown = MathF.Max(0f, st.ReactionCooldown - dt);
            st.NextSpeakAt = MathF.Max(0f, st.NextSpeakAt - dt);
            st.NextActivityAt = MathF.Max(0f, st.NextActivityAt - dt);
            st.AmbientReactionAt = MathF.Max(0f, st.AmbientReactionAt - dt);

            _personLookup.TryGetValue(agent.Id, out var person);
            var pos = person != null ? person.HeadWorld : new Vector3((float)agent.X, 1.55f + (float)agent.Story * 2.7f, (float)agent.Z);
            float dist = pos.DistanceTo(listener);
            bool own = agent.Id == controlledId;
            bool audible = SoundRules.VoiceGain(dist, own) > 0.01f;

            // ---- A. Conversation speech & listener reactions ----
            bool talking = person != null ? person.Talking : (agent.Attention == "talk" || agent.Action == "talk" || agent.Speaking);
            bool speaking = person != null ? person.Speaking : (talking && (agent.TalkTopic != null ? agent.TalkSpeaker : Turns.Speaks(agent.Id, agent.PartnerId ?? "", _clock)));

            if (agent.TalkStamp >= 0 && agent.TalkStamp != st.LastTalkStamp)
            {
                bool fresh = st.LastTalkStamp >= 0;
                st.LastTalkStamp = agent.TalkStamp;
                if (fresh && audible && person?.Kind is not (PoseKind.Sleep or PoseKind.Lie))
                {
                    if (agent.TalkSpeaker)
                    {
                        var capturedAgent = agent;
                        var capturedSt = st;
                        var capturedPos = pos;
                        voiceRequests.Add((
                            new VoiceCandidate(agent.Id, dist, own, IsSpeaking: true, IsReaction: false, IsBaby: false),
                            () => PlayUtterance(capturedAgent, capturedSt, capturedPos, dist, own, shortBackchannel: false)));
                    }
                    else if (!string.IsNullOrEmpty(agent.TalkReaction))
                    {
                        // Listeners respond naturally 0.55 - 1.15 s after the speaker starts (never interrupting on frame 0).
                        var react = ActivityRules.ReactionForTalk(agent.TalkTopic, agent.TalkReaction, agent.Emotion, st.Profile.Seed ^ ++st.UtteranceSeq);
                        if (react is { } rk)
                        {
                            st.PendingReaction = rk;
                            st.PendingReactionAt = _rng.RandfRange(0.55f, 1.15f);
                        }
                        else if (agent.TalkReaction is "lands" or "offends" or "awkward")
                        {
                            st.NextSpeakAt = _rng.RandfRange(0.85f, 1.45f);
                        }
                    }
                }
            }
            else if (talking && speaking && (!st.WasSpeaking || st.NextSpeakAt <= 0f) && audible && !IsAgentVocalizing(agent.Id))
            {
                // Non-Live or sustained turn-taking talk (two people alternate via Turns.Speaks).
                if (person?.Kind is not (PoseKind.Sleep or PoseKind.Lie))
                {
                    st.NextSpeakAt = _rng.RandfRange(2.4f, 3.8f);
                    var capturedAgent = agent;
                    var capturedSt = st;
                    var capturedPos = pos;
                    voiceRequests.Add((
                        new VoiceCandidate(agent.Id, dist, own, IsSpeaking: true, IsReaction: false, IsBaby: false),
                        () => PlayUtterance(capturedAgent, capturedSt, capturedPos, dist, own, shortBackchannel: false)));
                }
            }
            st.WasSpeaking = talking && speaking;

            // ---- B. Pending listener reactions, sight reactions, memory reactions, act/emotion reactions ----
            if (st.PendingReactionAt > 0f)
            {
                st.PendingReactionAt -= dt;
                if (st.PendingReactionAt <= 0f && st.PendingReaction is { } pr && audible && !IsAgentVocalizing(agent.Id))
                {
                    st.PendingReaction = null;
                    var capturedAgent = agent;
                    var capturedSt = st;
                    var capturedPos = pos;
                    voiceRequests.Add((
                        new VoiceCandidate(agent.Id, dist, own, IsSpeaking: false, IsReaction: true, IsBaby: false),
                        () => PlayReaction(capturedAgent.Id, capturedSt, pr, capturedPos, dist, own)));
                }
            }

            if (agent.ReactKind is { } rKind && st.LastReact != (rKind, agent.ReactStamp))
            {
                bool fresh = st.LastReact.At >= 0;
                st.LastReact = (rKind, agent.ReactStamp);
                if (fresh && audible && st.ReactionCooldown <= 0f && ActivityRules.ReactionForSight(rKind) is { } sr)
                {
                    var capturedId = agent.Id;
                    var capturedSt = st;
                    var capturedPos = pos;
                    voiceRequests.Add((
                        new VoiceCandidate(agent.Id, dist, own, IsSpeaking: false, IsReaction: true, IsBaby: false),
                        () => PlayReaction(capturedId, capturedSt, sr, capturedPos, dist, own)));
                }
            }

            if (agent.MemoryStamp > st.LastMemoryStamp)
            {
                bool fresh = st.LastMemoryStamp >= 0;
                st.LastMemoryStamp = agent.MemoryStamp;
                if (fresh && audible && st.ReactionCooldown <= 0f && ActivityRules.ReactionForMemory(agent.MemorySlant, agent.Emotion) is { } mr)
                {
                    var capturedId = agent.Id;
                    var capturedSt = st;
                    var capturedPos = pos;
                    voiceRequests.Add((
                        new VoiceCandidate(agent.Id, dist, own, IsSpeaking: false, IsReaction: true, IsBaby: false),
                        () => PlayReaction(capturedId, capturedSt, mr, capturedPos, dist, own)));
                }
            }

            // Ongoing act / aside / strong emotion voice reactions (yawn, sigh, sob, hum, grumble, laugh).
            string? actId = person?.Anim?.Acts.Act?.Id;
            string? actFace = person?.Anim?.Acts.Face;
            if (audible && !talking && person?.Kind is not (PoseKind.Sleep or PoseKind.Lie))
            {
                bool faceChanged = !string.IsNullOrEmpty(actFace) && actFace != st.LastActFace;
                st.LastActFace = actFace;
                if ((faceChanged || st.AmbientReactionAt <= 0f) && st.ReactionCooldown <= 0f && !IsAgentVocalizing(agent.Id))
                {
                    var emoReact = ActivityRules.ReactionForActAndEmotion(actId, actFace, agent.Emotion, agent.EmotionStrength, st.Profile.Seed ^ ++st.UtteranceSeq);
                    if (emoReact is { } er)
                    {
                        st.AmbientReactionAt = _rng.RandfRange(7.5f, 15.0f);
                        var capturedId = agent.Id;
                        var capturedSt = st;
                        var capturedPos = pos;
                        voiceRequests.Add((
                            new VoiceCandidate(agent.Id, dist, own, IsSpeaking: false, IsReaction: true, IsBaby: false),
                            () => PlayReaction(capturedId, capturedSt, er, capturedPos, dist, own)));
                    }
                    else if (st.AmbientReactionAt <= 0f)
                    {
                        st.AmbientReactionAt = _rng.RandfRange(6.0f, 11.0f);
                    }
                }
            }

            // ---- C. Activity sounds (30 activities tied to acts, fixtures, tools, enter/exit stages) ----
            if (SoundRules.ActivityGain(dist) > 0.01f && person?.Kind != PoseKind.Walk)
            {
                string? fixture = agent.ObjectId != null && _objCache.TryGetValue(agent.ObjectId, out var obj) ? obj.Fixture : null;
                string? tool = person?.Anim?.Acts.With is { Length: > 0 } w ? w[0] : null;
                bool stageChanged = agent.Stage != st.LastStage || actId != st.LastActId;
                st.LastStage = agent.Stage;
                st.LastActId = actId;

                var cue = ActivityRules.CueFor(actId, tool, fixture, agent.Clip, agent.Stage, st.Profile.Seed ^ ++st.UtteranceSeq);
                if (cue is { } ac)
                {
                    if ((ac.OnEnterOnly || ac.OnExitOnly) && stageChanged)
                    {
                        PlayActivity(ac.Sound, pos, ac.GainDb + SoundRules.Db(SoundRules.ActivityGain(dist)));
                        st.NextActivityAt = _rng.RandfRange(ac.MinEverySec, ac.MaxEverySec);
                    }
                    else if (!ac.OnEnterOnly && !ac.OnExitOnly && st.NextActivityAt <= 0f)
                    {
                        PlayActivity(ac.Sound, pos, ac.GainDb + SoundRules.Db(SoundRules.ActivityGain(dist)));
                        st.NextActivityAt = _rng.RandfRange(ac.MinEverySec, ac.MaxEverySec);
                    }
                }
            }
        }

        // 3. Babies: cry and coo from cot or holder's arms.
        foreach (var baby in snap.Infants)
        {
            if (!_infantNextAt.TryGetValue(baby.Id, out float next)) next = _rng.RandfRange(2f, 5f);
            next -= dt;
            if (next <= 0f)
            {
                var reaction = ActivityRules.ReactionForInfant(baby.Crying, baby.Asleep);
                next = baby.Crying ? _rng.RandfRange(3.2f, 5.2f) : _rng.RandfRange(8.0f, 15.0f);
                if (reaction is { } br)
                {
                    Vector3 bPos = new((float)baby.X, 1.0f, (float)baby.Z);
                    if (baby.HeldBy != null && _personLookup.TryGetValue(baby.HeldBy, out var holder))
                        bPos = holder.HeadWorld - new Vector3(0, 0.35f, 0);
                    else if (baby.CotId != null && _objCache.TryGetValue(baby.CotId, out var cot))
                        bPos = new Vector3((float)cot.X, 0.9f + (float)cot.Story * 2.7f, (float)cot.Z);

                    float dist = bPos.DistanceTo(listener);
                    if (SoundRules.VoiceGain(dist) > 0.01f && !IsAgentVocalizing(baby.Id))
                    {
                        var capturedBaby = baby;
                        var capturedPos = bPos;
                        voiceRequests.Add((
                            new VoiceCandidate(baby.Id, dist, IsControlled: false, IsSpeaking: false, IsReaction: true, IsBaby: true),
                            () => PlayBaby(capturedBaby, br, capturedPos, dist)));
                    }
                }
            }
            _infantNextAt[baby.Id] = next;
        }

        // 4. Enforce simultaneous voice limit across all new requests and active slots.
        if (voiceRequests.Count > 0)
        {
            int activeCount = 0;
            foreach (var s in _voiceSlots) if (s.AgentId != null) activeCount++;
            int free = Math.Max(0, SoundRules.MaxSimultaneousVoices - activeCount);
            if (free > 0)
            {
                var candidates = new List<VoiceCandidate>(voiceRequests.Count);
                foreach (var r in voiceRequests) candidates.Add(r.Candidate);
                var allowed = new HashSet<string>(ActivityRules.SelectActiveVoices(candidates, free));
                foreach (var r in voiceRequests)
                    if (allowed.Contains(r.Candidate.AgentId)) r.Trigger();
            }
        }
    }

    AgentAudioState GetOrInitState(in AgentSnapshot agent)
    {
        if (!_agentState.TryGetValue(agent.Id, out var st))
            _agentState[agent.Id] = st = new AgentAudioState { AmbientReactionAt = _rng.RandfRange(4f, 12f) };

        string key = $"{agent.LifeStage}|{agent.Appearance.Frame}";
        if (st.StageKey != key)
        {
            st.StageKey = key;
            st.Profile = VoiceIdentity.For(
                agent.Id, agent.LifeStage, agent.Appearance.Frame,
                agent.Appearance.Height, agent.Appearance.Weight, agent.Appearance.Muscle,
                agent.Appearance.Chest, agent.Appearance.Shoulders);
        }
        return st;
    }

    bool IsAgentVocalizing(string agentId)
    {
        foreach (var s in _voiceSlots) if (s.AgentId == agentId) return true;
        return false;
    }

    VoiceSlot? FreeVoiceSlot()
    {
        foreach (var s in _voiceSlots) if (s.AgentId == null) return s;
        return null;
    }

    void PlayUtterance(in AgentSnapshot agent, AgentAudioState st, Vector3 at, float dist, bool own, bool shortBackchannel)
    {
        var slot = FreeVoiceSlot();
        if (slot == null) return;
        uint seed = st.Profile.Seed ^ (++st.UtteranceSeq * 2654435761u) ^ (uint)(Math.Max(0, agent.TalkStamp) * 31);
        var prosody = SpeechLanguage.ClassifyProsody(agent.TalkTopic, agent.TalkTone, agent.Emotion, agent.EmotionStrength, agent.TalkReaction, agent.TalkSpeaker, seed);
        var plan = SpeechLanguage.Plan(prosody, seed, shortBackchannel);
        var synth = VoiceSynth.Speak(st.Profile, plan);
        StartVoiceSlot(slot, agent.Id, synth, at, SoundRules.Db(SoundRules.VoiceGain(dist, own)) - 2f, isReaction: false);
    }

    void PlayReaction(string agentId, AgentAudioState st, VoiceReactionKind kind, Vector3 at, float dist, bool own)
    {
        var slot = FreeVoiceSlot();
        if (slot == null) return;
        st.ReactionCooldown = _rng.RandfRange(3.2f, 5.5f);
        uint seed = st.Profile.Seed ^ (++st.UtteranceSeq * 1597334677u);
        var synth = VoiceSynth.Reaction(st.Profile, kind, seed);
        StartVoiceSlot(slot, agentId, synth, at, SoundRules.Db(SoundRules.VoiceGain(dist, own)) - 3f, isReaction: true);
    }

    void PlayBaby(in InfantSnapshot baby, VoiceReactionKind kind, Vector3 at, float dist)
    {
        var slot = FreeVoiceSlot();
        if (slot == null) return;
        var profile = VoiceIdentity.For(baby.Id, "infant", "feminine");
        uint seed = profile.Seed ^ (uint)(_clock * 13);
        var synth = VoiceSynth.Reaction(profile, kind, seed);
        StartVoiceSlot(slot, baby.Id, synth, at, SoundRules.Db(SoundRules.VoiceGain(dist)) - 3f, isReaction: true);
    }

    static void StartVoiceSlot(VoiceSlot slot, string agentId, SynthesizedVoice synth, Vector3 at, float db, bool isReaction)
    {
        var wav = new AudioStreamWav
        {
            Format = AudioStreamWav.FormatEnum.Format16Bits,
            MixRate = synth.SampleRate,
            Stereo = false,
            Data = MemoryMarshal.AsBytes(synth.Pcm16.AsSpan()).ToArray(),
        };
        slot.AgentId = agentId;
        slot.Data = synth;
        slot.Elapsed = 0f;
        slot.IsReaction = isReaction;
        slot.Player.Stream = wav;
        slot.Player.GlobalPosition = at;
        slot.Player.VolumeDb = db;
        slot.Player.PitchScale = 1.0f;
        slot.Player.Play();
    }

    /// <summary>Play one of the 30 spatial activity sounds at <paramref name="at"/>.</summary>
    public void PlayActivity(string name, Vector3 at, float db = -5f)
    {
        if (!IsInsideTree() || _actPool.Count == 0) return;
        if (!_activities.TryGetValue(name, out var stream) || stream is null) return;
        var p = _actPool[_actNext];
        _actNext = (_actNext + 1) % _actPool.Count;
        p.Stream = stream;
        p.GlobalPosition = at;
        p.VolumeDb = db;
        p.PitchScale = _rng.RandfRange(0.95f, 1.05f);
        p.Play();
    }

    /// <summary>Play a warm wooden door knock at <paramref name="at"/>.</summary>
    public void Knock(Vector3 at)
    {
        float gain = SoundRules.ActivityGain(at.DistanceTo(Listener));
        if (gain > 0.01f) PlayActivity("act-knock", at, SoundRules.Db(gain) - 4f);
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

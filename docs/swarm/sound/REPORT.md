# Hearth Swarm — `sound` Stream Report

> **Important:** **No person has heard any of this audio.** Agents cannot listen. Every audio file and synthesizer output was evaluated numerically and visually via integrated LUFS (ITU-R BS.1770-4), RMS dBFS, 4× oversampled true peaks, clipping counts, LPC vowel formant extraction against Hillenbrand et al. (1995), YIN F0 pitch-contour tracking, seamless loop-seam analysis, and spectrogram inspection.

---

## 10 Files the Owner Should Listen to First

All 91 `.ogg` files live in `game/audio/`. Listen to these 10 first to judge every pillar (spoken language, prosody, turn-taking, voice reactions, infant audio, physical activity Foley, and the layered day/mood score):

| # | File | Duration | LUFS | True Peak | What to listen for |
|---:|---|---:|---:|---:|---|
| 1 | `game/audio/voice-duet-turns.ogg` | 4.65 s | -16.99 | -5.66 dBTP | Two distinct voices (feminine question → gap → masculine warm reply → feminine cheerful reply) taking turns in Hearthish. Judge warmth vs. robotic/siren artifacts. |
| 2 | `game/audio/voice-question-fem.ogg` | 1.31 s | -18.33 | -7.99 dBTP | Feminine adult question with rising terminal pitch contour (`213 → 290 Hz`, `+272.7 Hz/s` tail slope) and consonants. |
| 3 | `game/audio/voice-angry-masc.ogg` | 0.70 s | -17.61 | -4.80 dBTP | Short, loud, clipped masculine angry utterance with crisp stop onsets and elevated tense pitch (`140.2 Hz` mean). |
| 4 | `game/audio/voice-sad-fem.ogg` | 1.51 s | -24.92 | -13.88 dBTP | Slower, softer, breathy feminine sad utterance with clear falling declination (`210 → 155 Hz`, `-108.4 Hz/s`). |
| 5 | `game/audio/react-laugh-fem.ogg` | 1.30 s | -17.32 | -6.56 dBTP | Rhythmic voiced laugh with aspirative `"ha-ha-ha"` onsets and natural descending pitch arc. |
| 6 | `game/audio/react-baby-cry.ogg` | 2.78 s | -14.84 | -7.45 dBTP | Infant vocal tract (`F0 ~ 420 Hz`, `1.72×` formant scaling) arched cry wails separated by quick catch-breaths. |
| 7 | `game/audio/act-guitar.ogg` | 4.20 s | -17.66 | -7.48 dBTP | Karplus-Strong plucked acoustic guitar fingerpicked arpeggio with wooden body resonance. |
| 8 | `game/audio/act-toilet.ogg` | 4.00 s | -22.54 | -8.52 dBTP | Multi-stage toilet flush: lever click → bowl water rush → descending vortex → quiet tank refill hiss. |
| 9 | `game/audio/music-morning-melody.ogg` | 83.20 s | -25.90 | -10.72 dBTP | Sparse sunlit wooden flute & felt piano morning melody layer (pairs with 67.2 s `music-morning-bed.ogg` for a 29.1-minute non-repeating cycle). |
| 10 | `game/audio/music-trouble.ogg` | 65.46 s | -24.44 | -12.10 dBTP | Restrained dark D-minor bowed cello & muted piano overlay that swells smoothly during fights, breakups, crying, or storms. |

---

## What a Player Will Notice

1. **Invented spoken language ("Hearthish") with real prosody and lifelong voice identity**
   - Every resident gets a deterministic, lifelong `VoiceProfile` (`game/src/Audio/VoiceIdentity.cs`) derived from their `Id`, `LifeStage` (`infant`, `child`, `teen`, `young`, `adult`, `elder`), `Frame` (`masculine`/`feminine`), and body build (`Height`, `Weight`, `Muscle`, `Chest`, `Shoulders`). Clothing and hair never alter a person's voice.
   - Real-time pure-C# Klatt-inspired formant synthesizer (`game/src/Audio/VoiceSynth.cs`) runs a smooth Rosenberg-B asymmetric glottal pulse with micro-jitter/shimmer, aspiration noise, 4-formant cascade vocal tract (F1–F4), nasal branch, stops/fricatives/nasals/liquids, and subtle early room warmth.
   - Conversations drive prosody from `TalkTopic`, `TalkTone`, `Emotion`, `EmotionStrength`, and `TalkReaction` (`game/src/Audio/SpeechLanguage.cs`): questions rise, anger is short/loud/tense, sadness falls slowly and softly, gossip is hushed and breathy, flirt/deep/memory are warm and legato.
   - Two people take turns cleanly via `TalkStamp`/`TalkSpeaker` and `Turns.Speaks`; listeners respond after a natural 0.55–1.15 s gap.
   - Voices attenuate smoothly with distance (`SoundRules.VoiceGain`, 3D spatial `AudioStreamPlayer3D`, silent past 18 m) and are capped at **3 simultaneous voices** (`SoundRules.MaxSimultaneousVoices`), prioritizing the controlled person and nearest speakers.
   - Mouth movement (`Babble` in `game/src/Anim/Face.cs`) is driven frame-by-frame by `SynthesizedVoice.SampleMouth(t)` (50 Hz normalized RMS loudness + vowel rounding/width) so lips open, round, and close in sync with the actual audio.

2. **All 10 voice reactions** (`Laugh`, `Giggle`, `Sigh`, `Gasp`, `Sob`, `Yawn`, `Hum`, `Grumble`, `BabyCry`, `BabyCoo`)
   - Synthesized both per-person at runtime in `VoiceSynth.Reaction(...)` (matching each character's exact vocal tract without chipmunk pitch-shifting) and as reference `.ogg` files (`game/audio/react-*.ogg`).
   - Tied via `ActivityRules.cs` to conversation reactions, sight reactions, memory slants, acts/aside faces (`cry`/`weep`, `yawn`, `laugh`, `brood`, `sing`, `cook angrily`, `tired`, `sad`, `angry`), and `InfantSnapshot` crying/awake states.

3. **30 physically-modeled activity sounds** (`game/audio/act-*.ogg`)
   - Includes all 18 named activities (`act-pan`, `act-chop`, `act-stir`, `act-kettle`, `act-cutlery`, `act-tap`, `act-shower`, `act-toilet`, `act-keys`, `act-page-turn`, `act-pen`, `act-sweep`, `act-guitar`, `act-record-player`, `act-bed`, `act-chair`, `act-coins`, `act-knock`) plus 12 Hearth-native household/town sounds (`act-brush-teeth`, `act-bath-splash`, `act-fridge-open`, `act-washer`, `act-cloth-fold`, `act-water-plant`, `act-switch`, `act-phone-ring`, `act-tv-chatter`, `act-dig`, `act-hammer-mend`, `act-clap`).
   - Played spatially on the dedicated `Activity` bus via `Soundscape.Sync(...)` based on active `Act`, tool in hand, furniture `Fixture`, and `enter`/`hold`/`exit` stages.

4. **Layered day-and-mood music score**
   - 8 seamless stereo layers (`music-morning-bed`, `music-morning-melody`, `music-evening-bed`, `music-evening-melody`, `music-night-bed`, `music-night-melody`, `music-trouble`, `music-tenderness`), totaling ~9.85 minutes of unique sparse chamber music (felt piano, wooden flute, Karplus-Strong nylon guitar/harp, bowed cello/strings, celesta).
   - Each bed+melody pair shares exact BPM and key with **coprime bar counts** (`21 vs 26` bars = 29.1 min LCM for morning, `19 vs 24` = 26.8 min for evening, `17 vs 22` = 24.9 min for night) plus slow multi-minute melodic breathing envelopes in `SoundRules.MusicLayers`, preventing noticeable loop repetition.
   - Smoothly crossfades with time of day and live scene mood (`ActivityRules.SceneMood` detecting fights, breakups, crying, storms for Trouble; flirting, cuddling, rocking a baby, deep talks for Tenderness).

5. **Sound settings & volume controls**
   - Added `Voice` (default `0.75`) and `Activity` (default `0.65`) buses and volume controls to `SoundSettings` (backward compatible with old `sound.json` files) and exposed sliders in both the in-game Picture/Sound panel and main Settings menu.

---

## Acoustic Verification & Measurements

Full raw measurements are stored in `docs/swarm/sound/measurements.json` (generated by `game/tools/measure-audio.py`).

### Budget, Clipping & Loop Summary
- **Total audio files:** 91 `.ogg` files (28 pre-existing + 63 added: 14 voices, 11 reactions, 30 activities, 8 music layers)
- **Disk usage:** **8.35 MB** total across all 91 `.ogg` files (~5.95 MB added over the 2.4 MB baseline — well under the **40 MB** cap)
- **Clipped files (`|x| >= 0.995`):** **0 of 91** (highest true peak across all new files is `-4.80 dBTP` on `voice-angry-masc.ogg`)
- **Seamless loop failures:** **0 of 15** looping files

### Formant Positions vs. Published Vowel Chart (Hillenbrand et al., 1995)

LPC-extracted formants on isolated synthesized vowels compared directly to Hillenbrand et al. (1995, *JASA* 97(5), Table V):

| Voice | Mean \|F1 Error\| | Mean \|F2 Error\| | Highlight (`/i/`, `/a/`, `/u/` Measured vs. Published Hz) |
|---|---:|---:|---|
| Adult Male | **3.7%** | **3.0%** | `/i/` (341, 2306) vs (342, 2322); `/a/` (760, 1324) vs (768, 1333); `/u/` (369, 1004) vs (378, 997) |
| Adult Female | **7.2%** | **4.5%** | `/i/` (412, 2693) vs (437, 2761); `/a/` (944, 1631) vs (936, 1551); `/u/` (425, 1068) vs (459, 1105) |
| Child | **11.0%** | **10.1%** | `/i/` (530, 3240) vs (452, 3081); `/a/` (1077, 1876) vs (1002, 1688); `/u/` (538, 1363) vs (494, 1345) |

![Vowel Formants vs Hillenbrand 1995](vowel-formants.png)

### Emotion Pitch Contours (YIN F0 Tracking on Decoded OGGs)

| Clip | Duration | Integrated LUFS | Mean F0 | Start → End F0 | Final-Quarter Slope | Verification |
|---|---:|---:|---:|---:|---:|---|
| `voice-neutral-fem` | 1.23 s | -18.00 | 202.6 Hz | 214.9 → 190.4 Hz | -81.1 Hz/s | Gentle natural declarative fall |
| `voice-neutral-masc` | 1.47 s | -20.97 | 114.8 Hz | 123.0 → 105.1 Hz | -26.8 Hz/s | Gentle natural declarative fall |
| `voice-question-fem` | 1.31 s | -18.33 | 217.9 Hz | 213.0 → 226.4 Hz | **+272.7 Hz/s** | Clear rising question terminal |
| `voice-question-masc` | 1.54 s | -19.23 | 123.2 Hz | 113.1 → 133.5 Hz | **+200.0 Hz/s** | Clear rising question terminal |
| `voice-angry-fem` | **0.79 s** | **-15.34** | 245.1 Hz | 242.0 → 240.7 Hz | -677.5 Hz/s | Short, loud, tense, emphatic punch |
| `voice-angry-masc` | **0.70 s** | **-17.61** | 140.2 Hz | 134.9 → 147.5 Hz | -168.2 Hz/s | Short, loud, elevated tense F0 |
| `voice-sad-fem` | 1.51 s | **-24.92** | 183.4 Hz | **210.3 → 155.3 Hz** | **-108.4 Hz/s** | Slow, soft (~7–10 LU below angry), falling |
| `voice-sad-masc` | 1.24 s | **-25.25** | 102.5 Hz | **115.7 → 86.9 Hz** | **-61.6 Hz/s** | Soft, low, steady downward declination |
| `voice-gossip-fem` | 1.28 s | -24.74 | 217.2 Hz | 215.4 → 209.2 Hz | +155.9 Hz/s | Hushed, quick, intrigued upward hook |
| `voice-child-bright` | 1.26 s | -18.80 | 303.7 Hz | 307.9 → 288.1 Hz | +323.4 Hz/s | High child F0 & lively bounce |
| `voice-elder-warm` | 1.35 s | -19.59 | 123.9 Hz | 129.6 → 116.2 Hz | -76.0 Hz/s | Slower warm elder timbre |

![Pitch Contours by Emotion](pitch-contours.png)

### Seamless Music Loop Seams (Decoded OGG Wraparound)

| Layer | Duration | Bars (BPM) | LUFS | Boundary Jump | Seam RMS Step | Pass |
|---|---:|---|---:|---:|---:|:---:|
| `music-morning-bed` | 67.2 s | 21 (75 BPM) | -23.91 | -48.1 dB | 0.81 dB | Yes |
| `music-morning-melody` | 83.2 s | 26 (75 BPM) | -25.90 | -43.2 dB | 0.51 dB | Yes |
| `music-evening-bed` | 67.1 s | 19 (68 BPM) | -24.49 | -31.0 dB | 0.20 dB | Yes |
| `music-evening-melody` | 84.7 s | 24 (68 BPM) | -22.45 | -180.0 dB | 0.00 dB | Yes |
| `music-night-bed` | 68.0 s | 17 (60 BPM) | -25.20 | -34.2 dB | 0.59 dB | Yes |
| `music-night-melody` | 88.0 s | 22 (60 BPM) | -23.35 | -180.0 dB | 0.00 dB | Yes |
| `music-trouble` | 65.5 s | 18 (66 BPM) | -24.44 | -28.0 dB | 0.05 dB | Yes |
| `music-tenderness` | 67.5 s | 18 (64 BPM) | -22.79 | -44.3 dB | 0.41 dB | Yes |

### Diagnostic Spectrograms
- `docs/swarm/sound/spectrogram-voices.png` — Spoken language across prosodies & turn-taking duet
- `docs/swarm/sound/spectrogram-reactions.png` — All 10 non-verbal voice reactions
- `docs/swarm/sound/spectrogram-activities.png` — 8 representative activity Foley sounds
- `docs/swarm/sound/spectrogram-music.png` — All 8 day & mood music layers

---

## Critic Review Fixes (Merged with `origin/swarm/next`)

All eight findings from the critic review of `61560746` were fixed, unit-tested, and verified on a live macOS run with CoreAudio active:

| # | Finding | Fix | Before → After |
|---:|---|---|---|
| 1 | Main-thread speech synthesis stalls | Added single bounded background worker (`VoiceWorker.cs`, max 6 pending, generation + per-agent cancellation) with reusable `VoiceSynth.Workspace` DSP scratch buffers and direct 16-bit PCM byte output. | Main-thread synthesis: **3.5–6.0 ms median / 18.6 ms worst** → **`Soundscape.Sync` p50 = 0.029 ms, p99 = 0.146 ms** live on M4 with CoreAudio (`< 0.5 ms` target). |
| 2 | Overlap, duplicate picks & stale speech | Deduplicated `SelectActiveVoices` by `AgentId`, added conversation turn locking (`MayTakeConversationTurn` + `TurnGapSec = 0.22 s`), delayed & ducked listener backchannels (`-4.5 dB`, wait until `<= 0.25 s` remaining), and added smooth `0.16 s` fade-out when a talk ends, agent sleeps/leaves, or moves out of range. | Duplicate picks on 20 candidates: **possible `(0,0,17)`** → **0 duplicates** (tested); mid-phrase listener overlap at `0.55 s` → waits for turn end. |
| 3 | Pause, fast pace, skip & save loads | Added `SoundRules.ClassifyPace` (`Paused`, `Normal`, `Fast`, `Skip`): pause fades voices & activities and freezes timers; fast/skip suppress skipped event bursts; `snap.WorldVersion` change calls `ResetWorldState()`; departed agents & infants are pruned every frame. | Timers ran on real time during pause/fast and state leaked across loads → all gated on pace & `WorldVersion`, pruned each frame. |
| 4 | Activity self-overlap, crowd chaos & unwired knock | Added exact `ActivityRules.ClipDurationSec` for all 30 clips, updated every repeat interval to exceed clip length with varied gaps (`act-guitar`: `5.4–7.4 s` on `4.2 s` clip; `act-shower`: `4.05–4.45 s` on `4.0 s` clip), replaced fire-and-forget pool with tracked `ActivitySlot`s that fade on exit, capped ongoing activities at `MaxSimultaneousActivities = 4` with `CrowdDuckDb`, and wired `act-knock` to visitor door calls via transient `[JsonIgnore]` `World.DoorKnocks` → `SimSnapshot.DoorKnocks`. | Guitar `3.4–4.8 s` on `4.2 s` clip / 10 unmixed activities / 0 knock callers → **0 self-overlapping cues**, **4-slot crowd cap + ducking**, **door knocks live on visits**. |
| 5 | Paired music layers out of phase | Added `SoundRules.SharedMusicOffset(_musicClock, streamLength)` so all music beds and melody layers start phase-locked on one shared transport clock. | Independent `0–8 s` random offsets → **< 1 ms beat-phase error** across paired coprime tracks. |
| 6 | Stale voice cache, unused `Rate`, gain cancelled by normalization | Added `VoiceIdentity.KeyOf(...)` hashing life stage, frame, and all 5 build sliders; scaled syllable & pause durations by `1 / voice.Rate`; normalized raw vocal tract output to reference peak before applying `plan.GainMul` linearly (soft safety ceiling only above `0.86`). | Build changes ignored → refreshes immediately; `Rate` 0.80 vs 1.20 duration ratio `1.00×` → **`~1.48×`**; halving `GainMul`: **`0.74 dB` drop → `6.02 dB` drop**. |
| 7 | Python clips did not prove C# runtime `VoiceSynth` | Added deterministic C# WAV exporter test (`VoiceSynthTests.RuntimeVoiceShowcaseProducesCleanWavsUnderFiveMegabytes`, `HEARTH_EXPORT_VOICE_SAMPLES=1`) producing 5 PCM16 WAVs directly from the game's `VoiceSynth` in `docs/swarm/sound/runtime/`. | **0** C# runtime samples → **5 WAVs (`1.3 MB` total, 0 clips)** ready for owner review. |
| 8 | `music-trouble.ogg` left-channel loop jump `0.0175` | Added 6 ms cosine zero-crossing micro-taper at the ends of `_render_layer` in `make-audio.py` and upgraded `measure-audio.py` to verify per-channel seams. | `music-trouble.ogg` boundary jump: **`L = 0.01744, R = 0.06195` → `L = 0.00036, R = 0.00058`** (all 8 new music layers `< 0.006`). |

### C# Runtime `VoiceSynth` Proof Clips (`docs/swarm/sound/runtime/`, 1.3 MB total)

These 5 uncompressed 16-bit 22,050 Hz mono WAV files were synthesized directly by the game's own C# `VoiceSynth` (what players actually hear in Hearth):

| File | Duration | Size | RMS | Peak | Clips | Contents |
|---|---:|---:|---:|---:|---:|---|
| `docs/swarm/sound/runtime/conversation-15s.wav` | 17.38 s | 749 KB | -20.85 dB | -2.56 dBFS | 0 | Two-person turn-taking conversation (`mira` fem adult ↔ `jonah` masc adult) across Question, Neutral, Gossip, Gasp, Cheerful, Laugh, Angry, Sad, Sigh, and Tender prosodies. |
| `docs/swarm/sound/runtime/voice-young-and-elder.wav` | 3.14 s | 135 KB | -18.36 dB | -3.99 dBFS | 0 | Young feminine voice (`tess`) followed by slower, warmer elder masculine voice (`soren`, demonstrating `voice.Rate` & tremor). |
| `docs/swarm/sound/runtime/voice-child.wav` | 2.42 s | 104 KB | -19.64 dB | -3.99 dBFS | 0 | Child voice (`pip`, `1.40×` vocal tract & higher F0) asking a question and replying cheerfully. |
| `docs/swarm/sound/runtime/reaction-laugh.wav` | 2.83 s | 122 KB | -20.53 dB | -4.00 dBFS | 0 | Feminine laugh followed by masculine laugh from `VoiceSynth.Reaction(..., VoiceReactionKind.Laugh)`. |
| `docs/swarm/sound/runtime/reaction-cry.wav` | 5.84 s | 252 KB | -19.32 dB | -4.50 dBFS | 0 | Adult sob, baby cry (`BabyCry`), and baby coo (`BabyCoo`) from `VoiceSynth.Reaction(...)`. |

### Live macOS CoreAudio Run (Apple M4, Sound Output Active)

Ran Hearth with real CoreAudio output (`HEARTH_SOUND_PROBE=1`, `--new --hour=11 --picture=low --max-people=4 --faces=jonah,adele,tess --passers=off`, 14-step scripted talk with 3 people vocalizing):
- **Audio Driver:** `CoreAudio`, `8` buses, **0 audio errors** (`14/14` script steps passed)
- **Live Frame Time (1,370 frames):** `p50 = 8.37 ms`, `p99 = 12.38 ms`
- **Main-Thread `Soundscape.Sync`:** `p50 = 0.029 ms`, `p99 = 0.146 ms` (1 single cold-start JIT frame `max = 4.786 ms`)
- **Activity:** `voices_started = 14`, `peak_voices = 3` (at exact 3-voice cap), `acts_started = 3`

---

## Files Touched Outside `sound` Stream (Minimal Additive Edits)

- `game/src/People/Person.cs` (+4 lines): Added `DriveMouth(float loudness, float round, float wide)` forwarding to `_babble.Drive(...)` and let `Face(float dt)` step `_babble` when `_babble.HasDrive` so voice reactions also animate the mouth.
- `game/src/Main.cs` (+5 lines): Computed `(trouble, tenderness)` via `ActivityRules.SceneMood(...)` and called `_sound.Sync(Drawn, _people, _session.ControlledId, focus, (float)delta)` in `Listen(double delta)`.
- `game/src/Hud/PicturePanel.cs` (+2 lines): Added `Voice` and `Activities` sliders bound to `Soundscape.Settings.Voice` and `Soundscape.Settings.Activity`.
- `game/src/Menu/MenuLayer.Settings.cs` (+2 lines): Added `Voices` and `Activities` sliders on the Settings Sound page.
- `game/core/Sim/Types.cs` (+6 lines): Added transient `[JsonIgnore] public List<DoorKnock> DoorKnocks` on `World` and `DoorKnock` record struct (never serialized; zero save/golden impact).
- `game/core/Sim/Actions.Intents.cs` (+9 lines): Recorded transient `DoorKnock` when visitors call at a neighbour's door (`ArriveGuest`).
- `game/core/Sim/SimThread.cs` (+6 lines): Exposed recent `DoorKnocks` on `SimSnapshot`.
- `game/tests/Hearth.Core.Tests.csproj` (+5 lines): Compiled new Godot-free audio modules (`VoiceIdentity.cs`, `SpeechLanguage.cs`, `VoiceSynth.cs`, `VoiceWorker.cs`, `ActivityRules.cs`) into the unit test project.

---

## Tests & Build Verification

- `dotnet build game/Hearth.csproj`: **0 errors**
- `dotnet test game/tests/Hearth.Core.Tests.csproj` (full suite after merging `origin/swarm/next`): **1,356 passed, 0 failed, 0 skipped** (3 m 53 s), including:
  - `SoundRulesTests` (12 tests: ambience, surfaces, steps, voice/activity distance falloff, settings JSON backward-compatibility, 8-layer day/mood music mixing, shared music beat phase lock, pause/fast/skip pace classification, crowd ducking)
  - `VoiceSynthTests` (12 tests: lifelong voice identity & full build+age cache key, `voice.Rate` duration scaling, 6 dB linear gain scaling, prosody contours, non-clipping speech + 50 Hz mouth envelope, all 10 voice reactions, off-thread `VoiceWorker` `< 0.5 ms` main-thread timing + cancellation + bounded queue, loudness-driven `Babble`, vowel F1/F2 spectral differentiation, C# runtime WAV showcase `< 5 MB`)
  - `ActivityRulesTests` (8 tests: ≥25 distinct activities covering all 18 required, act/stage→activity mapping + clip-length non-overlap guarantee, talk/act/emotion/infant voice reaction rules, deduplicated simultaneous voice limit, conversation turn locking & backchannel ducking, crowd-capped activity selection, live visitor door-knock recording, scene mood trouble/tenderness detection)
  - `ClipTests` (9 tests including backward-compatible `Babble` and `Turns.Speaks`)
- `$GODOT --headless --path game --import`: **0 audio import errors** across all 91 `.ogg` files.

## Known Faults & Honest Caveats

1. **No human has listened to these files.** Formant positions, pitch contours, LUFS, and spectrograms are all verified quantitatively, but subjective musicality, emotional charm, and "warm human-ish" feel require human ear review — start with the 10 files listed above.
2. **Local `ffmpeg` lacks `libvorbis`.** `make-audio.py` auto-detects `libvorbis` and falls back to FFmpeg's built-in `vorbis` encoder (`-c:a vorbis -strict -2`), which requires 2 channels (so mono `.ogg` assets were encoded as dual-mono stereo, verified at `0.9901` spectral correlation and cleanly imported by Godot 4.7.2). Runtime in-game speech (`VoiceSynth`) streams native mono 16-bit PCM directly into `AudioStreamWav` with zero codec overhead.
3. **Child vowel scaling approximation.** Scaling adult male formants uniformly with a slight F1 boost hits Adult Male (3.7%/3.0%) and Adult Female (7.2%/4.5%) closely, while Child `/o/` and `/uh/` have ~13–25% deviation from Hillenbrand's non-uniform child vocal-tract proportions.
4. **Live Godot runtime playback not audited interactively.** Godot 4.7.2 headless `--import` succeeded cleanly for all 91 `.ogg` assets and `dotnet build game/Hearth.csproj` succeeded with 0 errors, and all Godot-free rules/synthesizers are covered by unit tests, but live 3D audio playback in an interactive Mac/Windows window has not been listened to.

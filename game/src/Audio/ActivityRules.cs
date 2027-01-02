using System;
using System.Collections.Generic;
using Hearth.Core.Sim;

namespace Hearth.Audio;

/// <summary>One activity sound cue scheduled while a resident performs an act or uses an object.</summary>
public readonly record struct ActivityCue(
    string Sound,
    float MinEverySec,
    float MaxEverySec,
    float GainDb = -4f,
    bool OnEnterOnly = false,
    bool OnExitOnly = false);

/// <summary>A candidate requesting one of the limited simultaneous voice slots.</summary>
public readonly record struct VoiceCandidate(
    string AgentId,
    float Distance,
    bool IsControlled,
    bool IsSpeaking,
    bool IsReaction,
    bool IsBaby,
    string? PartnerId = null,
    bool IsBackchannel = false,
    bool IsPartnerOfControlled = false);

/// <summary>Snapshot of an occupied voice slot for deterministic preemption decisions.</summary>
public readonly record struct ActiveVoiceSlotInfo(
    bool Active,
    bool FadingOut,
    float FadeGain,
    float Priority,
    bool IsVip);

/// <summary>Snapshot of an occupied one-shot activity slot for ownership &amp; proximity decisions.</summary>
public readonly record struct ActiveOneShotInfo(
    bool Active,
    string? AgentId,
    string? Sound,
    float BaseDb,
    float Elapsed,
    float Duration);

/// <summary>A candidate requesting one of the limited simultaneous ongoing activity slots.</summary>
public readonly record struct ActivityCandidate(
    string AgentId,
    string Sound,
    string ActKey,
    float Distance,
    bool IsControlled);

/// <summary>
/// Godot-free rules mapping Hearth acts, objects, emotions, conversation reactions, and infants to
/// the 30 activity sounds, the 10 voice reactions, dynamic music mood weights (trouble/tenderness),
/// conversation turn coordination, and simultaneous voice/activity caps.
/// </summary>
public static class ActivityRules
{
    /// <summary>Deliberate quieter level (dB) for brief listener backchannel sounds (chuckle, gasp, sigh).</summary>
    public const float BackchannelDuckDb = -4.5f;

    /// <summary>Minimum quiet turn gap (seconds) between one speaker finishing and their partner starting.</summary>
    public const float TurnGapSec = 0.22f;

    /// <summary>All 30 synthesized activity sound stems in <c>res://audio/act-*.ogg</c>.</summary>
    public static readonly string[] AllActivities =
    {
        // Core 18 required activities
        "act-pan",
        "act-chop",
        "act-stir",
        "act-kettle",
        "act-cutlery",
        "act-tap",
        "act-shower",
        "act-toilet",
        "act-keys",
        "act-page-turn",
        "act-pen",
        "act-sweep",
        "act-guitar",
        "act-record-player",
        "act-bed",
        "act-chair",
        "act-coins",
        "act-knock",
        // 12 additional Hearth-specific household & town activities (total: 30)
        "act-brush-teeth",
        "act-bath-splash",
        "act-fridge-open",
        "act-washer",
        "act-cloth-fold",
        "act-water-plant",
        "act-switch",
        "act-phone-ring",
        "act-tv-chatter",
        "act-dig",
        "act-hammer-mend",
        "act-clap",
    };

    /// <summary>Exact synthesized duration (seconds) of each activity clip in <c>res://audio/</c>.</summary>
    public static float ClipDurationSec(string sound) => sound switch
    {
        "act-pan" => 3.2f,
        "act-chop" => 2.4f,
        "act-stir" => 2.6f,
        "act-kettle" => 3.4f,
        "act-cutlery" => 2.1f,
        "act-tap" => 3.0f,
        "act-shower" => 4.0f,
        "act-toilet" => 4.0f,
        "act-keys" => 2.4f,
        "act-page-turn" => 0.95f,
        "act-pen" => 2.2f,
        "act-sweep" => 2.6f,
        "act-guitar" => 4.2f,
        "act-record-player" => 5.4f,
        "act-bed" => 1.6f,
        "act-chair" => 1.1f,
        "act-coins" => 1.4f,
        "act-knock" => 1.35f,
        "act-brush-teeth" => 2.2f,
        "act-bath-splash" => 2.4f,
        "act-fridge-open" => 1.8f,
        "act-washer" => 3.6f,
        "act-cloth-fold" => 1.6f,
        "act-water-plant" => 2.4f,
        "act-switch" => 0.32f,
        "act-phone-ring" => 2.6f,
        "act-tv-chatter" => 3.8f,
        "act-dig" => 2.0f,
        "act-hammer-mend" => 2.2f,
        "act-clap" => 2.2f,
        _ => 2.0f,
    };

    /// <summary>
    /// Pick an activity sound cue for what a person is currently doing: their active <paramref name="actId"/>,
    /// the tool currently in hand (<paramref name="tool"/>), the furniture <paramref name="fixture"/>,
    /// and the use stage ("enter", "hold", "exit"). Every repeat interval strictly exceeds the clip's
    /// duration (<see cref="ClipDurationSec"/>) with natural varied breathing gaps so clips never self-overlap.
    /// </summary>
    public static ActivityCue? CueFor(string? actId, string? tool, string? fixture, string? clip, string? stage, uint roll = 0)
    {
        if (stage == "enter")
        {
            if (fixture is "seat" or "bench" or "lounge" || clip == "sit")
                return new ActivityCue("act-chair", 1.8f, 2.8f, -7f, OnEnterOnly: true);
            if (fixture == "bed" || clip is "sleep" or "nap")
                return new ActivityCue("act-bed", 2.2f, 3.2f, -6f, OnEnterOnly: true);
            if (fixture == "larder" || clip == "snack")
                return new ActivityCue("act-fridge-open", 2.4f, 3.4f, -5f, OnEnterOnly: true);
            if (fixture == "lamp" || actId == "switch")
                return new ActivityCue("act-switch", 1.2f, 2.0f, -5f, OnEnterOnly: true);
            if (fixture == "phone" || actId == "telephone")
                return new ActivityCue("act-phone-ring", 3.2f, 4.4f, -6f, OnEnterOnly: true);
            return null;
        }

        if (stage == "exit")
        {
            if (fixture == "toilet" || actId == "toilet" || clip == "toilet")
                return new ActivityCue("act-toilet", 4.5f, 5.5f, -5f, OnExitOnly: true);
            if (fixture is "seat" or "bench" or "lounge")
                return new ActivityCue("act-chair", 1.8f, 2.8f, -8f, OnExitOnly: true);
            if (fixture == "bed")
                return new ActivityCue("act-bed", 2.2f, 3.2f, -7f, OnExitOnly: true);
            return null;
        }

        // Ongoing activity cues during "hold" or standing acts: MinEverySec >= ClipDurationSec + breathing gap!
        switch (actId)
        {
            case "cook" or "cook with care" or "cook angrily" or "grill" or "grill, open":
                if (tool == "knife") return new ActivityCue("act-chop", 2.9f, 4.3f, -5f);
                if (tool == "spoon")
                    return (roll % 3) == 0
                        ? new ActivityCue("act-pan", 3.4f, 4.6f, -6f)
                        : new ActivityCue("act-stir", 3.1f, 4.5f, -5f);
                return (roll % 4) switch
                {
                    0 => new ActivityCue("act-pan", 3.4f, 4.6f, -6f),
                    1 => new ActivityCue("act-chop", 2.9f, 4.3f, -5f),
                    2 => new ActivityCue("act-stir", 3.1f, 4.5f, -5f),
                    _ => new ActivityCue("act-kettle", 4.6f, 7.2f, -8f),
                };

            case "eat" or "eat standing" or "fridge snack" or "dish from the cupboard":
                return new ActivityCue("act-cutlery", 2.8f, 4.8f, -7f);

            case "wash hands":
                return new ActivityCue("act-tap", 3.2f, 4.4f, -6f);

            case "brush teeth":
                return new ActivityCue("act-brush-teeth", 2.5f, 3.8f, -7f);

            case "shower" or "shower, singing":
                return new ActivityCue("act-shower", 4.05f, 4.45f, -6f);

            case "bath":
                return new ActivityCue("act-bath-splash", 3.6f, 5.8f, -7f);

            case "load clothes":
                return new ActivityCue("act-washer", 3.8f, 4.8f, -7f);

            case "fold clothes" or "shake rug":
                return new ActivityCue("act-cloth-fold", 2.4f, 4.0f, -6f);

            case "make bed":
                return (roll & 1) == 0
                    ? new ActivityCue("act-bed", 2.6f, 4.2f, -6f)
                    : new ActivityCue("act-cloth-fold", 2.4f, 3.9f, -6f);

            case "sweep":
                return new ActivityCue("act-sweep", 3.0f, 4.4f, -5f);

            case "water plant":
                return new ActivityCue("act-water-plant", 2.8f, 4.4f, -6f);

            case "type" or "computer":
                return new ActivityCue("act-keys", 2.8f, 4.2f, -6f);

            case "write" or "study" or "paint picture" or "paint at easel":
                return tool == "pen" || (roll % 3) != 0
                    ? new ActivityCue("act-pen", 2.7f, 4.2f, -7f)
                    : new ActivityCue("act-page-turn", 3.5f, 5.8f, -7f);

            case "read" or "read poetry" or "browse shelf":
                return new ActivityCue("act-page-turn", 4.2f, 7.8f, -7f);

            case "play guitar":
                return new ActivityCue("act-guitar", 5.4f, 7.4f, -4f);

            case "listen to music" or "dance":
                return new ActivityCue("act-record-player", 5.6f, 6.8f, -6f);

            case "watch television":
                return new ActivityCue("act-tv-chatter", 4.4f, 6.6f, -9f);

            case "mend" or "carve":
                return new ActivityCue("act-hammer-mend", 2.8f, 4.4f, -6f);

            case "planting":
                return new ActivityCue("act-dig", 2.7f, 4.3f, -5f);

            case "market":
                return new ActivityCue("act-coins", 4.2f, 7.4f, -7f);

            case "audience" or "birthday":
                return new ActivityCue("act-clap", 3.8f, 6.4f, -6f);

            case "bake":
                return (roll % 3) switch
                {
                    0 => new ActivityCue("act-stir", 3.4f, 5.6f, -9f),
                    1 => new ActivityCue("act-pan", 5.0f, 8.0f, -10f),
                    _ => new ActivityCue("act-chop", 3.6f, 6.0f, -12f),
                };

            case "shift":
                return (roll % 3) switch
                {
                    0 => new ActivityCue("act-pen", 3.2f, 5.2f, -8f),
                    1 => new ActivityCue("act-coins", 4.8f, 7.8f, -8f),
                    _ => new ActivityCue("act-keys", 3.2f, 5.0f, -8f),
                };

            default:
                if (fixture == "guitar" || clip == "strum") return new ActivityCue("act-guitar", 5.4f, 7.4f, -4f);
                if (fixture is "stereo" or "radio" || clip is "listen" or "dance") return new ActivityCue("act-record-player", 5.6f, 6.8f, -6f);
                if (fixture == "shower" || clip == "bathe") return new ActivityCue("act-shower", 4.05f, 4.45f, -6f);
                if (fixture == "sink" || clip == "rinse") return new ActivityCue("act-tap", 3.2f, 4.4f, -6f);
                if (fixture == "bookcase" || clip == "read") return new ActivityCue("act-page-turn", 4.2f, 7.8f, -7f);
                if (fixture is "counter" or "grill" || clip == "cook") return new ActivityCue("act-pan", 3.4f, 4.6f, -6f);
                return null;
        }
    }

    /// <summary>
    /// Pick a voice reaction when a conversation beat lands on a listener, or null to respond with speech instead.
    /// </summary>
    public static VoiceReactionKind? ReactionForTalk(string? topic, string? reaction, string? emotion, uint roll) => reaction switch
    {
        "lands" => topic switch
        {
            "joke" => (roll % 3) == 0 ? VoiceReactionKind.Giggle : VoiceReactionKind.Laugh,
            "tease" => (roll & 1) == 0 ? VoiceReactionKind.Giggle : VoiceReactionKind.Laugh,
            "flirt" => VoiceReactionKind.Giggle,
            "gossip" => VoiceReactionKind.Gasp,
            "deep" or "memory" => VoiceReactionKind.Sigh,
            _ => null,
        },
        "offends" => (roll & 1) == 0 ? VoiceReactionKind.Gasp : VoiceReactionKind.Grumble,
        "awkward" => VoiceReactionKind.Sigh,
        "flat" => emotion is "tired" or "bored" ? VoiceReactionKind.Sigh : null,
        _ => null,
    };

    /// <summary>Pick a voice reaction for a sight reaction (<see cref="AgentSnapshot.ReactKind"/>).</summary>
    public static VoiceReactionKind? ReactionForSight(string? reactKind) => reactKind switch
    {
        "stare" => VoiceReactionKind.Gasp,
        "hurt" or "sting" => VoiceReactionKind.Sigh,
        "away" => VoiceReactionKind.Grumble,
        "warm" => VoiceReactionKind.Laugh,
        _ => null,
    };

    /// <summary>Pick a voice reaction for a fresh memory slant (-1..1).</summary>
    public static VoiceReactionKind? ReactionForMemory(double slant, string? emotion)
    {
        if (slant > 0.30) return VoiceReactionKind.Laugh;
        if (slant < -0.35) return emotion == "sad" ? VoiceReactionKind.Sob : VoiceReactionKind.Sigh;
        return null;
    }

    /// <summary>
    /// Pick an occasional ambient voice reaction tied to an ongoing act, aside face, or strong emotion.
    /// </summary>
    public static VoiceReactionKind? ReactionForActAndEmotion(string? actId, string? actFace, string? emotion, double strength, uint roll)
    {
        if (actId == "cry" || actFace == "weep") return VoiceReactionKind.Sob;
        if (actFace == "yawn") return VoiceReactionKind.Yawn;
        if (actFace == "laugh") return (roll & 1) == 0 ? VoiceReactionKind.Laugh : VoiceReactionKind.Giggle;
        if (actFace == "surprise") return VoiceReactionKind.Gasp;
        if (actId is "brood" or "lounge" or "bath") return VoiceReactionKind.Sigh;
        if (actId is "sing" or "listen to music" or "cook with care" or "rock the baby" or "water plant")
            return VoiceReactionKind.Hum;
        if (actId == "cook angrily" || actId == "seething") return VoiceReactionKind.Grumble;

        if (strength >= 0.45)
        {
            return emotion switch
            {
                "tired" => VoiceReactionKind.Yawn,
                "sad" or "lonely" => (roll % 3) == 0 ? VoiceReactionKind.Sob : VoiceReactionKind.Sigh,
                "angry" => VoiceReactionKind.Grumble,
                "bored" => VoiceReactionKind.Sigh,
                "cheerful" or "happy" => (roll % 3) == 0 ? VoiceReactionKind.Hum : VoiceReactionKind.Giggle,
                _ => null,
            };
        }
        return null;
    }

    /// <summary>Pick the baby vocalization for an infant's state: crying -> BabyCry, awake &amp; content -> BabyCoo, asleep -> null.</summary>
    public static VoiceReactionKind? ReactionForInfant(bool crying, bool asleep)
    {
        if (crying) return VoiceReactionKind.BabyCry;
        if (!asleep) return VoiceReactionKind.BabyCoo;
        return null;
    }

    /// <summary>
    /// Check whether <paramref name="agentId"/> may start speaking/reacting without talking over their
    /// conversation partner (<paramref name="partnerId"/>): full turns wait until the partner finishes
    /// (plus <see cref="TurnGapSec"/>); short listener backchannels wait until the partner is nearly done
    /// (<paramref name="partnerRemainingSec"/> &lt;= 0.25 s).
    /// </summary>
    public static bool MayTakeConversationTurn(
        bool partnerBusy,
        float partnerRemainingSec,
        bool isBackchannel)
    {
        if (!partnerBusy) return true;
        if (isBackchannel) return partnerRemainingSec <= 0.25f;
        return false;
    }

    /// <summary>
    /// Compute the lane's dynamic music mood overlays (<c>Trouble</c> 0..1, <c>Tenderness</c> 0..1)
    /// from the live snapshot around the listener so the score crossfades smoothly with what is happening.
    /// </summary>
    public static (float Trouble, float Tenderness) SceneMood(
        IReadOnlyList<AgentSnapshot> agents,
        IReadOnlyList<InfantSnapshot> infants,
        string? controlledId,
        string? weather,
        float listenerX,
        float listenerZ)
    {
        float trouble = 0f;
        float tender = 0f;

        if (string.Equals(weather, "storm", StringComparison.OrdinalIgnoreCase))
            trouble = MathF.Max(trouble, 0.35f);

        foreach (var a in agents)
        {
            float dx = (float)a.X - listenerX;
            float dz = (float)a.Z - listenerZ;
            float dist = MathF.Sqrt(dx * dx + dz * dz);
            bool own = a.Id == controlledId;
            if (!own && dist > 16f) continue;

            float w = own ? 1.0f : Math.Clamp(1f - dist / 16f, 0.15f, 0.85f);

            if (a.TalkTone is "fight" or "breakup") trouble = MathF.Max(trouble, 0.95f * w);
            else if (a.TalkReaction == "offends") trouble = MathF.Max(trouble, 0.60f * w);

            if (a.Emotion == "angry" && a.EmotionStrength >= 0.4)
                trouble = MathF.Max(trouble, (float)a.EmotionStrength * 0.80f * w);
            else if (a.Emotion == "sad" && a.EmotionStrength >= 0.55)
                trouble = MathF.Max(trouble, (float)a.EmotionStrength * 0.65f * w);
            else if (a.Emotion == "tense" && a.EmotionStrength >= 0.6)
                trouble = MathF.Max(trouble, (float)a.EmotionStrength * 0.45f * w);

            if (a.UseLabel == LiveOffers.CRY) trouble = MathF.Max(trouble, 0.85f * w);

            if (a.TalkTone is "fond" or "kiss" or "partner" or "movein" or "confide")
                tender = MathF.Max(tender, 0.90f * w);
            else if (a.TalkTopic is "flirt" or "deep" or "memory" && a.TalkReaction != "offends" && a.TalkReaction != "awkward")
                tender = MathF.Max(tender, 0.65f * w);

            if (a.Emotion == "flirty" && a.EmotionStrength >= 0.35)
                tender = MathF.Max(tender, 0.72f * w);
            else if (a.Emotion == "cheerful" && a.EmotionStrength >= 0.65)
                tender = MathF.Max(tender, 0.38f * w);

            if (a.Held == "baby" || a.UseLabel is LiveOffers.CUDDLE or LiveOffers.POETRY or Care.COMFORT or Care.FEED)
                tender = MathF.Max(tender, 0.82f * w);
        }

        foreach (var baby in infants)
        {
            if (baby.Crying) trouble = MathF.Max(trouble, 0.45f);
            else if (baby.HeldBy != null) tender = MathF.Max(tender, 0.55f);
        }

        return (Math.Clamp(trouble, 0f, 1f), Math.Clamp(tender, 0f, 1f));
    }

    /// <summary>
    /// Verify whether a speech or reaction job/slot is still valid for playback against the current
    /// snapshot (never skipped when a 3D <c>Person</c> figure is missing). Rejects stale speech if the
    /// agent left, fell asleep, stopped talking, moved out of range, or switched conversation partners.
    /// </summary>
    public static bool IsVoiceStillValid(
        bool presentInSnapshot,
        bool asleep,
        bool isReaction,
        bool talkingNow,
        string? currentPartnerId,
        string? jobPartnerId,
        float voiceGain)
    {
        if (!presentInSnapshot || asleep || voiceGain <= 0.01f) return false;
        if (!isReaction)
        {
            if (!talkingNow) return false;
            if (!string.IsNullOrEmpty(jobPartnerId) && !string.Equals(currentPartnerId, jobPartnerId, StringComparison.Ordinal))
                return false;
        }
        return true;
    }

    /// <summary>
    /// Choose a voice slot index for a newly ready phrase:
    /// 1) any empty slot, 2) the quietest already-fading slot (so admitted synthesis is never dropped
    /// because slots were fading out), 3) if the incoming phrase is VIP (played person or their partner),
    /// steal the least-important non-VIP slot. Returns -1 if no slot can be claimed.
    /// </summary>
    public static int PickVoiceSlot(IReadOnlyList<ActiveVoiceSlotInfo> slots, float incomingPriority, bool incomingIsVip)
    {
        for (int i = 0; i < slots.Count; i++)
            if (!slots[i].Active) return i;

        int bestFade = -1;
        float lowestFade = float.PositiveInfinity;
        for (int i = 0; i < slots.Count; i++)
        {
            if (slots[i].FadingOut && slots[i].FadeGain < lowestFade)
            {
                lowestFade = slots[i].FadeGain;
                bestFade = i;
            }
        }
        if (bestFade >= 0) return bestFade;

        if (!incomingIsVip) return -1;

        int worstNonVip = -1;
        float lowestPri = float.PositiveInfinity;
        for (int i = 0; i < slots.Count; i++)
        {
            if (!slots[i].IsVip && slots[i].Priority < lowestPri)
            {
                lowestPri = slots[i].Priority;
                worstNonVip = i;
            }
        }
        return worstNonVip >= 0 && incomingPriority > lowestPri ? worstNonVip : -1;
    }

    /// <summary>
    /// Pick the nearest audible fresh door knock strictly newer than <paramref name="lastStamp"/> so two
    /// knocks at the same sim minute never lose the nearer one to a distant knock listed first.
    /// </summary>
    public static DoorKnock? PickNearestFreshKnock(
        IReadOnlyList<DoorKnock> knocks,
        double lastStamp,
        float listenerX,
        float listenerZ,
        out double newLastStamp)
    {
        newLastStamp = lastStamp;
        DoorKnock? best = null;
        float bestDist = float.PositiveInfinity;
        for (int i = 0; i < knocks.Count; i++)
        {
            var k = knocks[i];
            if (k.Stamp <= lastStamp) continue;
            if (k.Stamp > newLastStamp) newLastStamp = k.Stamp;
            float dx = (float)k.X - listenerX;
            float dz = (float)k.Z - listenerZ;
            float dist = MathF.Sqrt(dx * dx + dz * dz);
            if (SoundRules.ActivityGain(dist) <= 0.01f) continue;
            if (dist < bestDist)
            {
                bestDist = dist;
                best = k;
            }
        }
        return best;
    }

    /// <summary>
    /// Choose a one-shot activity slot respecting ownership and proximity:
    /// 1) reuse the exact slot if the same <c>(agentId, sound)</c> is already playing (prevents quick chair
    ///    in/out self-overlap), 2) take any empty slot, 3) replace the weakest slot only if the incoming
    ///    one-shot is louder/nearer or the existing slot is nearly done (&gt;= 70% elapsed). Returns -1 if dropped.
    /// </summary>
    public static int PickOneShotSlot(IReadOnlyList<ActiveOneShotInfo> slots, string? agentId, string sound, float incomingDb)
    {
        if (!string.IsNullOrEmpty(agentId))
        {
            for (int i = 0; i < slots.Count; i++)
                if (slots[i].Active && slots[i].AgentId == agentId && slots[i].Sound == sound)
                    return i;
        }
        for (int i = 0; i < slots.Count; i++)
            if (!slots[i].Active) return i;

        int bestIdx = -1;
        float worstDb = float.PositiveInfinity;
        for (int i = 0; i < slots.Count; i++)
        {
            bool nearlyDone = slots[i].Duration > 0.05f && slots[i].Elapsed >= slots[i].Duration * 0.70f;
            if ((incomingDb > slots[i].BaseDb || nearlyDone) && slots[i].BaseDb < worstDb)
            {
                worstDb = slots[i].BaseDb;
                bestIdx = i;
            }
        }
        return bestIdx;
    }

    /// <summary>
    /// Select up to <paramref name="maxVoices"/> DISTINCT candidates allowed to vocalize simultaneously,
    /// deduplicating by <c>AgentId</c>, prioritizing the played person and their conversation partner,
    /// and preventing two partners proposed in the same frame from talking over each other.
    /// </summary>
    public static List<string> SelectActiveVoices(IReadOnlyList<VoiceCandidate> candidates, int maxVoices = SoundRules.MaxSimultaneousVoices)
    {
        if (maxVoices <= 0 || candidates.Count == 0) return new List<string>();
        var bestByAgent = new Dictionary<string, (float Score, VoiceCandidate Candidate)>(candidates.Count);
        foreach (var c in candidates)
        {
            float gain = SoundRules.VoiceGain(c.Distance, c.IsControlled);
            if (gain <= 0.01f) continue;
            float score = gain;
            if (c.IsControlled) score += 1.5f;
            else if (c.IsPartnerOfControlled) score += 1.15f;
            if (c.IsSpeaking) score += 0.6f;
            if (c.IsReaction) score += 0.35f;
            if (c.IsBaby) score += 0.25f;
            if (!bestByAgent.TryGetValue(c.AgentId, out var prev) || score > prev.Score)
                bestByAgent[c.AgentId] = (score, c);
        }
        var eligible = new List<(string Id, float Score, VoiceCandidate Candidate)>(bestByAgent.Count);
        foreach (var kv in bestByAgent) eligible.Add((kv.Key, kv.Value.Score, kv.Value.Candidate));
        eligible.Sort((a, b) => b.Score.CompareTo(a.Score));

        var result = new List<string>(Math.Min(maxVoices, eligible.Count));
        var claimedPartners = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < eligible.Count && result.Count < maxVoices; i++)
        {
            var (id, _, cand) = eligible[i];
            // Same-frame mutual exclusion: if our conversation partner was already admitted this frame
            // (as a full speaker), skip starting a colliding turn for us in the same frame.
            if (!cand.IsBackchannel && !string.IsNullOrEmpty(cand.PartnerId) && claimedPartners.Contains(id))
                continue;
            result.Add(id);
            if (!cand.IsBackchannel && !string.IsNullOrEmpty(cand.PartnerId))
            {
                claimedPartners.Add(cand.PartnerId!);
                claimedPartners.Add(id);
            }
        }
        return result;
    }

    /// <summary>
    /// Select up to <paramref name="maxActivities"/> DISTINCT nearest ongoing activity cues so a
    /// crowded room stays legible and never plays ten activities on top of each other.
    /// </summary>
    public static List<string> SelectActiveActivities(IReadOnlyList<ActivityCandidate> candidates, int maxActivities = SoundRules.MaxSimultaneousActivities)
    {
        if (maxActivities <= 0 || candidates.Count == 0) return new List<string>();
        var bestByAgent = new Dictionary<string, float>(candidates.Count);
        foreach (var c in candidates)
        {
            float gain = SoundRules.ActivityGain(c.Distance);
            if (gain <= 0.01f) continue;
            float score = gain + (c.IsControlled ? 1.0f : 0f);
            if (!bestByAgent.TryGetValue(c.AgentId, out var prev) || score > prev)
                bestByAgent[c.AgentId] = score;
        }
        var eligible = new List<(string Id, float Score)>(bestByAgent.Count);
        foreach (var kv in bestByAgent) eligible.Add((kv.Key, kv.Value));
        eligible.Sort((a, b) => b.Score.CompareTo(a.Score));
        int take = Math.Min(maxActivities, eligible.Count);
        var result = new List<string>(take);
        for (int i = 0; i < take; i++) result.Add(eligible[i].Id);
        return result;
    }
}

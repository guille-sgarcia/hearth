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
    bool IsBaby);

/// <summary>
/// Godot-free rules mapping Hearth acts, objects, emotions, conversation reactions, and infants to
/// the 30 activity sounds, the 10 voice reactions, dynamic music mood weights (trouble/tenderness),
/// and the simultaneous voice cap.
/// </summary>
public static class ActivityRules
{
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

    /// <summary>
    /// Pick an activity sound cue for what a person is currently doing: their active <paramref name="actId"/>,
    /// the tool currently in hand (<paramref name="tool"/>), the furniture <paramref name="fixture"/>,
    /// and the use stage ("enter", "hold", "exit"). Returns null if silent.
    /// </summary>
    public static ActivityCue? CueFor(string? actId, string? tool, string? fixture, string? clip, string? stage, uint roll = 0)
    {
        // Stage transitions: sitting down / getting up on a chair, getting into/out of bed, flushing toilet on exit.
        if (stage == "enter")
        {
            if (fixture is "seat" or "bench" or "lounge" || clip == "sit")
                return new ActivityCue("act-chair", 2.0f, 3.0f, -7f, OnEnterOnly: true);
            if (fixture == "bed" || clip is "sleep" or "nap")
                return new ActivityCue("act-bed", 2.0f, 3.0f, -6f, OnEnterOnly: true);
            if (fixture == "larder" || clip == "snack")
                return new ActivityCue("act-fridge-open", 2.0f, 3.0f, -5f, OnEnterOnly: true);
            if (fixture == "lamp" || actId == "switch")
                return new ActivityCue("act-switch", 1.5f, 2.0f, -5f, OnEnterOnly: true);
            if (fixture == "phone" || actId == "telephone")
                return new ActivityCue("act-phone-ring", 3.0f, 4.0f, -6f, OnEnterOnly: true);
            return null;
        }

        if (stage == "exit")
        {
            if (fixture == "toilet" || actId == "toilet" || clip == "toilet")
                return new ActivityCue("act-toilet", 3.0f, 4.0f, -5f, OnExitOnly: true);
            if (fixture is "seat" or "bench" or "lounge")
                return new ActivityCue("act-chair", 2.0f, 3.0f, -8f, OnExitOnly: true);
            if (fixture == "bed")
                return new ActivityCue("act-bed", 2.0f, 3.0f, -7f, OnExitOnly: true);
            return null;
        }

        // Ongoing activity loops / rhythmic cues during "hold" or standing acts.
        switch (actId)
        {
            case "cook" or "cook with care" or "cook angrily" or "grill":
                if (tool == "knife") return new ActivityCue("act-chop", 1.9f, 3.1f, -5f);
                if (tool == "spoon")
                    return (roll % 3) == 0
                        ? new ActivityCue("act-pan", 2.8f, 4.2f, -6f)
                        : new ActivityCue("act-stir", 2.2f, 3.5f, -5f);
                return (roll % 4) switch
                {
                    0 => new ActivityCue("act-pan", 2.8f, 4.2f, -6f),
                    1 => new ActivityCue("act-chop", 2.0f, 3.2f, -5f),
                    2 => new ActivityCue("act-stir", 2.4f, 3.6f, -5f),
                    _ => new ActivityCue("act-kettle", 4.5f, 7.0f, -8f),
                };

            case "eat" or "eat standing" or "fridge snack":
                return new ActivityCue("act-cutlery", 2.3f, 4.0f, -7f);

            case "wash hands":
                return new ActivityCue("act-tap", 2.6f, 4.0f, -6f);

            case "brush teeth":
                return new ActivityCue("act-brush-teeth", 2.0f, 3.2f, -7f);

            case "shower":
                return new ActivityCue("act-shower", 3.6f, 4.4f, -6f);

            case "bath":
                return new ActivityCue("act-bath-splash", 3.4f, 5.4f, -7f);

            case "load clothes":
                return new ActivityCue("act-washer", 3.8f, 5.2f, -7f);

            case "fold clothes" or "shake rug":
                return new ActivityCue("act-cloth-fold", 2.4f, 3.8f, -6f);

            case "make bed":
                return (roll & 1) == 0
                    ? new ActivityCue("act-bed", 2.8f, 4.2f, -6f)
                    : new ActivityCue("act-cloth-fold", 2.4f, 3.8f, -6f);

            case "sweep":
                return new ActivityCue("act-sweep", 1.8f, 2.9f, -5f);

            case "water plant":
                return new ActivityCue("act-water-plant", 2.4f, 3.8f, -6f);

            case "type" or "computer":
                return new ActivityCue("act-keys", 1.7f, 2.8f, -6f);

            case "write" or "study" or "paint picture" or "paint at easel":
                return tool == "pen" || (roll % 3) != 0
                    ? new ActivityCue("act-pen", 2.0f, 3.4f, -7f)
                    : new ActivityCue("act-page-turn", 3.5f, 5.5f, -7f);

            case "read" or "read poetry" or "browse shelf":
                return new ActivityCue("act-page-turn", 4.2f, 7.5f, -7f);

            case "play guitar":
                return new ActivityCue("act-guitar", 3.4f, 4.8f, -4f);

            case "listen to music" or "dance":
                return new ActivityCue("act-record-player", 5.2f, 6.4f, -6f);

            case "watch television":
                return new ActivityCue("act-tv-chatter", 4.5f, 6.5f, -9f);

            case "mend" or "carve":
                return new ActivityCue("act-hammer-mend", 2.2f, 3.6f, -6f);

            case "planting":
                return new ActivityCue("act-dig", 2.1f, 3.5f, -5f);

            case "market":
                return new ActivityCue("act-coins", 4.5f, 7.5f, -7f);

            case "audience" or "birthday":
                return new ActivityCue("act-clap", 3.5f, 6.0f, -6f);

            case "shift":
                return (roll % 3) switch
                {
                    0 => new ActivityCue("act-pen", 3.2f, 5.0f, -8f),
                    1 => new ActivityCue("act-coins", 5.0f, 8.0f, -8f),
                    _ => new ActivityCue("act-keys", 3.0f, 5.0f, -8f),
                };

            default:
                // Fallback by fixture/clip when no specific act id is attached.
                if (fixture == "guitar" || clip == "strum") return new ActivityCue("act-guitar", 3.4f, 4.8f, -4f);
                if (fixture is "stereo" or "radio" || clip is "listen" or "dance") return new ActivityCue("act-record-player", 5.2f, 6.4f, -6f);
                if (fixture == "shower" || clip == "bathe") return new ActivityCue("act-shower", 3.6f, 4.4f, -6f);
                if (fixture == "sink" || clip == "rinse") return new ActivityCue("act-tap", 2.6f, 4.0f, -6f);
                if (fixture == "bookcase" || clip == "read") return new ActivityCue("act-page-turn", 4.2f, 7.5f, -7f);
                if (fixture is "counter" or "grill" || clip == "cook") return new ActivityCue("act-pan", 2.8f, 4.2f, -6f);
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
    /// Pick an occasional ambient voice reaction tied to an ongoing act, aside face, or strong emotion
    /// (cry -> sob, tired -> yawn, cheerful/music/rocking -> hum, angry/seething -> grumble, sad/brood -> sigh).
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

            // Trouble signals: fight/breakup, anger, crying/deep sadness, offended reactions.
            if (a.TalkTone is "fight" or "breakup") trouble = MathF.Max(trouble, 0.95f * w);
            else if (a.TalkReaction == "offends") trouble = MathF.Max(trouble, 0.60f * w);

            if (a.Emotion == "angry" && a.EmotionStrength >= 0.4)
                trouble = MathF.Max(trouble, (float)a.EmotionStrength * 0.80f * w);
            else if (a.Emotion == "sad" && a.EmotionStrength >= 0.55)
                trouble = MathF.Max(trouble, (float)a.EmotionStrength * 0.65f * w);
            else if (a.Emotion == "tense" && a.EmotionStrength >= 0.6)
                trouble = MathF.Max(trouble, (float)a.EmotionStrength * 0.45f * w);

            if (a.UseLabel == LiveOffers.CRY) trouble = MathF.Max(trouble, 0.85f * w);

            // Tenderness signals: romance/fond/kiss/confide, flirting, cuddling, rocking baby, warm deep talk.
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
    /// Select up to <paramref name="maxVoices"/> candidates allowed to vocalize simultaneously,
    /// prioritizing the controlled person, active speakers, closer distance, and babies.
    /// </summary>
    public static List<string> SelectActiveVoices(IReadOnlyList<VoiceCandidate> candidates, int maxVoices = SoundRules.MaxSimultaneousVoices)
    {
        var eligible = new List<(string Id, float Score)>(candidates.Count);
        foreach (var c in candidates)
        {
            if (SoundRules.VoiceGain(c.Distance, c.IsControlled) <= 0.01f) continue;
            float score = SoundRules.VoiceGain(c.Distance, c.IsControlled);
            if (c.IsControlled) score += 1.5f;
            if (c.IsSpeaking) score += 0.6f;
            if (c.IsReaction) score += 0.35f;
            if (c.IsBaby) score += 0.25f;
            eligible.Add((c.AgentId, score));
        }
        eligible.Sort((a, b) => b.Score.CompareTo(a.Score));
        int take = Math.Min(Math.Max(0, maxVoices), eligible.Count);
        var result = new List<string>(take);
        for (int i = 0; i < take; i++) result.Add(eligible[i].Id);
        return result;
    }
}

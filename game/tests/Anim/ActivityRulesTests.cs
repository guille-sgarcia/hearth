using System.Collections.Generic;
using Hearth.Audio;
using Hearth.Core.Sim;
using Xunit;

namespace Hearth.Tests.Anim;

public class ActivityRulesTests
{
    [Fact]
    public void AtLeastTwentyFiveDistinctActivitiesIncludingAllRequired()
    {
        Assert.True(ActivityRules.AllActivities.Length >= 25, $"Expected >=25 activities, got {ActivityRules.AllActivities.Length}");
        var set = new HashSet<string>(ActivityRules.AllActivities);
        Assert.Equal(ActivityRules.AllActivities.Length, set.Count);

        foreach (var required in new[]
        {
            "act-pan", "act-chop", "act-stir", "act-kettle", "act-cutlery", "act-tap", "act-shower",
            "act-toilet", "act-keys", "act-page-turn", "act-pen", "act-sweep", "act-guitar",
            "act-record-player", "act-bed", "act-chair", "act-coins", "act-knock",
        })
        {
            Assert.Contains(required, set);
        }
    }

    [Fact]
    public void ActsAndStagesMapToExpectedActivitySounds()
    {
        Assert.Equal("act-chop", ActivityRules.CueFor("cook", "knife", "counter", "cook", "hold")?.Sound);
        Assert.Equal("act-stir", ActivityRules.CueFor("cook", "spoon", "counter", "cook", "hold", roll: 1)?.Sound);
        Assert.Equal("act-pan", ActivityRules.CueFor("cook", "spoon", "counter", "cook", "hold", roll: 0)?.Sound);
        Assert.Equal("act-kettle", ActivityRules.CueFor("cook", null, "counter", "cook", "hold", roll: 3)?.Sound);
        Assert.Equal("act-cutlery", ActivityRules.CueFor("eat", "fork", "table", "eat", "hold")?.Sound);
        Assert.Equal("act-tap", ActivityRules.CueFor("wash hands", null, "sink", "rinse", "hold")?.Sound);
        Assert.Equal("act-shower", ActivityRules.CueFor("shower", null, "shower", "bathe", "hold")?.Sound);
        Assert.Equal("act-toilet", ActivityRules.CueFor("toilet", null, "toilet", "toilet", "exit")?.Sound);
        Assert.Equal("act-keys", ActivityRules.CueFor("type", null, "desk", "work", "hold")?.Sound);
        Assert.Equal("act-page-turn", ActivityRules.CueFor("read", "book in hand", "bookcase", "read", "hold")?.Sound);
        Assert.Equal("act-pen", ActivityRules.CueFor("write", "pen", "desk", "work", "hold")?.Sound);
        Assert.Equal("act-sweep", ActivityRules.CueFor("sweep", "broom", null, "sweep", "hold")?.Sound);
        Assert.Equal("act-guitar", ActivityRules.CueFor("play guitar", null, "guitar", "strum", "hold")?.Sound);
        Assert.Equal("act-record-player", ActivityRules.CueFor("listen to music", null, "stereo", "listen", "hold")?.Sound);
        Assert.Equal("act-bed", ActivityRules.CueFor(null, null, "bed", "sleep", "enter")?.Sound);
        Assert.Equal("act-chair", ActivityRules.CueFor(null, null, "seat", "sit", "enter")?.Sound);
        Assert.Equal("act-coins", ActivityRules.CueFor("market", null, null, null, null)?.Sound);
    }

    [Fact]
    public void VoiceReactionsMapFromTalkActsEmotionsAndInfants()
    {
        Assert.Equal(VoiceReactionKind.Laugh, ActivityRules.ReactionForTalk("joke", "lands", "content", 1));
        Assert.Equal(VoiceReactionKind.Giggle, ActivityRules.ReactionForTalk("flirt", "lands", "content", 0));
        Assert.Equal(VoiceReactionKind.Gasp, ActivityRules.ReactionForTalk("gossip", "lands", "content", 0));
        Assert.Equal(VoiceReactionKind.Sigh, ActivityRules.ReactionForTalk("deep", "lands", "content", 0));
        Assert.Equal(VoiceReactionKind.Grumble, ActivityRules.ReactionForTalk("joke", "offends", "angry", 1));

        Assert.Equal(VoiceReactionKind.Sob, ActivityRules.ReactionForActAndEmotion("cry", "weep", "sad", 0.8, 0));
        Assert.Equal(VoiceReactionKind.Yawn, ActivityRules.ReactionForActAndEmotion("tired", "yawn", "tired", 0.8, 0));
        Assert.Equal(VoiceReactionKind.Hum, ActivityRules.ReactionForActAndEmotion("sing", "", "cheerful", 0.7, 0));
        Assert.Equal(VoiceReactionKind.Grumble, ActivityRules.ReactionForActAndEmotion("cook angrily", "stern", "angry", 0.8, 0));

        Assert.Equal(VoiceReactionKind.BabyCry, ActivityRules.ReactionForInfant(crying: true, asleep: false));
        Assert.Equal(VoiceReactionKind.BabyCoo, ActivityRules.ReactionForInfant(crying: false, asleep: false));
        Assert.Null(ActivityRules.ReactionForInfant(crying: false, asleep: true));
    }

    [Fact]
    public void SimultaneousVoiceLimitPrioritizesControlledAndNearest()
    {
        var candidates = new List<VoiceCandidate>
        {
            new("far", 19f, false, true, false, false),
            new("c1", 9f, false, true, false, false),
            new("c2", 3f, false, true, false, false),
            new("c3", 5f, false, false, true, false),
            new("me", 8f, true, true, false, false),
            new("c4", 2f, false, true, false, false),
        };

        var picked = ActivityRules.SelectActiveVoices(candidates, SoundRules.MaxSimultaneousVoices);
        Assert.Equal(SoundRules.MaxSimultaneousVoices, picked.Count);
        Assert.Contains("me", picked);
        Assert.Contains("c4", picked);
        Assert.Contains("c2", picked);
        Assert.DoesNotContain("far", picked);
    }

    [Fact]
    public void SceneMoodDetectsTroubleAndTenderness()
    {
        var look = new Appearance();
        var fighting = new AgentSnapshot("a", "Ada", "player", 0, 0, 0, 0, "talk", null, null, "b", 80, 80, 80, 80, 80, 80, 80, 100, "angry", null, null, look)
        { TalkTone = "fight", EmotionStrength = 0.8 };
        var (trouble, _) = ActivityRules.SceneMood(new[] { fighting }, new List<InfantSnapshot>(), "a", "clear", 0, 0);
        Assert.True(trouble > 0.7f);

        var cuddling = new AgentSnapshot("a", "Ada", "player", 0, 0, 0, 0, "use", null, null, "b", 80, 80, 80, 80, 80, 80, 80, 100, "flirty", null, null, look)
        { TalkTone = "fond", EmotionStrength = 0.7, UseLabel = LiveOffers.CUDDLE };
        var (trouble2, tender2) = ActivityRules.SceneMood(new[] { cuddling }, new List<InfantSnapshot>(), "a", "clear", 0, 0);
        Assert.True(trouble2 < 0.1f && tender2 > 0.7f);
    }
}

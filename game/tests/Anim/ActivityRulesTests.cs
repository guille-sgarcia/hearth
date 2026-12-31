using System.Collections.Generic;
using System.Linq;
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
    public void ActsAndStagesMapToExpectedActivitySoundsAndRespectClipLengths()
    {
        var ongoingChecks = new (string Expected, ActivityCue? Cue)[]
        {
            ("act-chop", ActivityRules.CueFor("cook", "knife", "counter", "cook", "hold")),
            ("act-stir", ActivityRules.CueFor("cook", "spoon", "counter", "cook", "hold", roll: 1)),
            ("act-pan", ActivityRules.CueFor("cook", "spoon", "counter", "cook", "hold", roll: 0)),
            ("act-kettle", ActivityRules.CueFor("cook", null, "counter", "cook", "hold", roll: 3)),
            ("act-cutlery", ActivityRules.CueFor("eat", "fork", "table", "eat", "hold")),
            ("act-tap", ActivityRules.CueFor("wash hands", null, "sink", "rinse", "hold")),
            ("act-shower", ActivityRules.CueFor("shower", null, "shower", "bathe", "hold")),
            ("act-keys", ActivityRules.CueFor("type", null, "desk", "work", "hold")),
            ("act-page-turn", ActivityRules.CueFor("read", "book in hand", "bookcase", "read", "hold")),
            ("act-pen", ActivityRules.CueFor("write", "pen", "desk", "work", "hold")),
            ("act-sweep", ActivityRules.CueFor("sweep", "broom", null, "sweep", "hold")),
            ("act-guitar", ActivityRules.CueFor("play guitar", null, "guitar", "strum", "hold")),
            ("act-record-player", ActivityRules.CueFor("listen to music", null, "stereo", "listen", "hold")),
            ("act-coins", ActivityRules.CueFor("market", null, null, null, null)),
            ("act-brush-teeth", ActivityRules.CueFor("brush teeth", null, "sink", "rinse", "hold")),
            ("act-bath-splash", ActivityRules.CueFor("bath", null, "tub", "soak", "hold")),
            ("act-washer", ActivityRules.CueFor("load clothes", null, "washer", "wash", "hold")),
            ("act-cloth-fold", ActivityRules.CueFor("fold clothes", null, "dryer", "dry", "hold")),
            ("act-water-plant", ActivityRules.CueFor("water plant", null, "plant", "water", "hold")),
            ("act-tv-chatter", ActivityRules.CueFor("watch television", null, "television", "watch", "hold")),
            ("act-hammer-mend", ActivityRules.CueFor("mend", null, "counter", "craft", "hold")),
            ("act-dig", ActivityRules.CueFor("planting", null, null, null, null)),
            ("act-clap", ActivityRules.CueFor("birthday", null, null, null, null)),
        };

        foreach (var (expected, cue) in ongoingChecks)
        {
            Assert.NotNull(cue);
            Assert.Equal(expected, cue!.Value.Sound);
            float clipLen = ActivityRules.ClipDurationSec(expected);
            Assert.True(cue.Value.MinEverySec >= clipLen,
                $"{expected}: MinEverySec ({cue.Value.MinEverySec}s) < ClipDurationSec ({clipLen}s) — would self-overlap!");
            Assert.True(cue.Value.MaxEverySec > cue.Value.MinEverySec,
                $"{expected}: MaxEverySec must vary above MinEverySec");
        }

        // Enter/exit one-shots
        Assert.Equal("act-toilet", ActivityRules.CueFor("toilet", null, "toilet", "toilet", "exit")?.Sound);
        Assert.Equal("act-bed", ActivityRules.CueFor(null, null, "bed", "sleep", "enter")?.Sound);
        Assert.Equal("act-chair", ActivityRules.CueFor(null, null, "seat", "sit", "enter")?.Sound);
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
    public void SimultaneousVoiceLimitDeduplicatesSamePersonAndPrioritizesControlledAndNearest()
    {
        // Include 20 candidates with heavy duplicates (mirrors critic finding: same person picked twice).
        var candidates = new List<VoiceCandidate>
        {
            new("far", 19f, false, true, false, false),
            new("me", 8f, true, true, false, false),
            new("me", 8f, true, false, true, false),
            new("me", 8f, true, true, false, false),
            new("c4", 2f, false, true, false, false),
            new("c4", 2f, false, false, true, false),
            new("c2", 3f, false, true, false, false),
            new("c3", 5f, false, false, true, false),
            new("c1", 9f, false, true, false, false),
        };
        for (int i = 0; i < 11; i++)
            candidates.Add(new VoiceCandidate($"extra-{i}", 6f + i * 0.5f, false, true, false, false));

        var picked = ActivityRules.SelectActiveVoices(candidates, SoundRules.MaxSimultaneousVoices);
        Assert.Equal(SoundRules.MaxSimultaneousVoices, picked.Count);
        Assert.Equal(picked.Count, picked.Distinct().Count()); // zero duplicate AgentIds!
        Assert.Contains("me", picked);
        Assert.Contains("c4", picked);
        Assert.Contains("c2", picked);
        Assert.DoesNotContain("far", picked);
    }

    [Fact]
    public void ConversationTurnHoldsFloorUntilPhraseEnds()
    {
        Assert.True(ActivityRules.MayTakeConversationTurn(partnerBusy: false, partnerRemainingSec: 0f, isBackchannel: false));
        Assert.False(ActivityRules.MayTakeConversationTurn(partnerBusy: true, partnerRemainingSec: 1.4f, isBackchannel: false));
        Assert.False(ActivityRules.MayTakeConversationTurn(partnerBusy: true, partnerRemainingSec: 0.1f, isBackchannel: false));
        // Brief quieter backchannel only allowed near end of partner's phrase (<= 0.25s) or after finish.
        Assert.False(ActivityRules.MayTakeConversationTurn(partnerBusy: true, partnerRemainingSec: 1.2f, isBackchannel: true));
        Assert.True(ActivityRules.MayTakeConversationTurn(partnerBusy: true, partnerRemainingSec: 0.20f, isBackchannel: true));
        Assert.True(ActivityRules.BackchannelDuckDb <= -3.5f);
    }

    [Fact]
    public void SelectActiveActivitiesCapsCrowdPrefersNearestAndDeduplicates()
    {
        var list = new List<ActivityCandidate>
        {
            new("far", "act-pan", "cook", 19f, false),
            new("me", "act-guitar", "play guitar", 7f, true),
            new("me", "act-guitar", "play guitar", 7f, true),
        };
        for (int i = 0; i < 10; i++)
            list.Add(new ActivityCandidate($"p{i}", "act-chop", "cook", 2f + i * 1.1f, false));

        var picked = ActivityRules.SelectActiveActivities(list, SoundRules.MaxSimultaneousActivities);
        Assert.Equal(SoundRules.MaxSimultaneousActivities, picked.Count);
        Assert.Equal(picked.Count, picked.Distinct().Count());
        Assert.Contains("me", picked);
        Assert.Contains("p0", picked);
        Assert.Contains("p1", picked);
        Assert.DoesNotContain("far", picked);
    }

    [Fact]
    public void VisitorCallingAtDoorRecordsDoorKnock()
    {
        var world = Worlds.CreateLane(7);
        var guest = world.Agents.First(a => a.HouseholdId != "birch");
        var birch = world.Households.First(h => h.Id == "birch");
        var door = Households.DoorStep(birch.HomeChunkId)!.Value;
        guest.X = door.X;
        guest.Z = door.Z;
        world.DoorKnocks.Clear();

        Actions.BeginIntent(world, guest, new Intent { Type = "visit", HostHouseholdId = birch.Id });
        Assert.NotEmpty(world.DoorKnocks);
        Assert.Equal(guest.Id, world.DoorKnocks[^1].AgentId);
        Assert.InRange(world.DoorKnocks[^1].X, door.X - 0.5, door.X + 0.5);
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

    [Fact]
    public void PickVoiceSlotReusesFadingSlotAndLetsVipPreemptLeastImportantNpc()
    {
        // All 3 slots fading -> pick the quietest fading slot so admitted synthesis is never rejected.
        var fading = new ActiveVoiceSlotInfo[]
        {
            new(true, true, 0.7f, 1.0f, false),
            new(true, true, 0.15f, 1.5f, false),
            new(true, true, 0.45f, 1.2f, false),
        };
        Assert.Equal(1, ActivityRules.PickVoiceSlot(fading, incomingPriority: 0.9f, incomingIsVip: false));

        // All 3 slots active with background NPCs -> VIP (played person or partner) steals lowest-priority NPC; non-VIP cannot.
        var fullNpcs = new ActiveVoiceSlotInfo[]
        {
            new(true, false, 1f, 1.2f, false),
            new(true, false, 1f, 0.5f, false),
            new(true, false, 1f, 0.9f, false),
        };
        Assert.Equal(-1, ActivityRules.PickVoiceSlot(fullNpcs, incomingPriority: 1.5f, incomingIsVip: false));
        Assert.Equal(1, ActivityRules.PickVoiceSlot(fullNpcs, incomingPriority: 2.5f, incomingIsVip: true));

        // All 3 slots VIP -> do not preempt.
        var fullVips = new ActiveVoiceSlotInfo[]
        {
            new(true, false, 1f, 2.5f, true),
            new(true, false, 1f, 2.0f, true),
            new(true, false, 1f, 1.9f, true),
        };
        Assert.Equal(-1, ActivityRules.PickVoiceSlot(fullVips, incomingPriority: 2.8f, incomingIsVip: true));
    }

    [Fact]
    public void VoiceValidationRejectsPartnerSwitchAndSameFramePairCollision()
    {
        // Partner switch mid-phrase invalidates speech even when agent is still Talking.
        Assert.True(ActivityRules.IsVoiceStillValid(true, false, false, true, "jonah", "jonah", 0.8f));
        Assert.False(ActivityRules.IsVoiceStillValid(true, false, false, true, "adele", "jonah", 0.8f));
        Assert.False(ActivityRules.IsVoiceStillValid(false, false, false, true, "jonah", "jonah", 0.8f));
        Assert.False(ActivityRules.IsVoiceStillValid(true, true, false, true, "jonah", "jonah", 0.8f));
        Assert.False(ActivityRules.IsVoiceStillValid(true, false, false, false, "jonah", "jonah", 0.8f));

        // Two partners proposed for full speech in the SAME frame: only one is admitted!
        var pairSameFrame = new List<VoiceCandidate>
        {
            new("mira", 2f, true, true, false, false, PartnerId: "jonah", IsBackchannel: false, IsPartnerOfControlled: false),
            new("jonah", 2f, false, true, false, false, PartnerId: "mira", IsBackchannel: false, IsPartnerOfControlled: true),
            new("tess", 4f, false, true, false, false, PartnerId: "ren", IsBackchannel: false, IsPartnerOfControlled: false),
        };
        var picked = ActivityRules.SelectActiveVoices(pairSameFrame, SoundRules.MaxSimultaneousVoices);
        Assert.Contains("mira", picked);
        Assert.DoesNotContain("jonah", picked);
        Assert.Contains("tess", picked);
    }

    [Fact]
    public void OneShotsRespectNearestKnockOwnershipAndCap()
    {
        // Two knocks at the EXACT same sim timestamp: distant (14 m) listed BEFORE nearby (2 m) -> nearer wins!
        var knocks = new List<DoorKnock>
        {
            new("distant", 14, 0, 0, 600.0),
            new("near", 2, 0, 0, 600.0),
        };
        var picked = ActivityRules.PickNearestFreshKnock(knocks, lastStamp: 599.0, listenerX: 0, listenerZ: 0, out var newStamp);
        Assert.NotNull(picked);
        Assert.Equal("near", picked!.Value.AgentId);
        Assert.Equal(600.0, newStamp);

        // Quick chair enter/exit by same person reuses their own slot (no self-overlap into slot 1!).
        var slots = new ActiveOneShotInfo[]
        {
            new(true, "mira", "act-chair", -7f, 0.2f, 1.1f),
            new(false, null, null, -80f, 0f, 0f),
        };
        Assert.Equal(0, ActivityRules.PickOneShotSlot(slots, "mira", "act-chair", -8f));

        // Full one-shot pool rejects a quieter/distant sound rather than evicting louder nearby sounds.
        var fullSlots = new ActiveOneShotInfo[]
        {
            new(true, "mira", "act-chair", -6f, 0.2f, 1.1f),
            new(true, "jonah", "act-knock", -5f, 0.3f, 1.35f),
        };
        Assert.Equal(-1, ActivityRules.PickOneShotSlot(fullSlots, "far", "act-bed", -18f));
        Assert.Equal(0, ActivityRules.PickOneShotSlot(fullSlots, "close", "act-knock", -3f));
    }
}

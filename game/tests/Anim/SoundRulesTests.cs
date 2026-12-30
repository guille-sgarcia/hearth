using System;
using Hearth.Audio;
using Xunit;

namespace Hearth.Tests.Anim;

public class SoundRulesTests
{
    [Fact]
    public void BirdsByDayCricketsByNight()
    {
        var dawn = SoundRules.Mix(6.8f, 0, 1.4f, 0);
        var noon = SoundRules.Mix(12.5f, 0, 1.4f, 0);
        var night = SoundRules.Mix(23, 0, 1.4f, 0);
        Assert.True(dawn.Birds > noon.Birds && noon.Birds > 0.3f);
        Assert.Equal(0, night.Birds, 3);
        Assert.True(night.Crickets > 0.9f);
        Assert.Equal(0, noon.Crickets, 3);
    }

    [Fact]
    public void MusicTurnsWithTheLight()
    {
        var noon = SoundRules.Mix(12, 0, 1, 0);
        var night = SoundRules.Mix(2, 0, 1, 0);
        Assert.Equal(1, noon.MusicDay, 3);
        Assert.Equal(1, night.MusicNight, 3);
        for (float h = 0; h < 24; h += 0.25f)
        {
            var m = SoundRules.Mix(h, 0, 1, 0);
            Assert.Equal(1, m.MusicDay + m.MusicNight, 4);
        }
        // Midnight is continuous across the day boundary.
        Assert.Equal(SoundRules.Daylight(-0.5f), SoundRules.Daylight(23.5f), 4);
    }

    [Fact]
    public void RainQuietsTheBirdsAndIsHeard()
    {
        var dry = SoundRules.Mix(9, 0, 1.4f, 0);
        var wet = SoundRules.Mix(9, SoundRules.RainOf("storm"), 7, 0);
        Assert.True(wet.Birds < dry.Birds * 0.2f);
        Assert.Equal(1, wet.Rain, 3);
        Assert.True(wet.Wind > dry.Wind);
        Assert.Equal(0, SoundRules.RainOf("clear"));
    }

    [Fact]
    public void IndoorsMufflesTheStreet()
    {
        var outside = SoundRules.Mix(9, 0.7f, 3, 0);
        var inside = SoundRules.Mix(9, 0.7f, 3, 1);
        Assert.True(inside.Birds < outside.Birds && inside.Wind < outside.Wind);
        Assert.True(inside.Room > 0.3f && outside.Room == 0);
        Assert.Equal(20000, outside.MuffleHz, 0);
        Assert.Equal(900, inside.MuffleHz, 0);
        Assert.True(SoundRules.Muffle(0.5f) < 6000 && SoundRules.Muffle(0.5f) > 2000);
    }

    [Fact]
    public void GainsStayInRange()
    {
        for (float h = 0; h < 24; h += 0.5f)
            foreach (var rain in new[] { 0f, 0.7f, 1f })
                foreach (var wind in new[] { 0f, 1.4f, 7f, 20f })
                    foreach (var inside in new[] { 0f, 1f })
                    {
                        var m = SoundRules.Mix(h, rain, wind, inside);
                        foreach (var g in new[] { m.Birds, m.Crickets, m.Wind, m.Rain, m.Room, m.MusicDay, m.MusicNight })
                            Assert.InRange(g, 0, 1);
                    }
    }

    [Fact]
    public void StepsBySurface()
    {
        Assert.Equal("floor", SoundRules.Surface(true, "AshLawn"));
        Assert.Equal("grass", SoundRules.Surface(false, "AshLawn"));
        Assert.Equal("street", SoundRules.Surface(false, "Ground"));
        Assert.Equal("street", SoundRules.Surface(false, null));
        Assert.Equal("floor", SoundRules.Surface(false, "Porch_Wood"));
    }

    [Fact]
    public void StepsFadeWithDistance()
    {
        Assert.True(SoundRules.StepGain(1, true) > SoundRules.StepGain(1, false));
        Assert.True(SoundRules.StepGain(3, false) > SoundRules.StepGain(10, false));
        Assert.Equal(0, SoundRules.StepGain(16, false));
    }

    [Fact]
    public void SettingsAreQuietByDefaultAndRepaired()
    {
        var d = SoundSettings.FromJson(null);
        Assert.True(d.Music < 0.5f && d.Master <= 0.8f);
        var back = SoundSettings.FromJson(new SoundSettings { Music = 0.25f }.ToJson());
        Assert.Equal(0.25f, back.Music);
        var bad = SoundSettings.FromJson("{\"music\": 7, \"master\": -1}");
        Assert.Equal(d.Music, bad.Music);
        Assert.Equal(d.Master, bad.Master);
        Assert.Equal(d.Music, SoundSettings.FromJson("not json").Music);
        Assert.Equal(-80, SoundSettings.BusDb(0));
        Assert.Equal(0, SoundSettings.BusDb(1), 4);
        Assert.True(SoundSettings.BusDb(0.5f) < -10);
        // New Voice & Activity controls default cleanly and survive round-trip / old JSON without them.
        Assert.InRange(d.Voice, 0.5f, 1.0f);
        Assert.InRange(d.Activity, 0.4f, 1.0f);
        var custom = SoundSettings.FromJson(new SoundSettings { Voice = 0.35f, Activity = 0.45f }.ToJson());
        Assert.Equal(0.35f, custom.Voice);
        Assert.Equal(0.45f, custom.Activity);
        var oldSave = SoundSettings.FromJson("{\"master\":0.7,\"music\":0.3,\"ambience\":0.5,\"effects\":0.6,\"interface\":0.4}");
        Assert.Equal(d.Voice, oldSave.Voice);
        Assert.Equal(d.Activity, oldSave.Activity);
    }

    [Fact]
    public void VoiceAndActivityFadeWithDistance()
    {
        Assert.True(SoundRules.VoiceGain(1, true) > SoundRules.VoiceGain(1, false));
        Assert.True(SoundRules.VoiceGain(2, false) > SoundRules.VoiceGain(10, false));
        Assert.Equal(0, SoundRules.VoiceGain(18, false));
        Assert.True(SoundRules.ActivityGain(1) > SoundRules.ActivityGain(9));
        Assert.Equal(0, SoundRules.ActivityGain(18));
    }

    [Fact]
    public void MusicLayersFollowDayAndMoodWithoutClipping()
    {
        var morn = SoundRules.MusicLayers(9f, 0f, 0f);
        var eve = SoundRules.MusicLayers(19f, 0f, 0f);
        var night = SoundRules.MusicLayers(2f, 0f, 0f);
        Assert.True(morn.MorningBed > 0.9f && morn.EveningBed < 0.05f && morn.NightBed < 0.05f);
        Assert.True(eve.EveningBed > 0.9f && eve.MorningBed < 0.05f && eve.NightBed < 0.05f);
        Assert.True(night.NightBed > 0.9f && night.MorningBed < 0.05f && night.EveningBed < 0.05f);

        // Continuous across midnight and all gains stay in [0, 1].
        var beforeMid = SoundRules.MusicLayers(23.9f, 0f, 0f);
        var afterMid = SoundRules.MusicLayers(0.1f, 0f, 0f);
        Assert.Equal(beforeMid.NightBed, afterMid.NightBed, 3);

        // Trouble swells trouble layer and ducks bright melody; tenderness swells tenderness layer.
        var trouble = SoundRules.MusicLayers(10f, 0.9f, 0f);
        var tender = SoundRules.MusicLayers(19f, 0f, 0.9f);
        Assert.True(trouble.Trouble > 0.7f && trouble.MorningMelody < morn.MorningMelody);
        Assert.True(tender.Tenderness > 0.65f);

        // When both trouble and tenderness are high, trouble takes precedence so harmonies don't clash.
        var both = SoundRules.MusicLayers(19f, 1.0f, 1.0f);
        Assert.True(both.Trouble > both.Tenderness * 3f);

        for (float h = 0; h < 24; h += 0.5f)
        {
            var m = SoundRules.MusicLayers(h, 0f, 0f);
            Assert.Equal(1f, m.MorningBed + m.EveningBed + m.NightBed, 4);
            foreach (var g in new[] { m.MorningBed, m.MorningMelody, m.EveningBed, m.EveningMelody, m.NightBed, m.NightMelody, m.Trouble, m.Tenderness })
                Assert.InRange(g, 0f, 1f);
        }
    }

    [Fact]
    public void SharedMusicOffsetLocksPairedLayersOnExactBeat()
    {
        // Morning (75 BPM, bar = 3.2s): 21-bar bed (67.2s) & 26-bar melody (83.2s)
        double bar = 3.2;
        double bedLen = 21 * bar;
        double melLen = 26 * bar;
        foreach (double t in new[] { 0.0, 4.75, 67.2, 123.45, 999.9, 3600.125 })
        {
            double bOff = SoundRules.SharedMusicOffset(t, bedLen);
            double mOff = SoundRules.SharedMusicOffset(t, melLen);
            Assert.InRange(bOff, 0, bedLen);
            Assert.InRange(mOff, 0, melLen);
            double pb = bOff % bar;
            double pm = mOff % bar;
            double diff = Math.Abs(pb - pm);
            diff = Math.Min(diff, bar - diff);
            Assert.True(diff < 1e-3, $"Phase mismatch at t={t}: bed={pb}, mel={pm}");
        }
    }

    [Fact]
    public void ClassifyPaceHandlesPauseNormalFastAndSkip()
    {
        Assert.Equal(SoundRules.PlaybackPace.Paused, SoundRules.ClassifyPace(0, 1, 0));
        Assert.Equal(SoundRules.PlaybackPace.Paused, SoundRules.ClassifyPace(1.5, 0, 0));
        Assert.Equal(SoundRules.PlaybackPace.Normal, SoundRules.ClassifyPace(1.5, 1, 0.05));
        Assert.Equal(SoundRules.PlaybackPace.Fast, SoundRules.ClassifyPace(4.5, 1, 0.15));
        Assert.Equal(SoundRules.PlaybackPace.Fast, SoundRules.ClassifyPace(9.0, 1, 0.30));
        Assert.Equal(SoundRules.PlaybackPace.Skip, SoundRules.ClassifyPace(1.5, 1, 15.0));
        Assert.Equal(SoundRules.PlaybackPace.Skip, SoundRules.ClassifyPace(1.5, 1, -2.0));
        Assert.True(SoundRules.CrowdDuckDb(4) < SoundRules.CrowdDuckDb(1));
    }

    [Fact]
    public void SimThreadPublishesSnapshotImmediatelyWhenPaceDropsToZero()
    {
        using var sim = new Hearth.Core.Sim.SimThread(Hearth.Core.Sim.Worlds.CreateLane(7));
        Assert.Equal(1.0, sim.Latest().Pace, 4);
        sim.Pace = 0;
        // Advance with NO queued commands: Pace=0 must still publish so Soundscape pauses immediately.
        sim.Advance(0.05);
        Assert.Equal(0.0, sim.Latest().Pace, 4);
        sim.Pace = 1;
        sim.Advance(0.05);
        Assert.Equal(1.0, sim.Latest().Pace, 4);
    }

    [Fact]
    public void MusicDriftServoCorrectsSmallDriftAcrossWraparoundAndSeeksOnLargeDrift()
    {
        double len = 67.2;
        // Inside 12 ms deadband -> exact unity pitch, no seek.
        float p0 = SoundRules.MusicDriftPitchScale(10.005, 10.000, len, out bool seek0);
        Assert.False(seek0);
        Assert.Equal(1.0f, p0, 5);

        // Ahead by +60 ms -> gently slow down (< 1.0, within 0.995..1.005).
        float pAhead = SoundRules.MusicDriftPitchScale(10.060, 10.000, len, out bool seekAhead);
        Assert.False(seekAhead);
        Assert.InRange(pAhead, 0.995f, 0.9995f);

        // Behind across loop wraparound (actual=67.16 vs target=0.02 -> err=-0.06s) -> gently speed up (> 1.0).
        double wrapErr = SoundRules.MusicPhaseError(67.16, 0.02, len);
        Assert.InRange(wrapErr, -0.061, -0.059);
        float pBehind = SoundRules.MusicDriftPitchScale(67.16, 0.02, len, out bool seekBehind);
        Assert.False(seekBehind);
        Assert.InRange(pBehind, 1.0005f, 1.005f);

        // Large drift (> 220 ms) -> snap seek, unity pitch.
        float pBig = SoundRules.MusicDriftPitchScale(10.40, 10.00, len, out bool seekBig);
        Assert.True(seekBig);
        Assert.Equal(1.0f, pBig, 5);
    }
}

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
    }
}

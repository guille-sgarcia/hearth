using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Menu;
using Hearth.View;
using Xunit;

namespace Hearth.Core.Tests.Menu;

public class SettingsTests
{
    [Theory]
    [InlineData(PictureQuality.Low, true)]
    [InlineData(PictureQuality.Medium, true)]
    [InlineData(PictureQuality.High, false)]
    public void OnlyHighUsesMultisampling(PictureQuality quality, bool fxaa) => Assert.Equal(fxaa, quality.UsesFxaa());

    [Theory]
    [InlineData(PictureQuality.Low, 2, 0.1f, false)]
    [InlineData(PictureQuality.Medium, 2, 0.3f, false)]
    [InlineData(PictureQuality.High, 4, 0.1f, true)]
    public void SunShadowsFollowThePreset(PictureQuality quality, int maps, float first, bool blend) =>
        Assert.Equal((maps, first, blend), quality.SunShadows());

    [Fact]
    public void SettingsComeBackAsTheyWereKept()
    {
        var kept = new GameSettings { TextSize = 1.3, Interface = 1.25, ReducedMotion = true, PopAmount = GameSettings.FEW, EdgePan = true, PanSpeed = 1.5, AutosaveMinutes = 0, Keys = new() { ["build"] = "H" } };
        Assert.Equal(kept.ToJson(), GameSettings.FromJson(kept.ToJson()).ToJson());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("{")]
    [InlineData("null")]
    [InlineData("[1]")]
    [InlineData("{\"textSize\":90,\"interface\":-4,\"panSpeed\":0,\"autosaveMinutes\":-1,\"popAmount\":\"lots\"}")]
    public void DamagedSettingsReadAsTheDefaults(string? text) => Assert.Equal(new GameSettings().ToJson(), GameSettings.FromJson(text).ToJson());

    [Fact]
    public void TheOlderHudFileIsTakenOverOnce()
    {
        var old = "{\"scale\":1.5,\"pops\":false}";
        var taken = GameSettings.FromJson(null, old);
        Assert.Equal((1.5, GameSettings.NONE), (taken.Interface, taken.PopAmount));
        Assert.Equal(0, GameSettings.FromJson(new GameSettings().ToJson(), old).Interface);
        Assert.Equal(0, GameSettings.FromJson(null, "{\"scale\":\"big\"}").Interface);
        Assert.Equal(0, GameSettings.FromJson(null, "7").Interface);
    }

    [Fact]
    public void FewLinesKeepWhatMattersAndWhatGoesWrong()
    {
        var few = new GameSettings { PopAmount = GameSettings.FEW };
        Assert.True(few.Shows("goal", true));
        Assert.True(few.Shows("mood", false));
        Assert.False(few.Shows("bond", true));
        Assert.False(new GameSettings { PopAmount = GameSettings.NONE }.Shows("goal", true));
        Assert.True(new GameSettings().Shows("bond", true));
    }

    [Fact]
    public void EveryActionHasItsOwnKey()
    {
        var keys = KeyBinds.ACTIONS.SelectMany((a) => new[] { a.Default, a.Also }).Where((k) => k.Length > 0).ToList();
        Assert.Equal(keys.Count, keys.Distinct().Count());
        Assert.Equal(KeyBinds.ACTIONS.Count, KeyBinds.ACTIONS.Select((a) => a.Id).Distinct().Count());
        var binds = new KeyBinds();
        Assert.Equal("pause", binds.ActionOf("Space"));
        Assert.Equal("people", binds.ActionOf("P"));
        Assert.Null(binds.ActionOf("Escape"));
        Assert.Null(binds.ActionOf(""));
    }

    [Fact]
    public void AKeyThatIsTakenIsTraded()
    {
        var binds = new KeyBinds();
        Assert.True(binds.Bind("build", "J", out var traded));
        Assert.Equal("journal", traded);
        Assert.Equal(("J", "B"), (binds.KeyOf("build"), binds.KeyOf("journal")));
        Assert.False(binds.Bind("build", "Escape", out _));
        Assert.False(binds.Bind("nothing", "X", out _));
        Assert.True(binds.Bind("news", "P", out traded));
        Assert.Equal("people", traded);
        Assert.Equal("news", binds.ActionOf("P"));
        Assert.Equal("pause", binds.ActionOf("Space"));
        var again = KeyBinds.From(binds.Changed());
        Assert.All(KeyBinds.ACTIONS, (a) => Assert.Equal(binds.KeyOf(a.Id), again.KeyOf(a.Id)));
        binds.Reset();
        Assert.Empty(binds.Changed());
    }

    [Fact]
    public void KeptKeysThatMakeNoSenseAreDropped()
    {
        var binds = KeyBinds.From(new Dictionary<string, string> { ["fly"] = "X", ["build"] = "Escape", ["journal"] = "Zork" }, (key) => key != "Zork");
        Assert.Empty(binds.Changed());
        Assert.Empty(KeyBinds.From(new Dictionary<string, string> { ["build"] = "J" }).Changed());
        Assert.Empty(KeyBinds.From(null).Changed());
    }

    [Fact]
    public void AnActionThatCameLaterGivesWayToThePlayersOwnKey()
    {
        var binds = KeyBinds.From(new Dictionary<string, string> { ["journal"] = "T" });
        Assert.Equal("T", binds.KeyOf("journal"));
        Assert.NotEqual("T", binds.KeyOf("ring"));
        Assert.Equal(KeyBinds.ACTIONS.Count, KeyBinds.ACTIONS.Select((a) => binds.KeyOf(a.Id)).Distinct().Count());
    }

    [Fact]
    public void AnAutosaveComesAfterSoMuchPlay()
    {
        var clock = new AutosaveClock();
        var times = 0;
        for (var i = 0; i < 60 * 11; i++) if (clock.Tick(1, true, 5)) times++;
        Assert.Equal(2, times);
        // Held, or switched off, it waits.
        for (var i = 0; i < 6000; i++) Assert.False(clock.Tick(1, false, 5));
        for (var i = 0; i < 6000; i++) Assert.False(clock.Tick(1, true, 0));
        Assert.False(clock.Tick(100000, true, 5));
    }
}

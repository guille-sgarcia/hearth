using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using Hearth.Core.Sim;
using Hearth.Hud.Glass;
using Xunit;

namespace Hearth.Core.Tests.Hud;

public class ActionIconsTests
{
    [Theory]
    [InlineData("present", "Give a real present · 30 marks", "gift")]
    [InlineData("lie", "Lie about cooking", "mask-sad")]
    [InlineData("insult", "Insult their manners", "thumbs-down")]
    [InlineData("favour", "Ask for help with chores", "broom")]
    [InlineData("betray_secret:ren", "Betray Ren's secret", "lock-key-open")]
    [InlineData("introduce:ren", "Introduce to Ren", "hand-waving")]
    [InlineData("topic:work", "Work at the bakery", "briefcase")]
    [InlineData("topic:memory", "Old times", "clock")]
    [InlineData("opening:print-morning", "Mention the print shop", "storefront")]
    [InlineData("chat", "Chat", "chat-circle-dots")]
    [InlineData("play", "Play guitar", "guitar")]
    [InlineData("play", "Play together", "game-controller")]
    [InlineData("work", "Work", "briefcase")]
    [InlineData("wash-up", "Wash up", "shower")]
    // What is running or waiting has only its words.
    [InlineData("", "Lie about cooking", "mask-sad")]
    [InlineData("", "Give a real present · 30 marks", "gift")]
    [InlineData("", "Cook a proper meal", "cooking-pot")]
    public void WhatItIsDecidesBeforeTheWords(string id, string label, string icon) => Assert.Equal(icon, ActionIcons.For(id, label));

    [Fact]
    public void EveryOfferOfAThingHasItsPicture()
    {
        var bare = ObjectActions.EveryOffer.Concat(LiveOffers.EveryOffer).Where((o) => ActionIcons.For(o.Offer.Id, o.Offer.Label) == ActionIcons.None).Select((o) => $"{o.Offer.Id} \"{o.Offer.Label}\"").Distinct();
        Assert.Empty(bare);
    }

    [Fact]
    public void EveryPictureIsThere()
    {
        var icons = Path.Combine(Path.GetDirectoryName(Here())!, "../../ui/icons");
        var names = ObjectActions.EveryOffer.Concat(LiveOffers.EveryOffer).Select((o) => ActionIcons.For(o.Offer.Id, o.Offer.Label))
            .Concat(new[] { "present", "lie", "insult", "favour", "betray_secret:a", "tell_secret", "challenge_lie", "warn:a", "introduce:a", "plan_date", "propose", "wedding", "breakup", "topic:event", "topic:complain" }.Select((id) => ActionIcons.For(id, "")));
        Assert.Empty(names.Distinct().Where((name) => !File.Exists(Path.Combine(icons, name + ".svg"))));
    }

    static string Here([CallerFilePath] string path = "") => path;

    [Fact]
    public void OnlyAGoodMoodSmiles()
    {
        var good = new[] { "content", "cheerful", "happy" };
        Assert.Equal(good.Order(), Moods.EMOTIONS.Where((mood) => ActionIcons.Emotion(mood) == "smiley").Order());
    }
}

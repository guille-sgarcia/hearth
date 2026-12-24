using System;
using System.IO;
using System.Linq;
using Hearth.Anim;
using Xunit;

public class HeldPropsTests
{
    static string Repo()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "public", "models"))) dir = dir.Parent;
        Assert.NotNull(dir);
        return dir!.FullName;
    }

    [Fact]
    public void EveryHeldThingIsAnExistingPropOrIsNotDrawn()
    {
        var models = Path.Combine(Repo(), "public", "models");
        foreach (var prop in HeldProps.All)
        {
            Assert.True(File.Exists(Path.Combine(models, prop.Model)), $"{prop.Item}: {prop.Model} is not in public/models");
            Assert.True(prop.Hand is 1 or -1);
            Assert.InRange(prop.Scale, 0.3f, 1.5f);
        }
        // Everything Live.Held names is drawn.
        foreach (var item in new[] { "book", "plate", "groceries", "umbrella", "baby" }) Assert.NotNull(HeldProps.For(item));
        Assert.Empty(HeldProps.Undrawn);
        // An umbrella stays upright, held by its grip and not by the foot of the handle.
        Assert.True(HeldProps.For("umbrella")!.Level);
        Assert.InRange(HeldProps.For("umbrella")!.Grip, 0.08f, 0.2f);
        Assert.Null(HeldProps.For(null));
        // A plate is carried flat, not turned with the palm (it stood on its rim like a disc).
        Assert.True(HeldProps.For("plate")!.Level);
        Assert.True(HeldProps.For("plate")!.Carried);
        Assert.Empty(HeldProps.All.Select((p) => p.Item).Intersect(HeldProps.Undrawn));
    }

    [Fact]
    public void AnUmbrellasColourIsThePersonsOwnAndTheStreetHasSeveral()
    {
        var residents = new[] { "mira", "jonah", "adele", "ren", "nia", "soren", "maren", "tess", "hugo" };
        foreach (var id in residents)
        {
            Assert.Contains(HeldProps.UmbrellaColour(id), HeldProps.UmbrellaColours);
            Assert.Equal(HeldProps.UmbrellaColour(id), HeldProps.UmbrellaColour(new string(id.ToCharArray())));
        }
        Assert.True(residents.Select(HeldProps.UmbrellaColour).Distinct().Count() == HeldProps.UmbrellaColours.Count);
        // The first five drawn together all differ.
        Assert.Equal(5, residents.Take(5).Select(HeldProps.UmbrellaColour).Distinct().Count());
        // (Pinned: a changed hash would swap everyone's umbrella on an old save.)
        Assert.Equal("#2c3f63", HeldProps.UmbrellaColour("mira"));
    }
}

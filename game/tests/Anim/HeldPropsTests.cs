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
        // What Live.Held names: three drawn, the umbrella not (there is no umbrella prop).
        foreach (var item in new[] { "book", "plate", "groceries" }) Assert.NotNull(HeldProps.For(item));
        Assert.Null(HeldProps.For("umbrella"));
        Assert.Contains("umbrella", HeldProps.Undrawn);
        Assert.Null(HeldProps.For(null));
        // A plate is carried flat, not turned with the palm (it stood on its rim like a disc).
        Assert.True(HeldProps.For("plate")!.Level);
        Assert.True(HeldProps.For("plate")!.Carried);
        Assert.Empty(HeldProps.All.Select((p) => p.Item).Intersect(HeldProps.Undrawn));
    }
}

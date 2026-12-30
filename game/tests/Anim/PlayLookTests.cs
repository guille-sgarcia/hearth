using System;
using System.IO;
using System.Linq;
using Hearth.Core.Sim.Look;
using Hearth.Core.Tests.Building;
using Hearth.People;
using Hearth.People.LookData;
using Xunit;

namespace Hearth.Tests.Anim;

[CollectionDefinition("Play wardrobe", DisableParallelization = true)]
public sealed class PlayWardrobeCollection { }

[Collection("Play wardrobe")]
public sealed class PlayLookTests
{
    [Fact]
    public void EverydaySetsSurviveCatalogueProjection()
    {
        var catalog = LookData.CATALOGUE;
        var presets = PlayWardrobe.Presets(catalog).ToArray();
        Assert.Equal(12, presets.Select(p => p.Id).Distinct().Count());
        foreach (string frame in new[] { "feminine", "masculine" })
        {
            var person = LookMigrate.PlainLook(frame, catalog).Person;
            foreach (var (set, preset) in PlayWardrobe.Collection.Zip(presets))
            {
                var outfit = preset.Outfits["everyday"].ToOutfit("day");
                var a = Hearth.Core.Sim.Appearance.FromRender(LookProject.LookFor(person, outfit, catalog));
                Assert.Equal(set.Top, a.TopStyle);
                Assert.Equal(set.Main, a.Top, ignoreCase: true);
                Assert.Equal(set.Print, a.Print);
                if (set.Top != "dress") Assert.Equal(set.Bottom, a.BottomStyle);
                Assert.Equal(set.Shoes, a.ShoeStyle);
            }
        }
    }

    [Fact]
    public void EarlierSaveStillDressesOnTheSculpt()
    {
        string root = Gltf.RepoRoot();
        HumanAsset.Load(Path.Combine(root, "public/models/human.bin"));
        Sculpt.Path = Path.Combine(root, "game/people/heads.bin");
        var world = Hearth.Core.Sim.SaveFormat.LoadWorld(File.ReadAllText(Path.Combine(root, "game/tests/fixtures/save-seed7-6h.json")));
        bool before = Sculpt.On;
        try
        {
            Sculpt.On = true;
            foreach (var agent in world.Agents)
            {
                var map = agent.Appearance.ToRender();
                var drawn = Appearance.FromJson(System.Text.Json.JsonSerializer.Serialize(map.Keys.ToDictionary(k => k, k => map[k])));
                var person = PersonShape.Shape(Individual.Known(drawn, agent.Id), 0);
                Assert.True(person.Human.Positions.All(float.IsFinite));
                Assert.True(person.Plan.Marks.Crown > person.EyeL.Y);
            }
        }
        finally { Sculpt.On = before; }
    }
}

using System;
using System.Collections.Generic;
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
                Assert.Equal(set.Contrast, a.TopAccent, ignoreCase: true);
                var child = YoungLook.Apply(a, 7);
                Assert.DoesNotContain(child.TopStyle, new[] { "croptop", "tank" });
                Assert.NotEqual("mini", child.BottomStyle);
            }
        }
    }

    [Fact]
    public void PinnedBunKeepsItsCrownAtEveryDistance()
    {
        var head = new HairLocks.Head
        {
            Style = "tie", Feminine = true, Rx = 0.085f, Ry = 0.112f, Rz = 0.105f, Cy = 0.13f,
            Under = (_, _, _) => 0, Body = (_, _, _) => 0, Line = (_, _, _) => 0,
        };
        var locks = new List<HairLocks.Lock>();
        Groom.Chignon(new Godot.Vector3(0, 0.22f, -0.07f), locks);
        var mesh = HairLocks.Mesh(head, locks);
        int count = mesh.Indices.Count;
        foreach (var indices in mesh.Far)
        {
            Assert.InRange(indices.Count, 3, count);
            Assert.Equal(0, indices.Count % 3);
            var points = indices.Select(i => mesh.Positions[i]).ToArray();
            Assert.All(points, p => Assert.True(p.IsFinite()));
            Assert.True(points.Max(p => p.Y) > head.Cy + head.Ry + 0.032f);
            Assert.True(points.Max(p => p.X) - points.Min(p => p.X) > 0.085f);
            count = indices.Count;
        }
    }

    [Fact]
    public void CloseCoilsTravelAlongTheCrownBeforeTuckingBackIn()
    {
        // A round scalp makes it possible to measure the real generator's
        // tangential reach separately from its raised, rounded shell.
        static float Scalp(float x, float y, float z) => new Godot.Vector3(x, y - 0.125f, z).Length() - 0.1f;
        var head = new HairLocks.Head
        {
            Style = "coils", Feminine = true, Rx = 0.1f, Ry = 0.1f, Rz = 0.1f, Cy = 0.125f,
            Under = Scalp, Body = Scalp, Line = (_, y, _) => y - 0.125f
        };
        var crown = HairLocks.Plan(head, 7)!.Where(p => p.Coil != null && p.Points[0].Y > 0.19f).ToList();
        Assert.NotEmpty(crown);
        var reach = crown.Average(p =>
        {
            var d = p.Points[(p.Points.Count - 1) / 3] - p.Points[0];
            var normal = p.Normals[0];
            return (d - normal * d.Dot(normal)).Length();
        });
        Assert.InRange(reach, 0.0015f, 0.0029f);
    }

    [Theory]
    [InlineData("locs")]
    [InlineData("coils")]
    public void TexturedLocksKeepTheirLengthAtEveryDistance(string style)
    {
        var head = new HairLocks.Head
        {
            Style = style, Feminine = true, Rx = 0.085f, Ry = 0.112f, Rz = 0.105f, Cy = 0.13f,
            Under = (_, _, _) => 0, Body = (_, _, _) => 0, Line = (_, _, _) => 0,
        };
        var paths = new List<HairLocks.Lock>();
        float length = style == "locs" ? 0.26f : 0.035f;
        for (int i = 0; i < 20; i++)
        {
            var path = new HairLocks.Lock { Points = [], Normals = [], Seed = i / 20f };
            if (style == "coils") path.Coil = (0.004f, 2.5f, 0.002f);
            for (int j = 0; j <= 32; j++)
            {
                path.Points.Add(new Godot.Vector3(0.09f, 0.18f - length * j / 32, 0.004f * i));
                path.Normals.Add(Godot.Vector3.Right);
            }
            paths.Add(path);
        }
        var locks = style == "locs" ? Groom.Locs(paths) : paths;
        var mesh = HairLocks.Mesh(head, locks);
        foreach (var indices in mesh.Far.Prepend(mesh.Indices))
        {
            Assert.NotEmpty(indices);
            var points = indices.Select(i => mesh.Positions[i]).ToArray();
            Assert.All(points, p => Assert.True(p.IsFinite()));
            Assert.True(points.Max(p => p.Y) - points.Min(p => p.Y) >= 0.95f * length);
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

using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Js;
using Hearth.Core.Sim;
using Hearth.Core.Sim.Look;
using Xunit;

namespace Hearth.Core.Tests.Sim.Look;

/// <summary>test/look-random.test.ts.</summary>
public class LookRandomTests
{
    static readonly Catalogue CAT = LookData.CATALOGUE;
    static readonly Wearing AT = new() { Occasion = "everyday", Outfit = "everyday-1" };
    static Func<double> S(double seed) => new RngStream(seed).Next;
    static string J(object? v) => LookCheck.Canon(v);
    static readonly HashSet<string> ALL = new(LookRandom.RANDOM_PARTS);

    static List<Pick> AllPicks(LookV2 look)
    {
        var p = look.Person;
        var output = new List<Pick?> { p.Hair, p.Brows, p.FacialHair };
        output.AddRange(p.Makeup.Values);
        output.AddRange(p.Details.Values);
        output.AddRange(p.Tattoos.Values);
        output.AddRange(p.Piercings.Values);
        foreach (var occ in LookSlots.OCCASIONS)
            foreach (var o in look.Outfits[occ])
            {
                output.AddRange(o.Wear.Values);
                output.AddRange(o.Acc.Values);
            }
        return output.Where((x) => x != null).Select((x) => x!).ToList();
    }

    static string PartOf(LookV2 look, string part)
    {
        var p = look.Person;
        object? value = part switch
        {
            "body" => ShapeKeys.BODY_KEYS.Select((k) => p.Shape[k]).ToList(),
            "face" => p.Shape.Where((kv) => !ShapeKeys.BODY_KEYS.Contains(kv.Key)).Select((kv) => new object[] { kv.Key, kv.Value }).ToList(),
            "skin" => p.Skin,
            "eyes" => p.Eyes,
            "hair" => new object[] { p.Hair, p.HairColor },
            "brows" => p.Brows,
            "facialHair" => p.FacialHair,
            "makeup" => p.Makeup,
            "details" => p.Details,
            "tattoos" => p.Tattoos,
            "piercings" => p.Piercings,
            "accessories" => LookSlots.OCCASIONS.Select((o) => look.Outfits[o].Select((x) => x.Acc).ToList()).ToList(),
            "outfits" => LookSlots.OCCASIONS.Select((o) => look.Outfits[o].Select((x) => x.Wear).ToList()).ToList(),
            "currentOutfit" => look.Outfits["everyday"][0],
            _ => throw new ArgumentException(part),
        };
        return J(value);
    }

    [Fact]
    public void LeavesLockedOrUnchosenPartsExactlyAsTheyWere()
    {
        var parts = LookRandom.RANDOM_PARTS;
        for (var seed = 1; seed <= 40; seed++)
        {
            var b = LookRandom.RandomLook(CAT, S(seed));
            var second = JsJson.CloneExact(b.Outfits["party"][0]);
            second.Id = "party-2";
            second.Name = "Second";
            b.Outfits["party"] = b.Outfits["party"].Append(second).ToList();
            var chosen = parts.Where((_, i) => ((seed >> (i % 5)) & 1) != 0 || i % 3 == seed % 3).ToList();
            var after = LookRandom.Randomize(b, new HashSet<string>(chosen), AT, CAT, S(seed + 1000));
            foreach (var part in parts)
            {
                if (chosen.Contains(part)) continue;
                if (part == "currentOutfit" && (chosen.Contains("outfits") || chosen.Contains("accessories"))) continue;
                if ((part == "outfits" || part == "accessories") && chosen.Contains("currentOutfit"))
                {
                    foreach (var occ in LookSlots.OCCASIONS)
                        for (var i = 0; i < b.Outfits[occ].Count; i++)
                        {
                            if (occ == "everyday" && i == 0) continue;
                            var o = b.Outfits[occ][i];
                            var a = after.Outfits[occ][i];
                            Assert.Equal(J(part == "outfits" ? o.Wear : o.Acc), J(part == "outfits" ? a.Wear : a.Acc));
                        }
                    continue;
                }
                Assert.True(PartOf(b, part) == PartOf(after, part), $"seed {seed} part {part}");
            }
            Assert.Equal(b.Person.Frame, after.Person.Frame);
            Assert.Equal(b.Person.WearPref, after.Person.WearPref);
        }
    }

    [Fact]
    public void OnlyOutfitsTickedKeepsPersonIdsNamesAndOverrides()
    {
        var b = LookRandom.RandomLook(CAT, S(7));
        var withName = JsJson.CloneExact(b.Outfits["party"][0]);
        withName.Name = "Night out";
        withName.Hair = new Pick { Id = "hair.bob" };
        b.Outfits["party"] = new List<Outfit> { withName };
        var after = LookRandom.Randomize(b, new HashSet<string> { "outfits" }, AT, CAT, S(8));
        Assert.Same(b.Person, after.Person);
        Assert.Equal(withName.Id, after.Outfits["party"][0].Id);
        Assert.Equal("Night out", after.Outfits["party"][0].Name);
        Assert.Equal("{\"id\":\"hair.bob\"}", J(after.Outfits["party"][0].Hair));
        Assert.Equal(J(withName.Acc), J(after.Outfits["party"][0].Acc));
    }

    [Fact]
    public void ProducesLooksThatValidateWithNoIssues()
    {
        for (var seed = 1; seed <= 120; seed++)
        {
            var look = LookRandom.RandomLook(CAT, S(seed));
            Assert.Empty(LookCheck.ValidIssues(look, CAT));
            var again = LookRandom.Randomize(look, ALL, new Wearing { Occasion = "party", Outfit = "party-1" }, CAT, S(seed * 3));
            Assert.Empty(LookCheck.ValidIssues(again, CAT));
        }
    }

    [Fact]
    public void IsDeterministicPerSeedAndDoesNotMutateItsInput()
    {
        var b = LookDefaults.NewLook("masculine", CAT, S(3));
        var copy = J(b);
        var a1 = LookRandom.Randomize(b, ALL, AT, CAT, S(11));
        var a2 = LookRandom.Randomize(b, ALL, AT, CAT, S(11));
        Assert.Equal(J(a1), J(a2));
        Assert.Equal(copy, J(b));
        Assert.Equal(J(LookRandom.RandomLook(CAT, S(5))), J(LookRandom.RandomLook(CAT, S(5))));
    }

    [Fact]
    public void LeansHairAndClothesTowardTheWearPreference()
    {
        foreach (var frame in new[] { "feminine", "masculine" })
        {
            var against = frame == "feminine" ? "masc" : "fem";
            var ok = 0;
            var total = 0;
            for (var seed = 1; seed <= 500; seed++)
            {
                var look = LookRandom.RandomLook(CAT, S(seed), frame);
                if (look.Person.WearPref != frame) continue;
                foreach (var p in new[] { look.Person.Hair }.Concat(look.Outfits["everyday"][0].Wear.Values))
                {
                    total++;
                    if (CAT.ById[p.Id].Lean != against) ok++;
                }
            }
            Assert.True((double)ok / total > 0.8, frame);
        }
    }

    [Fact]
    public void UsesOneMetalPerOutfitAtLeast80PercentOfTheTime()
    {
        var multi = 0;
        var same = 0;
        for (var seed = 1; seed <= 400; seed++)
        {
            var look = LookRandom.RandomLook(CAT, S(seed), "feminine");
            foreach (var occ in LookSlots.OCCASIONS)
            {
                var metals = look.Outfits[occ][0].Acc.Values.Select((p) => p?.C?.Get("metal")).Where((m) => !string.IsNullOrEmpty(m)).ToList();
                if (metals.Count < 2) continue;
                multi++;
                if (metals.Distinct().Count() == 1) same++;
            }
        }
        Assert.True(multi > 50);
        Assert.True((double)same / multi >= 0.8);
    }

    [Fact]
    public void KeepsShapesWithinTheSpreadAroundTheCentre()
    {
        var values = new List<double>();
        for (var seed = 1; seed <= 300; seed++)
        {
            var look = LookRandom.RandomLook(CAT, S(seed));
            foreach (var key in ShapeKeys.BODY_KEYS)
            {
                var v = look.Person.Shape[key];
                if (!Support.ShapeLive(key))
                {
                    Assert.Equal(0.5, v);
                    continue;
                }
                Assert.InRange(v, 0.08, 0.92);
                if (key == "weight") values.Add(v);
            }
        }
        var mean = values.Sum() / values.Count;
        var sd = Math.Sqrt(values.Sum((v) => (v - mean) * (v - mean)) / values.Count);
        var spread = ShapeKeys.SHAPE_DEF["weight"].Spread;
        Assert.True(Math.Abs(mean - 0.5) < 0.03);
        Assert.InRange(sd, spread * 0.75, spread * 1.25);
    }

    [Fact]
    public void NeverDrawsPlannedItemsWhenLiveOnly()
    {
        for (var seed = 1; seed <= 200; seed++)
            foreach (var pick in AllPicks(LookRandom.RandomLook(CAT, S(seed))))
                Assert.True(Support.ItemLive(CAT.ById[pick.Id], pick.V), pick.Id);
    }

    [Fact]
    public void MayDrawPlannedItemsWhenLiveOnlyIsFalseStillStructurallySound()
    {
        var planned = 0;
        for (var seed = 1; seed <= 60; seed++)
        {
            var look = LookRandom.Randomize(LookDefaults.NewLook("feminine", CAT, S(seed)), ALL, AT, CAT, S(seed), false);
            Assert.Empty(LookCheck.LookIssues(look, CAT, false));
            planned += AllPicks(look).Count((p) => !Support.ItemLive(CAT.ById[p.Id], p.V));
        }
        Assert.True(planned > 0);
    }

    [Fact]
    public void PiercingsFollowTheirOddsTattoosStayOff()
    {
        var counts = new int[3];
        for (var seed = 1; seed <= 500; seed++)
        {
            var look = LookRandom.RandomLook(CAT, S(seed));
            var n = look.Person.Piercings.Count;
            Assert.True(n <= 2);
            counts[n]++;
            foreach (var pick in look.Person.Piercings.Values) Assert.True(Support.ItemLive(CAT.ById[pick.Id]), pick.Id);
            Assert.Empty(look.Person.Tattoos);
        }
        Assert.InRange(counts[0] / 500.0, 0.6, 0.8);
        Assert.True(counts[1] > counts[2]);
        Assert.True(counts[2] > 0);
    }

    [Fact]
    public void RandomPickGivesALiveItemForASlotOrNullWhenNothingFits()
    {
        var person = LookDefaults.NewLook("feminine", CAT, S(1)).Person;
        for (var seed = 1; seed <= 30; seed++)
        {
            var top = LookRandom.RandomPick("top", person, "everyday", CAT, S(seed));
            Assert.Equal("top", CAT.ById[top!.Id].Slot);
            Assert.Equal("shoe.bare", LookRandom.RandomPick("shoes", person, "sleep", CAT, S(seed))!.Id);
            Assert.Null(LookRandom.RandomPick("wristL", person, "everyday", CAT, S(seed)));
        }
    }
}

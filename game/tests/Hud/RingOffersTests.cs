using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Sim;
using Hearth.Core.Tests.Sim;
using Hearth.Hud;
using Xunit;

namespace Hearth.Core.Tests.Hud;

public class RingOffersTests
{
    /// <summary>Walks every ring there is, and counts what is met.</summary>
    static RingOffers Check(HudCard card)
    {
        var rings = new RingOffers(card);
        var met = new List<string>();
        void Walk(string ring, int page)
        {
            var pills = rings.Ring(ring, page);
            Assert.InRange(pills.Count, 1, RingOffers.Most);
            Assert.Equal(ring.Length > 0 || page > 0, pills[^1].Back);
            foreach (var pill in pills)
            {
                if (pill.Item != null) met.Add(pill.Item.Id);
                else if (!pill.Back) Walk(pill.Opens, pill.Page);
            }
            // What cannot be done never stands before what can.
            var can = pills.Where((p) => p.Item != null).Select((p) => p.Item!.Refusal == null && !p.Item.Disabled).ToList();
            if (ring.Length > 0 || card.Kind != "person") Assert.Equal(can.OrderByDescending((c) => c), can);
        }
        Walk("", 0);
        Assert.Equal(card.Items.Concat(card.Topics).Select((i) => i.Id).Order(), met.Order());
        return rings;
    }

    [Fact]
    public void EveryRealOfferIsMetOnce()
    {
        for (var seed = 1; seed <= 8; seed++)
        {
            var world = ReactionTests.Calm(seed);
            var mira = world.Agents.First((a) => a.Id == "mira");
            var jonah = world.Agents.First((a) => a.Id == "jonah");
            var soren = world.Agents.First((a) => a.Id == "soren");
            var adele = world.Agents.First((a) => a.Id == "adele");
            HudCard Read(Agent agent) => HudCapture.CardFor(world, mira, SocialOffers.PERSON_TARGET + agent.Id)!;
            Assert.Equal("Brother", Read(jonah).Kin);
            foreach (var other in world.Agents.Where((a) => a != mira)) Check(Read(other));
            Town.Ensure(world).Rhythm = true;
            Family.Ensure(world);
            Life.Couple(world, mira, soren, "living");
            Check(Read(soren));
            var child = Expect.Give(world, mira.Id, soren.Id, 8, "Pia", "feminine");
            Check(Read(world.Agents.Single((a) => a.Id == child)));
            jonah.Needs.Social = adele.Needs.Social = 20;
            SocialModel.FormGroup(world, [jonah.Id, adele.Id], "stand", "kind", jonah.Id, adele.Id, 12);
            var busy = Read(jonah);
            Assert.Equal("join", Check(busy).Ring("")[0].Item?.Id);
            foreach (var thing in world.Objects.Where((o) => ObjectActions.OffersFor(o).Count > 0).Take(60))
                if (HudCapture.CardFor(world, mira, thing.Id) is { Items.Count: > 0 } card) Check(card);
        }
    }

    static HudCard Person(params string[] ids) => new("person:test", "person", "Test", "", ids.Select((id) => new HudCardItem(id, id, false, "")).ToList(), 0, 0, 0, 0, 0, 0)
    {
        Topics = [new("topic:small_talk", "Small talk", false, ""), new("topic:weather", "Weather", false, ""), new("topic:work", "Work", false, "")],
    };

    [Fact]
    public void APersonHasTheFourWaysOn()
    {
        var card = Person("chat", "kind", "walk", "joke", "meal", "confide", "gift", "present", "plan_date", "child", "lie", "argue", "future");
        var rings = Check(card);
        var root = rings.Ring("");
        Assert.Equal("topic:small_talk", root[0].Item!.Id);
        Assert.Equal(RingOffers.Groups, root.Where((p) => p.Item == null).Select((p) => p.Opens));
        Assert.Contains(rings.Ring(RingOffers.FRIENDLY), (p) => p.Item?.Id == "future");
        Assert.DoesNotContain(rings.Ring(RingOffers.FRIENDLY), (p) => p.Item?.Id == "lie");
    }

    [Fact]
    public void WhatIsRefusedStaysWithItsReason()
    {
        var card = Person("chat", "kind", "gift", "present");
        card.Items.Add(new("kiss", "Kiss", false, "") { Refusal = "Too soon" });
        card.Items.Add(new("propose", "Propose", false, "") { Refusal = "Too soon" });
        var romance = Check(card).Ring(RingOffers.ROMANCE);
        Assert.Equal(["Too soon", "Too soon"], romance.Where((p) => p.Item != null).Select((p) => p.Item!.Refusal));
        Assert.Equal((RingOffers.ROMANCE, 0), Check(card).Refused());
        Assert.Null(Check(Person("chat", "kind", "gift", "present")).Refused());
    }

    [Theory]
    [InlineData(1)]
    [InlineData(8)]
    [InlineData(9)]
    [InlineData(15)]
    [InlineData(40)]
    public void ALongListGoesOnRingByRing(int count) =>
        Check(new HudCard("thing", "object", "Thing", "", Enumerable.Range(0, count).Select((i) => new HudCardItem($"o{i}", $"Offer {i}", i % 5 == 4, "")).ToList(), 0, 0, 0, 0, 0, 0));

    [Fact]
    public void InATalkTheLikeliestIsMoreOfItAndTheWayOutStandsLast()
    {
        var root = Check(Person("leave", "chat", "kind", "joke", "gift", "present", "argue", "insult")).Ring("");
        Assert.Equal("topic:small_talk", root[0].Item!.Id);
        Assert.Equal(RingOffers.LEAVE, root[^1].Item!.Id);
    }
}

using System.Linq;
using Hearth.Core.Sim;
using Hearth.Core.Tests.Sim;
using Hearth.Hud;
using Xunit;

namespace Hearth.Core.Tests.Hud;

public class FanOffersTests
{
    static FanOffers Check(HudCard card)
    {
        var fan = new FanOffers(card);
        var folders = new[] { fan.Talk, fan.Gifts, fan.Romance, fan.More, fan.Refused };
        Assert.True(fan.Quick.Count + folders.Count(g => g.Count > 0) <= 8);
        var all = fan.Quick.Concat(folders.SelectMany(g => g)).ToList();
        Assert.Equal(card.Items.Concat(card.Topics).Select(i => i.Id).Order(), all.Select(i => i.Id).Order());
        Assert.Equal(all.Count, all.DistinctBy(i => i.Id).Count());
        return fan;
    }

    [Fact]
    public void EveryRealOfferHasOneRoute()
    {
        for (int seed = 1; seed <= 8; seed++)
        {
            var world = ReactionTests.Calm(seed);
            var mira = world.Agents.First(a => a.Id == "mira");
            var jonah = world.Agents.First(a => a.Id == "jonah");
            var soren = world.Agents.First(a => a.Id == "soren");
            var adele = world.Agents.First(a => a.Id == "adele");
            HudCard Read(Agent agent) => HudCapture.CardFor(world, mira, SocialOffers.PERSON_TARGET + agent.Id)!;
            Assert.Equal("Brother", Read(jonah).Kin);
            foreach (var other in world.Agents.Where(a => a != mira)) Check(Read(other));
            Town.Ensure(world).Rhythm = true;
            Family.Ensure(world);
            Life.Couple(world, mira, soren, "living");
            Check(Read(soren));
            var child = Expect.Give(world, mira.Id, soren.Id, 8, "Pia", "feminine");
            Check(Read(world.Agents.Single(a => a.Id == child)));
            jonah.Needs.Social = adele.Needs.Social = 20;
            SocialModel.FormGroup(world, [jonah.Id, adele.Id], "stand", "kind", jonah.Id, adele.Id, 12);
            var busy = Read(jonah);
            Assert.Contains(busy.Items, i => i.Id == "join");
            Check(busy);
        }
    }

    [Fact]
    public void FullFanKeepsTheFourthQuickOfferAndUnknownOffers()
    {
        string[] ids = ["chat","kind","walk","joke","meal","join","leave","sit","apology_for:42","gift","present","plan_date","child","adopt","wedding","future"];
        var card = new HudCard("person:test", "person", "Test", "", ids.Select(id => new HudCardItem(id, id, false, "")).ToList(), 0,0,0,0,0,0)
        {
            Topics = [new("topic:small_talk","Small talk",false,""), new("topic:weather","Weather",false,"")],
        };
        card.Items.Add(new("argue","Argue",false,"") { Refusal = "No reason" });
        var fan = Check(card);
        Assert.Equal(3, fan.Quick.Count);
        Assert.Contains(fan.Quick, i => i.Id == "topic:small_talk");
        Assert.Contains(fan.More, i => i.Id == "future");
        Assert.Equal(4, fan.Romance.Count);
    }
}

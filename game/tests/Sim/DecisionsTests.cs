using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Js;
using Hearth.Core.Sim;
using Xunit;
using SimAction = Hearth.Core.Sim.Action;

namespace Hearth.Core.Tests.Sim;

/// <summary>test/decisions.test.ts.</summary>
public class DecisionsTests
{
    static World W() => Worlds.CreateWorld(11);
    static Agent P(World world, string id) => SimulateTests.Person(world, id);
    static NeedValues N(double h, double e, double s, double p) => SimulateTests.N(h, e, s, p);

    [Fact]
    public void SendsAHungryPersonToFoodStorage()
    {
        var w = W();
        var jonah = P(w, "jonah");
        jonah.X = 6.55;
        jonah.Z = 4.15;
        jonah.Needs = N(12, 90, 90, 90);
        jonah.SocialCooldown = 30;
        Assert.Equal("eat", Decisions.ChooseIntent(w, jonah).Type);
    }

    [Fact]
    public void EatsFoodAlreadyInHandInsteadOfTakingMoreFromTheFridge()
    {
        var w = W();
        var jonah = P(w, "jonah");
        jonah.X = 6.55;
        jonah.Z = 4.15;
        jonah.Needs = N(12, 90, 90, 90);
        jonah.SocialCooldown = 30;
        jonah.Carried = new Carried { Kind = "food", From = "fridge" };
        var intent = Decisions.ChooseIntent(w, jonah);
        Assert.Equal("eat", intent.Type);
        Assert.NotEqual("ash-fridge", intent.ObjectId);
    }

    [Fact]
    public void SendsAnExhaustedPersonToABedAtNight()
    {
        var w = W();
        w.Clock.Minute = 23 * 60;
        var ren = P(w, "ren");
        ren.X = 13.55;
        ren.Z = 6.35;
        ren.Needs = N(85, 8, 85, 85);
        ren.Traits.NightOwl = false;
        ren.SocialCooldown = 30;
        Assert.Equal("sleep", Decisions.ChooseIntent(w, ren).Type);
    }

    [Fact]
    public void SendsADiligentPersonToTheDeskOnceTheShiftHasClosed()
    {
        var w = W();
        w.Clock.Minute = 18 * 60;
        var adele = P(w, "adele");
        adele.X = 13.15;
        adele.Z = 7.15;
        adele.Needs = N(92, 92, 92, 8);
        adele.Traits.Diligence = 0.95;
        adele.SocialCooldown = 30;
        var intent = Decisions.ChooseIntent(w, adele);
        Assert.Equal("work", intent.Type);
        Assert.Equal("ash-desk", intent.ObjectId);
    }

    [Fact]
    public void CrossesTowardACloseBondAndOtherwiseUsesASocialObject()
    {
        var w = W();
        w.Clock.Minute = 19 * 60;
        var mira = P(w, "mira");
        var adele = P(w, "adele");
        var ren = P(w, "ren");
        adele.Needs = N(95, 95, 12, 95);
        adele.Traits.Sociability = 0.8;
        adele.SocialCooldown = 0;
        adele.X = 22.4;
        adele.Z = 3.15;
        mira.X = 40;
        mira.Z = 20;
        ren.X = 38;
        ren.Z = 18;
        foreach (var rel in w.Relationships) rel.Affinity = 8;
        Assert.Equal("social", Decisions.ChooseIntent(w, adele).Type);

        var close = w.Relationships.First((rel) => rel.A == "adele" && rel.B == "mira");
        close.Affinity = 84;
        mira.X = 4;
        mira.Z = 3.2;
        adele.X = 24;
        adele.Z = 4;
        var intent = Decisions.ChooseIntent(w, adele);
        Assert.Equal("seek", intent.Type);
        Assert.Equal("mira", intent.PartnerId);
    }

    [Fact]
    public void LetsADistantAcquaintanceDeclineAndAFriendAccept()
    {
        var w = W();
        var jonah = P(w, "jonah");
        var ren = P(w, "ren");
        ren.Needs = N(80, 80, 82, 80);
        var rel = w.Relationships.First((item) => item.A == "jonah" && item.B == "ren");
        rel.Affinity = 2;
        Assert.False(Hearth.Core.Sim.Relationships.WillAcceptTalk(w, jonah, ren));
        rel.Affinity = 70;
        Assert.True(Hearth.Core.Sim.Relationships.WillAcceptTalk(w, jonah, ren));
    }

    [Fact]
    public void DoesNotAutopilotThePlayerWhenOff()
    {
        var w = W();
        var mira = P(w, "mira");
        Autonomy.Set(w, mira, "off");
        var (x, z) = (mira.X, mira.Z);
        SimLoop.Simulate(w, 4);
        Assert.Equal(x, mira.X, 5);
        Assert.Equal(z, mira.Z, 5);
        Assert.Null(mira.Action);
    }

    [Fact]
    public void RaisesAffinityAfterAConversationAndKeepsItOnTheSameAgents()
    {
        var w = W();
        var jonah = P(w, "jonah");
        var ren = P(w, "ren");
        jonah.X = -10;
        jonah.Z = -18;
        ren.X = -9.4;
        ren.Z = -18;
        jonah.Action = null;
        ren.Action = null;
        jonah.ThinkAt = 0;
        ren.ThinkAt = 0;
        jonah.Needs = N(90, 90, 10, 90);
        ren.Needs = N(90, 90, 20, 90);
        foreach (var agent in w.Agents)
        {
            if (agent.Id != "jonah" && agent.Id != "ren")
            {
                agent.X = -36;
                agent.Z = -8;
                agent.Needs = N(95, 95, 95, 95);
            }
        }
        w.Clock.Minute = 19 * 60;
        var before = Hearth.Core.Sim.Relationships.AffinityBetween(w, "jonah", "ren");
        SimLoop.Simulate(w, 14);
        Assert.True(Hearth.Core.Sim.Relationships.AffinityBetween(w, "jonah", "ren") > before);
        Assert.Equal(new[] { "mira", "jonah", "adele", "ren", "nia", "soren", "maren", "tess", "hugo" }, w.Agents.Select((agent) => agent.Id));
    }

    static (World Sim, Agent Ren) Stroll(double seed)
    {
        var sim = Worlds.CreateWorld(seed);
        var ren = P(sim, "ren");
        foreach (var other in sim.Agents)
        {
            if (other.Id == "ren") continue;
            other.Action = new SimAction { Type = "talk", PartnerId = "ren", Remaining = 8000 };
            other.Channels = null;
            JsJson.DeleteKey(other, "channels");
            other.Queue = new List<QueuedUse>();
            other.ThinkAt = 9_000_000;
            other.X = 80;
            other.Z = 40;
        }
        ren.X = 13.55;
        ren.Z = 6.35;
        ren.Goals = new List<Goal>();
        ren.SocialCooldown = 400;
        ren.Queue = new List<QueuedUse>();
        ren.LastAct = null;
        ren.Traits.NightOwl = false;
        ren.Needs = N(92, 92, 92, 92);
        ren.Motives = new Motives { Fun = 92, Hygiene = 92, Comfort = 92 };
        ren.Action = new SimAction { Type = "go", Waypoints = new List<Waypoint> { new(ren.X + 4, ren.Z) }, Next = new Followup { Type = "idle" }, Stuck = 0 };
        ren.ThinkAt = 9_000_000;
        ren.Channels = null;
        JsJson.DeleteKey(ren, "channels");
        return (sim, ren);
    }

    static string Aim(Agent ren)
    {
        var action = ren.Action;
        if (action?.Type == "go" && action.Next!.Type == "idle") return "wander";
        if (action?.Type == "go" && action.Next!.Type == "use")
        {
            if (action.Next.Verb == "eat" || action.Next.Verb == "sleep") return action.Next.Verb;
            return action.Next.Clip ?? action.Next.Verb!;
        }
        if (action?.Type == "use")
        {
            if (action.Verb == "eat" || action.Verb == "sleep") return action.Verb;
            return action.Clip ?? action.Verb!;
        }
        return action?.Type ?? "none";
    }

    [Fact]
    public void LeavesAStrollForHungerEnergyOrFunAndKeepsOneWhenThoseAreFine()
    {
        var fed = Stroll(2);
        var same = fed.Ren.Action;
        SimLoop.Simulate(fed.Sim, 1);
        Assert.Same(same, fed.Ren.Action);
        Assert.Equal("wander", Aim(fed.Ren));

        var hungry = Stroll(3);
        hungry.Ren.Needs.Hunger = 12;
        SimLoop.Simulate(hungry.Sim, 1);
        Assert.Equal("eat", Aim(hungry.Ren));

        var tired = Stroll(4);
        tired.Sim.Clock.Minute = 23 * 60;
        tired.Ren.Needs.Energy = 8;
        SimLoop.Simulate(tired.Sim, 1);
        Assert.Equal("sleep", Aim(tired.Ren));

        var bored = Stroll(5);
        bored.Ren.Motives = new Motives { Fun = 8, Hygiene = 92, Comfort = 92 };
        SimLoop.Simulate(bored.Sim, 1);
        Assert.Contains(Aim(bored.Ren), new[] { "watch", "listen", "read", "work" });
    }
}

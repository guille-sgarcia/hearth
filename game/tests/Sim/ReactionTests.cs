using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Hearth.Core.Building;
using Hearth.Core.Sim;
using Xunit;

namespace Hearth.Core.Tests.Sim;

/// <summary>People reacting to what they see: sight, greetings, looking away, comfort, witnesses, jealousy, and what the lane says of someone.</summary>
public class ReactionTests
{
    static Agent P(World w, string id) => w.Agents.First((item) => item.Id == id);

    /// <summary>A lane at ten in the morning with everyone standing far apart, awake, content and doing nothing.</summary>
    internal static World Calm(double seed = 4)
    {
        var w = Worlds.CreateWorld(seed);
        Life.Ensure(w);
        for (var i = 0; i < w.Agents.Count; i++)
        {
            var agent = w.Agents[i];
            agent.Action = null;
            agent.Channels = null;
            agent.Queue = new List<QueuedUse>();
            agent.Memory.Clear();
            agent.Life!.Moodlets.Clear();
            agent.Life.Feeling = new Emotion { Name = "content", Strength = 0.4 };
            agent.Needs.Hunger = agent.Needs.Energy = 80;
            agent.Needs.Social = 85;
            agent.Story = 0;
            (agent.X, agent.Z) = (-60 + i * 15, 0);
        }
        foreach (var obj in w.Objects) obj.OccupantId = null;
        w.Society.Groups.Clear();
        w.Clock.Minute = 600;
        // A dry morning: nobody has an umbrella in hand.
        while (Weathers.WeatherOf(w).Kind is "rain" or "storm") w.Clock.Day += 1;
        return w;
    }

    internal static void Stand(Agent a, double x, double z, Agent? facing = null)
    {
        (a.X, a.Z) = (x, z);
        if (facing != null) a.Yaw = Math.Atan2(facing.X - x, facing.Z - z);
    }

    static void Feel(World w, Agent from, Agent to, double friendship, double resentment = 0, double familiarity = 50, double attraction = 0)
    {
        var row = SocialModel.Feelings(w, from.Id, to.Id);
        (row.Friendship, row.Resentment, row.Familiarity, row.Attraction) = (friendship, resentment, familiarity, attraction);
    }

    static void Both(World w, Agent a, Agent b, double friendship, double resentment = 0, double familiarity = 50)
    {
        Feel(w, a, b, friendship, resentment, familiarity);
        Feel(w, b, a, friendship, resentment, familiarity);
    }

    static void Couple(World w, Agent a, Agent b, string romance)
    {
        w.Life!.Bonds.RemoveAll((bond) => (bond.A == a.Id && bond.B == b.Id) || (bond.A == b.Id && bond.B == a.Id));
        var (lo, hi) = string.CompareOrdinal(a.Id, b.Id) < 0 ? (a.Id, b.Id) : (b.Id, a.Id);
        w.Life.Bonds.Add(new PairBond { A = lo, B = hi, Stage = "friend", Romance = romance });
    }

    // ---- sight

    [Fact]
    public void WallsBlockSightAndDoorwaysDoNot()
    {
        var w = Calm();
        var (a, b) = (P(w, "jonah"), P(w, "nia"));
        // Ash House's back wall is at z 13.
        Stand(a, 10, 12);
        Stand(b, 10, 14.5);
        Assert.False(Sight.Between(a, b));
        Stand(b, 7, 12);
        Assert.True(Sight.Between(a, b), "same room");
        // The inner wall at z 8.15, east of the opening in the middle.
        Stand(a, 13.5, 9.5);
        Stand(b, 13.5, 7);
        Assert.False(Sight.Between(a, b));
        // The front door stands in the gap between the two front walls (x 8.95 to 11.05).
        Stand(a, 10, 4.5);
        Stand(b, 10, 1);
        Assert.True(Sight.Between(a, b), "through the doorway");
    }

    [Fact]
    public void SightKeepsToOneFloorAndItsRange()
    {
        var w = Calm();
        var (a, b) = (P(w, "jonah"), P(w, "nia"));
        Stand(a, 0, 0);
        Stand(b, 5, 0);
        Assert.True(Sight.Between(a, b));
        b.Story = 1;
        Assert.False(Sight.Between(a, b));
        b.Story = 0;
        Stand(b, Sight.RANGE + 1, 0);
        Assert.False(Sight.Between(a, b));
        // Behind the back: out of the field unless close enough to touch.
        Stand(b, 6, 0);
        a.Yaw = -Math.PI / 2;
        Assert.False(Sight.Sees(a, b));
        a.Yaw = Math.PI / 2;
        Assert.True(Sight.Sees(a, b));
    }

    [Fact]
    public void AnEditedHouseBlocksSightWithItsOwnWallsAndNotItsFurniture()
    {
        var before = Occupy.WalkField();
        try
        {
            Occupy.SetWalkField(new WalkField
            {
                Solids = new List<SolidSpan> { new(0, new Vec2(60, -2), new Vec2(60, 2), 0.2), new(0, new Vec2(64, -2), new Vec2(64, 2), 0.2) },
                Walls = new List<SolidSpan> { new(0, new Vec2(60, -2), new Vec2(60, 2), 0.2) },
            });
            Assert.True(Sight.Blocked(58, 0, 62, 0, 0));
            Assert.False(Sight.Blocked(62, 0, 66, 0, 0));
        }
        finally { Occupy.SetWalkField(null); }
        Assert.False(Sight.Blocked(58, 0, 62, 0, 0));
        Assert.NotNull(before);
    }

    [Fact]
    public void TheBathroomWallIsSolidToTheEyeAndItsDoorwayIsNot()
    {
        var before = Occupy.WalkField();
        try
        {
            Occupy.PublishModel(null, true);
            Assert.True(Sight.Blocked(11.5, 9, 14, 9, 0));
            Assert.False(Sight.Blocked(11.5, 10.8, 14, 10.8, 0));
            Occupy.PublishModel(null);
            Assert.False(Sight.Blocked(11.5, 9, 14, 9, 0));
        }
        finally { Occupy.SetWalkField(before); }
    }

    // ---- greetings

    [Fact]
    public void FriendsWaveAcquaintancesNodAndPartnersDoMore()
    {
        var w = Calm();
        var (a, b) = (P(w, "jonah"), P(w, "nia"));
        Stand(a, 0, 0);
        Stand(b, 4, 0, a);
        a.Yaw = Math.PI / 2;
        Both(w, a, b, 50);
        Reactions.Tick(w);
        Assert.Equal("wave", a.Life!.React!.Kind);
        Assert.Equal("wave", b.Life!.React!.Kind);
        Assert.Equal(b.Id, a.Life.React.TargetId);

        Assert.Equal("nod", Reactions.Warmth(w, a, b, new DirectedFeelings { Friendship = 20 }));
        Couple(w, a, b, "dating");
        Assert.Equal("warm", Reactions.Warmth(w, a, b, new DirectedFeelings { Friendship = 40 }));
    }

    [Fact]
    public void StrangersAndPeopleBehindAWallDoNotGreet()
    {
        var w = Calm();
        var (a, b) = (P(w, "jonah"), P(w, "nia"));
        Stand(a, 0, 0);
        Stand(b, 4, 0, a);
        a.Yaw = Math.PI / 2;
        Both(w, a, b, 4, 0, 5);
        Reactions.Tick(w);
        Assert.Null(a.Life!.React);
        Both(w, a, b, 60);
        Stand(a, 10, 12);
        Stand(b, 10, 14.5, a);
        a.Yaw = 0;
        Reactions.Tick(w);
        Assert.Null(a.Life.React);
        Assert.Null(b.Life!.React);
    }

    [Fact]
    public void AGreetingHasACooldownForThePair()
    {
        var w = Calm();
        var (a, b) = (P(w, "jonah"), P(w, "nia"));
        Stand(a, 0, 0);
        Stand(b, 4, 0, a);
        a.Yaw = Math.PI / 2;
        Both(w, a, b, 50);
        var greetings = 0;
        double last = -1;
        for (var minute = 0; minute < Reactions.GREET_AGAIN * 2 - 2; minute++)
        {
            Reactions.Tick(w);
            if (a.Life!.React is { } react && react.At != last) { greetings++; last = react.At; }
            w.Clock.Minute += 1;
        }
        Assert.Equal(2, greetings);
    }

    [Fact]
    public void SleepWorkAndAutonomyComeFirst()
    {
        var w = Calm();
        var (a, b) = (P(w, "jonah"), P(w, "nia"));
        Stand(a, 0, 0);
        Stand(b, 4, 0, a);
        a.Yaw = Math.PI / 2;
        Both(w, a, b, 50);
        Autonomy.Set(w, a, "off");
        a.Action = null;
        Reactions.Tick(w);
        Assert.Null(a.Life!.React);
        Autonomy.Set(w, a, "full");
        w.Life!.Glances = null;
        a.Action = new Hearth.Core.Sim.Action { Type = "shift", WorkplaceId = "bakery" };
        Channels.EnsureChannels(a);
        Reactions.Tick(w);
        Assert.Null(a.Life.React);
    }

    // ---- looking away

    [Fact]
    public void SomeoneResentedIsLookedAwayFromAndMayNotice()
    {
        var w = Calm();
        var (a, b) = (P(w, "jonah"), P(w, "nia"));
        Stand(a, 0, 0);
        Stand(b, 4, 0, a);
        a.Yaw = Math.PI / 2;
        Feel(w, a, b, 15, 60);
        Feel(w, b, a, 45, 0);
        Reactions.Tick(w);
        Assert.Equal("away", a.Life!.React!.Kind);
        var held = b.Memory.Single((m) => m.Kind == "snubbed");
        Assert.Equal(a.Id, held.About);
        // They take another way: a walk that leads off from the other.
        var end = a.Action?.Waypoints?.LastOrDefault();
        Assert.NotNull(end);
        Assert.True(end!.X < -1, $"walks to {end.X}, {end.Z}");
        // Not again straight away.
        var at = a.Life.React.At;
        w.Clock.Minute += 10;
        Stand(a, 0, 0);
        Reactions.Tick(w);
        Assert.Equal(at, a.Life.React.At);
        Assert.Single(b.Memory, (m) => m.Kind == "snubbed");
    }

    [Fact]
    public void ThePlayedPersonLooksAwayButIsNeverMoved()
    {
        var w = Calm();
        var (a, b) = (w.Agents.First((x) => x.Role == "player"), P(w, "nia"));
        Stand(a, 0, 0);
        Stand(b, 4, 0, a);
        a.Yaw = Math.PI / 2;
        Feel(w, a, b, 15, 60);
        Reactions.Tick(w);
        Assert.Equal("away", a.Life!.React!.Kind);
        Assert.Null(a.Action);
    }

    // ---- comfort

    [Fact]
    public void AFriendGoesToSomeoneSadAndTheyRememberIt()
    {
        var w = Calm();
        var (a, b) = (P(w, "jonah"), P(w, "nia"));
        Stand(a, 0, 0);
        Stand(b, 6, 0, a);
        a.Yaw = Math.PI / 2;
        Both(w, a, b, 60);
        b.Life!.Feeling = new Emotion { Name = "sad", Strength = 0.7 };
        Reactions.Tick(w);
        Assert.True(SocialModel.SharedGroup(w, a.Id, b.Id) != null || a.Action?.Next?.PartnerId == b.Id, "goes over");

        // Together in a kind talk: comfort, once.
        w.Society.Groups.Clear();
        Stand(b, 1.2, 0, a);
        SocialModel.FormGroup(w, new List<string> { a.Id, b.Id }, "stand", "kind", a.Id, b.Id, 12);
        w.Clock.Minute += 1;
        Reactions.Tick(w);
        Assert.Equal("comfort", a.Life!.React!.Kind);
        var held = b.Memory.Single((m) => m.Kind == "comforted");
        Assert.Equal(a.Id, held.About);
        Assert.True(held.Slant > 0);
        var weight = held.Weight;
        w.Clock.Minute += 5;
        Reactions.Tick(w);
        Assert.Equal(weight, b.Memory.Single((m) => m.Kind == "comforted").Weight);
    }

    // ---- witnesses and gossip

    static (Agent Starter, Agent Other, Agent Witness, Agent Friend) Row(World w)
    {
        var (a, b, c, d) = (P(w, "soren"), P(w, "maren"), P(w, "nia"), P(w, "tess"));
        Stand(a, 0, 0);
        Stand(b, 1.2, 0);
        Stand(c, 5, 0, a);
        Both(w, c, d, 60, 0, 70);
        SocialModel.Feelings(w, d.Id, c.Id).Trust = 70;
        Life.OnAccepted(w, a, b, "argue");
        return (a, b, c, d);
    }

    [Fact]
    public void ARowIsRememberedByWhoeverSawItOnce()
    {
        var w = Calm();
        var (a, b, c, d) = Row(w);
        Reactions.Tick(w);
        Assert.Equal("stare", c.Life!.React!.Kind);
        for (var i = 0; i < 6; i++) { w.Clock.Minute += 1; Reactions.Tick(w); }
        var held = c.Memory.Single((m) => m.Kind == "saw_row");
        Assert.Equal(a.Id, held.About);
        Assert.Contains(b.Id, held.Participants!);
        Assert.DoesNotContain(d.Memory, (m) => m.Kind == "saw_row");
        // It does not hang about for whoever comes by later.
        w.Clock.Minute += Reactions.SCENE_MINUTES;
        Reactions.Tick(w);
        Assert.Null(w.Life!.Scenes);
    }

    [Fact]
    public void ARowBehindAWallHasNoWitness()
    {
        var w = Calm();
        var (_, _, c, _) = Row(w);
        var (a, b) = (P(w, "soren"), P(w, "maren"));
        Stand(a, 10, 12);
        Stand(b, 11, 12);
        Stand(c, 10, 14.5, a);
        Reactions.Tick(w);
        Assert.Empty(c.Memory);
    }

    [Fact]
    public void WhatWasSeenIsPassedOnAsGossipAndComesFromAHeldMemory()
    {
        var w = Calm();
        var (a, _, c, d) = Row(w);
        Reactions.Tick(w);
        var held = c.Memory.Single((m) => m.Kind == "saw_row");
        Stand(d, 6, 0, c);
        held.Slant = -0.55;
        w.Life!.Bonds.Add(new PairBond { A = "nia", B = "tess", Stage = "friend" });
        // The talk between Nia and Tess ends well, again and again, until it is told (the more open, the sooner).
        for (var i = 0; i < 12 && !d.Memory.Any((m) => m.Heard != null); i++)
        {
            w.Clock.Minute += 7;
            Life.OnGroupClosed(w, new GroupClose(new List<string> { c.Id, d.Id }, new List<GroupPair>(), "chat") { StartedBy = c.Id, FocusId = d.Id });
        }
        var told = d.Memory.First((m) => m.Heard != null);
        Assert.Equal(c.Id, told.Heard);
        Assert.Equal(held.Id, told.From);
        Assert.Equal("saw_row", told.Told);
        Assert.Equal(a.Id, told.About);
        Assert.Equal("Nia saw Soren have a row with Maren", told.Text);
    }

    [Fact]
    public void ATaleIsNotToldInFrontOfWhoeverIsInIt()
    {
        var w = Calm();
        var (_, b, c, _) = Row(w);
        Reactions.Tick(w);
        Assert.NotNull(Topics.GossipMemory(w, c, new[] { c.Id, "tess" }));
        Assert.Null(Topics.GossipMemory(w, c, new[] { c.Id, b.Id }));
    }

    // ---- jealousy

    static (Agent Partner, Agent Other, Agent Me) Flirt(World w, string romance, string deed)
    {
        var (partner, other, me) = (P(w, "maren"), P(w, "soren"), P(w, "tess"));
        Stand(partner, 0, 0);
        Stand(other, 1.2, 0);
        Stand(me, 5, 0, partner);
        if (romance.Length > 0) Couple(w, partner, me, romance);
        Reactions.Stage(w, deed, partner, other);
        Reactions.Tick(w);
        return (partner, other, me);
    }

    [Theory]
    [InlineData("dating", true)]
    [InlineData("partners", true)]
    [InlineData("living", true)]
    [InlineData("flirting", false)]
    [InlineData("attracted", false)]
    [InlineData("ex", false)]
    [InlineData("", false)]
    public void OnlyAnActualPartnerIsJealous(string romance, bool jealous)
    {
        var w = Calm();
        var (partner, _, me) = Flirt(w, romance, "kiss");
        Assert.Equal(jealous, me.Memory.Any((m) => m.Kind == "jealous" && m.About == partner.Id));
        Assert.Equal(jealous, me.Life!.Moodlets.Any((m) => m.Id == "jealous"));
        if (jealous) Assert.Equal("hurt", me.Life.React!.Kind);
        // And no warm hello for either of them straight after.
        w.Clock.Minute += 10;
        Reactions.Tick(w);
        if (jealous) Assert.Contains(me.Life.React!.Kind, new[] { "hurt", "away" });
        else Assert.Contains(me.Memory, (m) => m.Kind is "saw_couple" or "heartache");
    }

    [Fact]
    public void JealousyCutsDeeperForAKissAndIsHeldAgainstWhoeverDidIt()
    {
        double Hurt(string deed)
        {
            var w = Calm();
            var row = SocialModel.Feelings(w, "tess", "maren");
            var before = row.Resentment;
            Flirt(w, "partners", deed);
            return row.Resentment - before;
        }
        Assert.True(Hurt("kiss") > Hurt("flirt") && Hurt("flirt") > 0);

        // A flirt nobody asked for is the flirter's doing, not the partner's.
        var world = Calm();
        var (partner, pest, me) = (P(world, "maren"), P(world, "soren"), P(world, "tess"));
        Stand(partner, 0, 0);
        Stand(pest, 1.2, 0);
        Stand(me, 5, 0, partner);
        Couple(world, partner, me, "partners");
        Reactions.Stage(world, "flirt", pest, partner, false);
        Reactions.Tick(world);
        Assert.Equal(pest.Id, me.Memory.Single((m) => m.Kind == "jealous").About);
    }

    [Fact]
    public void AnUnwelcomeFlirtIsNotHeldAgainstWhoeverGotIt()
    {
        Memory Seen(bool welcome)
        {
            var w = Calm();
            var (taken, pest, me) = (P(w, "maren"), P(w, "soren"), P(w, "nia"));
            Couple(w, taken, P(w, "tess"), "partners");
            Stand(taken, 0, 0);
            Stand(pest, 1.2, 0);
            Stand(me, 5, 0, taken);
            Reactions.Stage(w, "flirt", pest, taken, welcome);
            Reactions.Tick(w);
            return me.Memory.Single((m) => m.Kind == "saw_couple");
        }
        var alone = Seen(false);
        Assert.Equal("soren", alone.About);
        Assert.True(alone.Slant > 0);
        var both = Seen(true);
        Assert.Equal("maren", both.About);
        Assert.True(both.Slant < 0);
    }

    [Fact]
    public void HearingOfItStingsAPartnerToo()
    {
        var w = Calm();
        var (partner, other, me, teller) = (P(w, "maren"), P(w, "soren"), P(w, "tess"), P(w, "nia"));
        Couple(w, partner, me, "dating");
        var seen = Life.Remember(w, teller, "saw_couple", "Saw Maren and Soren kissing", partner.Id, -0.5, 52);
        seen.Participants = new List<string> { teller.Id, partner.Id, other.Id };
        var before = SocialModel.Feelings(w, me.Id, partner.Id).Resentment;
        Reactions.OnHeard(w, me, teller, seen);
        Assert.True(SocialModel.Feelings(w, me.Id, partner.Id).Resentment > before);
        Assert.Contains(w.Life!.Journal!.Today, (e) => e.Kind == "jealous" && e.Text == "Tess heard from Nia about Maren kissing Soren, and was jealous.");
        Assert.DoesNotContain(me.Memory, (m) => m.Kind == "jealous");

        // Flirted at, and not having it: the one who told does not turn them against their partner.
        w = Calm();
        (me, teller) = (P(w, "tess"), P(w, "nia"));
        Couple(w, P(w, "maren"), me, "dating");
        seen = Life.Remember(w, teller, "saw_couple", "Saw Soren flirting with Maren", "soren", 0.3, 40);
        seen.Participants = new List<string> { teller.Id, "maren", "soren" };
        before = SocialModel.Feelings(w, me.Id, "maren").Resentment;
        var pest = SocialModel.Feelings(w, me.Id, "soren").Resentment;
        Reactions.OnHeard(w, me, teller, seen);
        Assert.Equal(before, SocialModel.Feelings(w, me.Id, "maren").Resentment);
        Assert.True(SocialModel.Feelings(w, me.Id, "soren").Resentment > pest);
    }

    // ---- standing

    [Fact]
    public void AStandingComesFromWhatPeopleHoldAndGoesWithIt()
    {
        var w = Calm();
        var maren = P(w, "maren");
        Assert.Empty(Repute.Of(w, maren.Id));
        foreach (var id in new[] { "nia", "tess", "hugo" })
        {
            Life.Remember(w, P(w, id), "meal", "Maren cooked us stew", maren.Id, 0.45, 30);
            if (id == "nia") Assert.Empty(Repute.Of(w, maren.Id));
        }
        var cook = Assert.Single(Repute.Of(w, maren.Id));
        Assert.Equal(("Good cook", "Three people loved Maren's stew"), (cook.Label, cook.Reason));
        Assert.True(Repute.Draw(w, maren.Id) > 0);
        maren.Role = "player";
        Assert.Equal("Three people loved your stew", Repute.Of(w, maren.Id)[0].Reason);
        // They forget, and it is gone.
        P(w, "tess").Memory.Clear();
        P(w, "hugo").Memory.Clear();
        Assert.Empty(Repute.Of(w, maren.Id));
        Assert.Equal(0, Repute.Draw(w, maren.Id));
    }

    [Fact]
    public void RumourAloneMakesNoNameButAddsToOne()
    {
        var w = Calm();
        var soren = P(w, "soren");
        foreach (var id in new[] { "nia", "tess", "hugo", "adele" }) Life.Remember(w, P(w, id), "heard", "x", soren.Id, -0.3, 30, null, "maren", "m1").Told = "saw_row";
        Assert.Empty(Repute.Of(w, soren.Id));
        Life.Remember(w, P(w, "maren"), "argument", "Soren picked a fight with me", soren.Id, -0.7, 60);
        var said = Assert.Single(Repute.Of(w, soren.Id));
        Assert.Equal("quarrelsome", said.Id);
        Assert.Contains("four people heard of it", said.Reason);
        Assert.True(Repute.Draw(w, soren.Id) < 0);
    }

    [Fact]
    public void ANameColoursAFirstMeetingOnceAndOnlyByWhatTheyHeard()
    {
        var w = Calm();
        var (nia, hugo) = (P(w, "nia"), P(w, "hugo"));
        w.Life!.Bonds.Clear();
        double Trust() => SocialModel.Feelings(w, nia.Id, hugo.Id).Trust;
        SocialModel.Feelings(w, nia.Id, hugo.Id).Trust = 40;
        Repute.FirstMeeting(w, nia, hugo);
        Assert.Equal(40, Trust());
        Life.Remember(w, nia, "heard", "Tess says Hugo breaks promises", hugo.Id, -0.4, 40, null, "tess", "m9").Told = "broken_promise";
        Life.Remember(w, nia, "heard", "Tess saw Hugo have a row with Soren", hugo.Id, -0.4, 40, null, "tess", "m10").Told = "saw_row";
        Repute.FirstMeeting(w, nia, hugo);
        var after = Trust();
        Assert.True(after < 40);
        Repute.FirstMeeting(w, nia, hugo);
        Assert.Equal(after, Trust());
    }

    [Fact]
    public void AGoodNameIsInvitedAndDrawsPeopleABadOneDoesNot()
    {
        List<string> Invited(System.Action<World> set)
        {
            var w = Calm();
            foreach (var other in w.Agents.Where((a) => a.Id is not ("nia" or "hugo"))) Hearth.Core.Sim.Relationships.ShiftAffinity(w, "nia", other.Id, -100);
            var had = Hearth.Core.Sim.Relationships.AffinityBetween(w, "nia", "hugo");
            Hearth.Core.Sim.Relationships.ShiftAffinity(w, "nia", "hugo", 9 - had);
            set(w);
            return Happenings.HostGathering(w, "nia")!.Invited!;
        }
        void Names(World w, string kind, string text, double slant)
        {
            foreach (var id in new[] { "tess", "maren", "adele" }) Life.Remember(w, P(w, id), kind, text, "hugo", slant, 60);
        }
        Assert.DoesNotContain("hugo", Invited((_) => { }));
        Assert.Contains("hugo", Invited((w) => Names(w, "kind", "Hugo said something kind", 0.6)));

        double Score(System.Action<World> set)
        {
            var w = Calm();
            set(w);
            Happenings.HostGathering(w, "hugo", invited: new[] { "nia" });
            w.Clock.Minute = 17.6 * 60;
            double got = double.NaN;
            Happenings.Offer(w, P(w, "nia"), Calendar.DayPlanOf(w.Clock.Day, w.Clock.Minute), (score, intent) => { if (w.Town!.Events.First((e) => e.Id == intent.EventId).HostId == "hugo") got = score; });
            return got;
        }
        var plain = Score((_) => { });
        Assert.True(Score((w) => Names(w, "kind", "Hugo said something kind", 0.6)) > plain);
        Assert.True(Score((w) => Names(w, "argument", "Hugo picked a fight with me", -0.6)) < plain);
    }
}

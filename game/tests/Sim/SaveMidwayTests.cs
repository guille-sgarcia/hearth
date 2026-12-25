using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Sim;
using Xunit;
using SimAction = Hearth.Core.Sim.Action;

namespace Hearth.Core.Tests.Sim;

/// <summary>A save made in the middle of something: loaded, it is gone on with as it would have been.</summary>
[Collection("Walk field")]
public class SaveMidwayTests
{
    static bool Doing(World world, string what) => world.Agents.Any((agent) => Channels.ActivitiesOf(agent).Any((a) => what switch
    {
        "walking" => a.Type == "go" && a.Waypoints!.Count > 2,
        "riding" => a.Type == "ride",
        "sitting down" => a.Type == "use" && a.Stage == "enter",
        "asleep" => a.Type == "use" && a.Stage == "hold" && a.Verb == "sleep",
        "at work" => a.Type == "shift",
        "talking" => a.Type == "talk" && a.Remaining > 0,
        _ => false,
    }));

    [Theory]
    [InlineData("walking")]
    [InlineData("riding")]
    [InlineData("sitting down")]
    [InlineData("asleep")]
    [InlineData("at work")]
    [InlineData("talking")]
    public void AWorldSavedInTheMiddleOfItGoesOnTheSame(string what)
    {
        try
        {
            BuildLife.ResetPublished();
            var world = Worlds.CreateLane(11);
            void Step(World w)
            {
                w.Clock.TimeScale = Time.PACE_SCALE[3];
                if (w.Agents.FirstOrDefault((a) => a.Role == "player") is { } me) w.Watch = new Watch { X = me.X, Z = me.Z };
                SimLoop.Simulate(w, 1);
            }
            var steps = 0;
            for (; steps < 4000 && !Doing(world, what); steps++) Step(world);
            Assert.True(Doing(world, what), $"nobody was {what} in {steps} steps");
            var text = SaveFormat.SaveWorld(world, "x");
            var copy = SaveFormat.LoadWorld(text);
            Assert.Null(Soak.Difference(text, SaveFormat.SaveWorld(copy, "x")));
            Assert.True(Doing(copy, what));
            for (var i = 0; i < 400; i++)
            {
                Step(world);
                Step(copy);
                if (i % 10 == 9 && Soak.Difference(SaveFormat.SaveWorld(world, "x"), SaveFormat.SaveWorld(copy, "x")) is { } parted) Assert.Fail($"{i + 1} steps on, at {Time.FormatClock(world.Clock.Minute)}: {parted}");
            }
        }
        finally
        {
            BuildLife.ResetPublished();
            Hearth.Core.Building.Occupy.SetWalkField(null);
        }
    }

    /// <summary>
    /// Out of the camera's reach a walk is taken off the body while the rest goes on. The list took that for being free: each
    /// step its next thing took the walk's place, so a whole list was run through at once and every piece on it stayed taken.
    /// </summary>
    [Fact]
    public void SomeoneOutOfSightDoesTheirListOneByOneAndLetsGoOfEachPiece()
    {
        try
        {
            BuildLife.ResetPublished();
            var world = Worlds.CreateLane(11);
            var maren = world.Agents.First((a) => a.Id == "maren");
            foreach (var other in world.Agents.Where((a) => a != maren)) Actions.CancelAction(world, other);
            Actions.CancelAction(world, maren);
            var cupboard = world.Objects.First((o) => o.Id == "willow-cupboard");
            (maren.X, maren.Z, maren.Needs.Hunger) = (cupboard.UseX, cupboard.UseZ, 20);
            string[] list = { "willow-cupboard", "willow-sink", "willow-desk", "willow-bed" };
            foreach (var id in list)
            {
                var offer = ObjectActions.OffersFor(world.Objects.First((o) => o.Id == id)).First();
                Assert.True(Actions.QueueUse(world, maren, id, offer.Id).Ok, id);
            }
            var used = new System.Collections.Generic.List<string>();
            for (var i = 0; i < 8000 && used.Count < list.Length; i++)
            {
                Away.AdvanceAway(world, maren, 0.1, 0.1);
                foreach (var a in Channels.ActivitiesOf(maren)) if (a.Type == "use" && !used.Contains(a.ObjectId!)) used.Add(a.ObjectId!);
            }
            Assert.Equal(string.Join(" ", list), string.Join(" ", used));
            Actions.StopAction(world, maren);
            for (var i = 0; i < 200; i++) Away.AdvanceAway(world, maren, 0.1, 0.1);
            Assert.DoesNotContain(world.Objects, (o) => o.OccupantId == "maren");
        }
        finally
        {
            BuildLife.ResetPublished();
            Hearth.Core.Building.Occupy.SetWalkField(null);
        }
    }

    /// <summary>In sight, played: "Work" and then "Sleep" on the list is both, not straight to bed.</summary>
    [Fact]
    public void SleepOnTheListWaitsForWhatIsBeforeIt()
    {
        try
        {
            BuildLife.ResetPublished();
            var world = Worlds.CreateLane(11);
            var me = world.Agents.First((a) => a.Role == "player");
            Actions.CancelAction(world, me);
            string[] list = { "ash-desk", "ash-bed" };
            foreach (var id in list)
            {
                var offer = ObjectActions.OffersFor(world.Objects.First((o) => o.Id == id)).First((o) => id != "ash-bed" || o.Verb == "sleep");
                Assert.True(Actions.QueueUse(world, me, id, offer.Id).Ok, id);
            }
            var used = new System.Collections.Generic.List<string>();
            for (var i = 0; i < 6000 && used.Count < list.Length; i++)
            {
                Actions.ProgressAction(world, me, 0.1, 0.1);
                foreach (var a in Channels.ActivitiesOf(me)) if (a.Type == "use" && !used.Contains(a.ObjectId!)) used.Add(a.ObjectId!);
            }
            Assert.Equal(string.Join(" ", list), string.Join(" ", used));
        }
        finally
        {
            BuildLife.ResetPublished();
            Hearth.Core.Building.Occupy.SetWalkField(null);
        }
    }

    [Fact]
    public void AFridgePutInDoesNotFillItselfWhenTheHouseIsPublishedAgain()
    {
        try
        {
            BuildLife.ResetPublished();
            var world = Worlds.CreateLane(11);
            var model = Builtins.Adopt(BuildLife.AdoptStructure(world.Building, "ash-house", BuildLife.AshBathOn(world)), world);
            var added = Hearth.Core.Building.Validate.TryAddFurniture(model, new Hearth.Core.Building.FurniturePiece
            {
                Id = "larder", Kind = "food_storage", Catalog = "pantry", Position = new Hearth.Core.Building.Vec2(7, 5.5), Rotation = 0, Footprint = new Hearth.Core.Building.Footprint(0.8, 0.6), Story = 0,
            });
            Assert.True(added.Ok, string.Join("; ", added.Issues.Select((i) => i.Message)));
            world.Building = added.Value!;
            world.BuildRevision += 1;
            BuildLife.PublishHousehold(world);
            SimObject Larder(World w) => w.Objects.First((o) => o.Id == "raised-larder");
            Assert.True(Larder(world).Servings > 2);
            Larder(world).Servings = 2;
            world.BuildRevision += 1;
            BuildLife.PublishHousehold(world);
            Assert.Equal(2, Larder(world).Servings);
            var copy = SaveFormat.LoadWorld(SaveFormat.SaveWorld(world, "x"));
            BuildLife.PublishHousehold(copy);
            Assert.Equal(2, Larder(copy).Servings);
        }
        finally
        {
            BuildLife.ResetPublished();
            Hearth.Core.Building.Occupy.SetWalkField(null);
        }
    }

    /// <summary>
    /// The house's own bed, moved and slept in: loading put it back where the layout has it, then moved it again as if the
    /// player just had, so the sleeper was turned out of bed and lost what was on their list.
    /// </summary>
    [Fact]
    public void LoadingDoesNotTurnAnyoneOutOfABedThatWasMoved()
    {
        try
        {
            BuildLife.ResetPublished();
            var world = Worlds.CreateLane(11);
            var model = Builtins.Adopt(BuildLife.AdoptStructure(world.Building, "ash-house", BuildLife.AshBathOn(world)), world);
            world.Building = model with { Furniture = model.Furniture.Select((p) => p.Builtin == "ash-bed" ? p with { Position = new Hearth.Core.Building.Vec2(p.Position.X - 0.25, p.Position.Z) } : p).ToList() };
            world.BuildRevision += 1;
            BuildLife.PublishHousehold(world);
            var me = world.Agents.First((a) => a.Role == "player");
            Actions.CancelAction(world, me);
            var bed = world.Objects.First((o) => o.Id == "ash-bed");
            Assert.NotEqual(Worlds.TemplateObjects().First((o) => o.Id == "ash-bed").X, bed.X);
            (me.X, me.Z, bed.OccupantId) = (bed.UseX, bed.UseZ, me.Id);
            Channels.Place(Channels.EnsureChannels(me), new SimAction { Type = "use", ObjectId = "ash-bed", Verb = "sleep", Clip = "sleep", Remaining = 90, Stage = "hold", StageTime = 0, Label = "Sleep" });
            Channels.Mirror(me);
            var text = SaveFormat.SaveWorld(world, "x");
            var copy = SaveFormat.LoadWorld(text);
            Assert.Null(Soak.Difference(text, SaveFormat.SaveWorld(copy, "x")));
            BuildLife.PublishHousehold(copy);
            Assert.Null(Soak.Difference(text, SaveFormat.SaveWorld(copy, "x")));
        }
        finally
        {
            BuildLife.ResetPublished();
            Hearth.Core.Building.Occupy.SetWalkField(null);
        }
    }

    /// <summary>How an empty house had eaten, what was broken there and what a dead person had made stayed in the world until a load took it out.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheWorkKeptForAHouseOrAPersonGoesWithThem(bool dies)
    {
        var world = Worlds.CreateLane(11);
        SimLoop.Simulate(world, 0.05);
        var home = world.Households.First((h) => h.Id != "ash" && h.MemberIds.Count == 1);
        var last = world.Agents.First((a) => a.Id == home.MemberIds[0]);
        Upkeep.SetTable(world, home.Id, "well");
        var works = world.Life!.Works!;
        works.Repairs.Add(new Repair { Id = "r", HomeId = home.Id, For = last.Id, Label = "sink", Marks = 9, Until = 1e6 });
        works.Made.Add(new Made { Id = "m", Kind = "painting", Label = "A painting", By = last.Id, Quality = 0.5, Day = 1 });
        works.Sittings[last.Id] = 1;
        if (dies) Passing.Die(world, last);
        else Life.Relocate(world, last, world.Households.First((h) => h != home).Id);
        Assert.DoesNotContain(home, world.Households);
        var text = SaveFormat.SaveWorld(world, "2026-01-01T00:00:00.000Z");
        Assert.Null(Soak.Difference(text, SaveFormat.SaveWorld(SaveFormat.LoadWorld(text), "2026-01-01T00:00:00.000Z")));
        Assert.Equal(!dies, works.Made.Count == 1);
    }

    /// <summary>A gift paid late in a step, or two purses put together: the money shown was the old amount until the next.</summary>
    [Fact]
    public void TheMoneyShownIsWhatThePurseHas()
    {
        var world = Worlds.CreateLane(11);
        SimLoop.Simulate(world, 0.05);
        void Same()
        {
            foreach (var home in world.Economy!.Households) foreach (var agent in world.Agents.Where((a) => a.HouseholdId == home.Id)) Assert.Equal(home.Marks, agent.Money);
        }
        var me = world.Agents.First((a) => a.Role == "player");
        var home = world.Households.First((h) => h.Id != "ash" && h.MemberIds.Count == 1);
        var other = world.Agents.First((a) => a.Id == home.MemberIds[0]);
        var had = me.Money;
        Life.OnAccepted(world, me, other, "gift");
        Assert.True(world.Economy!.Households.First((h) => h.Id == me.HouseholdId).Marks < had);
        Same();
        Life.Relocate(world, other, me.HouseholdId);
        Same();
    }

    /// <summary>Someone who lived alone moves in elsewhere: what their old house is known for is still there after a load, and their pot is not.</summary>
    [Fact]
    public void AHouseLeftEmptySavesAndLoadsTheSame()
    {
        var world = Worlds.CreateLane(11);
        var home = world.Households.First((h) => h.Id != "ash" && h.MemberIds.Count == 1);
        SimLoop.Simulate(world, 0.05);
        world.Life!.Renovations = new() { new Renovation { House = home.HomeChunkId, Before = 10, After = 40, Day = 1 } };
        world.Life.Meals = new() { new SharedMeal { HouseholdId = home.Id, CookId = home.MemberIds[0], Quality = 0.5, Servings = 2, Until = 9000 } };
        Life.Relocate(world, world.Agents.First((a) => a.Id == home.MemberIds[0]), "ash");
        Assert.DoesNotContain(world.Households, (h) => h.Id == home.Id);
        var text = SaveFormat.SaveWorld(world, "x");
        Assert.Null(Soak.Difference(text, SaveFormat.SaveWorld(SaveFormat.LoadWorld(text), "x")));
    }

    /// <summary>What the player listed while a piece was in use goes on once it is free, without another word from them.</summary>
    [Fact]
    public void AListWaitingForATakenPieceGoesOnWhenItIsFree()
    {
        var world = Worlds.CreateLane(11);
        BuildLife.PublishHousehold(world);
        SimLoop.Simulate(world, 0.05);
        var me = world.Agents.First((a) => a.Role == "player");
        foreach (var other in world.Agents.Where((a) => a != me)) (other.X, other.Z, other.Life!.Autonomy) = (60, 0, "off");
        Actions.CancelAction(world, me);
        var sink = world.Objects.First((o) => o.ChunkId == me.HomeChunkId && ObjectActions.FixtureOf(o) == "sink");
        var holder = world.Agents.First((a) => a != me);
        Actions.CancelAction(world, holder);
        sink.OccupantId = holder.Id;
        Channels.Place(Channels.EnsureChannels(holder), new Hearth.Core.Sim.Action { Type = "use", ObjectId = sink.Id, Verb = "work", Clip = "rinse", Remaining = 20, Stage = "hold", StageTime = 0 });
        Channels.Mirror(holder);
        me.Queue = new List<QueuedUse> { new() { ObjectId = sink.Id, Verb = "work", Clip = "rinse", Label = "Wash", Hold = 5 } };
        for (var i = 0; i < 20; i++) SimLoop.Simulate(world, 0.05);
        Assert.Null(me.Action);
        Actions.CancelAction(world, holder);
        for (var i = 0; i < 4; i++) SimLoop.Simulate(world, 0.05);
        Assert.Equal(sink.Id, me.Action?.Next?.ObjectId ?? me.Action?.ObjectId);
    }
}

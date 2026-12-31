using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Building;
using Hearth.Core.Sim;
using Xunit;
using Xunit.Abstractions;

namespace Hearth.Core.Tests.Sim;

/// <summary>
/// Build mode feeds play: a piece placed, moved or cleared in the edited house is a piece the sim's
/// residents walk to, claim and use, at the spot it now stands, and never at the spot it left.
/// The walk field is process-wide, so these run alone with the other walk-field tests.
/// </summary>
[Collection("Walk field")]
public class BuildPlayTests
{
    readonly ITestOutputHelper output;
    public BuildPlayTests(ITestOutputHelper output) => this.output = output;

    static Agent P(World w, string id) => w.Agents.First((a) => a.Id == id);

    /// <summary>The lane with Ash House adopted as the household's shell (as build mode does on entry).</summary>
    internal static (World World, BuildingSession Session) Adopted(double seed = 7)
    {
        BuildLife.ResetPublished();
        var world = Worlds.CreateLane(seed);
        var session = new BuildingSession("cinder-lane", world.Building);
        session.Replace(BuildLife.AdoptStructure(session.Model, "ash-house"));
        Commit(world, session);
        return (world, session);
    }

    internal static void Commit(World world, BuildingSession session)
    {
        world.Building = session.Model;
        world.BuildRevision += 1;
        BuildLife.PublishHousehold(world);
    }

    static void Done()
    {
        BuildLife.ResetPublished();
        Occupy.SetWalkField(null);
    }

    /// <summary>Everyone but <paramref name="keep"/> is put somewhere out of the way, well and busy-free.</summary>
    static void Quiet(World world, string keep)
    {
        foreach (var agent in world.Agents)
        {
            agent.Action = null;
            agent.Channels = null;
            agent.Queue = new List<QueuedUse>();
            agent.ThinkAt = 0;
            if (agent.Id == keep) continue;
            agent.Needs.Hunger = 95;
            agent.Needs.Energy = 95;
        }
        foreach (var obj in world.Objects) obj.OccupantId = null;
    }

    /// <summary>What the person is using or walking to use now, or null.</summary>
    static string? Target(Agent agent)
    {
        foreach (var action in Channels.ActivitiesOf(agent))
        {
            if (action.Type == "use") return action.ObjectId;
            if (action.Type == "go" && action.Next?.Type == "use") return action.Next.ObjectId;
        }
        return null;
    }

    /// <summary>Run the sim a sim minute at a time until <paramref name="until"/> holds, at most <paramref name="minutes"/>.</summary>
    static List<string?> Run(World world, Agent agent, double minutes, Func<bool> until)
    {
        var seen = new List<string?>();
        var step = Time.SUBSTEP;
        var perMinute = 1 / (step * world.Clock.TimeScale);
        for (var i = 0; i < minutes * perMinute; i++)
        {
            SimLoop.Simulate(world, step);
            var target = Target(agent);
            if (seen.Count == 0 || seen[^1] != target) seen.Add(target);
            if (until()) break;
        }
        return seen;
    }

    [Fact]
    public void ATiredResidentSleepsInABedPlacedInBuildMode()
    {
        try
        {
            var (world, session) = Adopted();
            // Both starting beds go, so the placed one is the only bed at home.
            world.Objects.RemoveAll(obj => obj.ChunkId == "ash-house" && obj.Kind == "bed");
            session.SetTool("bed");
            Assert.True(session.AddFurniture(new FurniturePiece { Id = "bed-1", Kind = "bed", Position = new Vec2(7, 5.2), Rotation = 0, Footprint = new Footprint(2, 1.2) }).Ok);
            Commit(world, session);
            var bed = world.Objects.Single((obj) => obj.Id == "raised-bed-1");
            Assert.Equal("bed", ObjectActions.FixtureOf(bed));
            Assert.NotEqual(true, bed.Unreachable);
            Assert.Contains(ObjectActions.OffersFor(bed), (offer) => offer.Id == "sleep");
            Quiet(world, "jonah");
            var jonah = P(world, "jonah");
            jonah.Needs.Energy = 6;
            world.Clock.Minute = 23 * 60;
            var slept = false;
            var seen = Run(world, jonah, 120, () =>
            {
                slept = jonah.Action?.Type == "use" && jonah.Action.ObjectId == "raised-bed-1" && jonah.Action.Verb == "sleep";
                return slept;
            });
            output.WriteLine(string.Join(" > ", seen.Select((s) => s ?? "-")));
            Assert.True(slept, "Jonah never lay down in the placed bed");
            Assert.True(Math.Abs(jonah.X - bed.UseX) < 1.6 && Math.Abs(jonah.Z - bed.UseZ) < 1.6, $"Jonah sleeps at {jonah.X:0.0},{jonah.Z:0.0}, away from the bed");
        }
        finally { Done(); }
    }

    static FurniturePiece Fridge(Vec2 at) => new() { Id = "fridge-1", Kind = "prop", Catalog = "fridge", Position = at, Rotation = 0, Footprint = new Footprint(0.7, 0.68) };

    [Fact]
    public void AMovedFridgeIsUsedWhereItNowStands()
    {
        try
        {
            var (world, session) = Adopted();
            world.Objects.RemoveAll((obj) => obj.Kind is "fridge" or "cupboard" || ObjectActions.FixtureOf(obj) is "table" or "counter");
            session.SetTool("prop");
            Assert.True(session.AddFurniture(Fridge(new Vec2(7, 4))).Ok);
            Commit(world, session);
            var before = world.Objects.Single((obj) => obj.Id == "raised-fridge-1");
            var oldUse = (before.UseX, before.UseZ);
            // Moved across the house, into the back room.
            var moved = Revise.TryMoveFurniture(session.Model, "fridge-1", new Vec2(9.6, 12.4));
            Assert.True(moved.Ok, string.Join(",", moved.Issues?.Select((i) => i.Message) ?? new List<string>()));
            session.Replace(moved.Value);
            Commit(world, session);
            var fridge = world.Objects.Single((obj) => obj.Id == "raised-fridge-1");
            Assert.True(Math.Abs(fridge.UseX - oldUse.UseX) + Math.Abs(fridge.UseZ - oldUse.UseZ) > 3);
            Quiet(world, "jonah");
            var jonah = P(world, "jonah");
            jonah.Needs.Hunger = 8;
            world.Clock.Minute = 19 * 60;
            var ate = false;
            var nearOld = false;
            var seen = Run(world, jonah, 90, () =>
            {
                if (Target(jonah) == "raised-fridge-1" && Math.Abs(jonah.X - oldUse.UseX) < 0.4 && Math.Abs(jonah.Z - oldUse.UseZ) < 0.4 && jonah.Action?.Type == "use") nearOld = true;
                ate = jonah.Action?.Type == "use" && jonah.Action.ObjectId == "raised-fridge-1" && (jonah.Action.Stage ?? "hold") == "hold";
                return ate;
            });
            output.WriteLine(string.Join(" > ", seen.Select((s) => s ?? "-")));
            Assert.True(ate, "Jonah never ate from the moved fridge");
            Assert.False(nearOld);
            Assert.True(Math.Abs(jonah.X - fridge.UseX) < 1.0 && Math.Abs(jonah.Z - fridge.UseZ) < 1.0, $"Jonah is at {jonah.X:0.0},{jonah.Z:0.0}, not the fridge's new spot {fridge.UseX:0.0},{fridge.UseZ:0.0}");
        }
        finally { Done(); }
    }

    [Fact]
    public void AClearedPieceIsDroppedMidWalkAndNeverUsedAgain()
    {
        try
        {
            var (world, session) = Adopted();
            world.Objects.RemoveAll((obj) => obj.Kind is "fridge" or "cupboard" || ObjectActions.FixtureOf(obj) is "table" or "counter");
            session.SetTool("prop");
            Assert.True(session.AddFurniture(Fridge(new Vec2(9.6, 12.4))).Ok);
            Commit(world, session);
            Quiet(world, "jonah");
            var jonah = P(world, "jonah");
            jonah.Needs.Hunger = 8;
            world.Clock.Minute = 19 * 60;
            // Wait until he is on his way to it, then clear it from under him.
            Run(world, jonah, 60, () => Target(jonah) == "raised-fridge-1");
            Assert.Equal("raised-fridge-1", Target(jonah));
            var removed = session.RemoveFurniture("fridge-1");
            Assert.True(removed.Ok);
            Commit(world, session);
            Assert.DoesNotContain(world.Objects, (obj) => obj.Id == "raised-fridge-1");
            Assert.NotEqual("raised-fridge-1", Target(jonah));
            var again = false;
            Run(world, jonah, 60, () => again = Target(jonah) == "raised-fridge-1" || (jonah.Queue?.Any((q) => q.ObjectId == "raised-fridge-1") ?? false));
            Assert.False(again);
        }
        finally { Done(); }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("chalk")]
    public void StudyShelfKeepsOriginalOrPaintedFinish(string? finish)
    {
        try
        {
            var (world, session) = Adopted();
            var entry = RoomShelf.All.Single(e => e.Catalog == "study/bookshelf");
            Assert.Contains(Swatches.InGroups(entry.Swatches), s => s.Id == "chalk");
            Assert.True(session.RemoveFurniture(Builtins.PieceId("ash-tub")).Ok);
            session.SetTool("prop");
            Assert.True(session.AddFurniture(new FurniturePiece
            {
                Id = "study-test", Kind = "prop", Catalog = entry.Catalog,
                Position = new Vec2(15.4, 9.2), Rotation = 0, Footprint = entry.Footprint!, Finish = finish,
            }).Ok);
            Commit(world, session);
            var saved = SaveFormat.SaveWorld(world);
            var again = SaveFormat.LoadWorld(saved);
            var shelf = again.Building!.Furniture.Single(p => p.Id == "study-test");
            Assert.Equal(entry.Catalog, shelf.Catalog);
            Assert.Equal(finish, shelf.Finish);
        }
        finally { Done(); }
    }

    [Fact]
    public void FurnishingsFromTheShelfOfferTheirActionsAndABoredResidentDancesToTheRadio()
    {
        try
        {
            var (world, session) = Adopted();
            // (The tub the house came with stands where the bookshelf goes.)
            Assert.True(session.RemoveFurniture(Builtins.PieceId("ash-tub")).Ok);
            session.SetTool("prop");
            var pieces = new (string Shelf, Vec2 At, string Fixture, string Offer)[]
            {
                ("radio", new Vec2(10.4, 9.0), "radio", "dance"),
                ("floor-plant", new Vec2(5.0, 12.2), "plant", "water"),
                ("wall-art", new Vec2(11.6, 3.35), "art", "admire"),
                ("rug", new Vec2(6.6, 5.6), "rug", "shake"),
                ("bookshelf", new Vec2(15.4, 9.2), "bookcase", "read"),
                ("floor-lamp", new Vec2(4.5, 7.6), "lamp", "turn-off"),
            };
            foreach (var (shelf, at, _, _) in pieces)
            {
                var entry = Catalog.FURNISH_SHELF.Single((e) => e.Id == shelf);
                var added = session.AddFurniture(new FurniturePiece { Id = $"{shelf}-1", Kind = "prop", Catalog = entry.Catalog, Position = at, Rotation = 0, Footprint = entry.Footprint!, Finish = Swatches.InGroups(entry.Swatches).LastOrDefault()?.Id });
                Assert.True(added.Ok, shelf + ": " + string.Join(",", (added.Issues ?? new()).Select((i) => i.Message)));
            }
            Commit(world, session);
            foreach (var (shelf, _, fixture, offer) in pieces)
            {
                var obj = world.Objects.Single((o) => o.Id == $"raised-{shelf}-1");
                Assert.Equal(fixture, ObjectActions.FixtureOf(obj));
                Assert.Contains(ObjectActions.OffersFor(obj), (o) => o.Id == offer);
                Assert.Equal(Catalog.FURNISH_SHELF.Single((e) => e.Id == shelf).Label, obj.Label);
            }
            // Nothing else on the lane is fun for him: the radio is.
            world.Objects.RemoveAll((obj) => !obj.Id.StartsWith("raised-") && ObjectActions.OffersFor(obj).Any((o) => Needs.UseGain(o.Verb, o.Clip).Fun >= 1.5));
            Quiet(world, "jonah");
            var jonah = P(world, "jonah");
            jonah.Motives!.Fun = 3;
            world.Clock.Minute = 19 * 60;
            var danced = false;
            Run(world, jonah, 120, () => danced = jonah.Action?.Type == "use" && jonah.Action.ObjectId == "raised-radio-1");
            Assert.True(danced, "Jonah never used the radio");
        }
        finally { Done(); }
    }
}

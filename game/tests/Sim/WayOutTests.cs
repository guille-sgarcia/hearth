using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Building;
using Hearth.Core.Sim;
using Xunit;
using Layout = Hearth.Core.Sim.Layout;

namespace Hearth.Core.Tests.Sim;

/// <summary>Wherever a body can get to in and around a house of the lane, it can walk away from.</summary>
[Collection("Walk field")]
public class WayOutTests : IDisposable
{
    public WayOutTests() => BuildLife.ResetPublished();

    public void Dispose()
    {
        BuildLife.ResetPublished();
        Occupy.SetWalkField(null);
    }

    const double Fine = 0.1;

    /// <summary>Every tenth of a metre a body fits, squeezing, and can come to from <paramref name="from"/>, squeezing.</summary>
    static HashSet<(int X, int Z)> Free(double x0, double z0, double x1, double z1, double story, IEnumerable<(double X, double Z)> from)
    {
        var spots = new HashSet<(int X, int Z)>();
        var queue = new Queue<(int X, int Z)>();
        void Add(int x, int z)
        {
            var (px, pz) = (x * Fine, z * Fine);
            if (px < x0 || px > x1 || pz < z0 || pz > z1 || spots.Contains((x, z)) || Grid.BodyBlocked(px, pz, Grid.PINCH_RADIUS, story)) return;
            spots.Add((x, z));
            queue.Enqueue((x, z));
        }
        foreach (var (x, z) in from) Add((int)Math.Round(x / Fine), (int)Math.Round(z / Fine));
        while (queue.TryDequeue(out var at))
            foreach (var (dx, dz) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) }) Add(at.X + dx, at.Z + dz);
        return spots;
    }

    static void AllWalkOut(World world, HashSet<(int X, int Z)> spots, double story, double toX, double toZ)
    {
        var who = world.Agents.First((a) => a.Role != "player");
        world.Agents.RemoveAll((a) => a != who);
        bool There() => Math.Abs(who.X - toX) + Math.Abs(who.Z - toZ) < 1.5;
        var stuck = new List<string>();
        var (walked, pockets) = (0, 0);
        foreach (var (x, z) in spots.Order())
        {
            // Where the grid finds the way it is walked from every half metre; from every spot where it does not.
            var pocket = Grid.PocketAt(x * Fine, z * Fine, story) != null;
            if (!pocket && (x % 5 != 0 || z % 5 != 0)) continue;
            walked++;
            if (pocket) pockets++;
            Actions.CancelAction(world, who);
            (who.X, who.Z, who.Story, who.Queue) = (x * Fine, z * Fine, story, new List<QueuedUse>());
            // (Whoever squeezed past a table may give that errand up in the open beyond it, and set off once more from there.)
            var left = false;
            for (var go = 0; go < 2 && !There(); go++)
            {
                left = Actions.QueueWalk(world, who, toX, toZ, 0).Ok;
                for (var i = 0; left && i < 1500 && who.Action?.Type == "go"; i++) Actions.ProgressAction(world, who, 0.1, 0.15);
            }
            if (!There()) stuck.Add($"{x * Fine:0.0},{z * Fine:0.0} {(left ? $"got to {who.X:0.00},{who.Z:0.00}" : "no route")}");
        }
        Assert.True(walked > 30, $"only {walked} spots");
        Assert.True(stuck.Count == 0, $"{stuck.Count} of {walked} ({pockets} in pockets): " + string.Join("; ", stuck.Take(12)));
    }

    /// <summary>Furnished as a new game has them, and as the lane itself is built, which older games have.</summary>
    public static TheoryData<string, bool> Houses()
    {
        var all = new TheoryData<string, bool>();
        foreach (var house in Layout.STRUCTURES)
            if (house.Kind == "house") { all.Add(house.Id, true); all.Add(house.Id, false); }
        return all;
    }

    [Theory, MemberData(nameof(Houses))]
    public void FromEveryFreeSpotOfAHouseAndItsYardOneCanWalkToTheStreet(string id, bool furnished)
    {
        var world = furnished ? Worlds.CreateFurnishedLane(11) : Worlds.CreateLane(11);
        BuildLife.PublishHousehold(world);
        var house = Layout.StructureById(id)!;
        var south = house.MinZ > 0;
        // (Its side of the street, and two metres of yard round the other sides.)
        var (z0, z1) = south ? (0.5, house.MaxZ + 2) : (house.MinZ - 2, -0.5);
        var kerb = south ? z0 : z1;
        var spots = Free(house.MinX - 2, z0, house.MaxX + 2, z1, 0, Enumerable.Range(0, 60).Select((i) => (house.MinX + i * 0.2, kerb)));
        Assert.Contains(spots, (at) => Layout.InsideClosedHouse(at.X * Fine, at.Z * Fine)?.Id == id);
        AllWalkOut(world, spots, 0, house.DoorX!.Value, kerb);
    }

    [Fact]
    public void FromEveryFreeSpotOfTheBellowsOneCanWalkToTheStreet()
    {
        var world = Worlds.CreateLane(11);
        Life.Ensure(world);
        BuildLife.PublishHousehold(world);
        var spots = Free(ClubPlan.MinX, 0.5, ClubPlan.MaxX, ClubPlan.MaxZ, 0, new[] { (ClubPlan.DoorX, 0.5) });
        // (Into all three rooms, and up to every piece there is something to do at.)
        Assert.All(ClubPlan.PIECES, (piece) => Assert.Contains(((int)Math.Round(piece.UseX / Fine), (int)Math.Round(piece.UseZ / Fine)), spots));
        AllWalkOut(world, spots, 0, ClubPlan.DoorX, 0.5);
    }

    [Fact]
    public void FromEveryFreeSpotOfTheReadyBuiltCottageOneCanWalkToTheStreet()
    {
        const string lot = "alder-house";
        var world = Worlds.CreateLane(11);
        Life.Ensure(world);
        BuildLife.PublishHousehold(world);
        Assert.True(HomeHousing.SwitchHousehold(world, "ash").Ok);
        BuildLife.RefundPurse(world, 3000);
        Assert.True(HomePlots.Buy(world, "ash", lot).Ok);
        var plot = BuildLife.OpenHome(world, lot);
        Assert.True(plot.Ok);
        var session = new BuildingSession("lane", plot.Value);
        Assert.True(Play.ApplyEdit(session, StarterHome.Build(session.Model), BuildLife.PursePort(world)).Ok);
        BuildPlayTests.Commit(world, session);
        var site = HomePlots.Find(lot)!;
        var step = Households.DoorStep(lot)!.Value;
        AllWalkOut(world, Free(site.MinX, site.MinZ, site.MaxX, -0.5, 0, new[] { (step.X, step.Z) }), 0, step.X, -0.6);
    }

    [Fact]
    public void FromEveryFreeSpotOfTheLoftOneCanWalkToTheStreet()
    {
        var world = Worlds.CreateFurnishedLane(11);
        BuildLife.PublishHousehold(world);
        var house = Layout.StructureById("ash-house")!;
        var land = Occupy.WalkField().Stairs.Single((stair) => stair.ToStory == 1).Land;
        AllWalkOut(world, Free(house.MinX, house.MinZ, house.MaxX, house.MaxZ, 1, new[] { (land.X, land.Z) }), 1, house.DoorX!.Value, 0.5);
    }
}

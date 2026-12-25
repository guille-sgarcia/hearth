using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using Hearth.Core.Building;
using Hearth.Core.Sim;
using Xunit;
using Xunit.Abstractions;

namespace Hearth.Core.Tests.Sim;

/// <summary>
/// Rooms that matter to people: the room someone stands in gives them a moodlet from its score, edits in
/// build mode change it, and friends notice a renovation. Publishing a house sets the process-wide walk
/// field, so these run with the other walk-field tests.
/// </summary>
[Collection("Walk field")]
public class HomeRoomsTests
{
    readonly ITestOutputHelper output;
    public HomeRoomsTests(ITestOutputHelper output) => this.output = output;

    static Agent P(World w, string id) => w.Agents.First((a) => a.Id == id);

    static (World, BuildingSession) Adopt(string house, double seed = 7)
    {
        BuildLife.ResetPublished();
        var world = Worlds.CreateLane(seed);
        Life.Ensure(world);
        var session = new BuildingSession("cinder-lane", world.Building);
        session.Replace(BuildLife.AdoptStructure(session.Model, house));
        BuildPlayTests.Commit(world, session);
        return (world, session);
    }

    /// <summary>Lay out a shelf piece somewhere free in the room at <paramref name="near"/> (local metres), scanning outward.</summary>
    static string Lay(BuildingSession session, string shelfId, Vec2 near, int serial)
    {
        var entry = Catalog.FURNISH_SHELF.Concat(Catalog.KIT_SHELF).Concat(Catalog.CITY_SHELF).First((e) => e.Id == shelfId);
        var room = Rooms.DeriveRooms(session.Model, 0).First((r) => Geom.PointInPolygon(near, r.Polygon));
        for (var ring = 0; ring < 30; ring++)
        {
            for (var k = 0; k < Math.Max(1, ring * 6); k++)
            {
                var angle = k * Math.PI * 2 / Math.Max(1, ring * 6);
                var at = new Vec2(Math.Round((near.X + Math.Cos(angle) * ring * 0.3) * 4) / 4, Math.Round((near.Z + Math.Sin(angle) * ring * 0.3) * 4) / 4);
                if (!Geom.PointInPolygon(at, room.Polygon)) continue;
                var piece = new FurniturePiece { Id = $"{shelfId}-{serial}", Kind = entry.Kind!, Catalog = entry.Catalog, Position = at, Rotation = 0, Footprint = entry.Footprint!, Story = 0 };
                if (session.AddFurniture(piece).Ok) return piece.Id;
            }
        }
        throw new InvalidOperationException($"No room for {shelfId} near {near}");
    }

    static void Done()
    {
        BuildLife.ResetPublished();
        Occupy.SetWalkField(null);
    }

    [Fact]
    public void DecorLaidInTheLivingRoomIsFeltByWhoeverSitsThere()
    {
        try
        {
            var (world, session) = Adopt("ash-house");
            var mira = P(world, "mira");
            // Standing in Ash House's back room (the lounge, the table and the television).
            mira.X = 9.6;
            mira.Z = 11.2;
            mira.Story = null;
            var before = HomeRooms.RoomAt(world, mira.X, mira.Z, 0);
            Assert.NotNull(before);
            Assert.Equal("living room", before!.Kind);
            var cached = HomeRooms.Of(world, "ash-house");
            Assert.Same(cached, HomeRooms.Of(world, "ash-house"));
            var serial = 1;
            foreach (var id in new[] { "floor-plant", "house-plant", "wall-art", "rug", "floor-lamp", "bookshelf", "armchair", "framed-print" })
                Lay(session, id, new Vec2(9, 10.6), serial++);
            BuildPlayTests.Commit(world, session);
            Assert.NotSame(cached, HomeRooms.Of(world, "ash-house"));
            var after = HomeRooms.RoomAt(world, mira.X, mira.Z, 0)!;
            output.WriteLine($"{before.Title} {before.Score} → {after.Title} {after.Score}: {RoomScores.FactorLine(after, 5)}");
            Assert.True(after.Score > before.Score);
            Assert.True(after.Score >= 3);
            Assert.Equal("Cosy living room", after.Title);
            var moods = Moods.Compute(world, mira);
            var room = moods.Single((m) => m.Id == "room");
            Assert.Equal(after.Score, room.Value);
            Assert.Equal("+" + after.Score + " Cosy living room", Moods.Line(room));
        }
        finally { Done(); }
    }

    [Fact]
    public void ABoxedInBedroomWithNoWindowFeelsBad()
    {
        try
        {
            var (world, session) = Adopt("ash-house");
            // A box room walled off between the kitchen's inner walls (its counter cleared): no window, a bed, nothing else.
            Assert.True(session.RemoveFurniture(Builtins.PieceId("ash-counter")).Ok);
            foreach (var (id, a, b) in new[] { ("c1", new Vec2(6.2, 5.4), new Vec2(9.05, 5.4)), ("c2", new Vec2(6.2, 5.4), new Vec2(6.2, 8.15)) })
            {
                var added = session.AddWall(new WallSegment { Id = id, A = a, B = b, Thickness = 0.12, Height = 2.7, Story = 0 });
                Assert.True(added.Ok, id + ": " + string.Join(",", (added.Issues ?? new()).Select((i) => i.Code + " " + i.Message)));
            }
            Lay(session, "bed", new Vec2(7.6, 6.8), 1);
            BuildPlayTests.Commit(world, session);
            var room = HomeRooms.RoomAt(world, 7.6, 7.7, 0)!;
            output.WriteLine($"{room.Title} {room.Score}: {RoomScores.FactorLine(room, 5)}");
            Assert.Equal("bedroom", room.Kind);
            Assert.True(room.Score <= -2);
            var jonah = P(world, "jonah");
            jonah.X = 7.6;
            jonah.Z = 7.7;
            var felt = Moods.Compute(world, jonah).Single((m) => m.Id == "room");
            Assert.True(felt.Value < 0);
            Assert.EndsWith("bedroom", felt.Label);
        }
        finally { Done(); }
    }

    [Fact]
    public void FriendsWhoVisitNoticeARenovationOnceAndTheLaneHearsOfIt()
    {
        try
        {
            var (world, session) = Adopt("moss-house");
            var baked = HomeRooms.BakedScore(world, "moss-house");
            var structure = Hearth.Core.Sim.Layout.StructureById("moss-house")!;
            var middle = new Vec2((structure.MinX + structure.MaxX) / 2, (structure.MinZ + structure.MaxZ) / 2);
            var serial = 1;
            foreach (var id in new[] { "floor-plant", "house-plant", "wall-art", "rug", "floor-lamp", "arc-lamp", "bookshelf", "framed-print", "loveseat", "floor-plant", "house-plant", "coffee-table", "dresser" })
                Lay(session, id, middle, serial++);
            BuildPlayTests.Commit(world, session);
            var now = HomeRooms.HouseScore(world, "moss-house");
            output.WriteLine($"moss-house {baked} → {now}");
            Assert.True(now - baked >= HomeRooms.NOTICE_GAIN);
            HomeRooms.Notice(world);
            var news = Assert.Single(world.Life!.Renovations!);
            Assert.Equal("moss-house", news.House);
            Assert.Empty(news.Seen);
            // Maren (a friend of Tess) walks in.
            var maren = P(world, "maren");
            maren.X = middle.X;
            maren.Z = middle.Z;
            var notes = world.Town!.Notes.Count;
            HomeRooms.Notice(world);
            Assert.Contains(maren.Memory, (m) => m.Text == "Loved what Tess did with the place" && m.Kind == "home_admired");
            Assert.Contains(maren.Life!.Moodlets, (m) => m.Id == "admired-home" && m.Value > 0);
            Assert.Contains("maren", news.Seen);
            Assert.Equal(notes + 1, world.Town.Notes.Count);
            Assert.Equal("Maren loved what Tess did with Moss House.", world.Town.Notes[^1].Text);
            // Noticed once: another minute inside adds nothing.
            var memories = maren.Memory.Count;
            HomeRooms.Notice(world);
            Assert.Equal(memories, maren.Memory.Count);
            Assert.Equal(notes + 1, world.Town.Notes.Count);
            // The news is saved with the world and read back.
            var again = SaveFormat.LoadWorld(SaveFormat.SaveWorld(world));
            var kept = Assert.Single(again.Life!.Renovations!);
            Assert.Equal(news.After, kept.After);
            Assert.Contains("maren", kept.Seen);
        }
        finally { Done(); }
    }

    [Fact]
    public void AnUneditedLaneHasNoRenovationsAndSavesAsBefore()
    {
        var world = Worlds.CreateLane(3);
        SimLoop.Simulate(world, 30);
        Assert.Null(world.Life?.Renovations);
        Assert.DoesNotContain("renovations", SaveFormat.SaveWorld(world));
    }

    [Fact]
    public void ASavedRenovationThatNoLongerFitsTheWorldIsDropped()
    {
        var world = Worlds.CreateLane(3);
        SimLoop.Simulate(world, 5);
        var saved = JsonNode.Parse(SaveFormat.SaveWorld(world))!;
        var life = saved["world"]?["life"] ?? saved["life"];
        Assert.NotNull(life);
        life!["renovations"] = JsonNode.Parse("[{\"house\":\"moss-house\",\"before\":0,\"after\":2.5,\"day\":1,\"seen\":[\"maren\",\"nobody\"],\"told\":false},{\"house\":\"the-moon\",\"before\":0,\"after\":3,\"day\":1,\"seen\":[],\"told\":false},{\"house\":\"moss-house\",\"before\":\"x\",\"after\":1,\"day\":1,\"seen\":[],\"told\":false}]");
        var loaded = SaveFormat.LoadWorld(saved.ToJsonString());
        var kept = Assert.Single(loaded.Life!.Renovations!);
        Assert.Equal("moss-house", kept.House);
        Assert.Equal(new[] { "maren" }, kept.Seen);
    }

    /// <summary>"A real home" asks for rooms that feel wonderful: reachable by buying better things, without building.</summary>
    [Fact]
    public void EveryHouseCanBeMadeARealHomeWithoutBuilding()
    {
        try
        {
            BuildLife.ResetPublished();
            var world = Worlds.CreateLane(7);
            Life.Ensure(world);
            var bad = new List<string>();
            foreach (var home in world.Households.Where((h) => h.MemberIds.Count > 0))
            {
                var me = P(world, home.MemberIds[0]);
                var before = HomeRooms.HouseScore(world, home.HomeChunkId);
                while (true)
                {
                    world.Economy = world.Economy with { Households = world.Economy.Households.Select((h) => h.Id == home.Id ? h with { Marks = 500, Envelopes = Hearth.Core.Economy.Money.Allocate(500, h.BudgetShares) } : h).ToList() };
                    if (HomePurse.Offers(world, me).FirstOrDefault() is not { } buy) break;
                    Assert.True(HomePurse.Better(world, me, buy.Target).Ok);
                }
                var rooms = HomeRooms.Of(world, home.HomeChunkId);
                var best = rooms.Where((r) => r.Kind != "bathroom").Max((r) => r.Score);
                var house = HomeRooms.HouseScore(world, home.HomeChunkId);
                output.WriteLine($"{home.Id}: {before} -> {house}, best {best}: {string.Join(" | ", rooms.Select((r) => $"{r.Kind} {r.Area} {r.Score} ({RoomScores.FactorLine(r)})"))}");
                if (best < 3 || house < 2) bad.Add($"{home.Id} best {best}, house {house}");
            }
            Assert.True(bad.Count == 0, string.Join("; ", bad));
        }
        finally { Done(); }
    }
}

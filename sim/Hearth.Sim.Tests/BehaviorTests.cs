using Hearth.Sim;
using Xunit;

namespace Hearth.Sim.Tests;

public class BehaviorTests
{
    [Fact]
    public void Floor_heights_stay_put()
    {
        Assert.Equal(0.34, Rules.FinishedFloor);
        Assert.Equal(0, Rules.ExteriorGround);
        Assert.Equal(2.88, Rules.UpperSlabTop, 6);
        Assert.Equal(0.34, Rules.CanonicalFloorY(0), 6);
        Assert.Equal(2.88, Rules.CanonicalFloorY(1), 6);
        Assert.Equal(2.88, Rules.FinishedFloorY(1, 2.7), 6);
    }

    [Fact]
    public void Opening_clock_is_monday_morning()
    {
        var world = Lane.Create();
        Assert.Equal("09:24", Rules.FormatClock(world.Clock.Minute));
        Assert.Equal("morning", Rules.PhaseOf(world.Clock.Minute));
        Assert.Equal("Monday", Rules.WeekdayName(world.Clock.Day));
        Assert.Equal(5, world.Agents.Count);
        Assert.Equal("Mira Ellison", world.Agents[0].Name);
        Assert.Equal(10, world.Objects.First(item => item.Id == "ash-fridge").Servings);
    }

    [Fact]
    public void Mulberry32_matches_the_typescript_stream()
    {
        var first = Rules.NextRng(1);
        Assert.Equal(1831565814u, first.State);
        Assert.Equal(0.6270739405881613, first.Value, 12);
        var seeded = Rules.NextRng(42);
        Assert.Equal(1831565855u, seeded.State);
        Assert.Equal(0.6011037519201636, seeded.Value, 12);
    }

    [Fact]
    public void Needs_decay_and_meals_use_the_same_rates()
    {
        var person = Lane.Create().Agents.First(agent => agent.Id == "mira");
        person.Action = null;
        var hunger = person.Needs.Hunger;
        Rules.DecayNeeds(person, 10);
        Assert.Equal(hunger - 1.6, person.Needs.Hunger, 6);
        Assert.Equal(8.4, Rules.UseGain("eat", "eat")["hunger"]);
        Assert.False(Rules.UseGain("eat", "snack").ContainsKey("hunger"));
    }

    [Fact]
    public void Pause_holds_the_clock_the_walk_and_clears_interact()
    {
        var world = Lane.Create(3);
        var mira = world.Agents.First(agent => agent.Id == "mira");
        var minute = world.Clock.Minute;
        var hunger = mira.Needs.Hunger;
        var x = mira.X;
        world.Clock.TimeScale = 0;
        world.Control.WishX = 1;
        world.Control.HasWish = true;
        world.Control.Interact = true;
        Lane.Simulate(world, 2);
        Assert.Equal(minute, world.Clock.Minute);
        Assert.Equal(hunger, mira.Needs.Hunger);
        Assert.Equal(x, mira.X);
        Assert.False(world.Control.Interact);
    }

    [Fact]
    public void A_faster_pace_moves_the_day_and_the_resident()
    {
        var calm = Lane.Create(4);
        var rush = Lane.Create(4);
        rush.Clock.TimeScale = 4.5;
        Lane.Simulate(calm, 2);
        Lane.Simulate(rush, 2);
        var start = 1 * 1440 + 9 * 60 + 24;
        var calmMinutes = calm.Clock.Day * 1440 + calm.Clock.Minute - start;
        var rushMinutes = rush.Clock.Day * 1440 + rush.Clock.Minute - start;
        Assert.True(rushMinutes > calmMinutes * 2);

        var slowWorld = Lane.Create(1);
        var fastWorld = Lane.Create(1);
        Person Park(World world)
        {
            var jonah = world.Agents.First(agent => agent.Id == "jonah");
            jonah.Action = new Act { Type = "go", Waypoints = [new Point { X = jonah.X + 4, Z = jonah.Z }], Next = "idle" };
            return jonah;
        }
        var slow = Park(slowWorld);
        var fast = Park(fastWorld);
        var slowStart = slow.X;
        var fastStart = fast.X;
        fastWorld.Clock.TimeScale = 4.5;
        Lane.Simulate(slowWorld, 0.5);
        Lane.Simulate(fastWorld, 0.5);
        Assert.True(fast.X - fastStart > (slow.X - slowStart) * 2);
    }

    [Fact]
    public void The_same_seed_stays_in_step()
    {
        var a = Lane.Create(42);
        var b = Lane.Create(42);
        Lane.Simulate(a, 18);
        Lane.Simulate(b, 18);
        Assert.Equal(Lane.Serialize(a, "t"), Lane.Serialize(b, "t"));
    }

    [Fact]
    public void A_snack_spends_a_serving_and_eating_it_fills_hunger()
    {
        var world = Lane.Create(8);
        var jonah = world.Agents.First(agent => agent.Id == "jonah");
        var fridge = world.Objects.First(item => item.Id == "ash-fridge");
        jonah.X = fridge.UseX;
        jonah.Z = fridge.UseZ;
        jonah.Needs.Hunger = 4;
        jonah.Action = null;
        jonah.ThinkAt = 0;
        foreach (var other in world.Agents.Where(agent => agent.Id != "jonah"))
        {
            other.Needs.Hunger = 95;
            other.Needs.Energy = 95;
            other.Needs.Social = 95;
            other.Needs.Purpose = 95;
            other.Motives.Fun = 95;
            other.SocialCooldown = 40;
            other.Action = new Act { Type = "use", Verb = "sit", Clip = "sit", Remaining = 500, Stage = "hold" };
        }
        var before = fridge.Servings;
        Lane.Simulate(world, 30);
        Assert.True(fridge.Servings < before);
        Assert.True(jonah.Needs.Hunger > 4);
    }

    [Fact]
    public void Low_affinity_declines_a_talk_when_company_is_high()
    {
        var world = Lane.Create();
        var mira = world.Agents.First(agent => agent.Id == "mira");
        var ren = world.Agents.First(agent => agent.Id == "ren");
        ren.Action = null;
        ren.Needs.Social = 80;
        ren.Needs.Energy = 80;
        ren.Needs.Hunger = 80;
        var bond = world.Relationships.First(item => item.A == "mira" && item.B == "ren");
        bond.Affinity = 7;
        Assert.False(Lane.WillAcceptTalk(world, mira, ren));
        bond.Affinity = 48;
        Assert.True(Lane.WillAcceptTalk(world, mira, ren));
        Assert.Equal("Distant", Rules.BondLabel(7));
        Assert.Equal("Close", Rules.BondLabel(74));
    }

    [Fact]
    public void A_finished_talk_raises_affinity_by_seven()
    {
        var world = Lane.Create();
        var ren = world.Agents.First(agent => agent.Id == "ren");
        var before = Lane.Affinity(world, "adele", "ren");
        ren.Action = new Act { Type = "talk", PartnerId = "adele", Remaining = 0.1 };
        Lane.Simulate(world, 1);
        Assert.Equal(before + 7, Lane.Affinity(world, "adele", "ren"));
    }

    [Fact]
    public void A_harbor_hour_pays_six_marks()
    {
        var world = Lane.Create();
        var mira = world.Agents.First(agent => agent.Id == "mira");
        world.Clock.Minute = 8 * 60;
        world.Clock.TimeScale = 1;
        mira.Role = "resident";
        mira.Action = new Act { Type = "shift", WorkplaceId = "harbor" };
        mira.ThinkAt = double.PositiveInfinity;
        var money = mira.Money;
        Lane.Simulate(world, 60);
        Assert.Equal(money + 6, mira.Money);
    }

    [Fact]
    public void Shift_minutes_stay_inside_the_window()
    {
        Assert.Equal(60, Rules.MinutesInShift(8 * 60, 60, 8 * 60, 16 * 60));
        Assert.Equal(0, Rules.MinutesInShift(2 * 60, 30, 8 * 60, 16 * 60));
        Assert.Equal(30, Rules.MinutesInShift(15 * 60 + 30, 60, 8 * 60, 16 * 60));
    }

    [Fact]
    public void Saves_round_trip_and_reject_another_schema()
    {
        var world = Lane.Create(5);
        Lane.AddFloor(world, "ash", 8.1, 6.2, 1);
        var json = Lane.Serialize(world, "2026-12-12T17:00:00Z");
        var loaded = Lane.Deserialize(json);
        Assert.Equal(world.Agents.Count, loaded.Agents.Count);
        Assert.Equal(2.88, Lane.FloorTop(loaded.Building.Floors[0]), 6);
        Assert.Equal(world.Clock.Minute, loaded.Clock.Minute);
        Assert.Throws<InvalidDataException>(() => Lane.Deserialize("{\"runtime\":\"typescript\",\"schemaVersion\":2,\"world\":{}}"));
    }

    [Fact]
    public void Build_mode_undoes_a_floor_and_snaps_to_the_grid()
    {
        var world = Lane.Create();
        var floor = Lane.AddFloor(world, "ash", 8.12, 6.08, 0, "tile");
        Assert.Equal(8.0, floor.Ax);
        Assert.Equal(6.0, floor.Az);
        Assert.Equal(0.34, Lane.FloorTop(floor));
        Assert.True(Lane.UndoBuild(world));
        Assert.Empty(world.Building.Floors);
        Assert.True(Lane.RedoBuild(world));
        Assert.Single(world.Building.Floors);
        var wall = Lane.AddWall(world, "ash", 4, 3, 8, 3, 0);
        Assert.Equal(Rules.GroundWallTop, wall.Height);
    }

    [Fact]
    public void Someone_stands_on_the_interior_floor_and_the_street()
    {
        var world = Lane.Create();
        var mira = world.Agents.First(agent => agent.Id == "mira");
        var jonah = world.Agents.First(agent => agent.Id == "jonah");
        Assert.Equal(0.34, Rules.StandingY(world, mira));
        Assert.Equal(0, Rules.StandingY(world, jonah));
        mira.Story = 1;
        Assert.Equal(2.88, Rules.StandingY(world, mira), 5);
    }
}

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

    [Fact]
    public void A_path_around_a_wall_is_not_the_straight_line()
    {
        var path = Nav.FindPath(2, 1, 6.55, 4.15);
        Assert.True(path.Count > 2);
        Assert.Contains(path, point => point.X > 8.5 && point.Z < 3.4);
        var straight = Rules.Hypot(6.55 - 2, 4.15 - 1);
        double walked = 0;
        var cursor = (X: 2.0, Z: 1.0);
        foreach (var point in path)
        {
            walked += Rules.Hypot(point.X - cursor.X, point.Z - cursor.Z);
            cursor = (point.X, point.Z);
        }
        Assert.True(walked > straight);
    }

    [Fact]
    public void Weather_commute_shop_and_study_follow_the_lane_rules()
    {
        var first = Weather.At(1, 1, 9 * 60 + 24);
        Assert.Equal(first, Weather.At(1, 1, 9 * 60 + 24));
        Assert.Equal("walk", Commute.Choose(6, wet: true, late: true));
        Assert.Equal("ride", Commute.Choose(20, wet: true, late: false));
        Assert.Equal("walk", Commute.Choose(20, wet: false, late: false));
        Assert.Equal("ride", Commute.Choose(50, wet: false, late: false));
        Assert.False(Shop.Open("ellison-stall", 7, 10 * 60));
        Assert.True(Shop.Open("ellison-stall", 1, 10 * 60));
        var world = Lane.Create();
        var adele = world.Agents.First(agent => agent.Id == "adele");
        adele.Needs.Hunger = 80;
        adele.Needs.Energy = 80;
        adele.X = 0;
        adele.Z = 0;
        Assert.NotNull(Study.Offer(world, adele));
        var jonah = world.Agents.First(agent => agent.Id == "jonah");
        jonah.Needs.Hunger = 80;
        jonah.Needs.Energy = 80;
        jonah.X = 0;
        jonah.Z = 0;
        Assert.NotNull(Shop.TendOffer(world, jonah));
    }

    [Fact]
    public void Duty_cards_talks_and_the_mind_change_the_record()
    {
        var world = Lane.Create();
        world.Clock.Minute = 9 * 60;
        var card = Duty.View(world, "harbor");
        Assert.NotNull(card);
        Assert.Contains(card!.Choices, choice => choice.Id == "clear");
        Duty.Choose(world, "harbor", "hold");
        Assert.True(Duty.View(world, "harbor")!.Late);
        Duty.Skip(world, "bakery");
        Assert.True(Duty.View(world, "bakery")!.RoutineDone);
        var before = Bonds.Between(world, "mira", "jonah").Affection;
        Bonds.Apply(world, "mira", "jonah", "pleasant_talk");
        Assert.Equal(before + 20, Bonds.Between(world, "mira", "jonah").Affection);
        Assert.Equal(before + 20, Bonds.Between(world, "jonah", "mira").Affection);
        var jonah = world.Agents.First(agent => agent.Id == "jonah");
        jonah.Needs.Hunger = 5;
        var choice = Mind.Decide(jonah, 0, [new MindAction { Id = "ash-fridge", Need = "appetite", Effect = 1.2, X = jonah.X, Z = jonah.Z }]);
        Assert.Equal("ash-fridge", choice);
    }

    [Fact]
    public void Schema_two_keeps_a_look_and_rejects_another_runtime()
    {
        var world = Lane.Create();
        world.Agents[0].Look.Height = 0.82;
        world.Agents[0].Look.Hair = "bob";
        var loaded = Lane.Deserialize(Lane.Serialize(world, "2026-12-12T18:00:00Z"));
        Assert.Equal(2, loaded.SchemaVersion);
        Assert.Equal(0.82, loaded.Agents[0].Look.Height);
        Assert.Equal("bob", loaded.Agents[0].Look.Hair);
        Assert.Throws<InvalidDataException>(() => Lane.Deserialize("{\"runtime\":\"typescript\",\"schemaVersion\":2,\"world\":{}}"));
    }

    [Fact]
    public void Tab_plays_the_next_household_member_and_the_one_left_starts_an_intent()
    {
        var world = Lane.Create();
        var mira = world.Agents.First(agent => agent.Id == "mira");
        var jonah = world.Agents.First(agent => agent.Id == "jonah");
        var sofa = world.Objects.First(item => item.Id == "ash-sofa");
        sofa.OccupantId = mira.Id;

        var played = Lane.SwitchPlayed(world);
        Assert.Same(jonah, played);
        Assert.Equal("player", jonah.Role);
        Assert.Equal("simple", jonah.NeedSet);
        Assert.Null(jonah.Action);
        Assert.Equal("resident", mira.Role);
        Assert.Equal("wellbeing", mira.NeedSet);
        Assert.NotNull(mira.Action);
        Assert.False(string.IsNullOrEmpty(mira.LastAct));
        Assert.NotEqual(mira.Id, sofa.OccupantId);
        Assert.Equal(1, world.Agents.Count(agent => agent.Role == "player"));

        var back = Lane.SwitchPlayed(world);
        Assert.Same(mira, back);
        Assert.Equal("player", mira.Role);
        Assert.Equal("simple", mira.NeedSet);
        Assert.Null(mira.Action);
        Assert.Equal("resident", jonah.Role);
        Assert.Equal("wellbeing", jonah.NeedSet);
        Assert.NotNull(jonah.Action);

        var maple = Lane.Create();
        foreach (var person in maple.Agents)
        {
            person.Role = person.Id == "nia" ? "player" : "resident";
            person.NeedSet = person.Role == "player" ? "simple" : "wellbeing";
        }
        var nia = maple.Agents.First(agent => agent.Id == "nia");
        Assert.Same(nia, Lane.SwitchPlayed(maple));
        Assert.Equal("player", nia.Role);
        Assert.Equal("resident", maple.Agents.First(agent => agent.Id == "mira").Role);
    }

    [Fact]
    public void A_refused_talk_names_the_check_that_failed()
    {
        var world = Lane.Create();
        var mira = world.Agents.First(agent => agent.Id == "mira");
        var ren = world.Agents.First(agent => agent.Id == "ren");
        ren.Needs.Energy = 80;
        ren.Needs.Hunger = 80;
        ren.Needs.Social = 40;
        ren.Action = new Act { Type = "use", Verb = "sit", Clip = "sit", Remaining = 10, Stage = "hold" };
        Assert.Equal("busy", Lane.TalkBlock(world, mira, ren));
        Assert.False(Lane.WillAcceptTalk(world, mira, ren));

        ren.Action = null;
        ren.Needs.Energy = 17;
        Assert.Equal("energy under 18", Lane.TalkBlock(world, mira, ren));

        ren.Needs.Energy = 18;
        ren.Needs.Hunger = 15;
        Assert.Equal("hunger under 16", Lane.TalkBlock(world, mira, ren));

        ren.Needs.Hunger = 16;
        Assert.Null(Lane.TalkBlock(world, mira, ren));
        Assert.True(Lane.WillAcceptTalk(world, mira, ren));

        ren.Needs.Social = 80;
        var bond = world.Relationships.First(item => item.A == "mira" && item.B == "ren");
        bond.Affinity = 7;
        Assert.Equal("affinity under 8 with social above 55", Lane.TalkBlock(world, mira, ren));
        Assert.False(Lane.WillAcceptTalk(world, mira, ren));

        bond.Affinity = 20;
        Assert.Equal("social at least 70", Lane.TalkBlock(world, mira, ren));

        bond.Affinity = 48;
        Assert.Null(Lane.TalkBlock(world, mira, ren));
        Assert.True(Lane.WillAcceptTalk(world, mira, ren));
    }

    [Fact]
    public void A_finished_talk_keeps_the_memory_line_it_wrote()
    {
        var world = Lane.Create();
        var ren = world.Agents.First(agent => agent.Id == "ren");
        var adele = world.Agents.First(agent => agent.Id == "adele");
        ren.Action = new Act { Type = "talk", PartnerId = "adele", Remaining = 0.1 };
        Lane.Simulate(world, 1);
        var affinity = Lane.Affinity(world, "adele", "ren");
        Assert.Equal($"Spoke together ({Rules.BondLabel(affinity)})", ren.Memory[^1].Text);
        Assert.Equal("Spoke with Ren Park", adele.Memory[^1].Text);
    }

    [Fact]
    public void A_player_wall_blocks_FindPath_on_its_story()
    {
        var before = Nav.FindPath(0, -4, 30, -4);
        Assert.DoesNotContain(before, point => point.Z < -6 || point.Z > -2);

        var world = Lane.Create();
        var wall = Lane.AddWall(world, "ash", 15, -6, 15, -2, 0);
        Assert.Equal(0, wall.Story);
        Assert.Equal(Rules.GroundWallTop, wall.Height);
        using (Nav.Rebuild(world.Building.Walls))
        {
            var blocked = Nav.FindPath(0, -4, 30, -4, 0);
            Assert.Contains(blocked, point => point.Z < -6.15 || point.Z > -1.85);
            Assert.DoesNotContain(blocked, point => Math.Abs(point.X - 15) <= 0.11 && point.Z > -5.9 && point.Z < -2.1);
        }

        Assert.True(Lane.UndoBuild(world));
        Assert.Empty(world.Building.Walls);
        using (Nav.Rebuild(world.Building.Walls))
        {
            var cleared = Nav.FindPath(0, -4, 30, -4);
            Assert.DoesNotContain(cleared, point => point.Z < -6 || point.Z > -2);
        }

        Lane.AddWall(world, "ash", 15, -6, 15, -2, 1);
        using (Nav.Rebuild(world.Building.Walls))
        {
            var ground = Nav.FindPath(0, -4, 30, -4, 0);
            Assert.DoesNotContain(ground, point => point.Z < -6 || point.Z > -2);
            var upper = Nav.FindPath(0, -4, 30, -4, 1);
            Assert.Contains(upper, point => point.Z < -6.15 || point.Z > -1.85);
        }

        var leaked = Nav.FindPath(0, -4, 30, -4);
        Assert.DoesNotContain(leaked, point => point.Z < -6 || point.Z > -2);
    }

    [Fact]
    public void Simulate_rebuilds_the_grid_around_a_new_wall()
    {
        var world = Lane.Create();
        var mira = world.Agents.First(agent => agent.Id == "mira");
        mira.X = 0;
        mira.Z = -4;
        mira.Story = 0;
        mira.Action = null;
        Lane.AddWall(world, "ash", 15, -6, 15, -2, 0);
        world.Control.WishX = 30;
        world.Control.WishZ = -4;
        world.Control.WishStory = 0;
        world.Control.HasWish = true;
        world.Clock.TimeScale = 1;
        Lane.Simulate(world, 0.05);
        var path = mira.Action!.Waypoints;
        Assert.Contains(path, point => point.Z < -6.15 || point.Z > -1.85);
    }

    [Fact]
    public void The_loft_stair_changes_story_at_the_landing()
    {
        var path = Nav.Route(12.9, 6.45, 0, 7.2, 10.8, 1);
        var up = path.ToList().FindIndex(point => point.Story == 1);
        Assert.True(up > 0);
        Assert.All(path.Take(up), point => Assert.Equal(0, point.Story));
        Assert.All(path.Skip(up), point => Assert.Equal(1, point.Story));
        Assert.InRange(path[up].X, Loft.HeadX - 0.75, Loft.HeadX + 0.75);
        Assert.InRange(path[up].Z, Loft.HeadZ - 0.75, Loft.HeadZ + 0.75);
        Assert.Equal(7.2, path[^1].X, 5);
        Assert.Equal(10.8, path[^1].Z, 5);

        var down = Nav.Route(7.2, 10.8, 1, 12.9, 6.45, 0);
        var drop = down.ToList().FindIndex(point => point.Story == 0);
        Assert.True(drop > 0);
        Assert.InRange(down[drop].X, Loft.FootX - 0.75, Loft.FootX + 0.75);
        Assert.InRange(down[drop].Z, Loft.FootZ - 0.75, Loft.FootZ + 0.75);

        var world = Lane.Create();
        var mira = world.Agents.First(agent => agent.Id == "mira");
        Lane.QueueWalk(world, mira, 7.2, 10.8, 1);
        Assert.NotNull(mira.Action);
        Assert.Equal(0, mira.Action!.Waypoints[0].Story);
        Assert.Contains(mira.Action.Waypoints, point => point.Story == 1);
        Assert.Equal(2.88, Rules.StandingY(world, new Person { Story = 1, X = 7.2, Z = 10.8 }), 5);
    }

    [Fact]
    public void Clicking_the_loft_or_the_stair_sets_the_story()
    {
        Assert.Equal(1, Loft.ClickStory(cameraUpstairs: true, 8, 8));
        Assert.Equal(0, Loft.ClickStory(cameraUpstairs: true, 0, -4));
        Assert.Equal(1, Loft.ClickStory(cameraUpstairs: false, Loft.CenterX, Loft.CenterZ));
        Assert.Equal(0, Loft.ClickStory(cameraUpstairs: false, 12.9, 6.45));
        Assert.Equal(0.34, Rules.FinishedFloor, 6);
        Assert.Equal(0, Rules.ExteriorGround, 6);
        Assert.Equal(2.88, Rules.UpperSlabTop, 6);
    }
}

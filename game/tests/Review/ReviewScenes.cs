using System;
using System.IO;
using System.Linq;
using Hearth.Core.Building;
using Hearth.Core.Sim;
using Hearth.Core.Tests.Sim;
using Xunit;

namespace Hearth.Core.Tests.Review;

/// <summary>Saves to look at in the running game. <c>REVIEW_SCENES=folder</c>: one folder for each, with <c>save.json</c> in it, as a player's own folder has.</summary>
[Collection("Walk field")]
public class ReviewScenes : IDisposable
{
    public void Dispose() { BuildLife.ResetPublished(); Occupy.SetWalkField(null); }

    static void Keep(World world, string folder, string name)
    {
        world.Clock.TimeScale = Time.PACE_SCALE[1];
        Directory.CreateDirectory(Path.Combine(folder, name));
        File.WriteAllText(Path.Combine(folder, name, "save.json"), SaveFormat.SaveWorld(world, "2026-12-31T00:00:00.000Z"));
        var me = world.Agents.First((agent) => agent.Role == "player");
        Kit.Out($"SCENE {name} {Time.FormatClock(world.Clock.Minute)} player {me.Id} {me.X:0.0},{me.Z:0.0},{me.Story ?? 0} scenes {string.Join(";", Crime.Scenes(world).Select((scene) => FormattableString.Invariant($"{scene.Kind}@{scene.X:0.0},{scene.Z:0.0},{scene.Story}")))}");
    }

    static void Go(World world, double minutes, Func<bool>? until = null, double step = 1) { var end = Life.Now(world) + minutes; while (Life.Now(world) < end && until?.Invoke() != true) SimLoop.Simulate(world, step); }

    [Fact]
    public void Folders()
    {
        if (Environment.GetEnvironmentVariable("REVIEW_SCENES") is not { Length: > 0 } folder) return;
        // At home: they have been found an hour ago, and the player stands in the room.
        {
            var (world, plan) = CrimeDeedTests.Going("killing", "stairs");
            var item = Crime.CaseOf(world, plan.CaseId)!;
            CrimePathTests.MakePlayer(world, "nia");
            var me = Kit.P(world, "nia");
            Actions.CancelAction(world, me);
            (me.X, me.Z, me.Story) = (item.X + 1.6, item.Z + 1, 0);
            Aftermath.Alarm(world, item, me, Life.Now(world));
            world.Clock.TimeScale = Time.PACE_SCALE[1];
            Keep(world, folder, "home");
            Go(world, 185);
            Actions.CancelAction(world, me);
            (me.X, me.Z, me.Story) = (item.X + 1.6, item.Z + 1, 0);
            world.Clock.Minute = 11 * 60; world.Clock.Day += 1;
            Keep(world, folder, "home-day");
        }
        // In a workplace, though the rules seldom let it come to that: the view has to know the walls all the same.
        {
            var world = CrimeSample.Lane(52);
            Crime.SetDark(world, "everyone");
            world.Clock.Minute = 13 * 60;
            var bakery = Workplaces.WorkSiteById("bakery")!;
            var item = Crime.Happened(world, "killing", bakery.ChunkId is { Length: > 0 } id ? id : bakery.Id, (bakery.MinX + bakery.MaxX) / 2, (bakery.MinZ + bakery.MaxZ) / 2, 0, "hugo", "maren");
            var victim = Kit.P(world, "hugo");
            (item.X, item.Z) = Deed.Room(bakery.UseX, bakery.UseZ + 0.6, 0);
            Aftermath.Killed(world, Crime.StateOf(world), item, victim, Life.Now(world));
            var me = world.Agents.First((agent) => agent.Role == "player");
            Actions.CancelAction(world, me);
            (me.X, me.Z, me.Story) = (item.X + 1, item.Z + 0.8, 0);
            Aftermath.Alarm(world, item, me, Life.Now(world));
            Keep(world, folder, "work");
        }
        // The station, lived in: a detective at the desk, a cadet, somebody in a cell with a visitor, people come for a hearing.
        foreach (var hour in new[] { 9.8, 21.5 })
        {
            var world = CrimeSample.NewGame(53);
            world.Clock.TimeScale = Time.PACE_SCALE[3];
            Go(world, 4 * 1440, () => world.Clock.Day >= 3 && Calendar.WeekdayIndex(world.Clock.Day) is >= 0 and < 3 && world.Clock.Minute > 700);
            var officers = world.Agents.Where((agent) => Careers.HasPoliceRank(world, agent, PoliceDuty.Desk)).ToList();
            var item = CrimeSample.Stage(world, "attempt");
            foreach (var clue in Crime.StateOf(world).Clues.Where((clue) => clue.CaseId == item.Id)) (clue.State, clue.Read, clue.FoundBy, clue.FoundAt, clue.Strength) = ("found", true, Crime.TOWN, Life.Now(world), 0.9);
            Detecting.Name(world, item.Id, CrimeSample.DOER, Crime.TOWN);
            var arrest = Law.Arrest(world, item.Id, CrimeSample.DOER, Crime.TOWN);
            foreach (var who in new[] { "nia", "tess", "adele", "ren", "jonah" }) if (world.Agents.Exists((agent) => agent.Id == who)) { var row = SocialModel.Feelings(world, who, CrimeSample.DOER); (row.Friendship, row.Trust, row.Closeness, row.Familiarity) = (90, 80, 80, 90); }
            Go(world, 2 * 1440, () => world.Clock.Minute >= hour * 60 && world.Clock.Minute < hour * 60 + 5 && Life.Now(world) > arrest.Custody!.From + 300);
            Kit.Out($"SCENE station officers {string.Join(",", officers.Select((one) => $"{one.Id} {one.Action?.Type} {one.X:0.0},{one.Z:0.0}"))} refused {arrest.Refused} inside {string.Join(",", world.Agents.Where((agent) => Trail.PlaceOf(agent) == Station.Id).Select((agent) => $"{agent.Id}:{agent.Action?.Type}:{agent.X:0.0}:{agent.Z:0.0}"))}");
            Keep(world, folder, hour < 12 ? "station-day" : "station-night");
        }
        // An officer half way up the stairs of a house, on duty.
        {
            var world = CrimeSample.Lane(54);
            Crime.SetDark(world, "everyone");
            var me = Kit.P(world, "jonah");
            Kit.Detective(world, me);
            var up = world.Objects.First((obj) => obj.Story == 1);
            var item = Crime.Happened(world, "attempt", up.ChunkId!, up.UseX, up.UseZ, 1, "hugo", "maren");
            Crime.Reported(world, item, "hugo");
            Crime.Lead(world, item.Id, me.Id);
            while (Calendar.WeekdayIndex(world.Clock.Day) > 4) world.Clock.Day += 1;
            world.Clock.Minute = 9 * 60;
            var stair = Occupy.WalkField().Stairs.First();
            (me.X, me.Z, me.Story) = (stair.Foot.X, stair.Foot.Z + 0.6, 0);
            Shift.BeginShift(me, Station.Id, world);
            var spot = Detecting.Spots(world, item.Id).First();
            var why = Investigation.Start(world, me, item.Id, "search", spot.Id);
            world.Clock.TimeScale = Time.PACE_SCALE[1];
            var seen = 0;
            for (var n = 0; n < 4000 && seen < 3; n++)
            {
                SimLoop.Simulate(world, 0.05);
                if (Occupy.StairVisual(me.X, me.Z, me.Story ?? 0) is not { } tread) continue;
                if (tread > 0.7 + seen * 0.7) { seen++; Keep(world, folder, $"stairs-{seen}"); Kit.Out($"SCENE stairs-{seen} tread {tread:0.00} yaw {me.Yaw:0.00} at {me.X:0.00},{me.Z:0.00},{me.Story ?? 0} action {me.Action?.Type} why {why}"); }
            }
            Kit.Out($"SCENE stairs seen {seen} why {why} at {me.X:0.0},{me.Z:0.0},{me.Story} label {me.Action?.Label}");
        }
        // Somebody a minute before their shift at the station, in what they wear at home.
        {
            var world = CrimeSample.Lane(55);
            world.Town!.Costs = true;
            var me = world.Agents.First((agent) => agent.Role == "player");
            PoliceDay.Register(world);
            Careers.TakeOn(world, me, Careers.Police);
            Careers.StepUp(world, me);
            while (Calendar.WeekdayIndex(world.Clock.Day) > 4) world.Clock.Day += 1;
            world.Clock.Minute = 8 * 60 + 2;
            Actions.CancelAction(world, me);
            (me.X, me.Z, me.Story) = (75.4, -16.4, 0);
            Dress.ChangeInto(world, me, "everyday", "player");
            Kit.Out($"SCENE uniform before {me.Wearing?.Occasion} {me.Wearing?.Outfit}");
            Keep(world, folder, "uniform-before");
            Shift.BeginShift(me, Station.Id, world);
            Kit.Out($"SCENE uniform after {me.Wearing?.Occasion} {me.Wearing?.Outfit}");
            Keep(world, folder, "uniform-after");
        }
            // An officer of the lane walks in to work in their own clothes, a moment before they are at the desk.
        {
            var world = CrimeSample.NewGame(53);
            world.Clock.TimeScale = Time.PACE_SCALE[3];
            Go(world, 6 * 1440, () => world.Clock.Day >= 3 && Calendar.WeekdayIndex(world.Clock.Day) is >= 0 and < 5 && world.Clock.Minute is > 360 and < 400 && world.Agents.Exists((agent) => Careers.JobOf(world, agent.Id)?.CareerId == Careers.Police));
            world.Clock.TimeScale = Time.PACE_SCALE[1];
            var texts = new System.Collections.Generic.Queue<string>();
            var officers = world.Agents.Where((agent) => Careers.JobOf(world, agent.Id)?.CareerId == Careers.Police).ToList();
            Agent? came = null;
            var minutes = Life.Now(world);
            while (came == null && world.Clock.Minute < 700)
            {
                if (Life.Now(world) >= minutes) { minutes += 0.4; texts.Enqueue(SaveFormat.SaveWorld(world, "2026-12-31T00:00:00.000Z")); if (texts.Count > 4) texts.Dequeue(); }
                SimLoop.Simulate(world, 0.1);
                came = officers.Find((agent) => agent.Action is { Type: "shift", WorkplaceId: Station.Id });
            }
            Kit.Out($"SCENE uniform-walk {string.Join(",", officers.Select((one) => one.Id))} came {came?.Id} {Time.FormatClock(world.Clock.Minute)} at {came?.X:0.0},{came?.Z:0.0} wears {came?.Wearing?.Occasion}/{came?.Wearing?.Outfit}");
            Directory.CreateDirectory(Path.Combine(folder, "uniform-walk"));
            File.WriteAllText(Path.Combine(folder, "uniform-walk", "save.json"), texts.Peek());
        }
    }

    /// <summary>The second round. A new case while the player sits at the desk; and somebody of the player's own house whom nobody has found.</summary>
    [Fact]
    public void MoreFolders()
    {
        if (Environment.GetEnvironmentVariable("REVIEW_SCENES") is not { Length: > 0 } folder) return;
        {
            var world = CrimeSample.Lane(56);
            Crime.SetDark(world, "everyone");
            var me = world.Agents.First((agent) => agent.Role == "player");
            Kit.Detective(world, me);
            while (Calendar.WeekdayIndex(world.Clock.Day) > 3) world.Clock.Day += 1;
            world.Clock.Minute = 9 * 60;
            Actions.CancelAction(world, me);
            (me.X, me.Z, me.Story) = (76, -16.5, 0);
            Shift.BeginShift(me, Station.Id, world);
            Keep(world, folder, "duty-none");
            var item = CrimeSample.Stage(world, "attempt");
            Keep(world, folder, "duty-case");
            Crime.Lead(world, item.Id, me.Id);
            foreach (var clue in Crime.StateOf(world).Clues.Where((clue) => clue.CaseId == item.Id)) (clue.State, clue.Read, clue.FoundBy, clue.FoundAt) = ("found", true, me.Id, Life.Now(world));
            foreach (var (who, shows, strength) in new[] { ("ren", "motive", .8), ("ren", "chance", .75), ("ren", "means", .7) }) { var clue = Crime.Leave(world, new Clue { CaseId = item.Id, Kind = "thing", Shows = shows, Strength = strength, Points = who, Maker = who, Source = "review", Text = "A thing of Ren's", Place = item.Place, Spot = item.Place + "/ground" }); (clue.State, clue.FoundBy, clue.FoundAt) = ("found", me.Id, Life.Now(world)); }
            foreach (var who in new[] { "maren", "ren" }) Detecting.Name(world, item.Id, who, me.Id);
            foreach (var line in PoliceDay.View(world)!.Choices.Take(6)) Kit.Out($"SCENE duty {line.Label} / {line.Detail}");
            Keep(world, folder, "duty-two");
        }
        {
            var world = CrimeSample.Lane(57);
            Crime.SetDark(world, "everyone");
            var me = world.Agents.First((agent) => agent.Role == "player");
            var mate = world.Agents.First((agent) => agent != me && Grown.Is(agent) && agent.HouseholdId == me.HouseholdId);
            world.Clock.Minute = 20 * 60 + 40;
            Keep(world, folder, "mate-before");
            var item = Crime.Happened(world, "killing", me.HomeChunkId, 14, 7, 0, mate.Id, "maren");
            Aftermath.Killed(world, Crime.StateOf(world), item, mate, Life.Now(world));
            Keep(world, folder, "mate-after");
            foreach (var bond in Hearth.Hud.HudCapture.Capture(world, me.Id)!.Bonds) Kit.Out($"SCENE people {bond.FirstName} | {bond.Stage} | {bond.Activity} | {bond.Place}");
            Kit.Out($"SCENE card of the dead: {(Hearth.Hud.HudCapture.CardFor(world, me, "person:" + mate.Id) == null ? "none" : "a card")}");
        }
        // How long somebody of the player's house lies there, killed at home of an evening with nobody else in.
        var waits = new System.Collections.Generic.List<string>();
        for (var seed = 985001; seed < 985013; seed++)
        {
            BuildLife.ResetPublished();
            var world = CrimeSample.NewGame(seed);
            world.Clock.TimeScale = Time.PACE_SCALE[2];
            Go(world, 6 * 1440, () => world.Clock.Day >= 3 && world.Clock.Minute > 1140);
            var me = world.Agents.First((agent) => agent.Role == "player");
            if (world.Agents.Find((agent) => agent != me && Grown.Is(agent) && agent.HouseholdId == me.HouseholdId && !Plots.OnlyCarer(world, agent)) is not { } mate) { waits.Add("none"); continue; }
            Go(world, 360, () => Trail.PlaceOf(mate) == mate.HomeChunkId && !world.Agents.Exists((agent) => agent != mate && Trail.PlaceOf(agent) == mate.HomeChunkId));
            var alone = !world.Agents.Exists((agent) => agent != mate && Trail.PlaceOf(agent) == mate.HomeChunkId);
            var at = Life.Now(world);
            var item = Crime.Happened(world, "killing", mate.HomeChunkId, mate.X, mate.Z, mate.Story ?? 0, mate.Id, world.Agents.First((agent) => agent != me && agent != mate && Grown.Is(agent) && agent.HouseholdId != me.HouseholdId).Id);
            Aftermath.Killed(world, Crime.StateOf(world), item, mate, at);
            Go(world, 960, () => item.Found != null);
            waits.Add($"{Time.FormatClock(at % 1440)}{(alone ? "" : "*")} +{item.Found - at:0} by {item.FoundBy ?? "constable"}{(item.FoundBy == me.Id ? "(player)" : "")}");
        }
        Kit.Out($"SCENE waits {string.Join("; ", waits)}");
    }

    /// <summary>The fourth round: to be played by clicks. A detective on the morning after a real killing; and a housemate who will be killed this evening.</summary>
    [Fact]
    public void FoldersToPlay()
    {
        if (Environment.GetEnvironmentVariable("REVIEW_SCENES") is not { Length: > 0 } folder) return;
        for (var seed = 981001; seed < 981040; seed++)
        {
            BuildLife.ResetPublished();
            if (NaturalCases.Natural(seed, 1).FirstOrDefault() is not { Kind: "killing", Best: >= 85 } real) continue;
            var world = SaveFormat.LoadWorld(real.Save);
            var item = Crime.CaseOf(world, real.CaseId)!;
            if (world.Agents.Where((agent) => Grown.Is(agent) && agent.Id != real.Doer && agent.Id != real.Victim && Crime.MayLead(world, item.Id, agent.Id) == null).OrderBy((agent) => agent.Id == "mira" ? 0 : 1).FirstOrDefault() is not { } officer) continue;
            Kit.Detective(world, officer);
            world.Life!.Crime!.Calm = double.MaxValue;
            world.Clock.TimeScale = Time.PACE_SCALE[3];
            Go(world, 5 * 1440, () => Town.WorkDay(Careers.Police, world.Clock.Day) && world.Clock.Minute is > 440 and < 470);
            Keep(world, folder, "officer");
            Actions.AttendWork(world, officer, Station.Id, "follow");
            Go(world, 120, () => officer.Action is { Type: "shift", WorkplaceId: Station.Id, Waypoints: null });
            Keep(world, folder, "officer-in");
            Kit.Out($"SCENE officer seed {seed} {officer.Id}: {real.Doer} did it to {real.Victim}, {real.Way}, {real.Place}, best {real.Best}, state {item.State} lead {item.Lead}");
            foreach (var line in PoliceDay.View(world)!.Choices) Kit.Out($"SCENE officer {line.Id} | {line.Label} | {line.Detail}");
            break;
        }
    }

    /// <summary>The evening itself, to be played as a housemate of the one who is killed: a few minutes before it, and nobody near.</summary>
    [Fact]
    public void TheHousematesEvening()
    {
        if (Environment.GetEnvironmentVariable("REVIEW_SCENES") is not { Length: > 0 } folder) return;
        for (var n = 1; n < 60; n++)
        {
            BuildLife.ResetPublished();
            var (world, plan) = CrimeDeedTests.Eve("stairs", $"p{n}", player: "tess");
            var (me, mate) = (Kit.P(world, "tess"), Kit.P(world, "hugo"));
            if (me.HouseholdId != mate.HouseholdId) Life.Relocate(world, me, mate.HouseholdId);
            foreach (var (a, b) in new[] { (me, mate), (mate, me) }) { var row = SocialModel.Feelings(world, a.Id, b.Id); (row.Familiarity, row.Friendship, row.Closeness, row.Trust) = (80, 60, 50, 60); }
            (Crime.StateOf(world).SeenBy, Crime.StateOf(world).LastSeen[mate.Id]) = (me.HouseholdId, Life.Now(world));
            world.Clock.TimeScale = Time.PACE_SCALE[1];
            // (Somebody of the played house is never struck out of the blue: the signs of the last two days are there.)
            foreach (var (id, ago, line) in new[] { ("s1", 2000.0, "Somebody stood across the way for a good while last night"), ("s2", 1500.0, "A note came under the door"), ("s3", 80.0, "There is somebody out there again") })
                Crime.StateOf(world).Signs.Add(new Sign { Id = id, Target = mate.Id, PlanId = plan.Id, Kind = "about", Text = line, At = Life.Now(world) - ago });
            me.Life!.Autonomy = "off";
            var text = SaveFormat.SaveWorld(world, "2026-12-31T00:00:00.000Z");
            BuildLife.ResetPublished();
            var test = SaveFormat.LoadWorld(text);
            var start = Life.Now(test);
            var kept = new System.Collections.Generic.Queue<string>();
            while (Life.Now(test) < start + 170 && test.Life!.Crime!.Bodies.Count == 0) { kept.Enqueue(SaveFormat.SaveWorld(test, "2026-12-31T00:00:00.000Z")); if (kept.Count > 2) kept.Dequeue(); Go(test, 8, () => test.Life!.Crime!.Bodies.Count > 0, 0.2); }
            text = kept.Peek();
            if (test.Life!.Crime!.Bodies.Count == 0) continue;
            var body = test.Life.Crime.Bodies[0];
            Directory.CreateDirectory(Path.Combine(folder, "mate-eve"));
            File.WriteAllText(Path.Combine(folder, "mate-eve", "save.json"), text);
            Kit.Out($"SCENE mate-eve p{n} at {Time.FormatClock(start % 1440)}, dead at {Time.FormatClock(body.At % 1440)} in {body.Place} {body.X:0.0},{body.Z:0.0},{body.Story}; player {me.Id} of {me.HouseholdId} at {me.X:0.0},{me.Z:0.0}; members {string.Join(",", Households.HouseholdById(world, me.HouseholdId)!.MemberIds)}");
            Keep(test, folder, "mate-dead");
            return;
        }
        Kit.Out("SCENE mate-eve never");
    }
}

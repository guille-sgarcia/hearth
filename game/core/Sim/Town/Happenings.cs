using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Js;

namespace Hearth.Core.Sim;

/// <summary>
/// Public life on Cinder Lane: the calendar's happenings (a Saturday market, a Friday bonfire, a
/// Sunday afternoon that follows the season, music under the pavilion on Wednesdays) and the
/// gatherings residents throw at home. Nobody is sent: each resident weighs a happening against
/// everything else they could do (<see cref="Offer"/>, from <c>Decisions.ChooseIntent</c>) by
/// their needs, their friends already there, the distance, the cold and the rain. Wet weather
/// moves an outdoor happening under the pavilion. All rolls are hashes of the seed and the day,
/// so planning takes nothing from the world's rng.
/// </summary>
public static class Happenings
{
    public static bool Private(TownEvent item) => item.Kind is "plan_date" or "invite";
    /// <summary>The open lawn of Cinder Green, east of the pavilion.</summary>
    public static readonly Spot MARKET = new(35.4, 8.2);
    public static readonly Spot BONFIRE = new(35.6, 15.4);
    public static readonly Spot PICNIC = new(35.2, 17.6);
    /// <summary>Under the pavilion's roof, in front of the cafe counter.</summary>
    public static readonly Spot PAVILION = new(25.2, 9.0);

    /// <summary>Days ahead the public happenings are put on the calendar.</summary>
    public const double PLAN_AHEAD = 7;
    /// <summary>Minutes before the start that people may set out.</summary>
    public const double SET_OUT = 30;
    const double KEEP_OVER = 2;

    /// <summary>Weekday (0 = Monday) chances that someone throws a gathering at home that evening.</summary>
    static readonly double[] HOST_CHANCE = { 0, 0, 0.18, 0.22, 0.45, 0.55, 0.2 };

    static double Now(World world) => world.Clock.Day * 1440 + world.Clock.Minute;

    public static TownEvent? EventById(World world, string? id) => id == null ? null : world.Town?.Events.FirstOrDefault((item) => item.Id == id);

    /// <summary>Happenings that are on now.</summary>
    public static IEnumerable<TownEvent> OnNow(World world) => world.Town?.Events.Where((item) => item.State == "on") ?? Enumerable.Empty<TownEvent>();

    // ---- the calendar

    static TownEvent Public(string kind, string title, Spot at, double radius, double day, double start, double end) => new()
    {
        Kind = kind, Title = title, Place = "Cinder Green", Venue = "cinder-green", X = at.X, Z = at.Z, Radius = radius, Day = day, Start = start, End = end,
    };

    /// <summary>The public happenings of one day, by its weekday and season.</summary>
    public static List<TownEvent> PublicFor(double day, double seasonDays)
    {
        var list = new List<TownEvent>();
        var weekday = (int)Calendar.WeekdayIndex(day);
        var season = Seasons.SeasonIndex(day, seasonDays);
        switch (weekday)
        {
            case 2:
                list.Add(Public("music", "Music under the pavilion", PAVILION, 3.6, day, 18 * 60, 20.5 * 60));
                list[^1].Indoors = true;
                list[^1].Place = "the pavilion";
                break;
            case 4:
                list.Add(Public("bonfire", season switch { 0 => "Spring bonfire", 1 => "Midsummer bonfire", 2 => "Harvest bonfire", _ => "Winter fire" }, BONFIRE, 3.2, day, 19 * 60, 22.5 * 60));
                break;
            case 5:
                list.Add(Public("market", season switch { 0 => "Seedling market", 1 => "Saturday market", 2 => "Harvest market", _ => "Winter market" }, MARKET, 4.2, day, season == 3 ? 10 * 60 : 9 * 60, 14 * 60));
                break;
            case 6:
                list.Add(season switch
                {
                    0 => Public("planting", "Planting on the Green", PICNIC, 4, day, 10 * 60, 13 * 60),
                    1 => Public("picnic", "Picnic on the Green", PICNIC, 4.2, day, 12 * 60, 16 * 60),
                    2 => Public("cider", "Cider afternoon", MARKET, 4, day, 14 * 60, 17 * 60),
                    _ => Public("lanterns", "Lantern evening", BONFIRE, 3.4, day, 16.5 * 60, 19 * 60),
                });
                break;
        }
        return list;
    }

    /// <summary>Put the next week's public happenings on the calendar (each day once).</summary>
    public static void PlanAhead(World world)
    {
        var town = world.Town!;
        var today = Math.Floor(world.Clock.Day);
        var through = today + PLAN_AHEAD - 1;
        var from = Math.Max(today, town.PlannedThrough + 1);
        for (var day = from; day <= through; day++)
        {
            foreach (var item in PublicFor(day, Seasons.SeasonDaysOf(world))) Add(world, item);
            if (Club.EveningOn(world, day) is { } evening) Add(world, evening);
        }
        if (through > town.PlannedThrough) town.PlannedThrough = through;
    }

    internal static TownEvent Add(World world, TownEvent item)
    {
        var town = world.Town!;
        item.Id = $"ev{JsNumber.Format(town.Serial)}";
        town.Serial += 1;
        town.Events.Add(item);
        town.Revision++;
        return item;
    }

    /// <summary>
    /// Host a gathering: someone asks people round (a birthday, a party, a supper). The event
    /// hook other systems call. At home unless a venue is named ("cinder-green"). Returns null when
    /// the host is unknown or already hosting then.
    /// </summary>
    public static TownEvent? HostGathering(World world, string hostId, string kind = "gathering", string? title = null,
        double? day = null, double startMinute = 17.5 * 60, double endMinute = 20 * 60, string? venue = null, IEnumerable<string>? invited = null)
    {
        Town.Ensure(world);
        var host = world.Agents.FirstOrDefault((agent) => agent.Id == hostId);
        // (Whoever is locked in asks nobody round, and nobody can ask them.)
        if (host == null || !(endMinute > startMinute) || Law.Kept(world, hostId)) return null;
        var on = day ?? Math.Floor(world.Clock.Day);
        if (world.Town!.Events.Any((item) => item.HostId == hostId && item.Day == on && item.State is "planned" or "on")) return null;
        var home = world.Households.FirstOrDefault((item) => item.Id == host.HouseholdId);
        var where = venue ?? host.HomeChunkId;
        var first = host.Name.Split(' ')[0];
        TownEvent item;
        if (where == "cinder-green")
        {
            item = Public(kind, title ?? $"{first}'s gathering on the Green", PICNIC, 4, on, startMinute, endMinute);
        }
        else
        {
            var house = Layout.StructureById(where);
            if (house?.Kind != "house") return null;
            var spot = Hearth.Core.Building.Occupy.WalkField().Entries.TryGetValue(where, out var door) ? door.Inside : RoomFor(house);
            item = new TownEvent
            {
                Kind = kind, Title = title ?? $"{first}'s gathering", Place = home?.Name ?? house.Name, Venue = where,
                X = spot.X, Z = spot.Z, Radius = 2.6, Day = on, Start = startMinute, End = endMinute, Indoors = true,
            };
        }
        item.HostId = hostId;
        item.Invited = invited?.Distinct().Where((id) => id != hostId && !Law.Kept(world, id) && world.Agents.Any((agent) => agent.Id == id)).ToList() ?? FriendsOf(world, host, 5);
        Add(world, item);
        if (!Private(item)) Town.Post(world, "event", kind is "farewell" or "wedding" ? $"{title}: on the Green, {When(world, item)}" : $"{first} is having people round at {item.Place} {When(world, item)}", new List<string> { hostId });
        return item;
    }

    /// <summary>"this evening", "tomorrow at 19:00", "on Friday".</summary>
    public static string When(World world, TownEvent item)
    {
        var today = Math.Floor(world.Clock.Day);
        if (item.Day == today) return item.Start >= 17 * 60 ? "this evening" : item.Start >= 12 * 60 ? "this afternoon" : "today";
        if (item.Day == today + 1) return $"tomorrow at {Time.FormatClock(item.Start)}";
        return $"on {Calendar.WeekdayName(item.Day)}";
    }

    internal static Spot? Room(string houseId) => Layout.StructureById(houseId) is { Kind: "house" } house ? RoomFor(house) : null;

    /// <summary>The middle of a house's main room, clear of its furniture.</summary>
    static Spot RoomFor(Structure house)
    {
        var cx = (house.MinX + house.MaxX) / 2;
        var cz = (house.MinZ + house.MaxZ) / 2;
        // A ring of tries from the middle outward; the first clear one.
        for (var ring = 0; ring < 5; ring++)
        {
            for (var step = 0; step < 8; step++)
            {
                var angle = step * Math.PI / 4;
                var x = cx + Math.Cos(angle) * ring * 0.8;
                var z = cz + Math.Sin(angle) * ring * 0.8;
                if (!Grid.BodyBlocked(x, z, 0.45, 0)) return new Spot(x, z);
                if (ring == 0) break;
            }
        }
        return new Spot(cx, cz);
    }

    static List<string> FriendsOf(World world, Agent host, int most) =>
        world.Agents
            .Where((agent) => agent.Id != host.Id && agent.HouseholdId != host.HouseholdId && !Law.Kept(world, agent.Id))
            .Select((agent) => (agent.Id, Affinity: Math.Max(Relationships.AffinityBetween(world, host.Id, agent.Id),
                SocialModel.Feelings(world, agent.Id, host.Id).Friendship - 15) + Repute.Draw(world, agent.Id) * 0.6))
            .Where((pair) => pair.Affinity >= 10)
            .OrderByDescending((pair) => pair.Affinity)
            .ThenBy((pair) => pair.Id, StringComparer.Ordinal)
            .Take(most)
            .Select((pair) => pair.Id)
            .ToList();

    /// <summary>Once a day after lunch: maybe someone sociable throws a gathering at home this evening.</summary>
    public static void MaybeHost(World world)
    {
        var town = world.Town!;
        var today = Math.Floor(world.Clock.Day);
        if (town.HostedCheck >= today || Calendar.HourClock(world.Clock.Minute) < 13) return;
        town.HostedCheck = today;
        var chance = HOST_CHANCE[(int)Calendar.WeekdayIndex(today)];
        // Someone living toward it makes an evening of it, whatever the day.
        if (!world.LifeOff && world.Agents.Any((agent) => LifeGoals.WantsToHost(agent) && !LifeGoals.Played(world, agent))) chance = Math.Max(chance, 0.6);
        if (chance <= 0) return;
        if (Weathers.Hash(world.Seed, today, 11) % 1000 / 1000.0 >= chance) return;
        Agent? best = null;
        var bestScore = double.NegativeInfinity;
        for (var i = 0; i < world.Agents.Count; i++)
        {
            var agent = world.Agents[i];
            if (agent.Role == "player" || Law.Kept(world, agent.Id)) continue;
            if (town.Events.Any((item) => item.HostId == agent.Id && item.Day > today - 4)) continue;
            if (agent.Needs.Energy < 35 || agent.Needs.Hunger < 25) continue;
            var friends = FriendsOf(world, agent, 5).Count;
            if (friends < 2) continue;
            if (!world.Agents.Any(p => p.Id != agent.Id && p.HouseholdId != agent.HouseholdId &&
                Autonomy.Full(p) && SocialModel.Feelings(world, p.Id, agent.Id).Friendship >= 36 &&
                !SocialStories.NeedsSpace(world, p, agent))) continue;
            var score = agent.Traits.Sociability * 40 + (100 - agent.Needs.Social) * 0.3 + friends * 3 + Weathers.Hash(world.Seed, today, 31 + i) % 100 / 10.0;
            if (LifeGoals.WantsToHost(agent)) score += 40;
            if (score > bestScore)
            {
                bestScore = score;
                best = agent;
            }
        }
        if (best == null) return;
        var weekend = Calendar.WeekdayIndex(today) >= 4;
        HostGathering(world, best.Id, weekend ? "party" : "supper", weekend ? $"{best.Name.Split(' ')[0]}'s house party" : $"Supper at {world.Households.FirstOrDefault((h) => h.Id == best.HouseholdId)?.Name ?? "home"}");
    }

    // ---- running them

    /// <summary>Start, move under cover, and end happenings by the clock; trim old ones.</summary>
    public static void Advance(World world)
    {
        var town = world.Town!;
        var now = Now(world);
        foreach (var item in town.Events)
        {
            if (item.State == "planned" && now >= item.StartsAt)
            {
                if (now >= item.EndsAt)
                {
                    item.State = "over";
                    town.Revision++;
                    continue;
                }
                item.State = "on";
                var sky = Weathers.WeatherOf(world);
                var cold = Seasons.TemperatureOf(world) < -4 && item.Kind != "bonfire" && item.Kind != "lanterns";
                if (!item.Indoors && (sky.Wet || sky.Kind == "snow" && item.Kind != "lanterns" || cold) && item.Venue == "cinder-green")
                {
                    SocialStories.Cover(world, item);
                    if (!Private(item)) Town.Post(world, "event", $"{Weather(sky)} moved {Named(world, item)} under the pavilion");
                }
                else if (item.Kind != "school" && !Private(item)) Town.Post(world, "event", $"{Capital(Named(world, item))} is on at {item.Place}");
                town.Revision++;
            }
            else if (item.State == "on" && now >= item.EndsAt)
            {
                item.State = "over";
                town.Revision++;
                EndLingers(world, item);
                if (Private(item)) continue;
                Family.OnGathered(world, item);
                if (item.Kind == "school") continue;
                Town.Post(world, "event", Summary(world, item), item.Came.Take(4).ToList());
                LifeGoals.NoteGathering(world, item);
                Journal.Gathering(world, item);
                Repute.OnGathering(world, item);
            }
        }
        var before = town.Events.Count;
        town.Events.RemoveAll((item) => (item.State is "over" or "off") && item.EndsAt < now - KEEP_OVER * 1440);
        if (town.Events.Count == before) return;
        town.Revision++;
        // (One that was called off never came to its end: what it was for goes with it.)
        world.Life?.Family?.Occasions.RemoveAll((row) => town.Events.All((item) => item.Id != row.EventId));
    }

    static string Weather(Weather sky) => sky.Kind switch { "snow" => "Snow", "storm" => "The storm", "rain" => "Rain", _ => "The cold" };

    static string FirstName(World world, string id) => world.Agents.FirstOrDefault((agent) => agent.Id == id)?.Name.Split(' ')[0] ?? id;

    /// <summary>How a sentence names a happening: "the midsummer bonfire", "supper at Moss House",
    /// "Jonah's house party". Only the first letter drops, so house names keep their capitals.</summary>
    public static string Named(World world, TownEvent item)
    {
        var title = item.Title;
        // (Somebody else's birthday, or a day to remember someone: it carries their name.)
        if (item.Kind is "birthday" or "farewell") return title;
        if (item.HostId != null && title.StartsWith(FirstName(world, item.HostId), StringComparison.Ordinal)) return title;
        // (A day keeps its capital: "the Saturday market".)
        var day = title.Split(' ')[0].EndsWith("day", StringComparison.Ordinal);
        var lower = day ? title : title.Length > 0 ? char.ToLowerInvariant(title[0]) + title[1..] : title;
        return item.HostId != null ? lower : "the " + lower;
    }

    static string Capital(string text) => text.Length > 0 ? char.ToUpperInvariant(text[0]) + text[1..] : text;

    /// <summary>"Maren, Soren and 3 others came to the bonfire" / "Nobody came to Hugo's supper".</summary>
    public static string Summary(World world, TownEvent item)
    {
        var title = Named(world, item);
        var guests = item.Came.Where((id) => id != item.HostId).ToList();
        if (guests.Count == 0) return item.HostId != null ? $"Nobody came to {title}" : $"{Capital(title)} came and went with nobody there";
        var names = guests.Take(2).Select((id) => FirstName(world, id)).ToList();
        var who = guests.Count switch
        {
            1 => names[0],
            2 => $"{names[0]} and {names[1]}",
            3 => $"{names[0]}, {names[1]} and one other",
            _ => $"{names[0]}, {names[1]} and {guests.Count - 2} others",
        };
        return $"{who} came to {title}";
    }

    static void EndLingers(World world, TownEvent item)
    {
        foreach (var agent in world.Agents)
        {
            var linger = agent.Channels?.Posture;
            if (linger?.Type == "linger" && linger.EventId == item.Id) linger.Remaining = 0;
        }
    }

    /// <summary>Who stands at a happening now (lingering there).</summary>
    public static IEnumerable<Agent> There(World world, TownEvent item) =>
        world.Agents.Where((agent) => agent.Channels?.Posture is { Type: "linger" } linger && linger.EventId == item.Id);

    /// <summary>Note who is there, once a sim minute: the most at once, and arrivals in the notices.</summary>
    public static void Count(World world)
    {
        foreach (var item in world.Town!.Events)
        {
            if (item.State != "on") continue;
            var here = There(world, item).ToList();
            if (here.Count > item.Most)
            {
                item.Most = here.Count;
                world.Town.Revision++;
                // "Maren and Soren are at the bonfire": once a happening draws a little crowd.
                if (here.Count is 2 or 4 && item.HostId == null && item.Kind != "school")
                {
                    var names = here.Take(2).Select((agent) => agent.Name.Split(' ')[0]).ToList();
                    var who = here.Count == 2 ? $"{names[0]} and {names[1]} are" : $"{names[0]}, {names[1]} and {here.Count - 2} more are";
                    Town.Post(world, "event", $"{who} at {Named(world, item)}", here.Select((agent) => agent.Id).ToList());
                }
            }
        }
    }

    // ---- choosing to go

    static double Urge(double value) => 100 - value;

    /// <summary>
    /// Offer each happening a resident could go to now as an "event" intent, scored by their own
    /// state: lonely and bored people want company, friends already there pull, the host is drawn
    /// home, hunger, tiredness and distance hold them back, and so do cold and rain on an open green.
    /// </summary>
    public static void Offer(World world, Agent agent, Calendar.DayPlan plan, Action<double, Intent> consider)
    {
        var town = world.Town;
        var played = agent.Role == "player";
        if (town == null || town.Events.Count == 0 || played && (!plan.Weekend || world.LifeOff || !Autonomy.Full(agent))) return;
        var now = Now(world);
        Weather? sky = null;
        double? celsius = null;
        foreach (var item in town.Events)
        {
            if (item.State is "over" or "off" || item.Kind == "school" || Private(item)) continue;
            if (played && (item.HostId != null || Stayed(item, agent.Id) >= 35)) continue;
            if (now < item.StartsAt - SET_OUT || now > item.EndsAt - 20) continue;
            if (item.Kind == "wedding" && (item.Came.Contains(agent.Id) || WeddingReception.Urgent(agent))) continue;
            var host = item.HostId == agent.Id;
            var household = item.HostId != null && world.Agents.FirstOrDefault((a) => a.Id == item.HostId)?.HouseholdId == agent.HouseholdId;
            if (item.Invited != null && !host && !household && !item.Invited.Contains(agent.Id)) continue;
            if (item.Venue.EndsWith("-house", StringComparison.Ordinal) && !host && !household && !Households.VisitingHours(world.Clock.Minute)) continue;
            var motives = Needs.MotiveLevelsOf(agent);
            var score = 18 + Urge(agent.Needs.Social) * (0.25 + agent.Traits.Sociability * 0.5) + Urge(motives.Fun) * 0.3;
            score += plan.Social * 0.6 + plan.Fun * 0.4;
            score += (agent.Traits.Sociability - 0.5) * 16;
            double pull = 0;
            foreach (var other in There(world, item))
            {
                if (other.Id == agent.Id) continue;
                pull += Math.Max(0, Relationships.AffinityBetween(world, agent.Id, other.Id)) / 8 + 1;
            }
            score += Math.Min(16, pull);
            if (host) score += 55;
            else if (household) score += 12;
            else if (item.Invited != null) score += 14 + (Perks.Has(world.Agents.FirstOrDefault((a) => a.Id == item.HostId), "open_door") ? Perks.DOOR_PULL : 0);
            if (item.Kind is "birthday" or "farewell") score += Family.Calls(world, item, agent);
            // Whose door it is matters: a good name fills a room, a bad one empties it.
            if (item.HostId != null && !host && !household) score += Repute.Draw(world, item.HostId) + Repute.Lean(agent, item.HostId) * 8;
            if (item.Kind is "party" or "supper" && item.HostId != null && !item.Came.Contains(agent.Id) &&
                agent.Needs.Hunger > 28 && agent.Needs.Energy > 25)
            {
                var friend = host ? 0 : SocialModel.Feelings(world, agent.Id, item.HostId).Friendship;
                if (host || friend >= 36) score += host ? 65 : Math.Min(130, 65 + friend);
            }
            if (item.Kind == "market" && agent.Needs.Hunger < 70) score += Urge(agent.Needs.Hunger) * 0.2;
            var stayed = item.Came.Contains(agent.Id) ? Stayed(item, agent.Id) : 0;
            score -= Math.Min(60, stayed * (host ? 0.05 : 0.22));
            if (now < item.StartsAt) score -= host ? 0 : 6;
            score -= JsMath.Hypot(agent.X - item.X, agent.Z - item.Z) * 0.12;
            if (agent.Needs.Hunger < 30) score -= 22;
            if (agent.Needs.Energy < 25) score -= 26;
            if (!item.Indoors && !item.Covered)
            {
                sky ??= Weathers.WeatherOf(world);
                celsius ??= Seasons.TemperatureOf(world);
                var cold = Seasons.OutdoorPull(celsius.Value, sky.Kind);
                // A fire warms its circle.
                score += item.Kind is "bonfire" or "lanterns" ? cold * 0.4 : cold;
                if (sky.Wet) score -= sky.Kind == "storm" ? 28 : 20;
            }
            if (played) score += item.Kind == "market" ? 112 : 90;
            consider(score, new Intent { Type = "event", EventId = item.Id });
        }
    }

    /// <summary>
    /// Asked to something at this house, or it is open to all: let in at the door, whoever they are. Someone the household
    /// hardly knew was turned away, wandered off, chose the party again and was back at the door, for as long as it lasted.
    /// </summary>
    public static bool Expected(World world, Agent guest, string chunkId) =>
        world.Town?.Events.Any((item) => item.Venue == chunkId && item.State is not ("over" or "off") && Now(world) >= item.StartsAt - SET_OUT && (item.Invited == null || item.Invited.Contains(guest.Id))) == true;

    /// <summary>Minutes this person has stood at the happening.</summary>
    public static double Stayed(TownEvent item, string agentId) => item.Stay.TryGetValue(agentId, out var minutes) ? minutes : 0;

    /// <summary>
    /// Somewhere to stand at a happening: a clear spot on a ring round its middle, the same one for
    /// the same person each time (a hash of who and which), the next along if someone stands there.
    /// </summary>
    public static Spot SpotFor(World world, TownEvent item, Agent agent)
    {
        if (WeddingReception.Place(world, item, agent) is { } place) return place;
        uint h = 2166136261;
        foreach (var ch in agent.Id + item.Id) h = unchecked((h ^ ch) * 16777619);
        var inner = item.Kind == "wedding" ? 2.1 : item.Kind is "bonfire" or "lanterns" && !item.Covered ? 1.7 : 0.9;
        // Whoever plants, plants at a bed.
        var places = OnTheGreen.Places(item);
        for (var tries = 0; tries < places.Count; tries++)
        {
            var beside = places[(int)((h + (uint)tries) % (uint)places.Count)];
            if (!Grid.BodyBlocked(beside.X, beside.Z, 0.32, 0) && !world.Agents.Any((other) => other.Id != agent.Id && JsMath.Hypot(other.X - beside.X, other.Z - beside.Z) < 0.7)) return beside;
        }
        // (In the lounge most of the ring is taken, so there every place on the floor is looked at, near and far.)
        var club = item.Venue == Club.ID;
        for (var tries = 0; tries < (club ? 208 : 16); tries++)
        {
            var k = h + (uint)tries * 7;
            var angle = (k % 360) * Math.PI / 180;
            var r = club ? 0.3 + ((k / 360 + tries * 37) % 100) / 100.0 * (Club.ROOMY - 0.3) : inner + (k / 360 % 100) / 100.0 * (item.Radius - inner);
            var x = item.X + Math.Cos(angle) * r;
            var z = item.Z + Math.Sin(angle) * r;
            if (OnTheGreen.Takes(item, x, z)) continue;
            if (Grid.BodyBlocked(x, z, 0.32, 0)) continue;
            if (club && (z > ClubPlan.LoungeZ - 0.5 || ClubPlan.ByTheGame(x, z))) continue;
            // Indoor music starts under the roof. Covered means weather moved an outdoor event there.
            if (item.Venue == "cinder-green" && !item.Indoors && !item.Covered && Layout.InsidePavilion(x, z) != null) continue;
            var crowded = world.Agents.Any((other) => other.Id != agent.Id && JsMath.Hypot(other.X - x, other.Z - z) < 0.75);
            if (crowded) continue;
            return new Spot(x, z);
        }
        return OnTheGreen.InFront(item, inner);
    }
}

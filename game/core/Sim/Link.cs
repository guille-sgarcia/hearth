using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Building;
using Hearth.Core.Economy;
using Hearth.Core.Js;
using Hearth.Core.Relationships;
using Presence = Hearth.Core.Economy.Presence;
using EconHousehold = Hearth.Core.Economy.Household;
using Catalog = Hearth.Core.Economy.Catalog;

namespace Hearth.Core.Sim;

/// <summary>link.ts: purse, bonds and the build lot for the neighbourhood.</summary>
public static class Link
{
    const string HOUSEHOLD_ID = "ash";
    internal const string STREET_PLACE = "cinder-street";
    static CityAnchor LotAnchor() => new(34, 9, 0);

    public static void AttachModules(World world)
    {
        world.Economy = CreateNeighborhoodEconomy(world);
        world.EconomyRemainder = 0;
        world.BondCity = CreateNeighborhoodBonds(world);
        world.Building = EmptyLot();
        world.BuildRevision = 0;
        MirrorPurse(world);
    }

    static string? CareerAt(string? workplaceId) => Workplaces.WorkSiteById(workplaceId)?.CareerId;

    static bool StreetPaysCareer(World world, string careerId)
    {
        foreach (var agent in world.Agents)
        {
            var action = agent.Action;
            if (action?.Type == "shift" && CareerAt(action.WorkplaceId) == careerId) return true;
        }
        if (world.Duties?.Posts is { } posts)
            foreach (var post in posts)
            {
                if (post.Attendance != "alone" || CareerAt(post.WorkplaceId) != careerId) continue;
                var stood = false;
                foreach (var agent in world.Agents) if (agent.Action?.Type == "shift" && agent.Action.WorkplaceId == post.WorkplaceId) { stood = true; break; }
                if (!stood) return true;
            }
        return false;
    }

    static List<Presence> WagePresences(World world)
    {
        var paidOnStreet = new List<string>(world.Agents.Count);
        var street = false;
        foreach (var agent in world.Agents) street |= agent.Action?.Type == "shift";
        if (world.Duties?.Posts is { } posts) foreach (var post in posts) street |= post.Attendance == "alone";
        if (street) foreach (var home in world.Economy.Households)
        {
            foreach (var job in home.Employments)
            {
                if (StreetPaysCareer(world, job.CareerId)) paidOnStreet.Add(job.CharacterId);
            }
        }
        var list = new List<Presence>(world.Agents.Count);
        foreach (var agent in world.Agents) if (!paidOnStreet.Contains(agent.Id)) list.Add(new Presence(agent.Id, agent.X, agent.Z));
        return list;
    }

    /// <summary>Hand elapsed neighbourhood time to the economy and copy the purse onto the household.</summary>
    public static void SyncPurse(World world, double elapsedSimSeconds)
    {
        if (!double.IsFinite(elapsedSimSeconds) || elapsedSimSeconds < 0) return;
        world.EconomyRemainder += elapsedSimSeconds;
        var whole = Math.Floor(world.EconomyRemainder);
        if (whole > 0)
        {
            world.EconomyRemainder -= whole;
            if (Hearth.Core.Economy.Simulate.OnlyTimePasses(world.Economy, whole)) world.Economy = world.Economy with { ClockSimSeconds = world.Economy.ClockSimSeconds + whole };
            else
            {
                var presences = world.MoneyMode == "tracked"
                    ? world.Agents.Select((agent) => new Presence(agent.Id, agent.X, agent.Z)).ToList()
                    : WagePresences(world);
                world.Economy = Hearth.Core.Economy.Simulate.Advance(world.Economy, presences, whole);
            }
        }
        MirrorPurse(world);
    }

    internal static double ClockSeconds(World world) => Math.Max(0, Math.Floor(((world.Clock.Day - 1) * 1440 + world.Clock.Minute) * 60));

    public static void CreditWage(World world, Agent agent, double marks, string placeId, string stepId, double simSeconds)
    {
        DepositWage(world, agent, marks);
        if (world.Economy == null || marks <= 0) return;
        var at = ClockSeconds(world);
        var ledger = new List<LedgerEntry>(world.Economy.Ledger)
        {
            new WageEntry { At = at, HouseholdId = agent.HouseholdId, CharacterId = agent.Id, PlaceId = placeId, StepId = stepId, Marks = marks, SimSeconds = simSeconds },
        };
        world.Economy = world.Economy with { Ledger = ledger };
    }

    public static void DepositWage(World world, Agent agent, double marks)
    {
        var household = world.Economy?.Households.FirstOrDefault((item) => item.Id == agent.HouseholdId);
        if (household == null)
        {
            agent.Money += marks;
            return;
        }
        var paid = household with
        {
            Marks = household.Marks + marks,
            Envelopes = Money.AddEnvelopes(household.Envelopes, Money.Allocate(marks, household.BudgetShares)),
        };
        world.Economy = world.Economy! with
        {
            Households = world.Economy.Households.Select((item) => item.Id == household.Id ? paid : item).ToList(),
        };
        MirrorPurse(world);
    }

    /// <summary>Take marks from the purse the agent's household shares. A short purse is left as it was.</summary>
    public static bool SpendPurse(World world, Agent agent, double marks, string placeId, string actionId)
    {
        if (world.Economy == null || !JsMath.IsSafeInteger(marks) || marks <= 0) return false;
        var household = world.Economy.Households.FirstOrDefault((item) => item.Id == agent.HouseholdId);
        if (household == null) return false;
        var drawn = Money.DrawMarks(household, marks);
        if (drawn.Unpaid > 0) return false;
        var at = ClockSeconds(world);
        var ledger = new List<LedgerEntry>(world.Economy.Ledger)
        {
            new SpendEntry { At = at, HouseholdId = household.Id, CharacterId = agent.Id, ActionId = actionId, PlaceId = placeId, Marks = marks },
        };
        world.Economy = world.Economy with
        {
            Households = world.Economy.Households.Select((item) => item.Id == household.Id ? drawn.Household : item).ToList(),
            Ledger = ledger,
        };
        MirrorPurse(world);
        return true;
    }

    public static double PurseMarks(World world) => world.Economy.Households.FirstOrDefault((household) => household.Id == HOUSEHOLD_ID)?.Marks ?? 0;

    public static string BondTitle(World world, string fromId, string toId)
    {
        string label;
        try
        {
            label = Bonds.InfluenceOn(world.BondCity, fromId, toId).Label;
        }
        catch (Exception)
        {
            return "Acquaintance";
        }
        return label.Length == 0 ? label : char.ToUpperInvariant(label[0]) + label[1..];
    }

    static OrderedMap<double> BondTraits(Agent agent) => new()
    {
        ["sociability"] = agent.Traits.Sociability * 2 - 1,
        ["diligence"] = agent.Traits.Diligence * 2 - 1,
        ["nightOwl"] = agent.Traits.NightOwl ? 0.6 : -0.4,
    };

    public static void AddBondPerson(World world, Agent agent)
    {
        if (world.BondCity == null) return;
        if (world.BondCity.People.Any((p) => p.Id == agent.Id)) return;
        var city = Bonds.AddPerson(world.BondCity, agent.Id, agent.HouseholdId, BondTraits(agent));
        city = Bonds.Arrive(city, agent.Id, agent.HomeChunkId, ClockSeconds(world));
        world.BondCity = city;
    }

    public static void EnsureBondPeople(World world)
    {
        foreach (var agent in world.Agents) AddBondPerson(world, agent);
    }

    public static void NoteMeeting(World world, string actorId, string targetId, string kind = "pleasant_talk")
    {
        var actor = world.Agents.FirstOrDefault((agent) => agent.Id == actorId);
        var target = world.Agents.FirstOrDefault((agent) => agent.Id == targetId);
        if (actor == null || target == null) return;
        AddBondPerson(world, actor);
        AddBondPerson(world, target);
        var placeId = MeetingPlace(actor, target);
        // A workplace the bond city does not list (the orchard on the smaller world) counts as the street.
        if (Bonds.FindPlace(world.BondCity, placeId) == null) placeId = STREET_PLACE;
        var simSeconds = ClockSeconds(world);
        foreach (var person in world.BondCity.People)
        {
            if (person.Id == actorId || person.Id == targetId) simSeconds = Math.Max(simSeconds, person.PlaceSinceSeconds ?? 0);
        }
        var city = Bonds.Arrive(world.BondCity, actorId, placeId, simSeconds);
        city = Bonds.Arrive(city, targetId, placeId, simSeconds);
        world.BondCity = Bonds.ApplyInteraction(city, new Interaction(placeId, actorId, targetId, kind, simSeconds)).City;
    }

    static string Issues(List<BuildingIssue> issues) => string.Join("; ", issues.Select((issue) => issue.Message));

    /// <summary>Call the building tools without leaving the street (the scripted path the link tests drive).</summary>
    public static string CallStreetTool(World world)
    {
        var session = new BuildingSession("cinder-lane", world.Buildings.GetValueOrDefault("cinder-green") ?? EmptyLot());
        string message;
        if (session.Model.Walls.Count == 0)
        {
            session.SetTool("wall");
            foreach (var wall in LotWalls())
            {
                var added = session.AddWall(wall);
                if (!added.Ok) return Issues(added.Issues);
            }
            var room = Rooms.DeriveRooms(session.Model).FirstOrDefault();
            if (room == null) return "The walls did not close a room";
            session.SetTool("floor");
            var floored = session.SetFloor(room.Id, "oak");
            if (!floored.Ok) return Issues(floored.Issues);
            session.SetTool("seat");
            var seat = session.AddFurniture(new FurniturePiece { Id = "lane-seat", Kind = "seat", Position = new Vec2(2, 2), Rotation = 0, Footprint = new Footprint(0.6, 0.6) });
            if (!seat.Ok) return Issues(seat.Issues);
            message = "Seat placed on Cinder Green";
        }
        else if (!session.Model.Furniture.Any((piece) => piece.Id == "lane-table"))
        {
            session.SetTool("table");
            var table = session.AddFurniture(new FurniturePiece { Id = "lane-table", Kind = "table", Position = new Vec2(2, 1.15), Rotation = 0, Footprint = new Footprint(0.7, 0.7) });
            if (!table.Ok) return Issues(table.Issues);
            message = "Table placed on Cinder Green";
        }
        else
        {
            var room = Rooms.DeriveRooms(session.Model).FirstOrDefault();
            if (room == null) return "No room to refinish";
            var current = session.Model.FloorFinishes.TryGetValue(room.Id, out var finish) ? finish : "oak";
            var next = current == "oak" ? "tile" : current == "tile" ? "painted" : "oak";
            session.SetTool("floor");
            var floored = session.SetFloor(room.Id, next);
            if (!floored.Ok) return Issues(floored.Issues);
            message = $"Floor changed to {next}";
        }
        world.Building = session.Model;
        world.BuildRevision += 1;
        BuildLife.PublishHousehold(world);
        return message;
    }

    public static Vec2 StreetPieceCity(HouseholdModel model, Vec2 local) => Geom.LocalToCity(model.CityAnchor, local);

    internal static void MirrorPurse(World world)
    {
        if (world.Economy == null) return;
        foreach (var home in world.Economy.Households)
        {
            foreach (var agent in world.Agents)
            {
                if (agent.HouseholdId == home.Id) agent.Money = home.Marks;
            }
        }
    }

    static string MeetingPlace(Agent actor, Agent target)
    {
        var left = Layout.ChunkContaining(actor.X, actor.Z)?.Id ?? STREET_PLACE;
        var right = Layout.ChunkContaining(target.X, target.Z)?.Id ?? STREET_PLACE;
        return left == right ? left : STREET_PLACE;
    }

    const double BIRCH_STARTING_MARKS = 22;
    const double MAPLE_MARKS = 22;

    static List<Employment> EmploymentFor(IReadOnlyList<string> memberIds) =>
        LaneJobs.LANE_JOBS.Where((job) => memberIds.Contains(job.CharacterId)).Select((job) => new Employment
        {
            CharacterId = job.CharacterId,
            CareerId = job.CareerId,
            WorkplacePlaceId = job.WorkplaceId,
            StepIndex = 0,
            BlocksOnStep = 0,
            BankedSimSeconds = 0,
        }).ToList();

    static double BilledRent(World world, string homeChunkId)
    {
        var home = world.Households.FirstOrDefault((item) => item.HomeChunkId == homeChunkId);
        if (home?.Tenure == "own") return 0;
        return HomeHousing.RentMarks(homeChunkId);
    }

    static Spot ResidencePoint(string id)
    {
        var structure = Layout.StructureById(id);
        if (structure == null) return new Spot(0, 0);
        return new Spot((structure.MinX + structure.MaxX) / 2, (structure.MinZ + structure.MaxZ) / 2);
    }

    /// <summary>The houses that stood empty until each got one resident (cedar, willow, moss, orchard): household id, house and starting marks.</summary>
    static readonly (string Id, string House, string Name, double Marks)[] OWNER_HOMES =
    {
        ("cedar", "cedar-house", "Cedar House", 18),
        ("willow", "willow-house", "Willow House", 27),
        ("moss", "moss-house", "Moss House", 31),
        ("orchard", "orchard-house", "Orchard House", 16),
    };

    static EconomyState CreateNeighborhoodEconomy(World world)
    {
        var minute = ((world.Clock.Day - 1) * 1440 + world.Clock.Minute) * 60;
        List<string> Members(string id) => world.Households.FirstOrDefault((item) => item.Id == id)?.MemberIds ?? new List<string>();
        var ashRent = BilledRent(world, "ash-house");
        var birchRent = BilledRent(world, "birch-house");
        var mapleRent = BilledRent(world, "maple-house");
        var ashMembers = Members(HOUSEHOLD_ID);
        var birchMembers = Members("birch");
        var mapleMembers = Members("maple");
        var ash = Money.BuildHousehold(new HouseholdDraft
        {
            Id = HOUSEHOLD_ID, ResidencePlaceId = "ash-house", MemberIds = ashMembers.ToList(), Marks = Catalog.ELLISON_STARTING_MARKS,
            WeeklyRentMarks = ashRent, BudgetShares = Catalog.DEFAULT_BUDGET_SHARES, Employments = EmploymentFor(ashMembers),
        });
        var birch = Money.BuildHousehold(new HouseholdDraft
        {
            Id = "birch", ResidencePlaceId = "birch-house", MemberIds = birchMembers.ToList(), Marks = BIRCH_STARTING_MARKS,
            WeeklyRentMarks = birchRent, BudgetShares = Catalog.DEFAULT_BUDGET_SHARES, Employments = EmploymentFor(birchMembers),
        });
        var maple = Money.BuildHousehold(new HouseholdDraft
        {
            Id = "maple", ResidencePlaceId = "maple-house", MemberIds = mapleMembers.ToList(), Marks = MAPLE_MARKS,
            WeeklyRentMarks = mapleRent, BudgetShares = Catalog.DEFAULT_BUDGET_SHARES, Employments = EmploymentFor(mapleMembers),
        });
        var ashAt = ResidencePoint("ash-house");
        var birchAt = ResidencePoint("birch-house");
        var mapleAt = ResidencePoint("maple-house");
        var places = new List<CityPlace>
        {
            new() { Id = "ash-house", Name = "Ash House", Kind = "residence", X = ashAt.X, Z = ashAt.Z, Radius = 8 },
            new() { Id = "birch-house", Name = "Birch House", Kind = "residence", X = birchAt.X, Z = birchAt.Z, Radius = 8 },
            new() { Id = "maple-house", Name = "Maple House", Kind = "residence", X = mapleAt.X, Z = mapleAt.Z, Radius = 8 },
        };
        var households = new List<EconHousehold> { ash, birch, maple };
        var leases = new List<ResidenceLease>
        {
            new() { PlaceId = "ash-house", WeeklyRentMarks = ashRent, OccupantHouseholdId = HOUSEHOLD_ID },
            new() { PlaceId = "birch-house", WeeklyRentMarks = birchRent, OccupantHouseholdId = "birch" },
            new() { PlaceId = "maple-house", WeeklyRentMarks = mapleRent, OccupantHouseholdId = "maple" },
        };
        foreach (var (id, house, name, marks) in OWNER_HOMES)
        {
            // Only a world that has the household (an older save may not) gets its purse and lease.
            if (!world.Households.Any((item) => item.Id == id)) continue;
            var members = Members(id);
            var rent = BilledRent(world, house);
            households.Add(Money.BuildHousehold(new HouseholdDraft
            {
                Id = id, ResidencePlaceId = house, MemberIds = members.ToList(), Marks = marks,
                WeeklyRentMarks = rent, BudgetShares = Catalog.DEFAULT_BUDGET_SHARES, Employments = EmploymentFor(members),
            }));
            var at = ResidencePoint(house);
            places.Add(new CityPlace { Id = house, Name = name, Kind = "residence", X = at.X, Z = at.Z, Radius = 8 });
            leases.Add(new ResidenceLease { PlaceId = house, WeeklyRentMarks = rent, OccupantHouseholdId = id });
        }
        places.AddRange(LaneJobs.WORKPLACE_PLACES);
        return Hearth.Core.Economy.Simulate.CreateEconomy(new EconomyOptions
        {
            ClockSimSeconds = Math.Floor(minute),
            RentPeriodSimSeconds = HomeHousing.HOME_RENT_PERIOD,
            City = new City { Id = "cinder-lane", Name = "Cinder Lane", Places = places },
            Careers = Catalog.CAREERS,
            Actions = new List<SpendAction>(),
            Households = households,
            Leases = leases,
            Stalls = new List<Stall>(),
        });
    }

    static CityRelationships CreateNeighborhoodBonds(World world)
    {
        var city = Bonds.CreateCity("cinder-lane");
        var houses = new[] { "ash-house", "birch-house", "cedar-house", "maple-house", "willow-house", "moss-house", "orchard-house" };
        foreach (var id in houses)
        {
            var home = world.Households.FirstOrDefault((item) => item.HomeChunkId == id);
            city = Bonds.AddPlace(city, id, id, "residence", home?.Id ?? HOUSEHOLD_ID);
        }
        city = Bonds.AddPlace(city, STREET_PLACE, "Cinder Lane", "park");
        city = Bonds.AddPlace(city, "cinder-green", "Cinder Green", "park");
        foreach (var agent in world.Agents)
        {
            city = Bonds.AddPerson(city, agent.Id, agent.HouseholdId, BondTraits(agent));
            var visiting = world.Visits.FirstOrDefault((visit) => visit.GuestId == agent.Id);
            var host = visiting != null ? world.Households.FirstOrDefault((home) => home.Id == visiting.HostHouseholdId) : null;
            city = Bonds.Arrive(city, agent.Id, host?.HomeChunkId ?? agent.HomeChunkId, 0);
        }
        void Meet(string actorId, string targetId, string kind, double simSeconds)
        {
            // (The lane's first nine have met; a lane cast from others has not.)
            if (city.People.All((p) => p.Id != actorId) || city.People.All((p) => p.Id != targetId)) return;
            city = Bonds.ApplyInteraction(city, new Interaction("ash-house", actorId, targetId, kind, simSeconds)).City;
        }
        Meet("jonah", "mira", "pleasant_talk", 1);
        Meet("jonah", "mira", "pleasant_talk", 2);
        Meet("adele", "mira", "pleasant_talk", 3);
        Meet("mira", "ren", "greet", 4);
        Meet("adele", "jonah", "greet", 5);
        Meet("jonah", "ren", "greet", 6);
        Meet("adele", "ren", "greet", 7);
        return city;
    }

    internal static HouseholdModel EmptyLot()
    {
        var model = Sample.CreateHousehold("lane-tools", "cinder-green");
        model.CityAnchor = LotAnchor();
        return model;
    }

    static List<WallSegment> LotWalls()
    {
        WallSegment Span(string id, double x1, double z1, double x2, double z2) => new()
        {
            Id = id, A = new Vec2(x1, z1), B = new Vec2(x2, z2), Thickness = 0.22, Height = 2.4, Exterior = "clapboard",
        };
        return new List<WallSegment>
        {
            Span("lot-south", 0.5, 0.5, 3.5, 0.5),
            Span("lot-east", 3.5, 0.5, 3.5, 3.5),
            Span("lot-north", 3.5, 3.5, 0.5, 3.5),
            Span("lot-west", 0.5, 3.5, 0.5, 0.5),
        };
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Hearth.Core.Building;
using Hearth.Core.Js;

namespace Hearth.Core.Sim;

public static partial class Actions
{
    /// <summary>The widest body (in 5 cm steps, up to a full one) that fits at this point.</summary>
    static double ClearRadius(double x, double z, double story)
    {
        for (var r = Grid.BODY_RADIUS; r > 0.04; r -= 0.05) if (!Grid.BodyBlocked(x, z, r, story)) return r;
        return 0;
    }

    /// <summary>A full body fits, or the gap is the squeeze a doorway and a stair rail already allow.</summary>
    static bool GapFits(double x, double z, double story) =>
        !Grid.BodyBlocked(x, z, Grid.BODY_RADIUS, story) || !Grid.BodyBlocked(x, z, Grid.PINCH_RADIUS, story);

    static bool StepFree(World world, Agent agent, double x, double z, bool squeeze = false)
    {
        if (x is > 76 and < 84 && z is > -25 and < -19.5 && LifeStages.Young(agent.Life?.Stage ?? LifeStages.Of(Aging.YearsOf(agent)))) return false;
        var story = StoryOf(agent);
        if (Grid.BodyBlocked(x, z, Grid.BODY_RADIUS, story))
        {
            if (!(squeeze && !Grid.BodyBlocked(x, z, Grid.PINCH_RADIUS, story)))
            {
                if (!Grid.BodyBlocked(agent.X, agent.Z, Grid.BODY_RADIUS, story)) return false;
                var there = ClearRadius(x, z, story);
                if (there < 0.05 || there < ClearRadius(agent.X, agent.Z, story)) return false;
            }
        }
        foreach (var other in world.Agents)
        {
            if (!Bodies.BodiesOverlap(agent, other, x, z)) continue;
            var ax = agent.X - other.X;
            var az = agent.Z - other.Z;
            var bx = x - other.X;
            var bz = z - other.Z;
            var now = ax * ax + az * az;
            var next = bx * bx + bz * bz;
            // (Away from a car's middle can still be further into the car.)
            if (next > now + 1e-10 && !InsideCar(agent, other, x, z)) continue;
            return false;
        }
        return true;
    }

    static void ApplyStair(Agent agent)
    {
        var walker = new StairWalker { X = agent.X, Z = agent.Z, Story = agent.Story };
        Occupy.ApplyStairStep(walker);
        if (walker.Story != agent.Story) agent.Story = walker.Story;
    }

    static void Settle(World world, Agent agent)
    {
        // A planned walk names its floor. Passing the top tread in the
        // hall underneath must not silently take this walker to the loft.
        // Manual movement and an actual climb still follow the treads.
        if (Rhythm.On(world) && PostureOf(agent) is { Type: "go" or "shift", Waypoints: { Count: > 0 } route } &&
            (route[0].Story ?? 0) == StoryOf(agent)) return;
        var x = agent.X;
        var z = agent.Z;
        var story = agent.Story;
        ApplyStair(agent);
        if ((agent.X != x || agent.Z != z) && Bodies.BlockedByBody(world, agent, agent.X, agent.Z))
        {
            agent.X = x;
            agent.Z = z;
            agent.Story = story;
        }
    }

    static bool HitsBody(World world, Agent agent, double x, double z)
    {
        var dist = JsMath.Hypot(x - agent.X, z - agent.Z);
        var slices = Math.Max(1, Math.Ceiling(dist / 0.08));
        for (var i = 1; i <= slices; i += 1)
        {
            var t = i / slices;
            if (Bodies.BlockedByBody(world, agent, agent.X + (x - agent.X) * t, agent.Z + (z - agent.Z) * t)) return true;
        }
        return false;
    }

    const double SLIDE_STEP = 0.08;
    /// <summary>Turns (radians) tried to step round a person ahead: bear right first, then left.</summary>
    static readonly double[] PASS_TURNS = { -0.6, -1.1, -1.5, 0.6, 1.1, 1.5 };

    static bool Slide(World world, Agent agent, double dirX, double dirZ, double distance, bool pass = false)
    {
        bool TryAt(double x, double z)
        {
            if (!StepFree(world, agent, x, z, pass)) return false;
            agent.X = x;
            agent.Z = z;
            Settle(world, agent);
            return true;
        }
        var steps = Math.Max(1, Math.Ceiling(distance / SLIDE_STEP));
        var sx = (dirX * distance) / steps;
        var sz = (dirZ * distance) / steps;
        bool Creep(double dx, double dz)
        {
            var scale = 0.5;
            for (var h = 0; h < 6; h += 1)
            {
                if (TryAt(agent.X + dx * scale, agent.Z + dz * scale)) return true;
                scale *= 0.5;
            }
            return false;
        }
        var moved = false;
        for (var i = 0; i < steps; i += 1)
        {
            if (TryAt(agent.X + sx, agent.Z + sz))
            {
                moved = true;
                continue;
            }
            // Against a person, a tiny sideways slide can pre-empt every
            // passing step. Use ProgressGo's 10% minimum forward progress:
            // an axis-only slide advances by that direction cosine squared.
            var passing = pass && Rhythm.On(world) && Bodies.BlockedByBody(world, agent, agent.X + sx, agent.Z + sz);
            var alongX = (!passing || dirX * dirX >= 0.1) && Math.Abs(sx) > 0.0001 && TryAt(agent.X + sx, agent.Z);
            var alongZ = !alongX && (!passing || dirZ * dirZ >= 0.1) && Math.Abs(sz) > 0.0001 && TryAt(agent.X, agent.Z + sz);
            if (alongX || alongZ)
            {
                moved = true;
                continue;
            }
            if (pass)
            {
                var span = JsMath.Hypot(sx, sz);
                if (span == 0 || double.IsNaN(span)) span = 1;
                var px = -sz / span;
                var pz = sx / span;
                var shifted = false;
                foreach (var side in new[] { 0.1, -0.1, 0.22, -0.22, 0.36, -0.36 })
                {
                    if (TryAt(agent.X + sx + px * side, agent.Z + sz + pz * side))
                    {
                        shifted = true;
                        break;
                    }
                }
                if (shifted)
                {
                    moved = true;
                    continue;
                }
            }
            if (pass && Bodies.BlockedByBody(world, agent, agent.X + sx, agent.Z + sz))
            {
                var around = false;
                foreach (var turn in PASS_TURNS)
                {
                    var c = JsTrig.Cos(turn);
                    var s = JsTrig.Sin(turn);
                    if (TryAt(agent.X + sx * c - sz * s, agent.Z + sx * s + sz * c))
                    {
                        around = true;
                        break;
                    }
                }
                if (around)
                {
                    moved = true;
                    continue;
                }
            }
            if (Creep(sx, sz) || (Math.Abs(sx) > 0.0001 && Creep(sx, 0)) || (Math.Abs(sz) > 0.0001 && Creep(0, sz))) return true;
            break;
        }
        return moved;
    }

    public static void MoveAgent(World world, Agent agent, double dirX, double dirZ, double realSeconds)
    {
        var length = JsMath.Hypot(dirX, dirZ);
        if (length < 1e-5) return;
        var nx = dirX / length;
        var nz = dirZ / length;
        Slide(world, agent, nx, nz, WALK_SPEED * realSeconds);
        Settle(world, agent);
        agent.Yaw = JsTrig.Atan2(nx, nz);
    }

    const double MAKE_WAY_WAIT = 60;
    const double REPLAN_EVERY = 8;
    const double MAX_REPLANS = 8;
    const double BODY_WAIT = 160;

    static Agent? BodyAhead(World world, Agent agent, double nx, double nz)
    {
        foreach (var probe in new[] { 0.12, 0.25, 0.4 })
        {
            var x = agent.X + nx * probe;
            var z = agent.Z + nz * probe;
            var other = world.Agents.FirstOrDefault(item => Bodies.BodiesOverlap(agent, item, x, z));
            if (other != null) return other;
        }
        return null;
    }

    /// <summary>Who keeps on when two walkers meet head on: the player, then whoever has the earlier id.</summary>
    static bool HasWay(Agent a, Agent b)
    {
        if (a.Role != b.Role) return a.Role == "player";
        return string.CompareOrdinal(a.Id, b.Id) < 0;
    }

    static void GiveWay(Agent blocker, Agent walker)
    {
        var action = blocker.Action;
        if (action?.Type != "go" || action.Waypoints!.Count == 0 || HasWay(blocker, walker)) return;
        if ((action.Replans ?? 0) >= MAX_REPLANS * 2) return;
        var story = StoryOf(blocker);
        var ax = blocker.X - walker.X;
        var az = blocker.Z - walker.Z;
        var length = Math.Max(JsMath.Hypot(ax, az), 1e-6);
        var apart = Bodies.BodyClearance(blocker.Appearance, walker.Appearance) + 0.12;
        foreach (var (side, back) in new[] { (1.0, 0.2), (-1.0, 0.2), (1.0, 0.7), (-1.0, 0.7), (0.0, 1.0) })
        {
            var sx = (-az / length) * side + (ax / length) * back;
            var sz = (ax / length) * side + (az / length) * back;
            var norm = Math.Max(JsMath.Hypot(sx, sz), 1e-6);
            foreach (var reach in new[] { 0.5, 0.75, 1.0 })
            {
                var cx = blocker.X + (sx / norm) * reach;
                var cz = blocker.Z + (sz / norm) * reach;
                if (Grid.BodyBlocked(cx, cz, Grid.BODY_RADIUS, story)) continue;
                if (JsMath.Hypot(cx - walker.X, cz - walker.Z) < apart) continue;
                if (!SegmentClear(blocker.X, blocker.Z, cx, cz, story)) continue;
                action.Waypoints.Insert(0, new Waypoint(cx, cz, story));
                action.Stuck = 0;
                action.Replans = (action.Replans ?? 0) + 1;
                return;
            }
        }
    }

    // The half-metre grid can run a final leg into a gap narrower than
    // a person (the hedge beside a grill, for example). Look just around
    // the two points at finer resolution, then walk the clear segments.
    static bool RoundCorner(World world, Agent agent, Action action, Waypoint goal)
    {
        var story = StoryOf(agent);
        if ((goal.Story ?? story) != story || !GapFits(goal.X, goal.Z, story)) return false;
        var x0 = Math.Floor(agent.X * 10) / 10 + .05;
        var z0 = Math.Floor(agent.Z * 10) / 10 + .05;
        var queue = new Queue<(int X, int Z)>();
        var parent = new Dictionary<(int X, int Z), (int X, int Z)>();
        Waypoint At((int X, int Z) at) => new(x0 + at.X * .1, z0 + at.Z * .1, story);
        bool Open(Waypoint a, Waypoint b) => SegmentClear(a.X, a.Z, b.X, b.Z, story, Grid.PINCH_RADIUS);
        // Allow a step out of an initial overlap, never a step through it.
        for (var x = -2; x <= 2; ++x)
        for (var z = -2; z <= 2; ++z)
        {
            var p = At((x, z));
            if (!GapFits(p.X, p.Z, story) || HitsBody(world, agent, p.X, p.Z) ||
                !SegmentClear(agent.X, agent.Z, p.X, p.Z, story, Math.Min(Grid.PINCH_RADIUS, ClearRadius(agent.X, agent.Z, story)))) continue;
            queue.Enqueue((x, z));
            parent[(x, z)] = (x, z);
        }
        while (queue.TryDequeue(out var cell))
        {
            var here = At(cell);
            if (Open(here, goal))
            {
                var route = new List<Waypoint> { goal };
                for (var at = cell; ; at = parent[at])
                {
                    if (at == parent[at] || !Open(At(parent[at]), route[^1])) route.Add(At(at));
                    if (at == parent[at]) break;
                }
                route.Reverse();
                action.Waypoints = route;
                action.Replans = (action.Replans ?? 0) + 1;
                action.Stuck = 0;
                return true;
            }
            foreach (var (dx, dz) in new[] { (-1, 0), (1, 0), (0, -1), (0, 1) })
            {
                var next = (X: cell.X + dx, Z: cell.Z + dz);
                if (Math.Abs(next.X) > 25 || Math.Abs(next.Z) > 25 || parent.ContainsKey(next)) continue;
                var point = At(next);
                if (!GapFits(point.X, point.Z, story) || Bodies.BlockedByBody(world, agent, point.X, point.Z)) continue;
                parent[next] = cell;
                queue.Enqueue(next);
            }
        }
        return false;
    }

    static bool ReplanAround(World world, Agent agent, Action action)
    {
        var story = StoryOf(agent);
        var points = action.Waypoints!;
        if (points.Count == 0 || (points[0].Story ?? story) != story) return false;
        var end = 0;
        while (end + 1 < points.Count && (points[end + 1].Story ?? story) == story) end += 1;
        var goal = points[end];
        var avoid = world.Agents
            .Where(other => other.Id != agent.Id && StoryOf(other) == story && other.Life?.Abed != true && JsMath.Hypot(other.X - agent.X, other.Z - agent.Z) < 5)
            .Where(other => JsMath.Hypot(other.X - goal.X, other.Z - goal.Z) > 0.3)
            .Select(other => new Avoid(other.X, other.Z, Bodies.BodyClearance(agent.Appearance, other.Appearance) + 0.05))
            .ToList();
        var people = Rhythm.On(world) ? avoid.ToArray() : null;
        AvoidCars(world, agent, story, goal.X, goal.Z, avoid);
        var path = Roomy(Grid.FindPath(agent.X, agent.Z, goal.X, goal.Z, story, avoid, Rhythm.On(world)), story, Rhythm.On(world));
        action.Replans = (action.Replans ?? 0) + 1;
        if (path == null || path.Count == 0) return false;
        if (Rhythm.On(world) && StepOut(agent, path[0], goal, story, avoid) is { } round) path = round;
        var joined = path.Select(point => new Waypoint(point.X, point.Z, goal.Story)).Concat(points.Skip(end + 1)).ToList();
        action.Waypoints = SmoothWaypoints(world, agent, joined, people);
        action.Stuck = 0;
        return true;
    }

    /// <summary>
    /// The way looked for begins at the middle of a cell, and the step to it is looked at by nobody: whoever two others had begun to
    /// talk across was led out between the two, again each time. They step back out of it first, and go round from there.
    /// Null: the first step is free, or there is nowhere to step to.
    /// </summary>
    static List<PathPoint>? StepOut(Agent agent, PathPoint first, Waypoint goal, double story, List<Avoid> bodies)
    {
        static Waypoint At(double x, double z) => new(x, z);
        var here = At(agent.X, agent.Z);
        if (!Through(bodies, here, At(first.X, first.Z))) return null;
        var tried = 0;
        for (var ring = 1; ring <= 5; ring += 1)
        {
            for (var k = 0; k < 12; k += 1)
            {
                // (Straight back from where they wanted to go, then more and more to the side.)
                var turn = (k % 2 != 0 ? 1 : -1) * Math.Ceiling(k / 2.0) * Math.PI / 6;
                var angle = JsTrig.Atan2(agent.Z - first.Z, agent.X - first.X) + turn;
                var (x, z) = (agent.X + JsTrig.Cos(angle) * ring * 0.25, agent.Z + JsTrig.Sin(angle) * ring * 0.25);
                if (bodies.Any(body => JsMath.Hypot(x - body.X, z - body.Z) < body.R) || Through(bodies, here, At(x, z))) continue;
                if (Grid.BodyBlocked(x, z, Grid.BODY_RADIUS, story) || !SegmentClear(agent.X, agent.Z, x, z, story)) continue;
                if (++tried > 4) return null;
                var path = Roomy(Grid.FindPath(x, z, goal.X, goal.Z, story, bodies, true), story, true);
                if (path == null || path.Count == 0 || Through(bodies, At(x, z), At(path[0].X, path[0].Z))) continue;
                path.Insert(0, new PathPoint(x, z));
                return path;
            }
        }
        return null;
    }

    static string FirstName(Agent agent) => agent.Name.Split(' ')[0];

    /// <summary>Walked for long enough and got nowhere (<see cref="Headway"/>).</summary>
    internal static void LetGo(World world, Agent agent, Action walk) => GiveUp(world, agent, walk, null);

    static void GiveUp(World world, Agent agent, Action walk, Agent? blocker)
    {
        var next = walk.Next!;
        if (agent.Role == "player" && next.Type == "use")
        {
            var obj = FindObject(world, next.ObjectId);
            var name = obj?.Label.ToLowerInvariant() ?? "there";
            Notify(world, blocker != null ? $"{FirstName(blocker)} is in the way of the {name}" : $"Can't find a way to the {name}");
        }
        if (agent.Role == "player" && next.Type == "shift")
        {
            var site = Workplaces.WorkSiteById(next.WorkplaceId!);
            Notify(world, blocker != null ? $"{FirstName(blocker)} is in the way of the {site?.Name ?? "workplace"}" : $"Can't find a way to the {site?.Name ?? "workplace"}");
        }
        if (agent.Role == "player" && next.Type == "visit")
        {
            var home = Households.HouseholdById(world, next.HostHouseholdId!);
            Notify(world, blocker != null ? $"{FirstName(blocker)} is in the way" : $"Can't find a way to {home?.Name ?? "the house"}");
        }
        StepClear(world, agent);
        Consent.Balked(world, agent, walk);
        FailRoute(world, agent, next, walk);
    }

    /// <summary>
    /// Pressed into a corner tighter than their own body, every route starts on the far side of the wall and none can
    /// be walked. Giving up there, they step to the nearest free floor on their own side of it.
    /// </summary>
    public static bool StepClear(World world, Agent agent)
    {
        var story = StoryOf(agent);
        // (The lane only: the parity world keeps its recorded traces.)
        if (!Family.On(world) || !Grid.BodyBlocked(agent.X, agent.Z, Grid.BODY_RADIUS, story)) return false;
        for (var ring = 1; ring <= 16; ring += 1)
        {
            for (var k = 0; k < 16; k += 1)
            {
                var (dx, dz) = (JsTrig.Cos(k * Math.PI / 8) * 0.05, JsTrig.Sin(k * Math.PI / 8) * 0.05);
                var (x, z) = (agent.X + dx * ring, agent.Z + dz * ring);
                if (Grid.BodyBlocked(x, z, Grid.BODY_RADIUS, story) || Bodies.BlockedByBody(world, agent, x, z)) continue;
                var through = false;
                // A restored hedge can cover the centre of a standing person. Allow
                // the initial overlap only, never a crossing after reaching clear ground.
                var inside = Grid.BodyBlocked(agent.X, agent.Z, 0.02, story);
                for (var step = 1; step < ring && !through; step += 1)
                {
                    var blocked = Grid.BodyBlocked(agent.X + dx * step, agent.Z + dz * step, 0.02, story);
                    through = blocked && !inside;
                    inside = blocked;
                }
                if (through) continue;
                (agent.X, agent.Z) = (x, z);
                return true;
            }
        }
        return false;
    }

    static readonly ConditionalWeakTable<World, List<string>> NOTICES = new();

    /// <summary>A line for the player (a walk that could not be finished). The HUD shows and clears them.</summary>
    public static void Notify(World world, string text)
    {
        var list = NOTICES.GetValue(world, _ => new List<string>());
        if (!list.Contains(text)) list.Add(text);
    }

    public static List<string> TakeNotices(World world)
    {
        if (!NOTICES.TryGetValue(world, out var list)) return new List<string>();
        NOTICES.Remove(world);
        return list;
    }

    internal static void MakeWay(World world, Agent blocker, Agent walker, double x, double z)
    {
        if (!Autonomy.MayThink(world, blocker)) return;
        var channels = blocker.Channels ?? Channels.EnsureChannels(blocker);
        if (Channels.IsBlocked(channels, "posture")) return;
        var posture = channels.Posture ?? (blocker.Action?.Type != "talk" ? blocker.Action : null);
        var talking = Channels.LiveTalk(blocker);
        var free = posture == null || (posture.Type == "go" && posture.Next!.Type == "idle");
        if (!free || (blocker.Queue?.Count ?? 0) > 0) return;
        if (posture?.Type == "go" && posture.Waypoints!.Count > 0) return;
        if (blocker.Role == "player" && (posture != null || talking != null)) return;
        var story = StoryOf(blocker);
        var apart = Bodies.BodyClearance(blocker.Appearance, walker.Appearance) + 0.1;
        // A straight street leg can be tens of metres long. Its midpoint
        // is not where the neighbour is standing. Step aside locally.
        if (Rhythm.On(world) && JsMath.Hypot(x - blocker.X, z - blocker.Z) > apart * 2)
            (x, z) = (blocker.X, blocker.Z);
        for (var ring = 1; ring <= 6; ring += 1)
        {
            var r = apart * (0.8 + ring * 0.2);
            for (var k = 0; k < 12; k += 1)
            {
                var angle = JsTrig.Atan2(blocker.Z - z, blocker.X - x) + ((k % 2 != 0 ? 1 : -1) * Math.Ceiling(k / 2.0) * Math.PI) / 6;
                var cx = x + JsTrig.Cos(angle) * r;
                var cz = z + JsTrig.Sin(angle) * r;
                if (Grid.BodyBlocked(cx, cz, Grid.BODY_RADIUS, story)) continue;
                if (JsMath.Hypot(cx - walker.X, cz - walker.Z) < apart) continue;
                if (Rhythm.On(world) && JsMath.Hypot(cx - blocker.X, cz - blocker.Z) > 2) continue;
                if (world.Agents.Any(other => other != blocker && other != walker && StoryOf(other) == story && JsMath.Hypot(other.X - cx, other.Z - cz) < apart)) continue;
                if (!SegmentClear(blocker.X, blocker.Z, cx, cz, story)) continue;
                Take(blocker, new Action { Type = "go", Waypoints = new List<Waypoint> { new(cx, cz, story) }, Next = Followup.Idle(), Stuck = 0 }, true);
                return;
            }
        }
    }

    /// <summary>A seat on the green or at the cafe: sitting there is being out among people.</summary>
    static bool InPublic(World world, string objectId)
    {
        var obj = FindObject(world, objectId);
        return obj != null && !obj.ChunkId.EndsWith("-house", StringComparison.Ordinal);
    }

    static Agent? CallerOn(World world, string objectId) =>
        world.Agents.FirstOrDefault(agent => agent.Action?.Type == "use" && agent.Action.Clip == "call" && agent.Action.ObjectId == objectId && agent.Action.Stage == "hold");

    static bool AnswererComing(World world, string objectId) =>
        world.Agents.Any(agent => agent.Action?.Type == "go" && agent.Action.Next!.Type == "use" && agent.Action.Next.Clip == "answer" && agent.Action.Next.ObjectId == objectId);

    static void PlayAnswer(Agent partner, Agent caller, string objectId)
    {
        partner.Yaw = JsTrig.Atan2(caller.X - partner.X, caller.Z - partner.Z);
        Take(partner, new Action { Type = "use", ObjectId = objectId, Verb = "sit", Clip = "answer", Remaining = 4, Stage = "enter", StageTime = 0, Label = "Answer" });
    }

    static bool FreeToAnswer(World world, Agent other, Agent caller)
    {
        var withCaller = other.HouseholdId == caller.HouseholdId || Households.IsGuest(world, other.Id, caller.HouseholdId);
        if (other.Id == caller.Id || !withCaller || other.Role == "player") return false;
        if (StoryOf(other) != StoryOf(caller)) return false;
        var running = Channels.RunningActivities(other);
        var free = running.All(action => action.Type == "talk" || (action.Type == "go" && action.Next!.Type == "idle"));
        return free && (other.Queue?.Count ?? 0) == 0;
    }

    const double ANSWER_REACH = 2.2;

    static void BeginAnswer(World world, Agent caller, string objectId)
    {
        Agent? partner = null;
        var best = ANSWER_REACH;
        foreach (var other in world.Agents)
        {
            if (!FreeToAnswer(world, other, caller)) continue;
            var distance = JsMath.Hypot(other.X - caller.X, other.Z - caller.Z);
            if (distance >= best) continue;
            partner = other;
            best = distance;
        }
        if (partner != null)
        {
            ReleaseObject(world, partner);
            LeaveTalk(world, partner);
            PlayAnswer(partner, caller, objectId);
            return;
        }
        var home = Layout.InsideClosedHouse(caller.X, caller.Z)?.Id;
        if (home == null) return;
        Agent? walker = null;
        var nearest = double.PositiveInfinity;
        foreach (var other in world.Agents)
        {
            if (!FreeToAnswer(world, other, caller) || Layout.InsideClosedHouse(other.X, other.Z)?.Id != home) continue;
            var distance = JsMath.Hypot(other.X - caller.X, other.Z - caller.Z);
            if (distance < nearest)
            {
                walker = other;
                nearest = distance;
            }
        }
        if (walker == null) return;
        var spot = AnswerSpot(world, caller, walker);
        if (spot == null) return;
        LeaveTalk(world, walker);
        ReleaseObject(world, walker);
        Go(world, walker, spot.Value.X, spot.Value.Z, new Followup { Type = "use", ObjectId = objectId, Verb = "sit", Clip = "answer", Hold = 4, Label = "Answer" }, null, StoryOf(caller));
    }

    static Spot? AnswerSpot(World world, Agent caller, Agent walker)
    {
        var story = StoryOf(caller);
        var toward = JsTrig.Atan2(walker.X - caller.X, walker.Z - caller.Z);
        foreach (var turn in new[] { 0, 0.5, -0.5, 1, -1, 1.6, -1.6, 2.3, -2.3, Math.PI })
        {
            foreach (var reach in new[] { 1.05, 1.3 })
            {
                var x = caller.X + JsTrig.Sin(toward + turn) * reach;
                var z = caller.Z + JsTrig.Cos(toward + turn) * reach;
                if (Grid.BodyBlocked(x, z, Grid.BODY_RADIUS, story)) continue;
                if (world.Agents.Any(other => other != walker && other != caller && StoryOf(other) == story && JsMath.Hypot(other.X - x, other.Z - z) < 0.7)) continue;
                return new Spot(x, z);
            }
        }
        return null;
    }

    static void EndAnswers(World world, string objectId)
    {
        foreach (var other in world.Agents)
        {
            var action = other.Action;
            var answering = action?.Type == "use" && action.Clip == "answer" && action.ObjectId == objectId;
            var coming = action?.Type == "go" && action.Next!.Type == "use" && action.Next.Clip == "answer" && action.Next.ObjectId == objectId;
            if (answering || coming)
            {
                Commit(world, other, action, null);
                PromoteQueue(world, other);
            }
        }
    }

    static void ServeMeal(World world, Agent agent, string cookedAt)
    {
        var stove = FindObject(world, cookedAt);
        if (stove == null || TableFor(world, agent, stove) is not { } best || AlreadyListed(world, agent, best.Object.Id)) return;
        var queued = ObjectActions.ToQueued(best.Object, best.Offer);
        queued.Label = "Eat the meal";
        var list = new List<QueuedUse> { queued };
        list.AddRange(agent.Queue ?? new List<QueuedUse>());
        agent.Queue = list;
    }

    /// <summary>Where a meal cooked here is eaten.</summary>
    internal static (SimObject Object, ObjectOffer Offer)? TableFor(World world, Agent agent, SimObject stove)
    {
        (SimObject Object, ObjectOffer Offer, double Distance)? best = null;
        foreach (var obj in world.Objects)
        {
            if (obj.ChunkId != stove.ChunkId || obj.Unreachable == true || ObjectActions.ReservedBy(world, obj.Id, agent.Id)) continue;
            var offer = ObjectActions.OffersFor(obj).FirstOrDefault(item => item.Verb == "eat" && item.Clip == "eat");
            if (offer == null || obj.Servings != null) continue;
            var distance = JsMath.Hypot(obj.X - stove.X, obj.Z - stove.Z) + Math.Abs(StoryOf(obj) - StoryOf(stove)) * 20;
            if (best == null || distance < best.Value.Distance) best = (obj, offer, distance);
        }
        return best is { } found ? (found.Object, found.Offer) : null;
    }

    static void FinishUse(World world, Agent agent, string verb, string objectId, string clip, string? label)
    {
        var obj = FindObject(world, objectId);
        if (clip == "call") EndAnswers(world, objectId);
        var finished = Channels.RunningActivities(agent).FirstOrDefault(action => action.Type == "use" && action.ObjectId == objectId && action.Verb == verb);
        if (clip == "answer")
        {
            Commit(world, agent, finished, null);
            PromoteQueue(world, agent);
            return;
        }
        // (A light switched is no work done, and nothing to remember.)
        if (obj != null && ObjectActions.FixtureOf(obj) == "lamp")
        {
            Commit(world, agent, finished, null);
            PromoteQueue(world, agent);
            return;
        }
        Decisions.NoteUsed(world, agent, objectId);
        var kind = FinishedKind(verb, clip);
        // (A body at work for its own sake: a set, a locker or a drink there is leisure, not the day's work.)
        if (kind == "work" && (Club.Is(obj) || Workouts.Of(label) != null)) kind = obj?.Kind == "shower" ? "wash" : "fun";
        var gain = Needs.UseGain(verb, clip);
        var also = new List<string>();
        if (gain.Comfort >= 0.3) also.Add("comfort");
        if (gain.Fun >= 1.4 && kind != "fun") also.Add("fun");
        NoteFinished(agent, kind, also.ToArray());
        var at = obj?.Id;
        if (clip == "call") Remember(world, agent, $"Called on the {obj?.Label ?? "phone"}", place: at, weight: 30, slant: 0.15);
        else if (clip == "listen") Remember(world, agent, "Listened to music", place: at, weight: 22, slant: 0.25);
        else if (clip == "read") Remember(world, agent, "Read a book", place: at, weight: 26, slant: 0.2);
        else if (clip == "snack") Remember(world, agent, $"Took food from {obj?.Label ?? "the fridge"}", place: at, weight: 18, slant: 0.1);
        else if (verb == "eat") Remember(world, agent, $"Ate from {obj?.Label ?? "the kitchen"}", place: at, weight: 24, slant: 0.1);
        else if (verb == "sleep")
        {
            Remember(world, agent, clip == "nap" || label == "Nap" ? "Napped" : "Slept", place: at, weight: 20, slant: 0.15);
            Dress.ChangeInto(world, agent, "everyday", "wake");
            if (clip == "sleep") HomePurse.Woke(world, agent, obj);
            Makeshift.Woke(world, agent, label);
        }
        else if (verb == "work") Remember(world, agent, label ?? "Worked at the desk", place: at, weight: 28, slant: 0.05);
        else if (clip == "work") Remember(world, agent, "Played on the computer", place: at, weight: 22, slant: 0.3);
        else if (verb == "sit" && obj != null && ObjectActions.FixtureOf(obj) == "television") Remember(world, agent, "Watched the television", place: at, weight: 18, slant: 0.2);
        else if (verb == "sit") Remember(world, agent, $"Sat at {obj?.Label ?? "a seat"}", place: at, weight: 14, slant: 0.05);
        Life.OnUseFinished(world, agent, verb, clip, obj);
        LiveOffers.OnFinished(world, agent, verb, clip, obj, label, finished?.PantryId);
        Commit(world, agent, finished, null);
        PromoteQueue(world, agent);
    }

    static void FinishTalk(World world, Agent agent, string partnerId)
    {
        var group = SocialModel.SharedGroup(world, agent.Id, partnerId) ?? SocialModel.GroupOf(world, agent.Id);
        if (group != null)
        {
            SettleGroup(world, group.Id);
            return;
        }
        var partner = FindAgent(world, partnerId);
        var affinity = Relationships.ShiftAffinity(world, agent.Id, partnerId, 7);
        Link.NoteMeeting(world, agent.Id, partnerId);
        agent.SocialCooldown = 8;
        var talk = Channels.LiveTalk(agent);
        Commit(world, agent, talk, null);
        if (partner != null)
        {
            partner.SocialCooldown = 8;
            var partnerTalk = Channels.LiveTalk(partner);
            if (partnerTalk != null && partnerTalk.PartnerId == agent.Id) Commit(world, partner, partnerTalk, null);
            var names = new List<string> { agent.Id, partner.Id };
            var where = PlaceOf(agent, null);
            var warm = agent.Traits.Sociability >= 0.5;
            Remember(world, agent, warm ? $"Enjoyed talking with {FirstName(partner)}" : $"Talked with {FirstName(partner)}",
                participants: names, place: where, weight: 28 + agent.Traits.Sociability * 34,
                slant: (agent.Traits.Sociability - 0.4) * (affinity >= 40 ? 1 : 0.25));
            var partnerWarm = partner.Traits.Sociability >= 0.55;
            Remember(world, partner, partnerWarm ? $"Glad to see {FirstName(agent)}" : $"{FirstName(agent)} kept me talking",
                participants: names, place: PlaceOf(partner, where), weight: 22 + partner.Traits.Sociability * 28,
                slant: (partner.Traits.Sociability - 0.72) * (affinity >= 55 ? 0.85 : -0.55));
            NoteFinished(agent, "seek");
            NoteFinished(partner, "seek");
            if (affinity >= 55)
            {
                Remember(world, agent, $"Feeling closer to {FirstName(partner)}", participants: names, place: where, weight: 40, slant: 0.7);
            }
            PromoteQueue(world, partner);
        }
        PromoteQueue(world, agent);
    }

    static readonly ConditionalWeakTable<Agent, StrongBox<double>> SHIFTED = new();

    internal static double? ShiftOf(Agent agent) => SHIFTED.TryGetValue(agent, out var box) ? box.Value : null;
    internal static void SetShift(Agent agent, double revision) => SHIFTED.AddOrUpdate(agent, new StrongBox<double>(revision));

    static bool ShiftedAt(Agent agent, double revision) => SHIFTED.TryGetValue(agent, out var box) && box.Value == revision;

    static bool HeadingTo(Agent agent, double x, double z)
    {
        var action = agent.Action;
        if (action?.Type != "go") return false;
        var last = action.Waypoints!.Count > 0 ? action.Waypoints[^1] : null;
        return last != null && JsMath.Hypot(last.X - x, last.Z - z) < 0.8;
    }

    /// <summary>Walk people onto the ring they share. Seated and eating members stay where they are.</summary>
    public static void ApplyGroupShift(World world)
    {
        foreach (var move in SocialModel.ConversationMoves(world))
        {
            var agent = FindAgent(world, move.AgentId);
            if (agent == null || move.Hold || agent.Role == "player") continue;
            // (Off to work or home, they have taken their leave: called back into the ring at every step, somebody rode on the spot all morning.)
            if (agent.Action?.Type == "ride" || agent.Action?.Next?.Type is "board" or "arrive" or "shift")
            {
                SocialModel.DropMember(world, agent.Id);
                continue;
            }
            if (agent.Action?.Type == "use" || agent.Action?.Type == "shift") continue;
            // (In a car they sit as it drives: turned to whoever they talk with, they turned the car round.)
            if (RideOf(agent) != null) continue;
            if (agent.Action?.Type == "go" && agent.Action.Next!.Type == "use") continue;
            // (In a hug they stand where they are, and take their place once it is over. Sent there meanwhile, they laid one more walk
            // aside with every step, and walked them all afterwards, to and fro.)
            if (Rhythm.On(world) && agent.Channels is { } busy && Channels.IsBlocked(busy, "posture")) continue;
            var partner = FindAgent(world, move.PartnerId);
            var group = SocialModel.GroupOf(world, agent.Id);
            if (group != null && group.MemberIds.Count < 3 && group.Mode != "walk")
            {
                if (partner != null && (agent.Channels?.Attention?.Type == "talk" || agent.Action?.Type == "talk"))
                {
                    agent.Yaw = JsTrig.Atan2(partner.X - agent.X, partner.Z - agent.Z);
                }
                continue;
            }
            var talking = agent.Channels?.Attention?.Type == "talk";
            if (talking && partner != null && JsMath.Hypot(agent.X - partner.X, agent.Z - partner.Z) < 1.8)
            {
                agent.Yaw = JsTrig.Atan2(partner.X - agent.X, partner.Z - agent.Z);
                continue;
            }
            var gap = JsMath.Hypot(agent.X - move.X, agent.Z - move.Z);
            if (gap < 0.45 || (agent.Action?.Type == "talk" && gap < 1.15 && ShiftedAt(agent, move.Revision)))
            {
                if (agent.Action?.Type != "go") agent.Yaw = move.Yaw;
                continue;
            }
            if (ShiftedAt(agent, move.Revision) && HeadingTo(agent, move.X, move.Z)) continue;
            // (In somebody's arms nobody walks: told to at every step, the walks were put by one behind the other, and he went to the same
            // spot and back thirty-seven times when it was over.)
            if (TouchPause.Active(agent) && Rhythm.On(world)) continue;
            var crowded = world.Agents.Any(other => other.Id != agent.Id && StoryOf(other) == move.Story && JsMath.Hypot(other.X - move.X, other.Z - move.Z) < 0.9);
            if (crowded) continue;
            SHIFTED.AddOrUpdate(agent, new StrongBox<double>(move.Revision));
            Go(world, agent, move.X, move.Z, new Followup { Type = "talk", PartnerId = move.PartnerId }, null, move.Story);
        }
    }

    /// <summary>Ask someone. They accept, refuse, or change the offer. The line is for the player.</summary>
    public static string OfferSocial(World world, Agent actor, string targetId, string offerId)
    {
        return StartSocial(world, actor, targetId, offerId, ordered: true);
    }

    static string StartSocial(World world, Agent actor, string targetId, string offerId, bool ordered = false)
    {
        var target = FindAgent(world, targetId);
        if (target == null || target.Id == actor.Id) return "They aren't here";
        // (They have just given each other up, for want of a way to stand together: not again for a while, whoever thinks of it. An order is an order.)
        if (!ordered && Rhythm.On(world) && (Headway.Avoids(world, actor, target.Id) || Headway.Avoids(world, target, actor.Id)))
        {
            actor.SocialCooldown = Math.Max(actor.SocialCooldown, 30);
            foreach (var action in Channels.RunningActivities(actor).Where((one) => one is { Type: "go", Next.Type: "talk" }).ToList()) Commit(world, actor, action, null);
            PromoteQueue(world, actor);
            return $"{FirstName(target)} is not to be had just now";
        }
        // (On their way to what the player told them, or at it, they do not stop for a neighbour's chat. In a chair or at a meal they can have both.)
        if (!ordered && !Consent.Yields(target, Consent.Breaks.Wish) && target.Role != "player" && SocialModel.PostureOf(target) is not ("sit" or "eat"))
        {
            actor.SocialCooldown = Math.Max(actor.SocialCooldown, 15);
            foreach (var action in Channels.RunningActivities(actor).Where((one) => one is { Type: "go", Next.Type: "talk" }).ToList()) Commit(world, actor, action, null);
            PromoteQueue(world, actor);
            return $"{FirstName(target)} has something to do first";
        }
        var result = SocialOffers.PerformSocial(world, actor, target, offerId, ordered);
        if (ordered && result.Refused && Autonomy.PlayingSelf(actor)) return result.Line;
        if (result.Refused)
        {
            actor.SocialCooldown = 30;
            foreach (var action in Channels.RunningActivities(actor))
            {
                if (action.Type == "talk" || (action.Type == "go" && action.Next!.Type == "talk")) Commit(world, actor, action, null);
            }
            PromoteQueue(world, actor);
        }
        // (Whoever gets up, or stops on the way, to talk: what they had been told is kept for after, and is no longer on their list meanwhile, or it stood there twice.)
        foreach (var id in result.ReleaseIds.Concat(result.Moves.Select((move) => move.AgentId)).Distinct())
            if (FindAgent(world, id) is { } told && Consent.Told(told) && (result.ReleaseIds.Contains(id) || PostureOf(told) is not { Type: "use" })) CancelAction(world, told);
        foreach (var id in result.ReleaseIds)
        {
            var person = FindAgent(world, id);
            if (person == null) continue;
            foreach (var action in Channels.RunningActivities(person).ToList())
            {
                if (action.Type == "use") Commit(world, person, action, null);
            }
            ReleaseObject(world, person);
        }
        foreach (var move in result.Moves)
        {
            var person = FindAgent(world, move.AgentId);
            if (person == null || (person.Role == "player" && person.Id != actor.Id)) continue;
            if (move.Kind == "talk")
            {
                Take(person, new Action { Type = "talk", PartnerId = move.PartnerId, Remaining = move.Minutes });
                var face = FindAgent(world, move.PartnerId);
                // (Who rides sits as the car stands.)
                if (face != null && RideOf(person) == null) person.Yaw = JsTrig.Atan2(face.X - person.X, face.Z - person.Z);
            }
            else
            {
                Go(world, person, move.X, move.Z, new Followup { Type = "talk", PartnerId = move.PartnerId }, null, move.Story);
            }
        }
        // (What they say to each other left to themselves is heard, and no notice.)
        if (result.Tell && (ordered || !Autonomy.PlayingSelf(actor)) && !string.IsNullOrEmpty(result.Line)) Notify(world, result.Line);
        return result.Line;
    }

    static void SettleGroup(World world, string groupId)
    {
        var closed = SocialModel.CloseGroup(world, groupId);
        if (closed == null) return;
        Life.OnGroupClosed(world, closed);
        var names = new Dictionary<string, string>();
        foreach (var agent in world.Agents) names[agent.Id] = FirstName(agent);
        foreach (var pair in closed.Pairs)
        {
            if (pair.Delta != 0) Relationships.ShiftAffinity(world, pair.A, pair.B, pair.Delta);
            if (pair.Pleasant) Link.NoteMeeting(world, pair.A, pair.B);
        }
        foreach (var id in closed.MemberIds)
        {
            var person = FindAgent(world, id);
            if (person == null) continue;
            // (A walk to this talk that was put by for the talk itself: it would only begin it again.)
            if (Rhythm.On(world)) person.Channels?.Paused.RemoveAll((paused) => paused.Action is { Type: "go", Next: { Type: "talk" } next } && closed.MemberIds.Contains(next.PartnerId ?? ""));
            var others = closed.MemberIds.Where(item => item != id).Select(item => names.TryGetValue(item, out var name) ? name : "them");
            var withWhom = string.Join(" and ", others);
            var talk = Channels.LiveTalk(person);
            if (talk != null)
            {
                Commit(world, person, talk, null);
                PromoteQueue(world, person);
            }
            person.SocialCooldown = Math.Max(person.SocialCooldown, 8);
            if (closed.Tone == "fight") Remember(world, person, $"Had it out with {withWhom}");
            else
            {
                Remember(world, person, $"Talked with {withWhom}");
                var pair = closed.Pairs.FirstOrDefault(item => item.A == id || item.B == id);
                var otherId = pair != null ? (pair.A == id ? pair.B : pair.A) : "";
                if (pair != null && pair.Delta > 0 && otherId.Length > 0 && Relationships.AffinityBetween(world, id, otherId) >= 55)
                {
                    Remember(world, person, $"Feeling closer to {withWhom}");
                }
            }
        }
    }

    /// <summary>Close conversations whose own timer ran out.</summary>
    public static void FinishSocial(World world, string groupId) => SettleGroup(world, groupId);

    /// <summary>End this person's own side of a chat through `commit`.</summary>
    public static void EndTalk(World world, Agent agent)
    {
        var talk = Channels.LiveTalk(agent);
        if (talk == null) return;
        Commit(world, agent, talk, null);
        PromoteQueue(world, agent);
    }

    public static void LeaveTalk(World world, Agent agent)
    {
        SocialModel.DropMember(world, agent.Id);
        var talk = Channels.LiveTalk(agent);
        if (talk == null) return;
        Commit(world, agent, talk, null);
        var other = FindAgent(world, talk.PartnerId);
        var otherTalk = other != null ? Channels.LiveTalk(other) : null;
        if (other != null && otherTalk != null && otherTalk.PartnerId == agent.Id)
        {
            Commit(world, other, otherTalk, null);
            other.SocialCooldown = Math.Max(other.SocialCooldown, 8);
            PromoteQueue(world, other);
        }
    }

    static readonly string[] CHANNEL_IDS = { "posture", "hands", "attention" };

    public static void ProgressAction(World world, Agent agent, double realSeconds, double simMinutes)
    {
        if ((agent.Queue?.Count ?? 0) > 0 && !TouchPause.Active(agent)) PromoteQueue(world, agent, true);
        if (agent.Action == null && agent.Channels == null) return;
        Channels.EnsureChannels(agent);
        foreach (var id in CHANNEL_IDS)
        {
            var action = agent.Channels?.Get(id);
            if (action == null) continue;
            ProgressOne(world, agent, action, realSeconds, simMinutes);
        }
        if (agent.Channels != null) Channels.Mirror(agent);
    }

    static void ProgressOne(World world, Agent agent, Action action, double realSeconds, double simMinutes)
    {
        if (agent.Channels != null && agent.Channels.Get(Channels.ChannelOf(action)) != action) return;
        if (action.Type == "go") { ProgressGo(world, agent, action, realSeconds); return; }
        if (action.Type == "ride") { ProgressRide(world, agent, action, realSeconds); return; }
        if (action.Type == "shift")
        {
            var site = Workplaces.WorkSiteById(action.WorkplaceId!);
            var open = site != null && (Shift.CareerWindowOpen(world.Clock.Minute, site.CareerId) ||
                Duties.DutyPostOf(world, site.Id)?.Late == true && Duties.DutyOpen(world, site.Id, true));
            if (!open || Autonomy.PlayingSelf(agent) && Autonomy.NeedsBreak(world, agent))
            {
                if (Autonomy.PlayingSelf(agent) && site != null && Commute.AtWorkplace(agent, site) &&
                    agent.Needs.Hunger < Shift.LUNCH_HUNGER && Shift.TakeLunch(agent, Decisions.HungerOnWayToFood(world, agent)))
                    Remember(world, agent, $"Ate a packed lunch before leaving {site.Name}", place: site.Id, weight: 18, slant: 0.1);
                EndShift(world, agent);
                PromoteQueue(world, agent);
                return;
            }
            if (action.WorkplaceId == Station.Id)
            {
                PoliceDay.Walk(world, agent, action, realSeconds);
                Investigation.Advance(world, agent, action, simMinutes);
            }
            var paid = Shift.AccrueShift(world, agent, simMinutes);
            if (agent.Channels?.Hands?.Label != Workday.Lunch && Shift.TakeLunch(agent))
            {
                var at = Workplaces.WorkSiteById(action.WorkplaceId!);
                Remember(world, agent, $"Ate lunch on the shift at the {at?.Name ?? "workplace"}", place: at?.Id ?? agent.HomeChunkId, weight: 6, slant: 0.1);
            }
            if (paid > 0)
            {
                var here = Workplaces.WorkSiteById(action.WorkplaceId!);
                Remember(world, agent, $"Earned {JsNumber.Format(paid)} marks at the {here?.Name ?? "workplace"}", place: here?.Id ?? agent.HomeChunkId, weight: 22, slant: 0.2);
            }
            return;
        }
        if (action.Type == "use") { ProgressUse(world, agent, action, realSeconds, simMinutes); return; }
        if (action.Type == "linger") { ProgressLinger(world, agent, action, simMinutes); return; }
        agent.Needs.Social = Math.Min(100, agent.Needs.Social + 1.6 * simMinutes);
        var partner = FindAgent(world, action.PartnerId);
        if (partner != null && RideOf(agent) == null) agent.Yaw = JsTrig.Atan2(partner.X - agent.X, partner.Z - agent.Z);
        action.Remaining = (action.Remaining ?? 0) - simMinutes;
        if (action.Remaining <= 0)
        {
            var partnerTalking = partner != null && Channels.LiveTalk(partner)?.PartnerId == agent.Id;
            if (!partnerTalking || string.CompareOrdinal(agent.Id, partner?.Id ?? agent.Id) < 0) FinishTalk(world, agent, action.PartnerId!);
            else
            {
                Commit(world, agent, action, null);
                PromoteQueue(world, agent);
            }
        }
    }

    static void ProgressGo(World world, Agent agent, Action action, double realSeconds)
    {
        var waypoints = action.Waypoints!;
        var target = waypoints.Count > 0 ? waypoints[0] : null;
        if (target == null)
        {
            if (action.Stage == AFTER_TALK && Channels.LiveTalk(agent) != null) return;
            StartFollowup(world, agent, action.Next!, action);
            return;
        }
        var dx = target.X - agent.X;
        var dz = target.Z - agent.Z;
        var distance = JsMath.Hypot(dx, dz);
        var left = waypoints.Count;
        if (action.BestLeft == null || left < action.BestLeft || distance < (action.Best ?? double.PositiveInfinity) - 0.1)
        {
            action.Best = distance;
            action.BestLeft = left;
            action.Idle = 0;
        }
        else
        {
            action.Idle = (action.Idle ?? 0) + realSeconds;
            if (action.Idle > WALK_PATIENCE)
            {
                GiveUp(world, agent, action, null);
                return;
            }
        }
        var speedScale = 1.0;
        if (agent.Role == "player" && distance > 1e-5)
        {
            var heading = JsTrig.Atan2(dx, dz);
            var delta = WrapAngle(heading - agent.Yaw);
            var turn = Math.Min(Math.Abs(delta), 5.5 * realSeconds);
            if (delta != 0) agent.Yaw += JsMath.Sign(delta) * turn;
            var align = JsTrig.Cos(delta);
            speedScale = align > 0.9 ? 1 : align > 0.4 ? 0.42 : 0.1;
            var remain = distance;
            for (var i = 1; i < waypoints.Count; i += 1)
            {
                var from = waypoints[i - 1];
                var toward = waypoints[i];
                remain += JsMath.Hypot(toward.X - from.X, toward.Z - from.Z);
            }
            speedScale *= Math.Min(1, Math.Max(0.32, remain / 0.9));
        }
        var step = WALK_SPEED * realSeconds * speedScale;
        var occupied = Bodies.BlockedByBody(world, agent, target.X, target.Z);
        var arriveStory = target.Story ?? agent.Story ?? 0;
        if (distance <= Math.Max(0.12, step) && !HitsBody(world, agent, target.X, target.Z) && GapFits(target.X, target.Z, arriveStory))
        {
            agent.X = target.X;
            agent.Z = target.Z;
            if (target.Story != null) agent.Story = target.Story;
            Settle(world, agent);
            waypoints.RemoveAt(0);
            action.Stuck = 0;
            if (waypoints.Count == 0) StartFollowup(world, agent, action.Next!, action);
            return;
        }
        Slide(world, agent, dx / Math.Max(distance, 1e-6), dz / Math.Max(distance, 1e-6), Math.Min(step, distance), true);
        var remains = JsMath.Hypot(target.X - agent.X, target.Z - agent.Z);
        // (On the lane creeping does not count: pressed against a corner by someone passing, a walker slid along it a hand's
        // breadth in twenty minutes, was always "closer", and never looked for a way round.)
        var closer = remains < distance - (Rhythm.On(world) ? Math.Max(1e-4, 0.1 * Math.Min(step, distance)) : 1e-4);
        if (agent.Role != "player") agent.Yaw = JsTrig.Atan2(dx, dz);
        if (action.Next!.Type == "talk")
        {
            var partner = FindAgent(world, action.Next.PartnerId);
            if (partner != null && Bodies.TouchingBody(agent, partner))
            {
                action.Waypoints = new List<Waypoint>();
                StartFollowup(world, agent, action.Next, action);
                return;
            }
        }
        if (Rhythm.On(world) && action.Next.Type == "use" && !closer && action.Idle >= 2 / Time.DEFAULT_TIMESCALE)
        {
            var blocked = world.Agents.FirstOrDefault(other => other != agent && StoryOf(other) == StoryOf(agent) &&
                PostureOf(other)?.Type is "use" or "shift" &&
                JsMath.Hypot(other.X - agent.X, other.Z - agent.Z) < Bodies.BodyClearance(agent.Appearance, other.Appearance) + 0.2);
            if (blocked != null)
            {
                // Someone using a bed or chair cannot step aside. Release
                // the reservation and let this walker choose again.
                if (agent.Role != "player" || Autonomy.PlayingSelf(agent)) Headway.BusyApproach(world, agent, action.Next);
                GiveUp(world, agent, action, blocked);
                return;
            }
            if (!occupied && waypoints.Count == 1 && remains < 1.5 && action.Stuck == 5 && (action.Replans ?? 0) < MAX_REPLANS &&
                RoundCorner(world, agent, action, target)) return;
        }
        if (occupied && action.Waypoints!.Count == 1 && action.Next.Type == "use")
        {
            var blocker = world.Agents.FirstOrDefault(other => Bodies.BodiesOverlap(agent, other, target.X, target.Z));
            if ((action.Stuck ?? 0) < MAKE_WAY_WAIT)
            {
                action.Stuck = (action.Stuck ?? 0) + 1;
                if (blocker != null) MakeWay(world, blocker, agent, target.X, target.Z);
                return;
            }
            GiveUp(world, agent, action, blocker);
            return;
        }
        if (!closer && occupied)
        {
            var last = action.Waypoints!.Count == 1 && action.Next.Type == "use";
            var blocker = world.Agents.FirstOrDefault(other => Bodies.BodiesOverlap(agent, other, target.X, target.Z));
            if (last && (action.Stuck ?? 0) < MAKE_WAY_WAIT)
            {
                action.Stuck = (action.Stuck ?? 0) + 1;
                if (blocker != null) MakeWay(world, blocker, agent, target.X, target.Z);
                return;
            }
            if (last)
            {
                GiveUp(world, agent, action, blocker);
                return;
            }
            action.Waypoints.RemoveAt(0);
            action.Stuck = 0;
            if (action.Waypoints.Count == 0) StartFollowup(world, agent, action.Next, action);
            return;
        }
        if (!closer)
        {
            action.Stuck = (action.Stuck ?? 0) + 1;
            var blocker = BodyAhead(world, agent, dx / Math.Max(distance, 1e-6), dz / Math.Max(distance, 1e-6));
            if (blocker != null)
            {
                MakeWay(world, blocker, agent, agent.X + dx * 0.5, agent.Z + dz * 0.5);
                GiveWay(blocker, agent);
                if (action.Stuck % REPLAN_EVERY == 0 && (action.Replans ?? 0) < MAX_REPLANS && ReplanAround(world, agent, action)) return;
                if (action.Stuck > BODY_WAIT) GiveUp(world, agent, action, blocker);
                return;
            }
            if (action.Stuck == REPLAN_EVERY && (action.Replans ?? 0) < MAX_REPLANS && ReplanAround(world, agent, action)) return;
            if (action.Stuck > 2 * REPLAN_EVERY)
            {
                var upcoming = action.Waypoints!.Count > 1 ? action.Waypoints[1] : null;
                var here = StoryOf(agent);
                if (upcoming != null && (upcoming.Story ?? here) == here && !SegmentClear(agent.X, agent.Z, upcoming.X, upcoming.Z, here, 0.3))
                {
                    if ((action.Replans ?? 0) < MAX_REPLANS && ReplanAround(world, agent, action)) return;
                    GiveUp(world, agent, action, null);
                    return;
                }
                action.Waypoints.RemoveAt(0);
                action.Stuck = 0;
                if (action.Waypoints.Count == 0)
                {
                    if (action.Next.Type == "use" && JsMath.Hypot(target.X - agent.X, target.Z - agent.Z) < 0.6) StartFollowup(world, agent, action.Next, action);
                    else GiveUp(world, agent, action, null);
                }
            }
        }
        else
        {
            action.Stuck = 0;
        }
    }

    static void ProgressRide(World world, Agent agent, Action action, double realSeconds)
    {
        if (Rhythm.On(world)) { Drive(world, agent, action, realSeconds); return; }
        // (The parity world keeps the rides its golden traces were recorded with.)
        var target = action.Waypoints!.Count > 0 ? action.Waypoints[0] : null;
        if (target == null)
        {
            var aim = action.Aim!;
            var goal = Commute.AlightAt(agent, aim);
            Commit(world, agent, action, null);
            if (goal != null) Go(world, agent, goal.Value.X, goal.Value.Z, new Followup { Type = "arrive", Aim = aim, By = "ride" });
            return;
        }
        var dx = target.X - agent.X;
        var dz = target.Z - agent.Z;
        var distance = JsMath.Hypot(dx, dz);
        var step = RIDE_SPEED * realSeconds;
        var arrive = distance <= Math.Max(0.08, step);
        var nextX = arrive ? target.X : agent.X + (dx / Math.Max(distance, 1e-6)) * step;
        var nextZ = arrive ? target.Z : agent.Z + (dz / Math.Max(distance, 1e-6)) * step;
        if (Bodies.BlockedByBody(world, agent, nextX, nextZ))
        {
            action.Stuck = (action.Stuck ?? 0) + realSeconds;
            if (action.Stuck > RIDE_GIVE_UP)
            {
                var aim = action.Aim!;
                var goal = Commute.AlightAt(agent, aim);
                Commit(world, agent, action, null);
                if (goal != null) Go(world, agent, goal.Value.X, goal.Value.Z, new Followup { Type = "arrive", Aim = aim, By = "ride" });
            }
            return;
        }
        action.Stuck = 0;
        agent.X = nextX;
        agent.Z = nextZ;
        if (arrive) action.Waypoints.RemoveAt(0);
        if (distance > 1e-4) agent.Yaw = JsTrig.Atan2(dx, dz);
        agent.Story = 0;
    }

    // A portable serving, not a reservation on a fixture. The worker keeps
    // their shift and the guest can keep talking at the same gathering.
    internal static void TakePlate(Agent a, string label, string place, string? eventId = null)
    {
        var plate = new SimObject { Id = (eventId ?? "lunch") + ":" + a.Id, Kind = "food", Label = label,
            ChunkId = place, X = a.X, Z = a.Z, UseX = a.X, UseZ = a.Z, Servings = 1 };
        Take(a, new Action
        {
            Type = "use", ObjectId = plate.Id, From = plate, Verb = "eat", Clip = "eat",
            Label = label, EventId = eventId, Stage = "hold", Remaining = 3.5
        });
        SyncHands(a);
    }

    static void ProgressUse(World world, Agent agent, Action action, double realSeconds, double simMinutes)
    {
        if (action is { Verb: "eat", From.Kind: "food" })
        {
            var atMeal = action.EventId == null ? agent.Action?.Type == "shift" :
                agent.Channels?.Posture?.EventId == action.EventId;
            var bite = Math.Min(action.Remaining ?? 0, simMinutes);
            if (atMeal) Needs.ApplyUseNeeds(agent, "eat", "eat", bite);
            action.Remaining -= bite;
            if (action.Remaining <= 0 || !atMeal)
            {
                Commit(world, agent, action, null);
                if (atMeal && action.EventId == null)
                    Remember(world, agent, $"Ate lunch on the shift at the {Workplaces.WorkSiteById(action.From.ChunkId)?.Name}",
                        place: action.From.ChunkId, weight: 6, slant: .1);
            }
            return;
        }
        var clip = action.Clip ?? ObjectActions.ClipFor(action.Verb!);
        var stage = action.Stage ?? "hold";
        if (stage == "enter")
        {
            action.Stage = "enter";
            action.StageTime = (action.StageTime ?? 0) + realSeconds;
            if (action.StageTime >= ObjectActions.ENTER_SECONDS[clip])
            {
                action.Stage = "hold";
                action.StageTime = 0;
                // (The hand is at the switch.)
                if (ObjectActions.Switched(FindObject(world, action.ObjectId), action.Label)) { action.Stage = "exit"; action.Remaining = 0; }
                if (clip == "call") BeginAnswer(world, agent, action.ObjectId!);
            }
            return;
        }
        if (stage == "exit")
        {
            action.StageTime = (action.StageTime ?? 0) + realSeconds;
            if (action.StageTime >= ObjectActions.EXIT_SECONDS[clip]) FinishUse(world, agent, action.Verb!, action.ObjectId!, clip, action.Label);
            return;
        }
        var before = agent.Needs.Energy;
        // The last fast-forward step may cover more than the remaining wash.
        if (clip == "bathe" || clip == "soak" && Rhythm.On(world)) simMinutes = Math.Min(simMinutes, Math.Max(0, action.Remaining ?? 0));
        Needs.ApplyUseNeeds(agent, action.Verb!, clip, simMinutes, InPublic(world, action.ObjectId!));
        HomePurse.Boost(world, agent, action.ObjectId, action.Verb!, clip, simMinutes);
        Upkeep.Hamper(world, agent, action.ObjectId, action.Verb!, clip, simMinutes);
        var rest = action.Verb == "sleep" ? Makeshift.Rest(action.Label) : null;
        if (rest is { } most) agent.Needs.Energy = Math.Min(agent.Needs.Energy, Math.Max(before, most));
        action.Remaining = (action.Remaining ?? 0) - simMinutes;
        if (clip == "call" && action.Remaining < 1 && AnswererComing(world, action.ObjectId!)) action.Remaining = 1;
        var rested = action.Verb == "sleep" && action.UntilRested != false && agent.Needs.Energy >= (rest ?? 96);
        var fed = action.Verb == "eat" && agent.Needs.Hunger >= 96;
        if (action.Remaining <= 0 || rested || fed)
        {
            action.Stage = "exit";
            action.StageTime = 0;
            var piece = FindObject(world, action.ObjectId);
            if (clip == "snack")
            {
                if (piece != null && piece.Servings != null && piece.Servings > 0) piece.Servings -= 1;
                agent.Carried = new Carried { Kind = "food", From = "fridge" };
                if (agent.Needs.Hunger < 96)
                {
                    var list = new List<QueuedUse> { new() { ObjectId = action.ObjectId!, Verb = "eat", Clip = "eat", Label = "Eat", Hold = 4 } };
                    list.AddRange(agent.Queue ?? new List<QueuedUse>());
                    agent.Queue = list;
                }
            }
            if (clip == "cook" && action.Remaining <= 0)
            {
                if (piece != null && ObjectActions.FixtureOf(piece) == "counter") agent.Carried = new Carried { Kind = "food", From = "counter" };
                ServeMeal(world, agent, action.ObjectId!);
            }
            if (clip == "eat" || clip == "dish") agent.Carried = new Carried { Kind = "dish", Dirty = true };
            if (clip == "rinse" && agent.Carried?.Kind == "dish") { agent.Carried = null; JsJson.DeleteKey(agent, "carried"); }
        }
    }

    /// <summary>How the player spends a workplace's day.</summary>
    public static void AttendWork(World world, Agent agent, string workplaceId, string attendance)
    {
        if (workplaceId == Station.Id && !Careers.HasPoliceRank(world, agent, PoliceDuty.Desk)) return;
        Duties.MarkAttendance(world, workplaceId, attendance);
        var site = Workplaces.WorkSiteById(workplaceId);
        if (site == null) return;
        // (Told to go in after all.)
        if (attendance is not ("watch" or "alone") && agent.Life != null) agent.Life.LeftWork = null;
        var onThis = agent.Action?.Type == "shift" && agent.Action.WorkplaceId == workplaceId;
        var walkingThere = agent.Action?.Type == "go" && agent.Action.Next!.Type == "shift" && agent.Action.Next.WorkplaceId == workplaceId;
        var travelling = GoingTo(agent, CommuteAim.Work(workplaceId)) ||
            agent.Action is { Type: "linger" } wait && wait.WorkplaceId == workplaceId;
        if (attendance == "watch" || attendance == "alone")
        {
            var shift = onThis ? agent.Action : null;
            if (onThis || walkingThere || travelling) CancelAction(world, agent);
            if (shift != null) Shift.Leave(world, agent, shift);
            return;
        }
        if (attendance == "follow" && agent.Role == "player" && Commute.Today(world, agent) is { } job &&
            job.Site.Id == workplaceId && world.Clock.Minute < job.End)
        {
            if (travelling)
            {
                agent.Life!.SelfDirected = null;
                return;
            }
            SocialModel.DropMember(world, agent.Id);
            CancelAction(world, agent);
            Households.LeaveGuest(world, agent.Id);
            if (Commute.AtWorkplace(agent, site)) StartOrWait(world, agent, job);
            else
            {
                var plan = Commute.Plan(world, agent, job, onFoot: !Autonomy.Acts(agent));
                Depart(world, agent, CommuteAim.Work(site.Id), plan.Mode);
                if (world.Clock.Minute > job.Start)
                    Remember(world, agent, $"Late for the {site.Name}: set off after opening", place: site.Id, weight: 28, slant: -0.2);
            }
            return;
        }
        if (Autonomy.PlayingSelf(agent))
        {
            Autonomy.Ordered(world, agent);
            walkingThere = false;
        }
        var near = JsMath.Hypot(agent.X - site.UseX, agent.Z - site.UseZ) <= Workplaces.WORK_REACH;
        if (near)
        {
            Shift.BeginShift(agent, workplaceId, world);
            return;
        }
        if (walkingThere) return;
        CancelAction(world, agent);
        Go(world, agent, site.UseX, site.UseZ, new Followup { Type = "shift", WorkplaceId = workplaceId });
    }

    /// <summary>Attendance, a skipped routine, or a choice. Leaving the stall steps the player off it.</summary>
    public static void PerformDuty(World world, Agent agent, DutyOrder order)
    {
        if (order.Kind == "attend")
        {
            AttendWork(world, agent, order.WorkplaceId, order.Attendance!);
            return;
        }
        Duties.ApplyDuty(world, order);
        if (order.Kind == "choose" && order.ChoiceId == "leave" && agent.Action?.Type == "shift" && agent.Action.WorkplaceId == order.WorkplaceId)
        {
            var shift = agent.Action;
            CancelAction(world, agent);
            Shift.Leave(world, agent, shift);
        }
    }

    public static void StartPlayerUse(World world)
    {
        var player = world.Agents.FirstOrDefault(agent => agent.Role == "player");
        if (player == null) return;
        Autonomy.Ordered(world, player);
        var bestDist = Workplaces.WORK_REACH;
        (string Kind, string Id)? best = null;
        var ownJob = Careers.JobNow(world, player.Id);
        var door = Households.NearestHostDoor(world, player, Workplaces.WORK_REACH);
        if (door != null)
        {
            bestDist = JsMath.Hypot(door.X - player.X, door.Z - player.Z);
            best = ("visit", door.HouseholdId);
        }
        var site = Workplaces.NearestWorkSite(player.X, player.Z, Workplaces.WORK_REACH);
        if (site != null && CounterWorkplaceShut(world, site.Id))
        {
            CancelAction(world, player);
            TurnFromCounter(world, player, null, site.DoorX, 1.7, site.Id);
            return;
        }
        if (site != null && ownJob != null && site.Id == ownJob.WorkplaceId)
        {
            bestDist = JsMath.Hypot(site.UseX - player.X, site.UseZ - player.Z);
            best = ("shift", site.Id);
        }
        var story = StoryOf(player);
        foreach (var obj in world.Objects)
        {
            if (obj.Id.Contains("address-") || StoryOf(obj) != story || ObjectActions.OffersFor(obj).Count == 0) continue;
            var d = JsMath.Hypot(obj.UseX - player.X, obj.UseZ - player.Z);
            var dCenter = JsMath.Hypot(obj.X - player.X, obj.Z - player.Z);
            var near = Math.Min(d, dCenter);
            if (near < bestDist)
            {
                bestDist = near;
                best = ("object", obj.Id);
            }
        }
        foreach (var other in world.Agents)
        {
            if (other.Id == player.Id || StoryOf(other) != story) continue;
            var d = JsMath.Hypot(other.X - player.X, other.Z - player.Z);
            if (d < bestDist)
            {
                bestDist = d;
                best = ("agent", other.Id);
            }
        }
        if (player.Action?.Type == "use" && player.Action.Clip != "answer")
        {
            StopAction(world, player);
            return;
        }
        if (best == null) return;
        var (kind, id) = best.Value;
        if (kind == "shift" && CounterWorkplaceShut(world, id))
        {
            var here = Workplaces.WorkSiteById(id);
            CancelAction(world, player);
            TurnFromCounter(world, player, null, here?.DoorX ?? player.X, 1.7, id);
            return;
        }
        CancelAction(world, player);
        if (kind == "shift")
        {
            Duties.MarkAttendance(world, id, "follow");
            Shift.BeginShift(player, id, world);
            return;
        }
        if (kind == "visit")
        {
            BeginIntent(world, player, new Intent { Type = "visit", HostHouseholdId = id });
            return;
        }
        if (kind == "agent")
        {
            BeginIntent(world, player, new Intent { Type = "seek", PartnerId = id });
            return;
        }
        var target = FindObject(world, id);
        var offer = target != null ? ObjectActions.OffersFor(target).FirstOrDefault() : null;
        if (target == null || offer == null) return;
        QueueUse(world, player, target.Id, offer.Id);
    }
}

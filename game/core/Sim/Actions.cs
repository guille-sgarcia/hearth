using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Building;
using Hearth.Core.Js;

namespace Hearth.Core.Sim;

/// <summary>A point a walk goes through (`{ x, z, story? }`).</summary>
public readonly record struct StairWayInfo(string Label, double Story, double X, double Z, double HereX, double HereY, double HereZ);

/// <summary>`{ ok: true } | { ok: false; reason }`.</summary>
public readonly record struct Outcome(bool Ok, string? Reason = null)
{
    public static readonly Outcome Done = new(true);
    public static Outcome Fail(string reason) => new(false, reason);
}

/// <summary>actions.ts: walks, uses, chats, shifts and rides, and how they finish.</summary>
public static partial class Actions
{
    public const double WALK_SPEED = 1.65;
    /// <summary>A cab along the carriageway, quicker than a walk and slow enough to watch.</summary>
    internal const double RIDE_SPEED = 5.4;

    static readonly HashSet<string> HELD_CLIPS = new() { "read", "snack", "call", "cook", "dish", "eat" };

    static double StoryOf(Agent agent) => agent.Story ?? 0;
    static double StoryOf(SimObject obj) => obj.Story ?? 0;
    static SimObject? FindObject(World world, string? id) => world.Objects.FirstOrDefault(item => item.Id == id);
    static Agent? FindAgent(World world, string? id) => world.Agents.FirstOrDefault(item => item.Id == id);

    /// <summary>Keep or clear what the hands hold, from the action underway. A camera change does not call this.</summary>
    public static void SyncHands(Agent agent)
    {
        var channels = agent.Channels;
        for (var i = 0; i < 4; i++)
        {
            var action = i switch { 0 => channels?.Posture, 1 => channels?.Hands, 2 => channels?.Attention, _ => agent.Action };
            if (action?.Type == "use" && action.Clip != null && action.Clip.Length > 0 && HELD_CLIPS.Contains(action.Clip) && (action.Stage ?? "hold") != "exit")
            {
                agent.Hands = new Hands { ObjectId = action.ObjectId!, Clip = action.Clip };
                return;
            }
        }
        agent.Hands = null;
        JsJson.DeleteKey(agent, "hands");
    }

    /// <summary>A posture use this far from its piece has been left behind, and does not resume.</summary>
    const double RESUME_REACH = 1.6;

    static bool Sleeping(Action? action) => action?.Type == "use" && action.Verb == "sleep";

    /// <summary>The piece a use or the walk to it has claimed. Answering a call claims nothing.</summary>
    static string? UseTarget(Action action)
    {
        if (action.Type == "use" && action.Clip != "answer") return action.ObjectId;
        if (action.Type == "go" && action.Next!.Type == "use" && action.Next.Clip != "answer") return action.Next.ObjectId;
        return null;
    }

    static bool StillHeld(World world, Agent agent, string id)
    {
        foreach (var action in Channels.ActivitiesOf(agent))
        {
            var objectId = UseTarget(action);
            if (string.IsNullOrEmpty(objectId)) continue;
            if (objectId == id) return true;
            var obj = FindObject(world, objectId);
            if (obj == null) continue;
            if (ObjectActions.SpotMates(world, obj).Any(item => item.Id == id)) return true;
            var fixture = ObjectActions.FixtureOf(obj);
            if (fixture != "table" && fixture != "television") continue;
            var seat = fixture == "table" ? ObjectActions.SeatBeside(world, obj, agent.Id, ObjectActions.TABLE_SEAT_REACH) : ObjectActions.SeatBeside(world, obj, agent.Id);
            if (seat?.Id == id) return true;
        }
        return false;
    }

    /// <summary>Drop claims no remaining activity needs, so a cancelled walk does not leave a seat taken.</summary>
    static void ReleaseUnheld(World world, Agent agent)
    {
        foreach (var obj in world.Objects)
        {
            if (obj.OccupantId != agent.Id || StillHeld(world, agent, obj.Id)) continue;
            obj.OccupantId = null;
        }
    }

    /// <summary>Let go of a finished use's piece, and of a seat it borrowed, when no channel still needs them.</summary>
    static void ReleaseUse(World world, Agent agent, Action action)
    {
        void ReleaseId(string id)
        {
            if (StillHeld(world, agent, id)) return;
            var piece = FindObject(world, id);
            if (piece != null && piece.OccupantId == agent.Id) piece.OccupantId = null;
        }
        ReleaseId(action.ObjectId!);
        var obj = FindObject(world, action.ObjectId);
        if (obj == null) return;
        foreach (var mate in ObjectActions.SpotMates(world, obj)) ReleaseId(mate.Id);
        var fixture = ObjectActions.FixtureOf(obj);
        if (fixture != "table" && fixture != "television") return;
        var seat = fixture == "table" ? ObjectActions.SeatBeside(world, obj, agent.Id, ObjectActions.TABLE_SEAT_REACH) : ObjectActions.SeatBeside(world, obj, agent.Id);
        if (seat != null) ReleaseId(seat.Id);
    }

    /// <summary>Let go of a use the walk was heading for, including a seat borrowed to eat or to watch.</summary>
    static void ReleaseFollowup(World world, Agent agent, Followup next)
    {
        if (next.Type != "use" || next.Clip == "answer") return;
        ReleaseUse(world, agent, new Action
        {
            Type = "use",
            ObjectId = next.ObjectId,
            Verb = next.Verb,
            Clip = next.Clip ?? ObjectActions.ClipFor(next.Verb!),
            Remaining = 0,
        });
    }

    /// <summary>A walk that something else took the place of: what it was heading for is free again.</summary>
    internal static void DropWalk(World world, Agent agent, Action walk)
    {
        if (walk.Type == "go" && walk.Next != null) ReleaseFollowup(world, agent, walk.Next);
    }

    /// <summary>Seconds a walk may go without getting any closer before it is given up.</summary>
    const double WALK_PATIENCE = 8;

    /// <summary>Seconds a carriage waits behind someone in its way before the rider walks the rest.</summary>
    const double RIDE_GIVE_UP = 3;

    static void Commit(World world, Agent agent, Action? finished, Action? next)
    {
        var channels = Channels.EnsureChannels(agent);
        if (finished != null)
        {
            var channel = Channels.ChannelOf(finished);
            if (channels.Get(channel) == finished) channels.Set(channel, null);
            channels.Paused = channels.Paused.Where(item => item.Action != finished).ToList();
            if (finished.Type == "use") ReleaseUse(world, agent, finished);
            StepOut(world, agent, finished);
            if (next == null && finished.Type == "go" && finished.Next!.Type == "use") ReleaseFollowup(world, agent, finished.Next);
        }
        if (next != null) Channels.Place(channels, next, next.Type == "go");
        var wake = Sleeping(finished);
        // On the lane nobody takes up again what they left somewhere else: waking in bed used to put a person back on a
        // bench across the street, still marked as upstairs, or on a shift in their bedroom. (The parity world keeps its traces.)
        var lived = Rhythm.On(world);
        // Earlier saves could keep the completed walk to a shift under the shift itself.
        if (lived) channels.Paused.RemoveAll(item => item.Action is { Type: "go", Next.Type: "shift", Waypoints.Count: 0 });
        Channels.ResumePaused(
            channels,
            wake && !lived,
            action =>
            {
                if (action.Type == "shift") return lived && Workplaces.WorkSiteById(action.WorkplaceId ?? "") is { } site && !Commute.AtWorkplace(agent, site);
                if (action.Type != "use") return false;
                var obj = FindObject(world, action.ObjectId);
                if (obj == null) return true;
                if (StoryOf(obj) != StoryOf(agent)) return true;
                return JsMath.Hypot(agent.X - obj.UseX, agent.Z - obj.UseZ) > RESUME_REACH;
            },
            action =>
            {
                if (action.Type == "use") ReleaseUse(world, agent, action);
            });
        if (lived && channels.Posture is { Type: "ride", Along: null, Aim: { } aim }) channels.Set("posture", AnotherCar(aim));
        if (wake)
        {
            var posture = channels.Posture;
            if (posture?.Type == "use")
            {
                var obj = FindObject(world, posture.ObjectId);
                if (obj != null)
                {
                    agent.X = obj.UseX;
                    agent.Z = obj.UseZ;
                    agent.Story = obj.Story ?? agent.Story;
                }
            }
        }
        Channels.Mirror(agent);
    }

    static void Take(Agent agent, Action action, bool redirect = false)
    {
        Channels.Place(Channels.EnsureChannels(agent), action, redirect);
        Channels.Mirror(agent);
    }

    /// <summary>Hands or attention can start where the person already stands. A posture still walks there.</summary>
    static bool CanLayerHere(Agent agent, Followup next, double x, double z, double story)
    {
        if (next.Type != "use" || next.Verb != "eat") return false;
        if (StoryOf(agent) != story) return false;
        return JsMath.Hypot(agent.X - x, agent.Z - z) < 1.15;
    }

    static string PlaceOf(Agent agent, string? place)
    {
        if (!string.IsNullOrEmpty(place)) return place;
        return Layout.ChunkContaining(agent.X, agent.Z)?.Id ?? agent.HomeChunkId;
    }

    static void Remember(World world, Agent agent, string text, List<string>? participants = null, string? place = null, double? weight = null, double? slant = null)
    {
        Memories.RecordMemory(world, agent, new MemoryInput
        {
            Text = text,
            Participants = participants,
            Place = PlaceOf(agent, place),
            Weight = weight,
            Slant = slant,
        });
    }

    /// <summary>The kind a finished use counts as, for the repeat penalty and for goal progress.</summary>
    static string FinishedKind(string verb, string clip)
    {
        if (clip == "snack") return "take";
        if (verb == "eat") return "eat";
        if (verb == "sleep") return "sleep";
        if (verb == "work") return "work";
        var gain = Needs.UseGain(verb, clip);
        if (gain.Hygiene >= 3 && gain.Hygiene >= gain.Fun) return "wash";
        if (gain.Social >= 2) return "social";
        if (gain.Comfort > gain.Fun) return "comfort";
        return "fun";
    }

    static void NoteFinished(Agent agent, string kind, params string[] also)
    {
        agent.LastAct = kind;
        Goals.CreditGoal(agent, kind);
        foreach (var extra in also)
        {
            if (extra != kind) Goals.CreditGoal(agent, extra);
        }
    }

    public static void ReleaseObject(World world, Agent agent)
    {
        foreach (var obj in world.Objects)
        {
            if (obj.OccupantId == agent.Id) obj.OccupantId = null;
        }
    }

    public static void CancelAction(World world, Agent agent)
    {
        Consent.SetAside(agent);
        if (agent.Life != null) agent.Life.SelfDirected = null;
        var talk = Channels.LiveTalk(agent);
        var running = Channels.RunningActivities(agent);
        var calling = running.FirstOrDefault(action => action.Type == "use" && action.Clip == "call");
        var slept = running.Any(action => action.Type == "use" && action.Verb == "sleep");
        var shifted = running.Any(action => action.Type == "shift");
        if (talk != null) EndPartnerTalk(world, agent, talk);
        foreach (var shift in running.Concat(agent.Channels?.Paused.Select(item => item.Action) ?? []).Where(action => action.Type == "shift")) Shift.KeepPart(world, agent, shift);
        ReleaseObject(world, agent);
        agent.Queue = new List<QueuedUse>();
        StepOut(world, agent, PostureOf(agent));
        Channels.ClearChannels(agent);
        if (calling?.Type == "use") EndAnswers(world, calling.ObjectId!);
        if (slept) Dress.ChangeInto(world, agent, "everyday", "wake");
        else if (shifted) Dress.Redress(world, agent);
        SyncHands(agent);
    }

    /// <summary>A chat that was only waiting (sleep had paused it) ends for the other person too.</summary>
    static void EndPausedTalk(World world, Agent agent, Action talk)
    {
        var other = FindAgent(world, talk.PartnerId);
        if (other == null) return;
        var running = other.Channels?.Attention;
        if (running?.Type == "talk" && running.PartnerId == agent.Id)
        {
            Commit(world, other, running, null);
            other.SocialCooldown = Math.Max(other.SocialCooldown, 8);
            PromoteQueue(world, other);
            return;
        }
        if (other.Channels != null)
        {
            other.Channels.Paused = other.Channels.Paused.Where(item => !(item.Action.Type == "talk" && item.Action.PartnerId == agent.Id)).ToList();
        }
    }

    /// <summary>The other person's side of a chat, without bringing this person's paused activities back.</summary>
    static void EndPartnerTalk(World world, Agent agent, Action talk)
    {
        var other = FindAgent(world, talk.PartnerId);
        var otherTalk = other != null ? Channels.LiveTalk(other) : null;
        if (other == null || otherTalk == null || otherTalk.PartnerId != agent.Id) return;
        Commit(world, other, otherTalk, null);
        other.SocialCooldown = Math.Max(other.SocialCooldown, 8);
        PromoteQueue(world, other);
    }

    static void RememberLeftTrip(World world, Agent agent)
    {
        var site = agent.Commute != null ? Workplaces.WorkSiteById(agent.Commute.WorkplaceId) : null;
        Remember(world, agent, $"Left the trip to the {site?.Name ?? "workplace"}. The shift will not pay",
            place: site?.Id ?? agent.HomeChunkId, weight: 34, slant: -0.65);
    }

    /// <summary>
    /// The player's Stop: a walk ends where the person is, and a use is got out of with its own
    /// get-up. The queue behind it is dropped. A get-up already under way plays out.
    /// </summary>
    /// <param name="asked">The player pressed it: a shift is then left for the day (<see cref="Shift.Leave"/>).</param>
    public static void StopAction(World world, Agent agent, bool asked = false)
    {
        Consent.SetAside(agent);
        if (agent.Role == "player" && agent.Life != null)
        {
            agent.Life.IdleSince = null;
            agent.Life.SelfDirected = null;
        }
        agent.Queue = new List<QueuedUse>();
        SocialModel.DropMember(world, agent.Id);
        var channels = Channels.EnsureChannels(agent);
        var dropped = channels.Paused.ToList();
        channels.Paused.Clear();
        foreach (var item in dropped) Forget(world, agent, item.Action);
        var running = new[] { channels.Posture, channels.Hands, channels.Attention }.Where(action => action != null).Select(action => action!).ToList();
        foreach (var action in running)
        {
            End(world, agent, action);
            if (asked && action.Type == "shift") Shift.Leave(world, agent, action);
        }
        ReleaseUnheld(world, agent);
        Channels.Mirror(agent);
    }

    /// <summary>
    /// Stop on one of several things a person does at once ("posture", "hands" or "attention"): the rest goes on, a chat over a meal without
    /// the meal, and what waits keeps waiting. With nothing else running it is Stop itself, which empties the list too.
    /// </summary>
    public static void StopOne(World world, Agent agent, string channel)
    {
        var channels = Channels.EnsureChannels(agent);
        // (It ended by itself a moment before, or was pressed twice: then there is nothing to stop.)
        if (channels.Get(channel) is not { } action) return;
        if (Channels.RunningActivities(agent).Count < 2) { StopAction(world, agent, asked: true); return; }
        // (What it had pushed aside does not come back for it.)
        var dropped = channels.Paused.FindAll(item => item.Channel == channel);
        channels.Paused.RemoveAll(item => item.Channel == channel);
        foreach (var item in dropped) Forget(world, agent, item.Action);
        End(world, agent, action);
        if (action.Type == "shift") Shift.Leave(world, agent, action);
        ReleaseUnheld(world, agent);
        Channels.Mirror(agent);
    }

    /// <summary>
    /// Stop on something that is paused just now, a walk while the two of them hug: it is not taken up again, and what it gave way to goes on.
    /// With <paramref name="list"/> what was to come after it is dropped too. Called through <see cref="Consent.StopPaused"/>.
    /// </summary>
    internal static void StopPaused(World world, Agent agent, Action action, bool list)
    {
        var channels = Channels.EnsureChannels(agent);
        if (!channels.Paused.Exists(item => ReferenceEquals(item.Action, action))) return;
        if (list) agent.Queue = new List<QueuedUse>();
        if (action.Type is "go" or "ride") End(world, agent, action);
        else
        {
            channels.Paused.RemoveAll(item => ReferenceEquals(item.Action, action));
            Forget(world, agent, action);
            if (action.Type == "shift") Shift.Leave(world, agent, action);
        }
        ReleaseUnheld(world, agent);
        Channels.Mirror(agent);
    }

    /// <summary>Something paused is not taken up again.</summary>
    static void Forget(World world, Agent agent, Action action)
    {
        if (action.Type == "talk") EndPausedTalk(world, agent, action);
        else if (action.Type == "shift") Shift.KeepPart(world, agent, action);
        else if (action.Type == "use") ReleaseUse(world, agent, action);
        else if (action.Type == "go" && action.Next!.Type == "use") ReleaseFollowup(world, agent, action.Next);
    }

    /// <summary>Something running ends: a walk where they are, a talk for both, a use with its own get-up.</summary>
    static void End(World world, Agent agent, Action action)
    {
        if (Commute.WorkTrip(action) && Commute.MarkLeft(agent)) RememberLeftTrip(world, agent);
        if (action.Type == "talk")
        {
            LeaveTalk(world, agent);
            return;
        }
        if (action.Type == "use" && action.Clip != "answer")
        {
            var clip = action.Clip ?? ObjectActions.ClipFor(action.Verb!);
            var stage = action.Stage ?? "hold";
            if (stage == "exit") return;
            var into = stage == "enter" ? Math.Min(1, (action.StageTime ?? 0) / ObjectActions.ENTER_SECONDS[clip]) : 1;
            action.Stage = "exit";
            action.StageTime = ObjectActions.EXIT_SECONDS[clip] * (1 - into);
            action.Remaining = 0;
            if (clip == "call") EndAnswers(world, action.ObjectId!);
            return;
        }
        Commit(world, agent, action, null);
        if (action.Type == "shift")
        {
            Shift.KeepPart(world, agent, action);
            Dress.Redress(world, agent);
        }
    }

    /// <summary>Where a stair takes the person from the floor they are on: up from its foot, down from its top.</summary>
    public static StairWayInfo? StairWay(Agent agent, string stairId)
    {
        var stair = Occupy.WalkField().Stairs.FirstOrDefault(item => item.Id == stairId);
        if (stair == null) return null;
        var story = StoryOf(agent);
        if (story == stair.FromStory) return new StairWayInfo("Go upstairs", stair.ToStory, stair.Land.X, stair.Land.Z, stair.Foot.X, stair.FromY, stair.Foot.Z);
        if (story == stair.ToStory) return new StairWayInfo("Go downstairs", stair.FromStory, stair.Foot.X, stair.Foot.Z, stair.Land.X, stair.ToY, stair.Land.Z);
        return null;
    }

    /// <summary>The player's "Go upstairs" / "Go downstairs".</summary>
    public static bool TakeStairs(World world, Agent agent, string stairId)
    {
        var way = StairWay(agent, stairId);
        if (way == null || !Autonomy.PlayingSelf(agent) && agent.Action?.Type is "use" or "shift") return false;
        if (Autonomy.PlayingSelf(agent) && PlanWalk(world, agent, way.Value.X, way.Value.Z, Followup.Idle(), null, way.Value.Story) == null) return false;
        Autonomy.Ordered(world, agent);
        CancelAction(world, agent);
        Go(world, agent, way.Value.X, way.Value.Z, Followup.Idle(), null, way.Value.Story);
        if (agent.Action == null) Notify(world, "Can't find a way to the stairs");
        return agent.Action != null;
    }

    static void ReleaseClaim(World world, Agent agent, string objectId)
    {
        var obj = FindObject(world, objectId);
        if (obj != null && obj.OccupantId == agent.Id) obj.OccupantId = null;
    }

    static void FailRoute(World world, Agent agent, Followup next, Action? walk = null)
    {
        Stranded.Failed(world, agent);
        if (walk != null) Commit(world, agent, walk, null);
        else ReleaseFollowup(world, agent, next);
        PromoteQueue(world, agent);
    }

    /// <summary>The one stair that joins these two stories, preferring the climb that starts on `fromStory`.</summary>
    static StairPortal? DirectStair(double fromStory, double toStory)
    {
        var stairs = Occupy.WalkField().Stairs;
        return stairs.FirstOrDefault(item => item.FromStory == fromStory && item.ToStory == toStory)
            ?? stairs.FirstOrDefault(item => item.ToStory == fromStory && item.FromStory == toStory);
    }

    static List<StairPortal>? ClimbChain(double fromStory, double toStory)
    {
        var direct = DirectStair(fromStory, toStory);
        if (direct != null) return new List<StairPortal> { direct };
        var stairs = Occupy.WalkField().Stairs;
        var queue = new Queue<(double Story, List<StairPortal> Chain)>();
        queue.Enqueue((fromStory, new List<StairPortal>()));
        var seen = new HashSet<double> { fromStory };
        while (queue.Count > 0)
        {
            var node = queue.Dequeue();
            if (node.Chain.Count >= 4) continue;
            foreach (var stair in stairs)
            {
                double? next = stair.FromStory == node.Story ? stair.ToStory : stair.ToStory == node.Story ? stair.FromStory : null;
                if (next == null || seen.Contains(next.Value)) continue;
                var chain = new List<StairPortal>(node.Chain) { stair };
                if (next.Value == toStory) return chain;
                seen.Add(next.Value);
                queue.Enqueue((next.Value, chain));
            }
        }
        return null;
    }

    /// <summary>A fridge with nothing left. Food already in the hands can still be eaten there.</summary>
    static bool OutOfFood(SimObject obj, Agent agent) => obj.Servings != null && obj.Servings <= 0 && agent.Carried?.Kind != "food";

    static void ReleaseSupersededWalk(World world, Agent agent, Followup next)
    {
        var channels = agent.Channels;
        if (channels == null || channels.Posture?.Type != "go") return;
        var previous = channels.Posture;
        if (previous.Next!.Type != "use" || previous.Next.Clip == "answer") return;
        if (next.Type == "use" && next.ObjectId == previous.Next.ObjectId) return;
        channels.Posture = null;
        Channels.Mirror(agent);
        ReleaseFollowup(world, agent, previous.Next);
    }

    static List<Waypoint> AtStory(IEnumerable<PathPoint> points, double story) =>
        points.Select(point => new Waypoint(point.X, point.Z, story)).ToList();

    static void Go(World world, Agent agent, double x, double z, Followup next, string? spotId = null, double story = 0)
    {
        // Ambient repositioning must not stack new strolls over a suspended route.
        if (next.Type == "idle" && TouchPause.Active(agent)) return;
        BuildLife.PublishHousehold(world);
        if (OnTheWay(world, agent, x, z, next, story)) return;
        ReleaseSupersededWalk(world, agent, next);
        StepOut(world, agent, PostureOf(agent));
        var answering = next.Type == "use" && next.Clip == "answer";
        if (next.Type == "use" && !answering)
        {
            var obj = FindObject(world, next.ObjectId);
            if (obj == null || ObjectActions.ReservedBy(world, obj.Id, agent.Id) || OutOfFood(obj, agent))
            {
                PromoteQueue(world, agent);
                return;
            }
            obj.OccupantId = agent.Id;
            ObjectActions.ClaimWatchSeat(world, obj, agent.Id);
        }
        var waypoints = PlanWalk(world, agent, x, z, next, spotId, story);
        if (waypoints == null)
        {
            Headway.NoRoute(world, agent, next);
            FailRoute(world, agent, next);
            return;
        }
        var current = PostureOf(agent);
        var continuing = (next.Type == "board" || next.Type == "arrive") && SameAim(next.Aim!, AimOf(current));
        if (Commute.WorkTrip(current) && !continuing && Commute.MarkLeft(agent)) RememberLeftTrip(world, agent);
        Take(agent, new Action { Type = "go", Waypoints = waypoints, Next = next, Stuck = 0 }, true);
    }

    /// <summary>
    /// Chosen again on the way there, by its name: they walk on. (Whoever goes to a happening thinks again every few minutes, and a
    /// new way starts at the nearest corner of the street: at the fastest pace one was called back to it each time, all evening.)
    /// </summary>
    static bool OnTheWay(World world, Agent agent, double x, double z, Followup next, double story) =>
        Rhythm.On(world) && next is { Type: "idle", Label: { } label } && PostureOf(agent) is { Type: "go", Next: { Type: "idle" } going, Waypoints: { Count: > 0 } way } walk &&
        going.Label == label && (walk.Replans ?? 0) == 0 && (way[^1].Story ?? 0) == story && JsMath.Hypot(way[^1].X - x, way[^1].Z - z) < 1.3;

    // Also used before surrendering a self-chosen act: no reservations, queue changes or notifications.
    static List<Waypoint>? PlanWalk(World world, Agent agent, double x, double z, Followup next, string? spotId, double story)
    {
        var fromStory = StoryOf(agent);
        if (next.Type == "use" && next.Clip != "answer")
        {
            var obj = FindObject(world, next.ObjectId);
            var stand = StandPoint(agent, x, z, story, obj != null ? new Spot(obj.X, obj.Z) : null);
            var fitted = StandAside(world, agent, stand.X, stand.Z, story, obj != null ? new Spot(obj.X, obj.Z) : null);
            // Someone just standing on the spot (the idle played person, say) steps aside on arrival (MakeWay),
            // so they do not keep a bed or a chair from everyone else. (Lived worlds only: the base sim keeps its snapshots.)
            if (fitted == null && !world.LifeOff && OnlyIdleBodiesOn(world, agent, stand.X, stand.Z, story)) fitted = stand;
            if (fitted == null) return null;
            x = fitted.Value.X;
            z = fitted.Value.Z;
        }
        else if (next.Type == "idle" || next.Type == "talk")
        {
            var spot = ClearSpot(world, agent, x, z, story);
            if (spot == null && next.Type == "idle") return null;
            if (spot != null && (next.Type == "idle" || JsMath.Hypot(spot.X - x, spot.Z - z) < 1.5))
            {
                x = spot.X;
                z = spot.Z;
            }
        }
        List<Waypoint>? waypoints = null;
        if (fromStory == story)
        {
            var street = StreetRoute(world, agent, x, z, spotId, story);
            var open = street != null && !RouteCrowded(world, agent, street, story) ? street : null;
            var around = open ?? FloorPath(world, agent, agent.X, agent.Z, x, z, story);
            if (around == null && story == 0 && Rhythm.On(world) && Layout.InsideClosedHouse(agent.X, agent.Z) == null)
                around = StepBackToStreet(world, agent, x, z);
            if (around == null && Rhythm.On(world)) around = ThreadOut(world, agent, x, z, story);
            waypoints = around != null ? AtStory(around, story) : null;
        }
        if (waypoints != null && waypoints.Count == 1 && JsMath.Hypot(waypoints[0].X - agent.X, waypoints[0].Z - agent.Z) > 1.2)
        {
            var around = FloorPath(world, agent, agent.X, agent.Z, x, z, story);
            if (around != null && around.Count > 1) waypoints = AtStory(around, story);
        }
        if (fromStory != story)
        {
            var chain = ClimbChain(fromStory, story);
            if (chain == null) return null;
            var cx = agent.X;
            var cz = agent.Z;
            var cs = fromStory;
            var climbed = new List<Waypoint>();
            foreach (var stair in chain)
            {
                var up = stair.FromStory == cs;
                var enter = StairEnd(stair, up ? stair.Foot : stair.Land, cs);
                var leaveStory = up ? stair.ToStory : stair.FromStory;
                var leave = StairEnd(stair, up ? stair.Land : stair.Foot, leaveStory);
                var climb = FloorPath(world, agent, cx, cz, enter.X, enter.Z, cs);
                if (climb == null) return null;
                climbed.AddRange(climb.Select(point => new Waypoint(point.X, point.Z, cs)));
                climbed.Add(new Waypoint(leave.X, leave.Z, leaveStory));
                cx = leave.X;
                cz = leave.Z;
                cs = leaveStory;
            }
            var onward = FloorPath(world, agent, cx, cz, x, z, story);
            if (onward == null) return null;
            climbed.AddRange(onward.Select(point => new Waypoint(point.X, point.Z, story)));
            waypoints = climbed;
        }
        return waypoints is { Count: > 0 } ? SmoothWaypoints(world, agent, waypoints) : null;
    }

    // A pedestrian can squeeze between a tree and a hedge, then find no
    // connected grid cell at their feet. Try a short, walkable first leg
    // back to open ground before giving up the errand. Never jump a wall.
    static List<PathPoint>? StepBackToStreet(World world, Agent a, double x, double z)
    {
        if (!Grid.BodyBlocked(a.X, a.Z, Grid.BODY_RADIUS + .1) || !GapFits(a.X, a.Z, 0)) return null;
        for (int i = 0; i < 48; i++)
        {
            var angle = i * Math.PI / 24;
            var px = a.X + 1.5 * Math.Cos(angle);
            var pz = a.Z + 1.5 * Math.Sin(angle);
            if (Grid.BodyBlocked(px, pz, Grid.BODY_RADIUS, 0) ||
                !SegmentClear(a.X, a.Z, px, pz, 0, Grid.PINCH_RADIUS) || HitsBody(world, a, px, pz)) continue;
            var rest = FloorPath(world, a, px, pz, x, z, 0);
            if (rest == null) return null;
            rest.Insert(0, new PathPoint(px, pz));
            return rest;
        }
        return null;
    }

    // Between the yard bench and the hedge at Ash there is a gap a person can edge
    // through, round a corner and off the grid, so no route and no straight step led
    // out of it. From a pocket like that, look for the way by the decimetre.
    static List<PathPoint>? ThreadOut(World world, Agent a, double x, double z, double story)
    {
        if (Grid.PocketAt(a.X, a.Z, story) is not { } pocket) return null;
        const int reach = 25;
        Spot At((int X, int Z) at) => new(a.X + at.X * .1, a.Z + at.Z * .1);
        bool Open(Spot from, Spot to) => SegmentClear(from.X, from.Z, to.X, to.Z, story, Grid.PINCH_RADIUS);
        // (Pressed against something, the first step may be as tight as they already stand.)
        var tight = Math.Min(Grid.PINCH_RADIUS, ClearRadius(a.X, a.Z, story));
        var parent = new Dictionary<(int X, int Z), (int X, int Z)>();
        var queue = new Queue<(int X, int Z)>();
        for (var dx = -2; dx <= 2; dx++)
        for (var dz = -2; dz <= 2; dz++)
        {
            var p = At((dx, dz));
            if (!GapFits(p.X, p.Z, story) || Bodies.BlockedByBody(world, a, p.X, p.Z) || !SegmentClear(a.X, a.Z, p.X, p.Z, story, tight)) continue;
            parent[(dx, dz)] = (dx, dz);
            queue.Enqueue((dx, dz));
        }
        while (queue.TryDequeue(out var cell))
        {
            var here = At(cell);
            if (!pocket.Contains(Grid.CellOf(here.X, here.Z)) && !Grid.BodyBlocked(here.X, here.Z, Grid.BODY_RADIUS, story) && Grid.PocketAt(here.X, here.Z, story) == null)
            {
                var rest = FloorPath(world, a, here.X, here.Z, x, z, story);
                if (rest == null) return null;
                var last = here;
                rest.Insert(0, new PathPoint(here.X, here.Z));
                for (var at = cell; at != parent[at]; at = parent[at])
                {
                    if (Open(At(parent[at]), last)) continue;
                    last = At(at);
                    rest.Insert(0, new PathPoint(last.X, last.Z));
                }
                var first = cell;
                while (first != parent[first]) first = parent[first];
                rest.Insert(0, new PathPoint(At(first).X, At(first).Z));
                return rest;
            }
            foreach (var (dx, dz) in new[] { (-1, 0), (1, 0), (0, -1), (0, 1) })
            {
                var next = (X: cell.X + dx, Z: cell.Z + dz);
                if (Math.Abs(next.X) > reach || Math.Abs(next.Z) > reach || parent.ContainsKey(next)) continue;
                var p = At(next);
                if (!GapFits(p.X, p.Z, story) || Bodies.BlockedByBody(world, a, p.X, p.Z)) continue;
                parent[next] = cell;
                queue.Enqueue(next);
            }
        }
        return null;
    }

    static CommuteAim AimOf(Action? action)
    {
        if (action?.Type == "ride") return action.Aim!;
        if (action?.Type == "go" && (action.Next!.Type == "board" || action.Next.Type == "arrive")) return action.Next.Aim!;
        return CommuteAim.Home();
    }

    static double WrapAngle(double delta)
    {
        var turn = delta;
        while (turn > Math.PI) turn -= Math.PI * 2;
        while (turn < -Math.PI) turn += Math.PI * 2;
        return turn;
    }

    /// <summary>Those standing about on a story, to be walked round. (On the lane only: the base sim keeps its recorded walks.)</summary>
    static List<Avoid>? Standing(World? world, Agent? agent, double story, Waypoint goal, List<Waypoint> run)
    {
        if (world == null || agent == null || run.Count < 3 || !Rhythm.On(world)) return null;
        // (Only those by the way: most ways have nobody standing near them.)
        double left = double.PositiveInfinity, right = double.NegativeInfinity, near = double.PositiveInfinity, far = double.NegativeInfinity;
        foreach (var point in run) (left, right, near, far) = (Math.Min(left, point.X), Math.Max(right, point.X), Math.Min(near, point.Z), Math.Max(far, point.Z));
        List<Avoid>? list = null;
        foreach (var other in world.Agents)
        {
            if (other.X < left - 2 || other.X > right + 2 || other.Z < near - 2 || other.Z > far + 2 || other.Id == agent.Id || StoryOf(other) != story || other.Life?.Abed == true || other.Action?.Type is "go" or "ride" || JsMath.Hypot(other.X - goal.X, other.Z - goal.Z) < 0.35) continue;
            (list ??= new()).Add(new Avoid(other.X, other.Z, Bodies.BodyClearance(agent.Appearance, other.Appearance) + 0.02));
        }
        return list;
    }

    /// <summary>Straight from a to b goes through somebody: nearer to them than there is room for, and than it starts out.</summary>
    static bool Through(IReadOnlyList<Avoid>? bodies, Waypoint a, Waypoint b)
    {
        if (bodies == null) return false;
        var (dx, dz) = (b.X - a.X, b.Z - a.Z);
        var length = dx * dx + dz * dz;
        foreach (var body in bodies)
        {
            var t = length < 1e-9 ? 0 : Math.Clamp(((body.X - a.X) * dx + (body.Z - a.Z) * dz) / length, 0, 1);
            var near = JsMath.Hypot(a.X + dx * t - body.X, a.Z + dz * t - body.Z);
            if (near < body.R && near < JsMath.Hypot(a.X - body.X, a.Z - body.Z) - 0.01) return true;
        }
        return false;
    }

    static List<Waypoint> SmoothWaypoints(World world, Agent agent, List<Waypoint> points, IReadOnlyList<Avoid>? round = null)
    {
        var output = new List<Waypoint>();
        var run = new List<Waypoint>();
        var story = points.Count > 0 ? points[0].Story : null;
        void Flush()
        {
            if (run.Count == 0) return;
            var bodies = (story ?? 0) == StoryOf(agent) ? round : null;
            bodies ??= Standing(world, agent, story ?? 0, points[^1], run);
            output.AddRange(SmoothRun(world, agent, run, story ?? 0, bodies));
            run = new List<Waypoint>();
        }
        foreach (var point in points)
        {
            if (run.Count > 0 && point.Story != story)
            {
                Flush();
                story = point.Story;
            }
            run.Add(point);
        }
        Flush();
        return output;
    }

    // (The way round somebody is a corner like any other, and was cut off like any other: straight through them, again each
    // time a new way was looked for. One stood an evening against a neighbour, with the whole lane free on the other side of a tree.)
    static List<Waypoint> SmoothRun(World world, Agent agent, List<Waypoint> points, double story, IReadOnlyList<Avoid>? bodies)
    {
        if (points.Count <= 2) return points;
        // How far each point is along the road on the way as it was found. Pulled straight, it may not go further along it.
        var road = story == 0 && Rhythm.On(world) ? new double[points.Count] : null;
        for (var k = 1; k < road?.Length; k++)
            road![k] = road[k - 1] + Road.OnFoot(points[k - 1].X, points[k - 1].Z, points[k].X, points[k].Z).Along;
        bool Strays(Waypoint from, Waypoint to, double along)
        {
            var step = Road.OnFoot(from.X, from.Z, to.X, to.Z);
            return step.Along > along + Road.Slant(step.Across);
        }
        var pulled = new List<Waypoint> { points[0] };
        var i = 0;
        while (i < points.Count - 1)
        {
            var j = points.Count - 1;
            while (j > i + 1 && (road != null && Strays(points[i], points[j], road[j] - road[i]) ||
                !SegmentClear(points[i].X, points[i].Z, points[j].X, points[j].Z, story, Grid.BODY_RADIUS) ||
                Through(bodies, points[i], points[j]) ||
                // (The way round a car that stands is not pulled straight again, through it.)
                CarBetween(world, agent, points[i].X, points[i].Z, points[j].X, points[j].Z, story))) j -= 1;
            pulled.Add(points[j]);
            i = j;
        }
        if (pulled.Count < 3) return pulled;
        var cut = new List<Waypoint> { pulled[0] };
        for (var k = 1; k < pulled.Count - 1; k += 1)
        {
            var prev = cut[^1];
            var corner = pulled[k];
            var next = pulled[k + 1];
            var inDx = corner.X - prev.X;
            var inDz = corner.Z - prev.Z;
            var outDx = next.X - corner.X;
            var outDz = next.Z - corner.Z;
            var inLen = JsMath.Hypot(inDx, inDz);
            var outLen = JsMath.Hypot(outDx, outDz);
            if (inLen < 1e-4 || outLen < 1e-4) continue;
            var dot = (inDx / inLen) * (outDx / outLen) + (inDz / inLen) * (outDz / outLen);
            if (dot > 0.985 && !(road != null && Strays(prev, next, Road.OnFoot(prev.X, prev.Z, corner.X, corner.Z).Along +
                    Road.OnFoot(corner.X, corner.Z, next.X, next.Z).Along)) && SegmentClear(prev.X, prev.Z, next.X, next.Z, story, Grid.BODY_RADIUS) &&
                !Through(bodies, prev, next)) continue;
            var placed = false;
            foreach (var reach in new[] { 0.62, 0.34, 0.18 })
            {
                var trim = Math.Min(reach, Math.Min(inLen * 0.42, outLen * 0.42));
                if (trim < 0.08) continue;
                var a = new Waypoint(corner.X - (inDx / inLen) * trim, corner.Z - (inDz / inLen) * trim, corner.Story);
                var b = new Waypoint(corner.X + (outDx / outLen) * trim, corner.Z + (outDz / outLen) * trim, corner.Story);
                if (Through(bodies, a, b)) continue;
                if (!SegmentClear(prev.X, prev.Z, a.X, a.Z, story, Grid.BODY_RADIUS)) continue;
                if (!SegmentClear(a.X, a.Z, b.X, b.Z, story, Grid.BODY_RADIUS)) continue;
                if (!SegmentClear(b.X, b.Z, next.X, next.Z, story, Grid.BODY_RADIUS)) continue;
                cut.Add(a);
                cut.Add(b);
                placed = true;
                break;
            }
            if (!placed) cut.Add(corner);
        }
        cut.Add(pulled[^1]);
        return cut;
    }

    /// <summary>Every standing spot already claimed: the walk under way, and each walk still waiting.</summary>
    static List<FloorPoint> StandingClaims(Agent agent)
    {
        var claims = new List<FloorPoint>();
        var posture = agent.Channels?.Posture;
        var action = posture?.Type == "go" ? posture : agent.Action?.Type == "go" ? agent.Action : null;
        if (action?.Type == "go" && action.Waypoints!.Count > 0)
        {
            var last = action.Waypoints[^1];
            claims.Add(new FloorPoint { X = last.X, Z = last.Z, Story = last.Story ?? agent.Story ?? 0 });
        }
        foreach (var item in agent.Queue ?? new List<QueuedUse>())
        {
            if (item.To != null) claims.Add(item.To);
        }
        return claims;
    }

    /// <summary>The spot is clear of walls and of everyone but people standing idle there, who can be asked to move.</summary>
    static bool OnlyIdleBodiesOn(World world, Agent agent, double x, double z, double story)
    {
        if (Grid.BodyBlocked(x, z, Grid.BODY_RADIUS, story)) return false;
        var any = false;
        foreach (var other in world.Agents)
        {
            if (other.Id == agent.Id || StoryOf(other) != story) continue;
            var need = Bodies.BodyClearance(agent.Appearance, other.Appearance);
            foreach (var aim in StandingClaims(other))
                if (aim.Story == story && JsMath.Hypot(aim.X - x, aim.Z - z) < need) return false;
            if (JsMath.Hypot(other.X - x, other.Z - z) >= need) continue;
            var posture = other.Channels?.Posture ?? (other.Action?.Type != "talk" ? other.Action : null);
            var idle = posture == null || (posture.Type == "go" && posture.Next!.Type == "idle" && (posture.Waypoints?.Count ?? 0) == 0);
            if (!idle || (other.Queue?.Count ?? 0) > 0 || Channels.LiveTalk(other) != null) return false;
            any = true;
        }
        return any;
    }

    /// <summary>True when a body, or a standing spot another body has claimed, already has this point.</summary>
    static bool SpotTaken(World world, Agent agent, double x, double z, double story)
    {
        if (Grid.BodyBlocked(x, z, Grid.BODY_RADIUS, story)) return true;
        foreach (var other in world.Agents)
        {
            if (other.Id == agent.Id || StoryOf(other) != story) continue;
            var need = Bodies.BodyClearance(agent.Appearance, other.Appearance);
            if (JsMath.Hypot(other.X - x, other.Z - z) < need) return true;
            foreach (var aim in StandingClaims(other))
            {
                if (aim.Story == story && JsMath.Hypot(aim.X - x, aim.Z - z) < need) return true;
            }
        }
        return false;
    }

    /// <summary>The clicked point when a body fits there and nobody else is bound for it; else the nearest clear point.</summary>
    public static FloorPoint? ClearSpot(World world, Agent agent, double x, double z, double story)
    {
        if (!SpotTaken(world, agent, x, z, story)) return new FloorPoint { X = x, Z = z, Story = story };
        for (var ring = 1; ring <= 18; ring += 1)
        {
            var radius = ring * 0.12;
            var count = 8 + ring * 2;
            for (var k = 0; k < count; k += 1)
            {
                var angle = ((double)k / count) * Math.PI * 2;
                var cx = x + JsTrig.Cos(angle) * radius;
                var cz = z + JsTrig.Sin(angle) * radius;
                if (!SpotTaken(world, agent, cx, cz, story)) return new FloorPoint { X = cx, Z = cz, Story = story };
            }
        }
        return null;
    }

    /// <summary>A stand for a use that nobody else is on or walking to.</summary>
    static Spot? StandAside(World world, Agent agent, double x, double z, double story, Spot? obj)
    {
        bool Faces(double px, double pz)
        {
            if (obj == null) return true;
            var o = obj.Value;
            var length = JsMath.Hypot(o.X - px, o.Z - pz);
            if (length < 0.2) return true;
            var stop = Math.Max(0, length - 0.4) / length;
            return SegmentClear(px, pz, px + (o.X - px) * stop, pz + (o.Z - pz) * stop, story, LINE_RADIUS);
        }
        if (!SpotTaken(world, agent, x, z, story)) return new Spot(x, z);
        for (var ring = 1; ring <= 8; ring += 1)
        {
            var radius = ring * 0.1;
            const int count = 10;
            for (var k = 0; k < count; k += 1)
            {
                var angle = ((double)k / count) * Math.PI * 2;
                var cx = x + JsTrig.Cos(angle) * radius;
                var cz = z + JsTrig.Sin(angle) * radius;
                if (SpotTaken(world, agent, cx, cz, story) || !Faces(cx, cz)) continue;
                return new Spot(cx, cz);
            }
        }
        return null;
    }

    /// <summary>Other people on this floor, except someone already standing on the point we must reach.</summary>
    static List<Avoid> BodiesToAvoid(World world, Agent agent, double story, double goalX, double goalZ)
    {
        var avoid = new List<Avoid>();
        foreach (var other in world.Agents)
        {
            if (other.Id == agent.Id || StoryOf(other) != story || other.Life?.Abed == true) continue;
            if (JsMath.Hypot(other.X - goalX, other.Z - goalZ) < 0.35) continue;
            avoid.Add(new Avoid(other.X, other.Z, Bodies.BodyClearance(agent.Appearance, other.Appearance) + 0.06));
        }
        AvoidCars(world, agent, story, goalX, goalZ, avoid);
        return avoid;
    }

    /// <summary>Grid route that prefers to go round other people, and falls back to the plain floor when it cannot.</summary>
    static List<PathPoint>? FloorPath(World world, Agent agent, double fromX, double fromZ, double x, double z, double story)
    {
        var avoid = BodiesToAvoid(world, agent, story, x, z);
        var preferred = avoid.Count > 0 ? Roomy(Grid.FindPath(fromX, fromZ, x, z, story, avoid, Rhythm.On(world)), story, Rhythm.On(world)) : null;
        if (preferred != null && preferred.Count > 0) return preferred;
        return Roomy(Grid.FindPath(fromX, fromZ, x, z, story, null, Rhythm.On(world)), story, Rhythm.On(world));
    }

    /// <summary>True when a street leg would walk through somebody who is not the person we are walking up to.</summary>
    static bool RouteCrowded(World world, Agent agent, List<PathPoint> points, double story)
    {
        var goal = points.Count > 0 ? points[^1] : null;
        var (fromX, fromZ) = (agent.X, agent.Z);
        foreach (var point in points)
        {
            if (CarBetween(world, agent, fromX, fromZ, point.X, point.Z, story)) return true;
            (fromX, fromZ) = (point.X, point.Z);
        }
        foreach (var other in world.Agents)
        {
            if (other.Id == agent.Id || StoryOf(other) != story) continue;
            var need = Bodies.BodyClearance(agent.Appearance, other.Appearance);
            if (goal != null && JsMath.Hypot(other.X - goal.X, other.Z - goal.Z) < need) continue;
            var ax = agent.X;
            var az = agent.Z;
            foreach (var point in points)
            {
                var length = JsMath.Hypot(point.X - ax, point.Z - az);
                var slices = Math.Max(1, Math.Ceiling(length / 0.25));
                for (var i = 1; i <= slices; i += 1)
                {
                    var t = i / slices;
                    var px = ax + (point.X - ax) * t;
                    var pz = az + (point.Z - az) * t;
                    if (JsMath.Hypot(px - other.X, pz - other.Z) < need) return true;
                }
                ax = point.X;
                az = point.Z;
            }
        }
        return false;
    }

    /// <summary>Where a body steps on or off a stair.</summary>
    internal static Spot StairEnd(StairPortal stair, Vec2 end, double story)
    {
        foreach (var k in new[] { 1, 0.95, 0.9, 0.85, 0.8, 0.75 })
        {
            var x = stair.Position.X + (end.X - stair.Position.X) * k;
            var z = stair.Position.Z + (end.Z - stair.Position.Z) * k;
            if (!Grid.BodyBlocked(x, z, Grid.BODY_RADIUS, story)) return new Spot(x, z);
        }
        return new Spot(end.X, end.Z);
    }

    /// <summary>Narrow enough to slip past a door jamb, wide enough to catch a table or a wall in the way.</summary>
    const double LINE_RADIUS = 0.12;
    /// <summary>A street-graph leg is walked only when this much of a body clears everything along it.</summary>
    const double STREET_RADIUS = 0.3;

    /// <summary>True when a straight walk from a to b stays off walls and furniture.</summary>
    internal static bool SegmentClear(double ax, double az, double bx, double bz, double story, double radius = LINE_RADIUS)
    {
        var length = JsMath.Hypot(bx - ax, bz - az);
        var slices = Math.Max(1, Math.Ceiling(length / 0.1));
        for (var i = 1; i < slices; i += 1)
        {
            var t = i / slices;
            if (Grid.BodyBlocked(ax + (bx - ax) * t, az + (bz - az) * t, radius, story)) return false;
        }
        return true;
    }

    const double ROOMY = 0.08;

    /// <summary>Slide each grid corner too near a jamb to the nearest spot with room for the body.</summary>
    static List<PathPoint>? Roomy(List<PathPoint>? path, double story, bool lived = false)
    {
        if (path == null) return path;
        PathPoint? Near(PathPoint point, double radius)
        {
            for (var ring = 1; ring <= 8; ring += 1)
            {
                var r = ring * 0.05;
                for (var k = 0; k < 16; k += 1)
                {
                    var angle = (k / 16.0) * Math.PI * 2;
                    var cx = point.X + JsTrig.Cos(angle) * r;
                    var cz = point.Z + JsTrig.Sin(angle) * r;
                    if (!Grid.BodyBlocked(cx, cz, radius, story)) return new PathPoint(cx, cz, point.Story);
                }
            }
            return null;
        }
        var result = new List<PathPoint>(path.Count);
        for (var i = 0; i < path.Count; i++)
        {
            var point = path[i];
            if (i == path.Count - 1 || !Grid.BodyBlocked(point.X, point.Z, Grid.BODY_RADIUS + ROOMY, story))
            {
                result.Add(point);
                continue;
            }
            result.Add(Near(point, Grid.BODY_RADIUS + ROOMY) ?? (Grid.BodyBlocked(point.X, point.Z, Grid.BODY_RADIUS, story) ? Near(point, Grid.BODY_RADIUS) : null)
                // (Behind a bed there may be room only to squeeze, and not at the grid's corner: aimed there, they stood trying.)
                ?? (lived && Grid.BodyBlocked(point.X, point.Z, Grid.PINCH_RADIUS, story) ? Near(point, Grid.PINCH_RADIUS) : null) ?? point);
        }
        return result;
    }

    /// <summary>The street graph's room route, only when it can be walked.</summary>
    static List<PathPoint>? StreetRoute(World world, Agent agent, double x, double z, string? spotId, double story)
    {
        var spots = StreetMap.RouteTo(new Spot(agent.X, agent.Z), new Spot(x, z), spotId);
        if (spots == null) return null;
        var route = spots.Select(item => new PathPoint(item.X, item.Z)).ToList();
        var last = route.Count > 0 ? route[^1] : null;
        if (last == null || JsMath.Hypot(last.X - x, last.Z - z) > 0.05) route.Add(new PathPoint(x, z));
        var ax = agent.X;
        var az = agent.Z;
        if (story == 0 && Rhythm.On(world))
        {
            // (The graph runs down the middle of the lane. Who would walk along there takes the pavement instead.)
            double along = 0, across = 0;
            foreach (var point in route)
            {
                var step = Road.OnFoot(ax, az, point.X, point.Z);
                (along, across, ax, az) = (along + step.Along, across + step.Across, point.X, point.Z);
            }
            if (along > Road.Slant(across)) return null;
            (ax, az) = (agent.X, agent.Z);
        }
        for (var i = 0; i < route.Count; i += 1)
        {
            var point = route[i];
            var final = i == route.Count - 1;
            if (!final && Grid.BodyBlocked(point.X, point.Z, Grid.BODY_RADIUS, story)) return null;
            if (!SegmentClear(ax, az, point.X, point.Z, story, STREET_RADIUS)) return null;
            ax = point.X;
            az = point.Z;
        }
        return route;
    }

    /// <summary>Where a body can stand to use a piece.</summary>
    public static Spot StandPoint(Agent agent, double x, double z, double story, Spot? obj)
    {
        if (!Grid.BodyBlocked(x, z, Grid.BODY_RADIUS, story)) return new Spot(x, z);
        var candidates = new List<(double X, double Z, double D)>();
        for (var ring = 1; ring <= 14; ring += 1)
        {
            var r = ring * 0.1;
            var count = 8 + ring * 4;
            for (var k = 0; k < count; k += 1)
            {
                var angle = ((double)k / count) * Math.PI * 2;
                var cx = x + JsTrig.Cos(angle) * r;
                var cz = z + JsTrig.Sin(angle) * r;
                if (Grid.BodyBlocked(cx, cz, Grid.BODY_RADIUS, story)) continue;
                candidates.Add((cx, cz, r));
            }
        }
        JsMath.StableSort(candidates, (a, b) => a.D - b.D);
        bool Reach((double X, double Z, double D) point) =>
            story != StoryOf(agent) || Grid.FindPath(agent.X, agent.Z, point.X, point.Z, story) != null;
        bool Facing((double X, double Z, double D) point)
        {
            if (obj == null) return true;
            var o = obj.Value;
            var length = JsMath.Hypot(o.X - point.X, o.Z - point.Z);
            var stop = Math.Max(0, length - 0.45) / Math.Max(length, 1e-6);
            return SegmentClear(point.X, point.Z, point.X + (o.X - point.X) * stop, point.Z + (o.Z - point.Z) * stop, story);
        }
        var tried = 0;
        foreach (var point in candidates)
        {
            if (!Facing(point)) continue;
            if (Reach(point)) return new Spot(point.X, point.Z);
            tried += 1;
            if (tried > 24) break;
        }
        tried = 0;
        foreach (var point in candidates)
        {
            if (Reach(point)) return new Spot(point.X, point.Z);
            tried += 1;
            if (tried > 24) break;
        }
        return new Spot(x, z);
    }

    /// <summary>Start the next queued use once the person is free.</summary>
    public static void PromoteQueue(World world, Agent agent, bool quiet = false)
    {
        var queue = agent.Queue ?? new List<QueuedUse>();
        void Tell(string text)
        {
            if (!quiet && agent.Role == "player") Notify(world, text);
        }
        while (queue.Count > 0)
        {
            var next = queue[0];
            if (next?.After != null && NeedOrder.Keeps(NeedOrder.Bound(world, agent))) return;
            if (next?.To != null)
            {
                if (Channels.EnsureChannels(agent).Posture != null) return;
                queue.RemoveAt(0);
                var spot = ClearSpot(world, agent, next.To.X, next.To.Z, next.To.Story);
                if (spot == null)
                {
                    Tell("Nowhere to stand there");
                    continue;
                }
                Go(world, agent, spot.X, spot.Z, Followup.Idle(string.IsNullOrEmpty(next.Label) ? SENT : next.Label), null, spot.Story);
                // A click inside one's own ceremony is the same timed trip as
                // “Go to it”, even when reaching the lawn takes a detour.
                if (agent.Action is { Type: "go", Next.Label: SENT } walk &&
                    WeddingReception.WeddingAt(world, agent, spot.X, spot.Z, spot.Story) is { } wedding)
                    walk.EventId = wedding.Id;
                if (agent.Action != null) return;
                Tell("Can't find a way there");
                continue;
            }
            var obj = next != null ? FindObject(world, next.ObjectId) : null;
            var holder = obj != null && ObjectActions.ReservedBy(world, obj.Id, agent.Id) ? ObjectActions.UsedBy(world, obj.Id, agent.Id) : null;
            var taken = holder != null || (obj != null && !string.IsNullOrEmpty(obj.OccupantId) && obj.OccupantId != agent.Id);
            if (taken) return;
            var blocked = next == null || obj == null || OutOfFood(obj, agent);
            if (blocked)
            {
                if (obj != null && OutOfFood(obj, agent)) Tell($"{obj.Label} is empty");
                queue.RemoveAt(0);
                continue;
            }
            var followup = new Followup
            {
                Type = "use",
                ObjectId = obj!.Id,
                Verb = next!.Verb,
                Clip = next.Clip,
                Hold = next.Hold,
                PantryId = next.PantryId,
                UntilRested = next.UntilRested,
                Label = next.Label,
                Tries = next.Tries,
            };
            var probe = new Action { Type = "use", ObjectId = obj.Id, Verb = next.Verb, Clip = next.Clip, Remaining = next.Hold, Stage = "hold" };
            var channels = Channels.EnsureChannels(agent);
            var channel = Channels.ChannelOf(probe);
            var blocking = Channels.BlocksOf(probe);
            var approach = ObjectActions.ApproachOf(world, obj, agent.Id, next.Clip);
            var here = CanLayerHere(agent, followup, approach.X, approach.Z, StoryOf(obj));
            // (Sleep takes the hands too. In a lived world it waits its turn on the list, or it would push out whatever comes before it.)
            if (blocking.Length > 0 && Rhythm.On(world) && (channels.Posture != null || channels.Hands != null)) return;
            if (blocking.Length == 0 && !here && channels.Posture != null) return;
            if (blocking.Length == 0 && (channels.Get(channel) != null || Channels.IsBlocked(channels, channel))) return;
            // (Off the list it is no longer known how long they waited: their turn is theirs until they are on the way.)
            Washroom.LetIn(agent, next.Since != null ? obj.Id : null);
            queue.RemoveAt(0);
            agent.Queue = queue;
            if (here)
            {
                StartFollowup(world, agent, followup, null);
                var hands = agent.Channels?.Hands;
                if (hands?.Type == "use" && hands.ObjectId == obj.Id) return;
                Tell($"Can't find a way to the {obj.Label.ToLowerInvariant()}");
                Consent.Later(world, agent, next);
                continue;
            }
            Go(world, agent, approach.X, approach.Z, followup, obj.Id, StoryOf(obj));
            Washroom.LetIn(agent, null);
            var posture = agent.Channels?.Posture;
            var started =
                (posture?.Type == "go" && posture.Next!.Type == "use" && posture.Next.ObjectId == obj.Id) ||
                Channels.RunningActivities(agent).Any(action => action.Type == "use" && action.ObjectId == obj.Id);
            if (started) return;
            Tell($"Can't find a way to the {obj.Label.ToLowerInvariant()}");
            Consent.Later(world, agent, next);
        }
        agent.Queue = queue;
    }

    /// <summary>The pieces on the person's list or under way now.</summary>
    static List<string> OnList(Agent agent)
    {
        var ids = (agent.Queue ?? new List<QueuedUse>()).Select(item => item.ObjectId).ToList();
        foreach (var action in Channels.ActivitiesOf(agent))
        {
            if (action.Type == "use" && action.Clip != "answer") ids.Add(action.ObjectId!);
            if (action.Type == "go" && action.Next!.Type == "use") ids.Add(action.Next.ObjectId!);
        }
        return ids;
    }

    /// <summary>True when this piece (or one used from the same spot) is already on the person's list.</summary>
    public static bool AlreadyListed(World world, Agent agent, string objectId)
    {
        var obj = FindObject(world, objectId);
        var ids = obj != null ? ObjectActions.SpotMates(world, obj).Select(item => item.Id).ToList() : new List<string> { objectId };
        return OnList(agent).Any(id => ids.Contains(id));
    }

    public static void DropQueued(Agent agent, int index)
    {
        agent.Queue = (agent.Queue ?? new List<QueuedUse>()).Where((_, at) => at != index).ToList();
    }

    /// <summary>The cafe counter serves only while the green is open.</summary>
    internal static bool CafeShut(World world, SimObject obj) =>
        obj.Id == "green-counter" && !Calendar.PlaceOpen("cinder-green", world.Clock.Day, world.Clock.Minute);

    /// <summary>The bakery counter serves only while its door is open.</summary>
    static bool CounterWorkplaceShut(World world, string workplaceId) =>
        Duties.DutyKind(workplaceId) == "counter" && !BlockLife.ShopOpen(workplaceId, world.Clock.Day, world.Clock.Minute);

    /// <summary>A closed counter does not serve. The person steps away.</summary>
    static void TurnFromCounter(World world, Agent agent, Action? replacing, double x, double z, string place)
    {
        Remember(world, agent, "The counter is closed", place: place, weight: 24, slant: -0.25);
        if (replacing != null) Commit(world, agent, replacing, null);
        Go(world, agent, x, z, Followup.Idle());
    }

    /// <summary>Append a use of this object. If the person is free, they set off at once.</summary>
    public static Outcome QueueUse(World world, Agent agent, string objectId, string actionId)
    {
        var obj = FindObject(world, objectId);
        if (obj == null) return Outcome.Fail("That is not here");
        var offer = ObjectActions.OffersFor(obj).FirstOrDefault(item => item.Id == actionId) ?? LiveOffers.Find(world, agent, obj, actionId);
        if (offer == null) return Outcome.Fail("Nothing to do there");
        // Cooking needs stock in the selected pantry even when food is already in hand.
        if (offer.Clip == "cook" && obj.Servings <= 0) return Outcome.Fail($"{obj.Label} is empty");
        var source = obj;
        obj = Kitchen.Station(world, agent, obj, offer);
        // (A lamp is switched by hand: they walk to it. At once only where it hangs from the ceiling or nobody can get to it, where somebody sits under it already,
        // and in the worlds replayed against the first sim.)
        var switches = offer.Light != null && Rhythm.On(world) && obj.Unreachable != true && !ObjectActions.Overhead(obj) &&
            (OnList(agent).Contains(obj.Id) || !AlreadyListed(world, agent, obj.Id) && !ObjectActions.PieceTaken(world, obj.Id, agent.Id));
        if (!switches && ObjectActions.ApplyOffer(obj, offer)) return Outcome.Done;
        if (obj.Unreachable == true) return Outcome.Fail($"Nowhere to stand at the {obj.Label.ToLowerInvariant()}");
        if (offer.Verb == "eat" && OutOfFood(obj, agent)) return Outcome.Fail($"{obj.Label} is empty");
        if (CafeShut(world, obj))
        {
            var atCounter = JsMath.Hypot(agent.X - obj.UseX, agent.Z - obj.UseZ) < 2.4;
            if (atCounter && !Autonomy.PlayingSelf(agent)) TurnFromCounter(world, agent, null, obj.UseX, obj.UseZ - 2, "cinder-green");
            else Remember(world, agent, "The counter is closed", place: "cinder-green", weight: 24, slant: -0.25);
            return Outcome.Fail("The counter is closed");
        }
        if (Club.WhyNot(world, agent, obj, offer.Label) is { } sorry) return Outcome.Fail(sorry);
        if (!Autonomy.PlayingSelf(agent) && AlreadyListed(world, agent, obj.Id)) return Outcome.Fail("Already on your list");
        // (The bathroom is somebody's, not the piece: it goes on their list and they wait outside. Whoever plans for themselves does something else.)
        var waits = !Autonomy.PlayingSelf(agent) && !ObjectActions.PieceTaken(world, obj.Id, agent.Id);
        if (!waits && ObjectActions.ReservedBy(world, obj.Id, agent.Id))
        {
            var holder = ObjectActions.UsedBy(world, obj.Id, agent.Id);
            return Outcome.Fail(holder != null ? $"{holder.Name.Split(' ')[0]} is using the {obj.Label.ToLowerInvariant()}" : "Someone is already using that");
        }
        if (Autonomy.PlayingSelf(agent))
        {
            var approach = ObjectActions.ApproachOf(world, obj, agent.Id, offer.Clip);
            var next = new Followup { Type = "use", ObjectId = obj.Id, Clip = offer.Clip, Verb = offer.Verb };
            if (OutOfFood(obj, agent) || PlanWalk(world, agent, approach.X, approach.Z, next, obj.Id, StoryOf(obj)) == null)
                return Outcome.Fail($"Can't find a way to the {obj.Label.ToLowerInvariant()}");
        }
        Autonomy.Ordered(world, agent);
        var order = ObjectActions.ToQueued(obj, offer);
        if (source != obj && source.Servings != null) order.PantryId = source.Id;
        agent.Queue = new List<QueuedUse>(agent.Queue ?? new List<QueuedUse>()) { order };
        if (agent.Role == "player" && Channels.LiveTalk(agent) != null) LeaveTalk(world, agent);
        PromoteQueue(world, agent, true);
        var started = Channels.ActivitiesOf(agent).Any(action =>
            (action.Type == "use" && action.ObjectId == obj.Id) ||
            (action.Type == "go" && action.Next!.Type == "use" && action.Next.ObjectId == obj.Id));
        var listed = (agent.Queue ?? new List<QueuedUse>()).Any(item => item.ObjectId == obj.Id);
        if (!started && !listed) return Outcome.Fail($"Can't find a way to the {obj.Label.ToLowerInvariant()}");
        if (agent.Role == "player") Guide.Do(world, "use");
        return Outcome.Done;
    }

    /// <summary>
    /// Put a use on the list without breaking off what they are at, whoever's idea that was (<see cref="QueueUse"/> stops what
    /// they chose themselves). <paramref name="after"/>: see <see cref="QueuedUse.After"/>.
    /// </summary>
    internal static Outcome ListUse(World world, Agent agent, string objectId, string actionId, string? after)
    {
        var obj = FindObject(world, objectId);
        if (obj == null || ObjectActions.OffersFor(obj).FirstOrDefault(item => item.Id == actionId) is not { } offer) return Outcome.Fail("Nothing to do there");
        if (AlreadyListed(world, agent, obj.Id)) return Outcome.Fail("Already on your list");
        var item = ObjectActions.ToQueued(obj, offer);
        item.After = after;
        agent.Queue = new List<QueuedUse>(agent.Queue ?? new List<QueuedUse>()) { item };
        if (agent.Role == "player") Guide.Do(world, "use");
        return Outcome.Done;
    }

    /// <summary>To a place to wait at, keeping what is on their list.</summary>
    internal static void WaitBeside(World world, Agent agent, double x, double z, double story, string label) => Go(world, agent, x, z, Followup.Idle(label), null, story);

    /// <summary>A shift ends where the person stands.</summary>
    static void EndShift(World world, Agent agent)
    {
        var channels = Channels.EnsureChannels(agent);
        var posture = channels.Posture;
        if (posture?.Type != "shift") return;
        Shift.KeepPart(world, agent, posture);
        channels.Posture = null;
        channels.Paused = channels.Paused.Where(item => item.Action != posture).ToList();
        Channels.Mirror(agent);
        Dress.Redress(world, agent);
    }

    /// <summary>
    /// What a walk is called that somebody was sent on: it is seen through, and not thought over on the way. It is said of the played person alone
    /// (<see cref="WalkOf"/>): beside anybody else's name it would say that somebody, or something, has sent them.
    /// </summary>
    public const string SENT = "Go here";

    /// <summary>
    /// What anybody may be told of a walk with nothing to do at the end of it. Of a resident it is the same for all that are not on their way to
    /// something with a name: a turn round the Green, a step aside, wherever a plan or a cell has them go.
    /// </summary>
    public static string? WalkOf(Agent agent, string? label) =>
        agent.Role == "player" ? string.IsNullOrEmpty(label) ? null : label : string.IsNullOrEmpty(label) || label is SENT or GREEN_WALK ? "Walking" : label;

    /// <summary>On a walk they were sent on.</summary>
    internal static bool Sent(Agent agent) => Channels.RunningActivities(agent).Exists((action) => action.Type == "go" && action.Next?.Label == SENT);

    /// <summary>Queue a walk to a point on the floor.</summary>
    public static Outcome QueueWalk(World world, Agent agent, double x, double z, double? story = null)
    {
        var floor = story ?? agent.Story ?? 0;
        var spot = ClearSpot(world, agent, x, z, floor);
        if (spot == null) return Outcome.Fail("Nowhere to stand there");
        if ((Autonomy.PlayingSelf(agent) || TouchPause.Active(agent)) &&
            PlanWalk(world, agent, spot.X, spot.Z, Followup.Idle(), null, floor) == null)
            return Outcome.Fail("Can't find a way there");
        if (agent.Role == "resident" && TouchPause.Active(agent)) StopAction(world, agent);
        Autonomy.Ordered(world, agent);
        if (agent.Role == "player" && Channels.LiveTalk(agent) != null) LeaveTalk(world, agent);
        agent.Queue = new List<QueuedUse>(agent.Queue ?? new List<QueuedUse>())
        {
            new QueuedUse { ObjectId = "", Verb = "sit", Clip = "sit", Label = SENT, Hold = 0, To = spot },
        };
        EndShift(world, agent);
        PromoteQueue(world, agent, true);
        var started = Channels.ActivitiesOf(agent).Any(action => action.Type == "go" && action.Next!.Type == "idle");
        var listed = (agent.Queue ?? new List<QueuedUse>()).Any(item => item.To != null);
        if (!started && !listed) return Outcome.Fail("Can't find a way there");
        return Outcome.Done;
    }
}

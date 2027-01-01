using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Js;
using Hearth.Core.Sim.Look;

namespace Hearth.Core.Sim;

/// <summary>
/// Everything that was somebody's in the minute they were killed, as the lane's lists had it. Nobody knows yet, so every list a player can read goes on
/// having it (<see cref="Believed"/>); it goes when they are found.
/// </summary>
public sealed class Left : JsObject
{
    public Agent Who { get; set; } = new();
    /// <summary>Their place among everybody, and in their household.</summary>
    public double At { get; set; }
    public double Seat { get; set; }
    public Economy.Employment? Job { get; set; }
    /// <summary>What they chose to do last, and why: a line on their card that no save has.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public string? Why { get; set; }
    [System.Text.Json.Serialization.JsonIgnore] public string? WhyWhat { get; set; }
    public List<Relationship> Relationships { get; set; } = new();
    public List<DirectedFeelings> Feelings { get; set; } = new();
    public List<KinLink> Kin { get; set; } = new();
    public List<PairBond> Bonds { get; set; } = new();
    public List<Promise> Promises { get; set; } = new();
    public List<LeftWant> Wants { get; set; } = new();
    public List<LeftEvent> Events { get; set; } = new();
}

/// <summary>What somebody else wished for with them.</summary>
public sealed class LeftWant : JsObject
{
    public string Of { get; set; } = "";
    public double At { get; set; }
    public Want Want { get; set; } = new();
}

/// <summary>Something they had asked others to, or were asked to.</summary>
public sealed class LeftEvent : JsObject
{
    public string Id { get; set; } = "";
    public string State { get; set; } = "";
    public double? Invited { get; set; }
}

/// <summary>
/// The lane as anybody takes it to be: with those in it who have been killed and not been found. What is read for a screen is read through this, so
/// that nothing on any screen changes in the minute somebody dies. The sim itself never does: for it they are gone.
/// </summary>
public static class Believed
{
    [ThreadStatic] static World? _now;

    /// <summary>What is theirs, before the lane lets go of it.</summary>
    internal static Left Of(World world, Agent agent)
    {
        var id = agent.Id;
        var left = new Left
        {
            Who = JsJson.CloneExact(agent), At = world.Agents.IndexOf(agent), Seat = Households.HouseholdById(world, agent.HouseholdId)?.MemberIds.IndexOf(id) ?? 0,
            Job = world.Economy?.Households.SelectMany((home) => home.Employments).FirstOrDefault((job) => job.CharacterId == id),
            Relationships = world.Relationships.Where((row) => row.A == id || row.B == id).ToList(),
            Feelings = world.Society?.Feelings.Where((row) => row.From == id || row.To == id).ToList() ?? new(),
            Kin = world.Society?.Kin.Where((row) => row.A == id || row.B == id).ToList() ?? new(),
            Bonds = world.Life?.Bonds.Where((row) => row.A == id || row.B == id).ToList() ?? new(),
            Promises = world.Life?.Promises.Where((row) => row.From == id || row.To == id).ToList() ?? new(),
        };
        // (Whoever is played when it happens: it is not them any more.)
        left.Who.Role = "resident";
        // (How they felt is worked out by the minute and never saved: kept here, and worked out once more after a load.)
        if (left.Who.Life is { } theirs && agent.Life is { } was) (theirs.Mood, theirs.Shown, theirs.Feeling) = (was.Mood, was.Shown, was.Feeling);
        if (agent.Life is { } last) (left.Why, left.WhyWhat) = (last.Why, last.WhyWhat);
        LookApply.SetLook(left.Who, left.Who.Look);
        foreach (var other in world.Agents)
            if (other.Id != id && other.Life is { } life)
                for (var n = 0; n < life.Wants.Count; n++) if (life.Wants[n].Target == id) left.Wants.Add(new LeftWant { Of = other.Id, At = n, Want = life.Wants[n] });
        var meetings = left.Bonds.Select((bond) => bond.MeetingId).OfType<string>().ToHashSet();
        foreach (var item in world.Town?.Events ?? new())
            if (item.State is "planned" or "on" && (item.HostId == id || item.Invited?.Contains(id) == true || meetings.Contains(item.Id)))
                left.Events.Add(new LeftEvent { Id = item.Id, State = item.State, Invited = item.Invited?.IndexOf(id) is >= 0 and var at ? at : null });
        return left;
    }

    /// <summary>Somebody who has been killed and not been found, as they were; null for anybody else.</summary>
    public static Agent? Unfound(World world, string? id) => id == null ? null : world.Life?.Crime?.Bodies.Find((body) => body.Who == id)?.Left?.Who;

    /// <summary>
    /// Read something as it is believed to be. What is put back is taken out again before anything else runs; nothing that <paramref name="read"/> adds to
    /// those lists stays.
    /// </summary>
    public static T In<T>(World world, Func<T> read)
    {
        if (ReferenceEquals(_now, world) || world.Life?.Crime?.Bodies is not { Count: > 0 } bodies || !bodies.Exists((body) => body.Left != null)) return read();
        var undo = new List<System.Action>();
        var before = _now;
        _now = world;
        try
        {
            var (agents, relationships, economy) = (world.Agents, world.Relationships, world.Economy);
            undo.Add(() => (world.Agents, world.Relationships, world.Economy) = (agents, relationships, economy));
            (world.Agents, world.Relationships) = (agents.ToList(), relationships.ToList());
            if (world.Society is { } society)
            {
                var (feelings, kin, index) = (society.Feelings, society.Kin, society.Index);
                undo.Add(() => (society.Feelings, society.Kin, society.Index) = (feelings, kin, index));
                (society.Feelings, society.Kin, society.Index) = (feelings.ToList(), kin.ToList(), null);
            }
            var life = world.Life!;
            var (bonds, promises) = (life.Bonds, life.Promises);
            undo.Add(() => (life.Bonds, life.Promises) = (bonds, promises));
            (life.Bonds, life.Promises) = (bonds.ToList(), promises.ToList());
            foreach (var body in bodies) if (body.Left is { } left) Back(world, left, undo);
            foreach (var body in bodies) if (body.Left?.Who is { Life: { Feeling: null } } who) Moods.Refresh(world, who);
            return read();
        }
        finally
        {
            for (var n = undo.Count - 1; n >= 0; n--) undo[n]();
            _now = before;
        }
    }

    static void Back(World world, Left left, List<System.Action> undo)
    {
        static int At(double at, int count) => (int)Math.Clamp(at, 0, count);
        var id = left.Who.Id;
        if (world.Agents.Exists((agent) => agent.Id == id)) return;
        world.Agents.Insert(At(left.At, world.Agents.Count), left.Who);
        if (left.Who.Life is { } life) (life.Why, life.WhyWhat) = (left.Why ?? "", left.WhyWhat ?? "");
        if (Households.HouseholdById(world, left.Who.HouseholdId) is { } home && !home.MemberIds.Contains(id))
        {
            var members = home.MemberIds;
            undo.Add(() => home.MemberIds = members);
            home.MemberIds = members.ToList();
            home.MemberIds.Insert(At(left.Seat, members.Count), id);
        }
        if (world.Economy != null)
            world.Economy = world.Economy with
            {
                Households = world.Economy.Households.Select((item) => item.Id != left.Who.HouseholdId ? item : item with
                {
                    MemberIds = item.MemberIds.Contains(id) ? item.MemberIds : item.MemberIds.Append(id).ToList(),
                    Employments = left.Job == null ? item.Employments : item.Employments.Append(left.Job).ToList(),
                }).ToList(),
            };
        // (Only between them and whoever is still there: somebody else may have gone since.)
        var here = world.Agents.Select((agent) => agent.Id).ToHashSet();
        world.Relationships.AddRange(left.Relationships.Where((row) => here.Contains(row.A) && here.Contains(row.B)));
        world.Society?.Feelings.AddRange(left.Feelings.Where((row) => here.Contains(row.From) && here.Contains(row.To)));
        world.Society?.Kin.AddRange(left.Kin.Where((row) => here.Contains(row.A) && here.Contains(row.B)));
        world.Life!.Bonds.AddRange(left.Bonds.Where((row) => here.Contains(row.A) && here.Contains(row.B)));
        world.Life.Promises.AddRange(left.Promises.Where((row) => here.Contains(row.From) && here.Contains(row.To)));
        foreach (var of in left.Wants.GroupBy((row) => row.Of))
        {
            if (world.Agents.Find((agent) => agent.Id == of.Key)?.Life is not { } other) continue;
            var wants = other.Wants;
            undo.Add(() => other.Wants = wants);
            other.Wants = wants.ToList();
            foreach (var row in of) if (!other.Wants.Exists((want) => want.Id == row.Want.Id)) other.Wants.Insert(At(row.At, other.Wants.Count), row.Want);
        }
        foreach (var row in left.Events)
        {
            // (Until its hour has come and gone: then it has not taken place, and that is so.)
            if (world.Town?.Events.Find((one) => one.Id == row.Id) is not { } item || item.Day * 1440 + item.Start <= Life.Now(world)) continue;
            var (state, invited) = (item.State, item.Invited);
            undo.Add(() => (item.State, item.Invited) = (state, invited));
            if (state == "off") item.State = row.State;
            if (row.Invited is not { } seat || invited == null || invited.Contains(id)) continue;
            item.Invited = invited.ToList();
            item.Invited.Insert(At(seat, invited.Count), id);
        }
    }

    // ---- not seen since

    /// <summary>Hours after which somebody has "not been seen", whoever it is and for whatever reason.</summary>
    public const double UNSEEN = 6 * 60;

    /// <summary>
    /// Every ten minutes, while dark stories are on: whom those of the played house have before their eyes. Of whoever was killed it goes on saying when
    /// that was, as of somebody who is only out.
    /// </summary>
    internal static void Look(World world, CrimeState state, double now)
    {
        if (Math.Floor(now) % 10 != 0) return;
        if (Crime.DarkOf(world) == "off" || world.Agents.Find((agent) => agent.Role == "player") is not { } me)
        {
            if (state.LastSeen.Count > 0) state.LastSeen = new();
            state.SeenBy = null;
            return;
        }
        // (Another house is played: what this one has seen nobody has written down.)
        if (state.SeenBy != me.HouseholdId) (state.SeenBy, state.LastSeen) = (me.HouseholdId, new());
        var eyes = world.Agents.Where((agent) => agent.HouseholdId == me.HouseholdId).ToList();
        foreach (var other in world.Agents)
        {
            var place = Trail.PlaceOf(other);
            if (eyes.Exists((eye) => eye.Id != other.Id && (place != "cinder-street" && Trail.PlaceOf(eye) == place || Sight.Sees(eye, other, Sight.RANGE)))) state.LastSeen[other.Id] = now;
        }
        foreach (var (id, _) in state.LastSeen.ToList()) if (!world.Agents.Exists((agent) => agent.Id == id) && !state.Bodies.Exists((body) => body.Who == id)) state.LastSeen.Remove(id);
    }

    /// <summary>When somebody of the played house last saw them, if that was long ago; null: lately, or nobody has kept count.</summary>
    public static double? NotSeenSince(World world, string id) =>
        world.Life?.Crime is { } state && state.LastSeen.TryGetValue(id, out var at) && Life.Now(world) - at >= UNSEEN ? at : null;
}

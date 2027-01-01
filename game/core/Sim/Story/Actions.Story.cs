using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Js;

namespace Hearth.Core.Sim;

// What an errand of a story has people do (Story/Errands): walk there, talk, and lay hands on a thing.
public static partial class Actions
{
    /// <summary>Off to a place, leaving what they were at.</summary>
    internal static void SendAbout(World world, Agent agent, double x, double z, double story, string label)
    {
        if (Channels.RunningActivities(agent).Count > 0) CancelAction(world, agent);
        if (SocialModel.GroupOf(world, agent.Id) != null) LeaveTalk(world, agent);
        Go(world, agent, x, z, Followup.Idle(label), null, story);
        // (Left to themselves, they are still that: they eat, and keep their promises, on the way.)
        if (agent.Role == "player" && agent.Life != null && Autonomy.Acts(agent)) agent.Life.SelfDirected = true;
    }

    /// <summary>These people fall to talking where they are.</summary>
    internal static void TalkTogether(World world, List<Agent> people, string tone, double minutes)
    {
        foreach (var agent in people)
        {
            if (SocialModel.GroupOf(world, agent.Id) != null) LeaveTalk(world, agent);
            if (Channels.RunningActivities(agent).Any((action) => action.Type is "use" or "go" or "linger") && SocialModel.PostureOf(agent) != "sleep") CancelAction(world, agent);
        }
        SocialModel.FormGroup(world, people.Select((agent) => agent.Id).ToList(), "stand", tone, people[0].Id, people[^1].Id, minutes);
        foreach (var agent in people)
        {
            if (SocialModel.PostureOf(agent) == "sleep") continue;
            var to = people.First((other) => other != agent);
            Take(agent, new Action { Type = "talk", PartnerId = to.Id, Remaining = minutes });
            agent.Yaw = JsTrig.Atan2(to.X - agent.X, to.Z - agent.Z);
        }
    }

    /// <summary>Hands on a piece for a while, whosever it is.</summary>
    internal static void WorkAt(World world, Agent agent, string objectId, double minutes, string label)
    {
        if (FindObject(world, objectId) is not { } piece || ObjectActions.ReservedBy(world, objectId, agent.Id)) return;
        if (Channels.RunningActivities(agent).Count > 0) CancelAction(world, agent);
        piece.OccupantId = agent.Id;
        Take(agent, new Action { Type = "use", ObjectId = objectId, Verb = "work", Clip = ObjectActions.FixtureOf(piece) is "sink" or "counter" ? "rinse" : ObjectActions.FixtureOf(piece) is "desk" ? "work" : "tidy", Remaining = minutes + 5, Stage = "enter", StageTime = 0, Label = label });
        agent.Yaw = JsTrig.Atan2(piece.X - agent.X, piece.Z - agent.Z);
    }

    /// <summary>Leave work for the day, by their own choice, and be counted as off it.</summary>
    internal static void WalkOut(World world, Agent agent)
    {
        if (agent.Life != null) agent.Life.OffDay = Math.Floor(world.Clock.Day);
        if (Channels.RunningActivities(agent).Any((action) => action.Type is "shift" or "ride" || action.Next?.Type is "shift" or "board")) CancelAction(world, agent);
    }
}

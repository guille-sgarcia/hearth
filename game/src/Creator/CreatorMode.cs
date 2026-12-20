using System;
using System.Linq;
using Godot;
using Hearth.Core.Creator;
using Hearth.Hud;
using Hearth.Play;

namespace Hearth.Creator;

/// <summary>
/// mode.ts: the HUD's "makeOver" opens the creator for the controlled person's household. While it
/// is open the sim's pace is held, the HUD and the town's 3D are switched off. Done commits the
/// members through <see cref="CreatorDraft.CommitMembers"/> on the sim thread (atomic: a failure
/// changes nothing and keeps the creator open); PeopleView then rebuilds the figures whose
/// appearance changed. Cancel leaves the world untouched.
/// </summary>
public static class CreatorMode
{
    const int AskMs = 4000;
    static CreatorLayer? open;

    public static bool IsOpen => open != null;

    public static void Open(Node parent, PlaySession session, GameHud? hud)
    {
        if (open != null) return;
        if (session.Controlled is not { } controlled || controlled.HouseholdId == "")
        {
            session.Say("Choose someone from a household first");
            return;
        }
        var householdId = controlled.HouseholdId;
        var sim = session.Sim;
        System.Collections.Generic.List<Member> members;
        System.Collections.Generic.List<Hearth.Core.Sim.StoryPerson> neighbours;
        string? slotLooks;
        try
        {
            var ask = sim.Ask((world) => (CreatorDraft.MembersOf(world, householdId), CreatorDraft.NeighboursOf(world, householdId), world.Looks));
            if (!ask.Wait(AskMs)) throw new TimeoutException("the sim did not answer");
            (members, neighbours, slotLooks) = ask.Result;
        }
        catch (Exception e)
        {
            GD.PushError($"creator: could not read the household: {e.GetBaseException().Message}");
            session.Say("The household could not be opened right now");
            return;
        }
        if (members.Count == 0) return;
        int focus = Math.Max(0, members.FindIndex((m) => m.AgentId == session.ControlledId));

        var pace = sim.Pace;
        sim.Pace = 0;
        var viewport = parent.GetViewport();
        var had3D = viewport.Disable3D;
        viewport.Disable3D = true;
        if (hud != null)
        {
            hud.Visible = false;
            hud.ProcessMode = Node.ProcessModeEnum.Disabled;
        }

        bool Commit(System.Collections.Generic.List<Member> done)
        {
            var ask = sim.Ask((world) =>
            {
                CreatorDraft.CommitMembers(world, householdId, done);
                return true;
            });
            try
            {
                return ask.Wait(AskMs) && ask.Result;
            }
            catch (AggregateException e)
            {
                GD.PushError($"creator: Done failed: {e.GetBaseException().Message}");
                return false;
            }
        }

        // Saved looks live in the save slot as well as user://looks.json.
        var store = new Hearth.Core.Sim.Look.SlotLibraryStore(new FileLibraryStore(), slotLooks, (text) => sim.Ask((world) => { world.Looks = text; return true; }));
        open = CreatorLayer.Open(parent, members, focus, Commit, store, neighbours: neighbours);
        open.Closed += (_) =>
        {
            open = null;
            sim.Pace = pace;
            viewport.Disable3D = had3D;
            if (hud != null)
            {
                hud.ProcessMode = Node.ProcessModeEnum.Inherit;
                hud.Visible = true;
            }
        };
    }
}

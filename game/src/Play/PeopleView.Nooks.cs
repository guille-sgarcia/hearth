using System;
using Godot;
using Hearth.Anim;
using Hearth.Core.Sim;
using Hearth.People;
using Hearth.View;

namespace Hearth.Play;

/// <summary>
/// A place to be at a happening, where the sim only has people standing about: on a blanket at a picnic, on their knees at a
/// planting bed (<see cref="HappeningProps.Places"/>). The view walks them the few steps there, down, up and back to where the
/// sim has them; nothing of it is the sim's. Also the hand that goes to a lamp.
/// </summary>
public partial class PeopleView
{
    /// <summary>Someone's place on the Green, and how far on they are with it.</summary>
    sealed class Nook
    {
        /// <summary>The top of the earth in a planting bed (metres).</summary>
        public const float Soil = 0.24f;
        public required string Event;
        public required int Index;
        /// <summary>The kind of happening it is at ("": a bench at work).</summary>
        public string Kind = "";
        public required Act Act;
        public required Vector2 To;
        public required float Yaw;
        public Vector2 At;
        public float Heading;
        /// <summary>Seconds since they came to it, and since they began to get up (less than nothing: not yet).</summary>
        public float There = -1, Up = -1;
        /// <summary>On their feet again and on the way back.</summary>
        public bool Back;
        public bool Settled => There > 0.35f && !Back;
        public string Down => Act.Moves[0].Clip;
        /// <summary>The height worked at.</summary>
        public float Top = Soil;
        /// <summary>Stood at, as a bench at work is: nothing to get down on or up from.</summary>
        public bool Bench;
    }

    sealed partial class Rig
    {
        public Nook? Nook;
        /// <summary>The use whose lamp has been reached for.</summary>
        public string Reached = "";
    }

    /// <summary>How fast they go to their place, and how much quicker than that back after whoever the sim has walked on (m/s).</summary>
    const float Strolls = 1.05f, Catches = 2.3f;

    void Settle(Rig rig, in AgentSnapshot agent, SimSnapshot snap)
    {
        if (rig.Person is not { Visible: true } person) { rig.Nook = null; return; }
        var sim = new Vector2((float)agent.X, (float)agent.Z);
        bool wanted = agent.LingerAt is "picnic" or "planting" && agent.LifeStage is not ("infant" or "toddler") && !Posted.ContainsKey(agent.Id) && person.Puppet.Touch == null;
        bool works = agent.Action == "shift" && !agent.Speaking && !Posted.ContainsKey(agent.Id) && person.Puppet.Touch == null;
        if (rig.Nook == null && works)
        {
            if (person.Motion.Speed > 0.15f || FreeBench(rig, sim) is not { } bench) return;
            bench.Heading = person.Rotation.Y;
            rig.Nook = bench;
        }
        wanted = rig.Nook switch { { Bench: true } => works, { } had => wanted && had.Kind == agent.LingerAt, null => wanted };
        if (rig.Nook is not { } nook)
        {
            if (!wanted || person.Motion.Speed > 0.15f || FreePlace(agent.LingerAt!, sim, snap) is not { } free) return;
            rig.Nook = nook = new Nook { Event = free.Event, Index = free.Index, Kind = agent.LingerAt!, To = free.At, Yaw = free.Yaw, At = sim, Heading = person.Rotation.Y, Act = Acts.ById(agent.LingerAt == "picnic" ? "picnic, seated" : "planting, kneeling") };
        }
        float dt = (float)_dt;
        if (dt <= 0) return;
        // (Taken somewhere else altogether.)
        if (nook.At.DistanceTo(sim) > 9) { Leave(rig, person); return; }
        if (!wanted && !nook.Back)
        {
            if (nook.There < 0.35f || nook.Bench) nook.Back = true;
            else if (nook.Up < 0) nook.Up = 0;
        }
        var move = ActClips.For(nook.Down);
        if (nook.Back)
        {
            person.Puppet.Carried = false; person.Anim.Acts.Led = null;
            var to = sim - nook.At;
            if (to.Length() > 0.05f) nook.Heading = MathF.Atan2(to.X, to.Y);
            nook.At = nook.At.MoveToward(sim, Catches * dt);
            if (nook.At.DistanceTo(sim) < 0.04f) rig.Nook = null;
            return;
        }
        if (nook.There < 0)
        {
            var to = nook.To - nook.At;
            if (to.Length() > 0.05f) nook.Heading = MathF.Atan2(to.X, to.Y);
            nook.At = nook.At.MoveToward(nook.To, Strolls * dt);
            if (nook.At == nook.To) nook.There = 0;
            return;
        }
        nook.Heading = nook.Yaw;
        nook.There += dt;
        if (!nook.Settled || nook.Bench) return;
        person.Puppet.Carried = true;
        if (nook.Up >= 0)
        {
            nook.Up += dt * 1.15f;
            float left = 1 - nook.Up / move.Seconds;
            person.Anim.Acts.Led = (nook.Down, MathF.Max(0, left));
            if (left <= 0) nook.Back = true;
            return;
        }
        float down = (nook.There - 0.35f) / move.Seconds, since = nook.There - 0.35f - move.Seconds + nook.Index * 3.1f;
        // (Now the one thing and now the other, each of them at a time of their own.)
        person.Anim.Acts.Led = down < 1 ? (nook.Down, down) : (nook.Act.Moves[since % 19 < 11 ? 1 : 2].Clip, -1);
    }

    static void Leave(Rig rig, Person person)
    {
        rig.Nook = null;
        person.Puppet.Carried = false;
        person.Anim.Acts.Led = null;
    }

    /// <summary>The nearest place nobody has, within a few steps.</summary>
    (string Event, int Index, Vector2 At, float Yaw)? FreePlace(string kind, Vector2 from, SimSnapshot snap)
    {
        (string, int, Vector2, float)? best = null;
        float near = 4.5f;
        foreach (var item in snap.Town.Events)
        {
            if (item.Kind != kind || item.State != "on") continue;
            var places = HappeningProps.Places(new(item.Id, item.Kind, (float)item.X, (float)item.Z, (float)item.Radius, item.Covered));
            for (int i = 0; i < places.Length; i++)
            {
                var at = places[i].At;
                float far = at.DistanceTo(from);
                if (far >= near) continue;
                bool taken = false;
                foreach (var other in _rigs.Values) if (other.Nook is { Back: false } had && had.Event == item.Id && had.Index == i) { taken = true; break; }
                if (!taken) (near, best) = (far, (item.Id, i, at, places[i].Yaw));
            }
        }
        return best;
    }

    static void InNook(Rig rig, ref Placement place)
    {
        if (rig.Nook is not { } nook) return;
        place = new Placement { X = nook.At.X, Z = nook.At.Y, Yaw = nook.Heading, Kind = PoseKind.Idle, Talking = false };
    }

    /// <summary>On the way to a lamp's switch the hand goes out to it, so that it is there as the light comes on.</summary>
    void Reach(Rig rig, in AgentSnapshot agent)
    {
        if (agent.Action != "use" || agent.Clip != "work" || agent.ObjectId is not { } id || !_objects.TryGetValue(id, out var piece) || piece.Fixture != "lamp") { rig.Reached = ""; return; }
        if (rig.Person?.Figure is not { } figure || rig.Reached == id || agent.Stage != "enter" || Beds?.Drawn(id) is not { } node) return;
        var clip = ActClips.For("switch lamp");
        if (ObjectActions.ENTER_SECONDS["work"] - agent.StageTime > clip.Seconds * 0.52f) return;
        rig.Reached = id;
        Godot.Aabb? box = null;
        Bounds(node, Transform3D.Identity, ref box);
        if (box is not { } b) return;
        float low = b.Position.Y - rig.Floor, top = low + b.Size.Y;
        // (One in the ceiling is out of reach: a snap of the fingers.)
        if (low > 1.75f) { rig.Person.Anim.Gesture(ActClips.For("snap fingers")); return; }
        figure.Posing.Top = Math.Clamp(top - MathF.Min(0.36f, b.Size.Y * 0.4f), 0.5f, 1.55f);
        rig.Person.Anim.Gesture(clip);
    }
}

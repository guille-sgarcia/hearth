using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Hearth.Core.Sim;
using Hearth.People;

namespace Hearth.Play;

/// <summary>
/// Everything there is to do in a house, done once after another by one person and looked at in every frame (no pictures):
/// <code>
/// every WHO [from= to=]                           each thing offered by the pieces of their home, a few seconds of it, then left alone a while; from= and to=: only those of the list
/// </code>
/// It fails where a body sinks through the seat or the bed it gets up from or sits down on, or through the bottom of a bath, or where somebody walks or stands turned away from
/// where they go: a turn on the spot left half done, a seat forgotten while the body still sits.
/// </summary>
public partial class PlayScript
{
    /// <summary>The hips are never lower than this over the floor but for what is done on it or in a tub (metres).</summary>
    const float LowestSeat = 0.30f;

    /// <summary>What is held once everything that can go has gone.</summary>
    static string Held()
    {
        for (var i = 0; i < 2; i++) { GC.Collect(); GC.WaitForPendingFinalizers(); }
        var probe = new MemoryProbe();
        var line = probe.Line();
        probe.Free();
        return line;
    }

    async Task<string?> Every(string who, int from, int to)
    {
        var all = await _session.Sim.Ask((world) =>
        {
            var list = new List<(string Piece, string Offer, string Clip, string Fixture)>();
            if (Named(world, who) is not { } one) return list;
            foreach (var piece in world.Objects.Where((o) => o.ChunkId == one.HomeChunkId && o.Unreachable != true).OrderBy((o) => o.Id, StringComparer.Ordinal))
                foreach (var offer in ObjectActions.OffersFor(piece))
                    if (ObjectActions.FixtureOf(piece) is { } fixture && !list.Exists((l) => l.Fixture == fixture && l.Offer == offer.Id)) list.Add((piece.Id, offer.Id, offer.Clip, fixture));
            return list;
        });
        if (all.Count == 0) return "nobody of that name, or nothing to do there";
        var faults = new List<string>();
        // (Bodies and sim at one speed, however slow the frames.)
        _filming = true;
        int done = 0;
        foreach (var (piece, offer, clip, fixture) in all.Skip(from).Take(Math.Max(0, to - from)))
        {
            var id = "";
            // (What is washed away is seen through to its end: getting out, drying and dressing belong to it.)
            double enough = clip is "bathe" or "soak" ? 40 : 14, longest = enough + (clip == "cook" ? 70 : 32);
            var refused = await _session.Sim.Ask<string?>((world) =>
            {
                var one = Named(world, who)!;
                id = one.Id;
                // (Nobody else at home: none comes back to sit where this one is to.)
                _alone ??= new[] { one.Id };
                Send(world);
                // (Fit for anything: neither too tired, too hungry nor short of something to eat.)
                (one.Needs.Energy, one.Needs.Hunger) = (70, 60);
                if (one.Action != null) Actions.CancelAction(world, one);
                var asked = Actions.QueueUse(world, one, piece, offer);
                return asked.Ok ? null : asked.Reason;
            });
            if (refused != null) { GD.Print($"Every: {fixture} {offer}: left out, {refused}"); continue; }
            var name = $"{fixture} {offer}";
            bool used = false, ended = false;
            double since = 0, after = 0, whole = 0;
            // (Done lying, in a tub or down on the floor: how low they are at it, and how low as they get up from it.)
            bool down = clip is "sleep" or "nap" or "soak" or "exercise", bed = clip is "sleep" or "nap";
            float low = 9, lowAt = 0, back = 0, most = 0, lay = 9, rose = 9, roseAt = 0;
            Vector3? was = null;
            while (whole < longest && after < 5)
            {
                await Frames(1);
                float dt = (float)GetProcessDeltaTime();
                whole += dt;
                if (_people.Of(id) is not { Visible: true } body || _session.Agent(id) is not { } now) continue;
                // (A meal or the dishes may be done at another piece of the kitchen: Kitchen.Station.)
                bool at = now.Action == "use" && (now.ObjectId == piece || now.Clip == clip);
                used |= at;
                if (at && (since += dt) > enough && !ended) { ended = true; await _session.Sim.Ask<string?>((world) => { Actions.CancelAction(world, Named(world, who)!); return null; }); }
                if (used && !at) after += dt;
                // The hips over the floor.
                float hips = (body.Puppet.Skeleton * body.Puppet.Posing.Frames()[Bone.Hips].Origin).Y - body.Position.Y;
                if (down)
                {
                    bool rising = used && (ended || !at || now.Stage == "exit" || body.Anim.Acts.Move is "bath rise" or "bath out");
                    if (at && !rising) lay = MathF.Min(lay, hips);
                    else if (rising && now.LingerAt == null && hips < rose) (rose, roseAt) = (hips, (float)whole);
                }
                else if (!(now.Action == "use" && now.Clip is "sleep" or "nap" or "soak" or "exercise") && body.Kind != PoseKind.Sleep && now.LingerAt == null && hips < low) (low, lowAt) = (hips, (float)whole);
                // The way they face against the way they go.
                if (was is { } before && dt > 0 && body.Position - before is var step && new Vector2(step.X, step.Z) is var go && go.Length() / dt is > 0.5f and < 4 && now.Action is not "use")
                {
                    float off = MathF.Abs(Mathf.AngleDifference(body.Rotation.Y, MathF.Atan2(go.X, go.Y)));
                    back = off > 1.9f ? back + dt : 0;
                    most = MathF.Max(most, back);
                }
                was = body.Position;
            }
            done += used ? 1 : 0;
            if (!used) { GD.Print($"Every: {name}: never begun, they are at {_session.Agent(id)?.Action ?? "nothing"} {_session.Agent(id)?.ObjectId}"); continue; }
            GD.Print($"Every: {name}: {(down ? $"hips {lay:0.00} m at it, {rose:0.00} m getting up at {roseAt:0.0} s" : $"hips {low:0.00} m at {lowAt:0.0} s")}, backwards {most:0.00} s, turned {_people.Askew(id):0.00}; {Held()}");
            if (down && rose > 8) faults.Add($"{name}: never seen getting up");
            else if (down && rose < (bed ? LowestSeat : lay - 0.05f)) faults.Add($"{name}: hips {rose:0.00} m over the floor getting up at {roseAt:0.0} s, {lay:0.00} m before");
            if (!down && low > 8) faults.Add($"{name}: their height was never looked at");
            if (low < LowestSeat) faults.Add($"{name}: hips {low:0.00} m over the floor at {lowAt:0.0} s");
            if (most > 0.45f) faults.Add($"{name}: walked back to front for {most:0.0} s");
            if (_people.Askew(id) > 0.02f) faults.Add($"{name}: left turned by a turn on the spot never finished");
        }
        _filming = false;
        GD.Print($"Every: {done} of {all.Count} things done by {who}{(faults.Count == 0 ? ", nothing wrong" : "")}");
        return faults.Count == 0 ? done == 0 ? "nothing was done" : null : string.Join("; ", faults);
    }
}

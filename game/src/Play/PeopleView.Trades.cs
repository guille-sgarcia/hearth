using System;
using System.Collections.Generic;
using Godot;
using Hearth.Anim;
using Hearth.Core.Sim;
using Hearth.People;

namespace Hearth.Play;

/// <summary>
/// At work the sim has people in the middle of the room; the view walks them to the bench of their trade and back
/// (<see cref="Nook"/>). And what a piece gives while hands are at it: the tap, the water out of a can, steam and smoke.
/// </summary>
public partial class PeopleView
{
    /// <summary>Where each trade stands: world x and z, the way they face (radians), the height worked at, and which way a second one stands beside.</summary>
    static readonly Dictionary<string, (Vector2 At, float Yaw, float Top, Vector2 Beside)> Benches = new()
    {
        // (From the drawn rooms: the ledger's desk, the dough table, the wheel, a vat, the fruit, the potter's board, the counter, the press's bed.)
        ["harbor"] = (new(51.90f, 6.05f), -MathF.PI / 2, 0.78f, new(0, 0.62f)),
        ["bakery"] = (new(59.85f, 5.76f), MathF.PI, 0.78f, new(-0.72f, 0)),
        ["ferry"] = (new(70.00f, 6.73f), 0, 1.25f, default),
        ["dye-works"] = (new(76.40f, 5.80f), 0, 0.78f, new(4.0f, 0)),
        ["orchard-rows"] = (new(86.45f, 6.74f), 0, 0.80f, new(0.85f, 0)),
        ["kiln-market"] = (new(94.75f, 6.64f), 0, 0.90f, new(0.72f, 0)),
        ["ellison-stall"] = (new(102.06f, 6.05f), -MathF.PI / 2, 0.92f, new(0, 0.75f)),
        ["press"] = (new(112.00f, 6.56f), 0, 0.91f, default),
        ["clinic"] = (new(118.95f, 5.74f), 0, 0.90f, new(0.72f, 0)),
        ["reading-room"] = (new(127.60f, 5.60f), MathF.PI, 0.76f, default),
    };

    /// <summary>The bench of the workplace they stand in, if a place at it is free.</summary>
    Nook? FreeBench(Rig rig, Vector2 from)
    {
        foreach (var site in Workplaces.WORK_SITES)
        {
            if (from.X < site.MinX || from.X > site.MaxX || from.Y < site.MinZ || from.Y > site.MaxZ) continue;
            if (!Benches.TryGetValue(site.Id, out var bench) || Acts.ForTrade(site.Id) is not { } act) return null;
            for (int i = 0; i < (bench.Beside == default ? 1 : 2); i++)
            {
                bool taken = false;
                foreach (var other in _rigs.Values) if (other != rig && other.Nook is { Back: false } had && had.Event == site.Id && had.Index == i) { taken = true; break; }
                if (!taken) return new Nook { Event = site.Id, Index = i, To = bench.At + bench.Beside * i, Yaw = bench.Yaw, At = from, Act = act, Top = bench.Top, Bench = true };
            }
            return null;
        }
        return null;
    }

    /// <summary>The taps found so far, by piece: where the water leaves and lands (null: none), and where the piece stood then.</summary>
    readonly Dictionary<string, ((Vector3 Tip, float Low)? Spout, Vector3 Stood)> _taps = new();

    (Vector3 Tip, float Low)? TapOf(in ObjectSnapshot piece)
    {
        if (Beds?.Drawn(piece.Id) is not { } node) return null;
        if (_taps.TryGetValue(piece.Id, out var known) && known.Stood == node.GlobalPosition) return known.Spout;
        var way = new Vector3((float)(piece.UseX - piece.X), 0, (float)(piece.UseZ - piece.Z));
        // (Straight out of the piece, whichever of its four sides they come to.)
        way = MathF.Abs(way.X) > MathF.Abs(way.Z) ? new Vector3(MathF.Sign(way.X), 0, 0) : new Vector3(0, 0, way.Z < 0 ? -1 : 1);
        var found = WorkFitting.Spout(node, new Vector3((float)piece.X, node.GlobalPosition.Y, (float)piece.Z), way);
        _taps[piece.Id] = (found, node.GlobalPosition);
        return found;
    }

    /// <summary>The tips of the things that pour, in each one's own space.</summary>
    static readonly Vector3 Rose = new(0, 0.05f, 0.362f);

    /// <summary>What runs and rises where they work, by the move under way.</summary>
    void Runs(Rig rig, in AgentSnapshot agent)
    {
        if (rig.Person is not { Visible: true, Figure: { } figure } person || agent.Action != "use" || agent.Stage is not (null or "hold") || agent.ObjectId is not { } id) return;
        var acts = person.Anim.Acts;
        if (acts.Move is "paint strokes" or "look at the picture")
        {
            if (!_objects.TryGetValue(id, out var easel) || easel.Fixture != "easel" || Beds is not { } shown || person.Position.DistanceSquaredTo(_eye) > 26 * 26) return;
            _fittings ??= new Fittings(shown.Drawn, this);
            (_fittings.Had<EaselFitting>(id) ?? _fittings.Of(id, static node => new EaselFitting(node)))?.Drive(acts.Done, acts.Move == "paint strokes" && acts.Round < 0.62f);
            return;
        }
        if (acts.Move is not ("rub hands" or "pour" or "stir" or "turn food" or "open lid" or "shut lid") || !_objects.TryGetValue(id, out var piece) || Beds is not { } drawn) return;
        if (person.Position.DistanceSquaredTo(_eye) > 26 * 26) return;
        _fittings ??= new Fittings(drawn.Drawn, this);
        WorkFitting? work = _fittings.Had<WorkFitting>(id) ?? _fittings.Of(id, static node => new WorkFitting(node));
        if (work == null) return;
        switch (acts.Move)
        {
            case "rub hands":
                if (TapOf(piece) is { } tap && agent.HoldLeft > 0.4) work.Pour(tap.Tip, tap.Low);
                break;
            case "pour":
                // (Only while the can is tipped, its rose under its handle, and over the pot.)
                if (Array.IndexOf(acts.With, "watering can") < 0 || !acts.Has) break;
                var can = figure.Skeleton.GlobalTransform * figure.Posing.ToolAt(Tools.For("watering can"));
                var rose = can * Rose;
                if (rose.Y < can.Origin.Y - 0.10f && new Vector2(rose.X - (float)piece.X, rose.Z - (float)piece.Z).LengthSquared() < 0.16f * 0.16f) work.Pour(rose, MathF.Min(rose.Y - 0.05f, rig.Floor + 0.32f));
                break;
            default:
                bool grill = acts.Move is "turn food" or "open lid" or "shut lid";
                if (grill) work.Lift(Answers.Lid(acts.Move, acts.Round));
                if (!acts.Has || acts.Move is "open lid" && acts.Round < 0.4f || acts.Move is "shut lid" && acts.Round > 0.6f) break;
                var ahead = new Vector3(MathF.Sin(person.Rotation.Y), 0, MathF.Cos(person.Rotation.Y));
                work.Steam(person.Position with { Y = rig.Floor + figure.Posing.Top + (grill ? 0.04f : 0.08f) } + ahead * (grill ? 0.56f : 0.38f), grill);
                break;
        }
    }
}

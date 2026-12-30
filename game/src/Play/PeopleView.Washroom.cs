using System;
using Godot;
using Hearth.Anim;
using Hearth.Core.Sim;
using Hearth.People;
using Aabb = Godot.Aabb;

namespace Hearth.Play;

/// <summary>
/// The bath (<see cref="BathWay"/>) and the toilet (<see cref="ToiletWay"/>): where the body is at them, what it has on
/// meanwhile, and the water that answers (<see cref="BathFitting"/>, <see cref="FlushFitting"/>).
/// </summary>
public partial class PeopleView
{
    sealed partial class Rig
    {
        public BathWay.Moment? Bath;
        public ToiletWay.Moment? Toilet;
        /// <summary>The bath they are at (made out once for each visit), and where in it they are put this frame.</summary>
        public Tub? Tub;
        public string? TubOf;
        public (Vector2 At, float Yaw) Put;
        /// <summary>The gesture last begun at the toilet, and the flush under way already.</summary>
        public string Washed = "", Stage1 = "";
        public bool Flushed;
        /// <summary>What is on the legs comes down, and its colour.</summary>
        public bool Undoes;
        public string Bottom = "#4a5a7a";
    }

    /// <summary>
    /// A bath as it stands in the room: where people come to it, the point before its rim and the one inside it, where they
    /// sit, the way they face over the rim and the way they face sat (both upright turns), and its inside for the water.
    /// </summary>
    sealed record Tub(Vector2 Use, Vector2 Before, Vector2 Inside, Vector2 Seat, float Inward, float Along, Vector2 Middle, Vector2 Half, Vector2 Long);

    /// <summary>The bath's shape from the piece that is drawn (null: it is not).</summary>
    Tub? TubAt(in ObjectSnapshot piece)
    {
        if (Beds?.Drawn(piece.Id) is not { } node) return null;
        Aabb? box = null;
        Bounds(node, node.GlobalTransform.AffineInverse(), ref box);
        if (box is not { } b) return null;
        bool byX = b.Size.X > b.Size.Z;
        var basis = node.GlobalBasis.Orthonormalized();
        Vector2 Flat(Vector3 v) => new Vector2(v.X, v.Z).Normalized();
        // (The taps are at the far end of a tub that lies along its own x: art/fittings/bath.py and the soaking tub.)
        var along = Flat(byX ? basis.X : -basis.Z);
        Vector2 middle = new((float)piece.X, (float)piece.Z), use = new((float)piece.UseX, (float)piece.UseZ), way = (use - middle).Normalized();
        float length = MathF.Max(b.Size.X, b.Size.Z) / 2, width = MathF.Min(b.Size.X, b.Size.Z) / 2;
        bool end = MathF.Abs(way.Dot(along)) > 0.7f;
        if (end && way.Dot(along) > 0) along = -along;
        var seat = middle - along * BathWay.Sat;
        // Over the end of it, or over the side a little behind where the hips will be.
        var rim = end ? middle - along * (length - 0.06f) : middle - along * 0.30f + way.Dot(new Vector2(-along.Y, along.X)) * new Vector2(-along.Y, along.X) * (width - 0.065f);
        var inward = end ? along : -(rim - (middle - along * 0.30f)).Normalized();
        return new Tub(use, rim - inward * BathWay.Outside, rim + inward * BathWay.Inside, seat, MathF.Atan2(inward.X, inward.Y), MathF.Atan2(along.X, along.Y), middle, new Vector2(length - 0.135f, width - 0.115f), along);
    }

    static void Bounds(Node node, Transform3D into, ref Aabb? box)
    {
        if (node is MeshInstance3D { Mesh: { } mesh } shown) { var its = into * shown.GlobalTransform * mesh.GetAabb(); box = box is { } had ? had.Merge(its) : its; }
        foreach (var child in node.GetChildren()) Bounds(child, into, ref box);
    }

    static readonly Costume[] InWater = { Costume.Swim };
    static readonly Costume[] Undone = { Costume.Lowered };

    /// <summary>Trousers and the like come down; a skirt or a dress is simply sat in, and children are left as they are.</summary>
    static bool Undoes(Rig rig, in AgentSnapshot agent)
    {
        if (agent.LifeStage == "child") return false;
        var look = LookBridge.ToDrawn(agent.Appearance, rig.Id, rig.Stage);
        rig.Bottom = look.Bottom;
        return !Outfit.Gown(look.TopStyle) && look.BottomStyle is ("jeans" or "trousers" or "leggings" or "shorts");
    }

    /// <summary>Before anyone is placed: the bath or the toilet they are at or on the way to.</summary>
    void Washroom(Rig rig, in AgentSnapshot agent)
    {
        rig.Bath = null; rig.Toilet = null;
        if (rig.Person is not { } person) return;
        person.Puppet.Carried = false;
        if (person.Anim is not { } anim) return;
        anim.Acts.Led = null;
        ObjectSnapshot piece = default;
        bool near = agent.ObjectId is { } id && _objects.TryGetValue(id, out piece) && piece.Fixture is "tub" or "toilet" && !Posted.ContainsKey(agent.Id);
        if (!near || agent.Action is not ("go" or "use")) { rig.TubOf = null; rig.Tub = null; rig.Washed = rig.Stage1 = ""; rig.Flushed = false; return; }
        bool tub = piece.Fixture == "tub", at = agent.Action == "use" && agent.Clip == (tub ? "soak" : "toilet");
        if (tub) Ready(rig, agent.Appearance, InWater);
        else
        {
            // (Found out once a visit: their look is read out for it.)
            if (rig.TubOf != piece.Id) (rig.TubOf, rig.Undoes) = (piece.Id, Undoes(rig, agent));
            if (rig.Undoes) Ready(rig, agent.Appearance, Undone);
        }
        if (!at) return;
        var stage = agent.Stage ?? "hold";
        float left = (float)(Math.Max(0, agent.HoldLeft) / _minutesASecond);
        if (stage == "hold" && rig.Stage1 != "hold") rig.Whole = agent.HoldLeft + (rig.Stage1 == "" ? 8 : 0);
        rig.Stage1 = stage;
        float held = stage == "hold" ? (float)((rig.Whole - agent.HoldLeft) / _minutesASecond) : (float)agent.StageTime;
        if (Beds is { } drawn) _fittings ??= new Fittings(drawn.Drawn, this);
        if (tub) InBath(rig, person, agent, piece, stage, held, left);
        else AtToilet(rig, person, piece, stage, held, left);
    }

    void InBath(Rig rig, Person person, in AgentSnapshot agent, in ObjectSnapshot piece, string stage, float held, float left)
    {
        if (rig.TubOf != piece.Id) { rig.TubOf = piece.Id; rig.Tub = TubAt(piece); rig.Washed = ""; }
        if (rig.Tub is not { } tub) return;
        rig.ComeOut = rig.Dried = 0; rig.Whirl = 1;
        var m = BathWay.At(stage, held, left);
        // (Called away before they were in it: straight back, with nothing climbed out of.)
        if (stage == "exit" && rig.Washed != "in") (m.Move, m.Up, m.In, m.Wears) = ("", 1 - (float)(agent.StageTime / ObjectActions.EXIT_SECONDS["soak"]), 0, rig.Wears);
        if (m.Move is "bath down" or "soak" or "wash leg seated" or "scrub arms seated" or "bath rise") rig.Washed = "in";
        if (m.Whirls && rig.Washed == "") { rig.Washed = "whirl"; person.Anim.Gesture(ActClips.For("whirl")); }
        // (Arms too short for their own ankles, sat.)
        if (agent.LifeStage == "child" && m.Move == "wash leg seated") m.Move = "scrub arms seated";
        rig.Bath = m;
        person.Puppet.Carried = true;
        person.Anim.Acts.Small = agent.LifeStage == "child";
        person.Anim.Acts.Led = (m.Move, m.Round);
        Change(rig, m.Wears);
        var at = tub.Use.Lerp(tub.Before, m.Up).Lerp(tub.Inside, m.In).Lerp(tub.Seat, m.Down);
        float spin = m.Whirls ? MathF.Tau * Mixer<int>.Smooth(held / ((float)ObjectActions.ENTER_SECONDS["soak"] * 0.42f)) : 0;
        float round = m.Turned > 0 ? Placing.TurnBetween(tub.Inward, tub.Along) * m.Turned : 0;
        // (Out again the other way: from the way they sat round to the rim they came over.)
        if (m.Leaving) round = m.Turned > 0 ? Placing.TurnBetween(tub.Inward, tub.Along) + Placing.TurnBetween(tub.Along, tub.Inward + MathF.PI) * (1 - m.Turned) : MathF.PI;
        rig.Put = (at, tub.Inward + round + spin);
        if (_fittings == null || Beds?.Drawn(piece.Id) == null) return;
        (_fittings.Had<BathFitting>(piece.Id) ?? NewBath(piece.Id, tub, rig.Floor))?.Want(m.Runs);
    }

    BathFitting? NewBath(string id, Tub tub, float floor) => _fittings!.Of(id, _ => new BathFitting(new Vector3(tub.Middle.X, floor, tub.Middle.Y), MathF.Atan2(-tub.Long.Y, tub.Long.X), tub.Half));

    void AtToilet(Rig rig, Person person, in ObjectSnapshot piece, string stage, float held, float left)
    {
        Vector2 middle = new((float)piece.X, (float)piece.Z), use = new((float)piece.UseX, (float)piece.UseZ), way = (use - middle).Normalized();
        var m = ToiletWay.At(stage, held, left, middle.DistanceTo(use));
        bool dressed = rig.Wears == Costume.Own && rig.Costumes[(int)Costume.Lowered] == null;
        // (A skirt needs no hands at a waistband.)
        if (dressed && m.Gesture != "press flush") m.Gesture = "";
        if (stage == "exit" && !rig.Flushed) { m.Yaw = 0; m.Stands = person.Kind != PoseKind.Sit; }
        if (m.Gesture != "" && m.Gesture != rig.Washed) { rig.Washed = m.Gesture; person.Anim.Gesture(ActClips.For(m.Gesture)); }
        rig.Toilet = m;
        if (m.Lowered && !dressed)
        {
            if (Change(rig, Costume.Lowered)) rig.Person!.Trousers = new Color(rig.Bottom);
        }
        else if (rig.Wears == Costume.Lowered) Change(rig, Costume.Own);
        rig.Put = (middle + way * m.Z, MathF.Atan2(way.X, way.Y) + m.Yaw);
        if (!m.Flushes || rig.Flushed) return;
        rig.Flushed = true;
        (_fittings?.Had<FlushFitting>(piece.Id) ?? NewFlush(piece.Id, new Vector3(middle.X, rig.Floor, middle.Y), MathF.Atan2(way.X, way.Y)))?.Flush();
    }

    FlushFitting? NewFlush(string id, Vector3 at, float yaw) => _fittings?.Of(id, node => new FlushFitting(node, at, yaw));

    /// <summary>Where the bath, or the way up from the toilet, has them this frame.</summary>
    static void InWashroom(Rig rig, ref Placement place)
    {
        if (rig.Bath is null && rig.Toilet is not { Stands: true }) return;
        place = new Placement { X = rig.Put.At.X, Z = rig.Put.At.Y, Yaw = rig.Put.Yaw, Kind = PoseKind.Idle, Talking = false };
    }
}

using System;
using System.Collections.Generic;
using Godot;
using Hearth.Core.Sim;
using Hearth.Core.Sim.Look;
using Hearth.People;
using Hearth.View;

namespace Hearth.Play;

/// <summary>
/// The children too small to be residents yet: a baby in its cot as a wrapped bundle (in arms it is held
/// like anything else in hand, see <see cref="PeopleView"/>), and from two years old a small figure of
/// their own, standing by the cot, going beside whoever has them by the hand, or asleep in it.
/// </summary>
public partial class LittleOnes : Node3D
{
    readonly Dictionary<string, Node3D> _bundles = new();
    readonly Dictionary<string, (double Years, Appearance Look)> _looks = new();
    readonly SimSnapshot _snap = new();
    readonly LaneState _state = new();
    readonly HashSet<string> _seen = new();
    readonly List<string> _gone = new();
    PeopleView? _walkers;
    float _time;

    public LittleOnes() => Name = "LittleOnes";

    /// <summary>The figures of those on their feet, if there are any (for scripts and stills).</summary>
    public PeopleView? Walkers => _walkers;

    public void Sync(SimSnapshot snap, Vector3 near)
    {
        if (snap.Infants.Count == 0 && _bundles.Count == 0 && _walkers == null) return;
        _time += (float)GetProcessDeltaTime();
        _seen.Clear();
        _snap.Agents.Clear();
        _snap.Objects.Clear();
        foreach (var infant in snap.Infants)
        {
            ObjectSnapshot? cot = null;
            foreach (var obj in snap.Objects) if (obj.Id == infant.CotId) { cot = obj; break; }
            if (cot is not { } bed) continue;
            if (!infant.Swaddled) Walk(infant, bed, snap);
            else if (infant.HeldBy == null) Lay(infant, bed);
        }
        _gone.Clear();
        foreach (var id in _bundles.Keys) if (!_seen.Contains(id)) _gone.Add(id);
        foreach (var id in _gone)
        {
            _bundles[id].QueueFree();
            _bundles.Remove(id);
        }
        if (_walkers == null) return;
        _snap.CopyClock(snap);
        _walkers.Sync(_snap, null, near, _state);
    }

    void Lay(in InfantSnapshot infant, in ObjectSnapshot cot)
    {
        _seen.Add(infant.Id);
        if (!_bundles.TryGetValue(infant.Id, out var bundle))
        {
            if (!ResourceLoader.Exists(Bundle.Model)) return;
            bundle = GD.Load<PackedScene>(Bundle.Model).Instantiate<Node3D>();
            bundle.Name = infant.Id;
            Bundle.Tint(bundle, infant.Skin);
            AddChild(bundle);
            _bundles[infant.Id] = bundle;
        }
        var floor = (float)Steps.HOUSE_FLOOR;
        var yaw = Mathf.Atan2((float)(cot.UseX - cot.X), (float)(cot.UseZ - cot.Z));
        // Crying is a restless wrap; asleep and content are still.
        var stir = infant.Crying ? 0.05f * Mathf.Sin(_time * 7) * (0.6f + 0.4f * Mathf.Sin(_time * 1.7f)) : 0;
        bundle.Position = new Vector3((float)cot.X, floor + MATTRESS, (float)cot.Z);
        bundle.Rotation = new Vector3(stir, yaw, 0);
    }

    /// <summary>The cot's mattress over the floor (art/sculta/cot.sculta).</summary>
    const float MATTRESS = 0.47f;

    void Walk(in InfantSnapshot infant, in ObjectSnapshot cot, SimSnapshot snap)
    {
        if (infant.Look == null) return;
        if (_walkers == null)
        {
            _walkers = new PeopleView { KeepsShapes = false };
            AddChild(_walkers);
        }
        var years = Math.Floor(infant.Years);
        if (!_looks.TryGetValue(infant.Id, out var kept) || kept.Years != years)
            _looks[infant.Id] = kept = (years, YoungLook.Apply(LookProject.WornLook(infant.Look, new Wearing { Occasion = "everyday", Outfit = infant.Look.Outfits["everyday"][0].Id }, LookData.CATALOGUE), years));
        var asleep = infant.Asleep && infant.HeldBy == null;
        string? going = null;
        foreach (var agent in snap.Agents) if (agent.Id == infant.HeldBy) going = agent.Action == "go" ? "go" : null;
        _snap.Objects.Add(cot);
        _snap.Agents.Add(new AgentSnapshot(infant.Id, infant.Name, "child", infant.X, infant.Z, infant.Yaw, 0, asleep ? "use" : going, asleep ? "sleep" : null, asleep ? cot.Id : null, null,
            80, 80, 80, 60, 70, 80, 80, 0, infant.Crying ? "sad" : "content", null, null, kept.Look)
        { Posture = going, Stage = asleep ? "hold" : null, EmotionStrength = infant.Crying ? 1 : 0.4 });
    }
}

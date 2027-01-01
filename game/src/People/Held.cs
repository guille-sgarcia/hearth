using System;
using System.Collections.Generic;
using Godot;
using Hearth.Anim;
using Hearth.Core.Sim;

namespace Hearth.People;

/// <summary>
/// The thing a person has in hand (the sim's <c>Held</c>): an existing prop GLB on a hand bone, as
/// <see cref="HeldProps"/> says. Items with no prop are not drawn.
/// </summary>
public partial class Person
{
    string? _held;
    Node3D? _heldNode;
    static readonly Dictionary<string, PackedScene?> _heldScenes = new();

    /// <summary>What is in hand ("book", "plate", "groceries", ...; null for nothing).</summary>
    public string? Held
    {
        get => _held;
        set
        {
            if (value == _held && (_heldNode == null || IsInstanceValid(_heldNode))) return;
            _held = value;
            AttachHeld();
        }
    }

    /// <summary>Whose hand it is (the sim's id): an umbrella is that person's own colour. Set it before <see cref="Held"/>.</summary>
    public string? HeldOwner { get; set; }

    /// <summary>The skin of the baby in arms (hex). Set it before <see cref="Held"/>.</summary>
    public string? HeldSkin
    {
        get => _heldSkin;
        set
        {
            if (value == _heldSkin) return;
            _heldSkin = value;
            // (Another baby on the same arm: a loaded day's, or a brother's.)
            if (value != null && _held == "baby" && _heldNode != null && IsInstanceValid(_heldNode)) Bundle.Tint(_heldNode, value);
        }
    }
    string? _heldSkin;

    static readonly Dictionary<string, Material> _cloths = new();

    /// <summary>Give the umbrella's cloth this person's colour (one material a colour, shared).</summary>
    static void DyeUmbrella(Node3D umbrella, string? owner)
    {
        var hex = HeldProps.UmbrellaColour(owner);
        foreach (var node in umbrella.FindChildren("*", "MeshInstance3D", true, false))
        {
            if (node is not MeshInstance3D { Mesh: { } mesh } cloth) continue;
            for (var i = 0; i < mesh.GetSurfaceCount(); i++)
            {
                if (mesh.SurfaceGetMaterial(i) is not BaseMaterial3D own || own.ResourceName != HeldProps.UmbrellaCloth) continue;
                if (!_cloths.TryGetValue(hex, out var dyed))
                {
                    var copy = (BaseMaterial3D)own.Duplicate();
                    copy.AlbedoColor = Color.FromHtml(hex);
                    _cloths[hex] = dyed = copy;
                }
                cloth.SetSurfaceOverrideMaterial(i, dyed);
            }
        }
    }

    /// <summary>The drawn prop in hand, if any (for stills and tests).</summary>
    public Node3D? HeldNode => _heldNode;

    /// <summary>The held item's prop says the forearm carries it in front.</summary>
    public bool CarriesInFront => HeldProps.For(_held) is { Carried: true };

    void AttachHeld()
    {
        if (_heldNode != null && IsInstanceValid(_heldNode)) _heldNode.QueueFree();
        _heldNode = null;
        if (Figure is null || HeldProps.For(_held) is not { } prop) return;
        var scene = HeldScene(prop.Model);
        if (scene == null) return;
        var bone = prop.Hand > 0 ? "handL" : "handR";
        var hand = Figure.Skeleton.GetNodeOrNull<BoneAttachment3D>("Held" + bone);
        if (hand == null)
        {
            hand = new BoneAttachment3D { Name = "Held" + bone, BoneName = bone };
            Figure.Skeleton.AddChild(hand);
        }
        var root = scene.Instantiate<Node3D>();
        Node3D shown = root;
        if (prop.Node != null)
        {
            // (Only one part of the GLB: taken out of the scene, its own transform dropped.)
            if (root.FindChild(prop.Node, true, false) is not Node3D part) { root.QueueFree(); return; }
            part.Owner = null;
            part.GetParent().RemoveChild(part);
            part.Transform = Transform3D.Identity;
            root.QueueFree();
            shown = part;
        }
        if (prop.Item == "umbrella") DyeUmbrella(root, HeldOwner);
        if (prop.Item == "baby" && HeldSkin is { } skin) Bundle.Tint(root, skin);
        // (The skeleton is in body units under the figure's world scale: a carried prop keeps its true
        // size; a hanging one is set upright in world units each frame, see KeepHeldUpright.)
        float body = Math.Max(0.01f, Figure.Plan.Marks.Scale);
        var holder = new Node3D { Name = "Held" };
        var offset = new Vector3(prop.X, prop.Y, prop.Z);
        if (prop.Carried)
        {
            holder.Position = offset / body;
            holder.RotationDegrees = new Vector3(prop.Pitch, prop.Yaw, prop.Roll);
            if (prop.Both) shown.RotationDegrees = new Vector3(prop.Pitch, prop.Yaw, prop.Roll);
            shown.Scale = Vector3.One * (prop.Scale / body);
            shown.Position = Vector3.Down * (prop.Grip * prop.Scale / body);
        }
        else
        {
            shown.Position = offset;
            shown.RotationDegrees = new Vector3(prop.Pitch, prop.Yaw, prop.Roll);
            shown.Scale = Vector3.One * prop.Scale;
        }
        holder.AddChild(shown);
        hand.AddChild(holder);
        _heldNode = holder;
        _heldHangs = !prop.Carried;
        _heldLevel = prop.Carried && prop.Level;
        KeepHeldUpright();
    }

    bool _heldHangs;
    bool _heldLevel;

    /// <summary>
    /// A hanging prop stays upright (it swings from the grip, not with the wrist), and a level one (a
    /// plate) stays flat at its size: after each pose.
    /// </summary>
    void KeepHeldUpright()
    {
        if (!(_heldHangs || _heldLevel) || _heldNode == null || !IsInstanceValid(_heldNode) || !_heldNode.IsInsideTree()) return;
        var turn = new Basis(Vector3.Up, GlobalRotation.Y);
        _heldNode.GlobalBasis = _heldLevel ? turn.Scaled(_heldNode.GlobalBasis.Scale) : turn;
    }

    static readonly Queue<string> _ahead = new();
    static readonly HashSet<string> _asked = new();

    /// <summary>
    /// Have the things these acts are done with ready by the time somebody is there. Asked for when they set off, and only then:
    /// all there are at once are 130 MB and some fifty pipelines, most of them for nobody.
    /// </summary>
    public static void Fetch(IEnumerable<Act> acts)
    {
        foreach (var act in acts)
            foreach (var move in act.Moves)
                foreach (var tool in move.With)
                    if (Tools.For(tool).Model is var model && _asked.Add(model)) _ahead.Enqueue(model);
    }

    /// <summary>
    /// The next of the things asked for: read from the disk, and the copy it is drawn by from afar made. One step a frame, on
    /// the main thread. Never on a thread of ours: Godot binds what is loaded to C# in two steps, and a second thread that
    /// comes for the same file between them ends the game (once in forty starts).
    /// </summary>
    public static void FetchNext()
    {
        if (!_ahead.TryPeek(out var model)) return;
        // (Read in one frame, its copy made in the next: the first of all is slow at both.)
        if (!_heldScenes.ContainsKey(model)) { HeldScene(model); return; }
        _ahead.Dequeue();
        if (HeldScene(model) is { } scene) { var one = scene.Instantiate<Node3D>(); one.Transform = Transform3D.Identity; Farther(one, model); one.Free(); }
    }

    static PackedScene? HeldScene(string model)
    {
        MainThread.Only(model);
        if (_heldScenes.TryGetValue(model, out var known)) return known;
        var path = "res://models/" + model;
        var scene = ResourceLoader.Exists(path) ? GD.Load<PackedScene>(path) : null;
        if (scene == null) GD.PushWarning($"held: no {path} (run tools/sync-models.sh)");
        return _heldScenes[model] = scene;
    }
}

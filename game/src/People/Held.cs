using System;
using System.Collections.Generic;
using Godot;
using Hearth.Anim;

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
    public string? HeldSkin { get; set; }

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

    static Queue<string>? _ahead;
    static bool _asked;

    /// <summary>
    /// The things acts are done with, had ready before the first act that takes them: a step of it, once a frame, on the main
    /// thread (true: there is more). Godot reads each file on a thread of its own, and the copy it is drawn by from afar is made
    /// here. Never on a thread of ours: an engine object that one thread takes up from C# for the first time while another
    /// counts it is not wholly there yet, and the game was gone (once in forty starts).
    /// </summary>
    public static bool FetchTools()
    {
        if (_ahead is null)
        {
            _ahead = new();
            foreach (var tool in Tools.All.Values) if (!_ahead.Contains(tool.Model)) _ahead.Enqueue(tool.Model);
        }
        if (!_ahead.TryPeek(out var model)) return false;
        var path = "res://models/" + model;
        bool known; lock (_heldScenes) known = _heldScenes.ContainsKey(model);
        if (!_asked && !known && ResourceLoader.Exists(path) && ResourceLoader.LoadThreadedRequest(path) == Error.Ok) { _asked = true; return true; }
        if (_asked && ResourceLoader.LoadThreadedGetStatus(path) == ResourceLoader.ThreadLoadStatus.InProgress) return true;
        // (Taken out again whatever came of it; it stays in the engine's cache for the line below.)
        var read = _asked ? ResourceLoader.LoadThreadedGet(path) : null;
        _asked = false;
        _ahead.Dequeue();
        if (HeldScene(model) is { } scene) { var one = scene.Instantiate<Node3D>(); one.Transform = Transform3D.Identity; Farther(one, model); one.Free(); }
        GC.KeepAlive(read);
        return true;
    }

    static PackedScene? HeldScene(string model)
    {
        lock (_heldScenes) if (_heldScenes.TryGetValue(model, out var known)) return known;
        var path = "res://models/" + model;
        var scene = ResourceLoader.Exists(path) ? GD.Load<PackedScene>(path) : null;
        if (scene == null) GD.PushWarning($"held: no {path} (run tools/sync-models.sh)");
        lock (_heldScenes) return _heldScenes.TryGetValue(model, out var first) ? first : _heldScenes[model] = scene;
    }
}

using System;
using System.Collections.Generic;
using Godot;
using Hearth.Anim;
using Hearth.Core.Sim;
using Expression = Hearth.Anim.Expression;

namespace Hearth.People;

/// <summary>What a person is at (<see cref="Act"/>): the body and the hands by <see cref="ActPlayer"/>, and here the face laid over the mood's and the things it is done with.</summary>
public partial class Person
{
    /// <summary>
    /// Be at this from now on (null: nothing in particular). <paramref name="top"/>: the height above the floor of the
    /// counter, desk or table it is done at (world metres), where it is done at one.
    /// </summary>
    /// <param name="left">The seconds there are for it from now on (NaN: not known).</param>
    /// <param name="away">How much further ahead than usual that top begins (world metres).</param>
    public void Do(Act? act, float? top = null, float left = float.NaN, float away = 0)
    {
        if (Anim is null) return;
        Anim.Acts.Left = left;
        if (top is { } y) (Figure.Posing.Top, Figure.Posing.Away) = (y, away);
        Anim.Acts.Play(act);
    }

    /// <summary>A face for a moment, over whatever the mood has (<see cref="ActFaces"/>).</summary>
    public void Show(string face, float weight)
    {
        if (weight <= 0 || ActFaces.For(face) is not { } made) return;
        _react = made; _reactW = weight; _reactT = 0;
    }

    Expression _actFace;
    float _actFaceOn;

    /// <summary>The act's face over the mood's, eased in and out, one into the next.</summary>
    Expression Acted(Expression face, float dt)
    {
        var want = Anim is null || Frozen ? null : Puppet.Touch is { } touch ? ActFaces.For(touch.Mien(Puppet).Face) : ActFaces.For(Puppet.Little is { Face.Length: > 0 } small ? small.Face : Anim.Acts.Face);
        float k = 1 - MathF.Exp(-dt / 0.16f);
        if (want is { } to) _actFace = _actFaceOn < 0.02f ? to : Expression.Lerp(_actFace, to, k);
        _actFaceOn += ((want is null ? 0 : 1) - _actFaceOn) * k;
        return _actFaceOn < 0.01f ? face : face.Over(_actFace, _actFaceOn);
    }

    readonly Dictionary<string, Node3D?> _tools = new();
    string[] _with = [];
    Figure? _toolsOf;
    float _givenBack = 1;

    static float Tells(Godot.Aabb box) => 30 + 40 * box.GetLongestAxisSize();

    /// <summary>A thing in hand is not drawn from where nobody could tell what it is: the further, the longer it is.</summary>
    static void OnlyNear(Node node)
    {
        if (node is MeshInstance3D { Mesh: { } mesh } shown) shown.VisibilityRangeEnd = Tells(mesh.GetAabb());
        foreach (var child in node.GetChildren()) OnlyNear(child);
    }

    /// <summary>
    /// Give a thing in hand (its model's path under <c>public/models</c>) what it is drawn by from further off, and until how
    /// many metres; false where it has nothing of the kind. (The one mesh of <c>Build/HomeCopies</c>: the view sets it.)
    /// </summary>
    public static Func<Node3D, string, Func<Godot.Aabb, float>, bool>? Copied;

    static void Farther(Node3D node, string model)
    {
        if (Copied?.Invoke(node, model, Tells) != true) OnlyNear(node);
    }

    /// <summary>The colour of what they have on their legs in their own clothes, for a thing that stands for those.</summary>
    public Color Trousers = new("#4a5a7a");

    void Dyed(Node node)
    {
        if (node is MeshInstance3D { Mesh: { } mesh } shown)
            for (int i = 0; i < mesh.GetSurfaceCount(); i++)
                if (mesh.SurfaceGetMaterial(i)?.Duplicate() is BaseMaterial3D own) { own.AlbedoColor = Trousers; shown.SetSurfaceOverrideMaterial(i, own); }
        foreach (var child in node.GetChildren()) Dyed(child);
    }

    /// <summary>Put what the act is done with where the hands and the top have it, after each pose.</summary>
    void ShowTools(float dt)
    {
        if (Anim is null) return;
        // (A new figure: the old one's things went with it.)
        if (_toolsOf != Figure) { _tools.Clear(); _inUse.Clear(); _with = []; _toolsOf = Figure; }
        var with = Anim.Acts.With;
        if (!ReferenceEquals(with, _with))
        {
            foreach (var name in _with) if (_tools.GetValueOrDefault(name) is { } old) old.Visible = false;
            _with = with;
            foreach (var name in with)
            {
                if (!_tools.TryGetValue(name, out var node))
                {
                    if (Made(Tools.For(name)) is { } made) { node = made; var holder = new Node3D { Name = "Tool " + name }; holder.AddChild(node); Begin(name, holder); if (Tools.For(name).Part == null) Farther(node, Tools.For(name).Model); else OnlyNear(node); if (Tools.For(name).Dyed) Dyed(node); Figure.Skeleton.AddChild(holder); node = holder; }
                    _tools[name] = node;
                }
                if (node is not null) node.Visible = true;
            }
        }
        bool instead = false;
        foreach (var name in _with)
        {
            var tool = Tools.For(name);
            instead |= tool.Instead is { } item && item == _held;
            if (_tools[name] is not { } node) continue;
            node.Visible = Anim.Acts.Has && name != Without;
            node.Transform = Figure.Posing.ToolAt(tool);
            Answer(name);
        }
        if (_heldNode is not null && IsInstanceValid(_heldNode)) _heldNode.Visible = !instead;
        // (Given back once the act's hands have eased away, or the arm would jump to the carrying.)
        _givenBack = instead ? 0 : _givenBack + dt;
        Figure.Posing.CarryKeeps = _givenBack > 0.6f;
    }
}

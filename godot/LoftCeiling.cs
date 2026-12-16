using Godot;

namespace Hearth;

/// <summary>
/// Hides the ground-floor ceiling while the camera is on the loft.
/// Roofs and the other houses stay as they are.
/// </summary>
public static class LoftCeiling
{
    const string Lower = "ash-house_ceiling";
    static Node3D? _ceiling;
    static bool _searched;

    public static void Apply(Node root, bool cameraUpstairs)
    {
        if (!_searched)
        {
            _searched = true;
            _ceiling = Find(root, Lower) as Node3D;
        }
        if (_ceiling != null) _ceiling.Visible = !cameraUpstairs;
    }

    static Node? Find(Node node, string name)
    {
        if (node.Name == name) return node;
        foreach (var child in node.GetChildren())
        {
            var found = Find(child, name);
            if (found != null) return found;
        }
        return null;
    }
}

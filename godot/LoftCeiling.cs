using Godot;

namespace Hearth;

/// <summary>
/// Hides the ground-floor ceiling while the camera is on the loft.
/// Showing it again stays with the occupied-house picture, so this only hides.
/// </summary>
public static class LoftCeiling
{
    const string Lower = "ash-house_ceiling";
    static Node3D? _ceiling;
    static bool _searched;

    public static void Apply(Node root, bool cameraUpstairs)
    {
        if (!cameraUpstairs) return;
        if (!_searched)
        {
            _searched = true;
            _ceiling = Find(root, Lower) as Node3D;
        }
        if (_ceiling != null) _ceiling.Visible = false;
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

using Godot;
using Hearth.Build;

namespace Hearth.View;

/// <summary>Finish a tinted instance while its geometry is still in model space.</summary>
public static class PlacedModel
{
    public static void Attach(Node3D model, string stem, string id, string? finish = null, bool propTint = false)
    {
        if (HomeCopies.Has(stem)) HomeCopies.Add(model, stem, finish, propTint);
        TelevisionView.Attach(model, stem, id);
        if (stem.EndsWith("-lamp") || stem.StartsWith("home/lamp-") || stem is "decor/ceiling-light" or "dining/chandelier" or "dining/pendant" or "kitchen/pendant")
            LampView.Attach(model, stem, id);
    }
}

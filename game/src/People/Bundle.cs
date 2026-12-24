using System.Collections.Generic;
using Godot;
using Hearth.Core.Sim.Look;

namespace Hearth.People;

/// <summary>A baby in a wrap (props/bedroom/baby.glb): the face takes the child's own skin.</summary>
public static class Bundle
{
    public const string Model = "res://models/props/bedroom/baby.glb";
    /// <summary>The surfaces of the GLB that are skin begin with this.</summary>
    public const string Skin = "baby_skin";
    static readonly Dictionary<string, Material> _skins = new();

    public static void Tint(Node3D bundle, string skinHex)
    {
        foreach (var node in bundle.FindChildren("*", "MeshInstance3D", true, false))
        {
            if (node is not MeshInstance3D { Mesh: { } mesh } part) continue;
            for (var i = 0; i < mesh.GetSurfaceCount(); i++)
            {
                if (mesh.SurfaceGetMaterial(i) is not BaseMaterial3D own || !own.ResourceName.StartsWith(Skin)) continue;
                if (!_skins.TryGetValue(skinHex, out var dyed))
                {
                    var tone = LookPalette.SkinTone(skinHex);
                    var copy = (BaseMaterial3D)own.Duplicate();
                    copy.AlbedoColor = new Color(tone.R, tone.G, tone.B).LinearToSrgb();
                    _skins[skinHex] = dyed = copy;
                }
                part.SetSurfaceOverrideMaterial(i, dyed);
            }
        }
    }
}

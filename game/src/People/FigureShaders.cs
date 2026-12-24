using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using Godot;

namespace Hearth.People;

/// <summary>
/// The figures' shaders, made before the first picture. A shader is turned into the card's language by the main thread
/// when something first asks for it, which with people arriving one after another fell into the game: a long one held the
/// picture for a good part of a second. Asked for while the game loads, it costs the same once, and is seen by nobody.
/// </summary>
public static class FigureShaders
{
    /// <summary>Off: as they are asked for (<c>--warm=off</c>, for comparing).</summary>
    public static bool Off;
    static bool _ready;
    static readonly List<Material> _kept = new();

    static void Keep(Node node)
    {
        if (node is GeometryInstance3D { MaterialOverride: { } material }) _kept.Add(material);
        foreach (var child in node.GetChildren()) Keep(child);
        node.Free();
    }

    public static void Ready()
    {
        if (Off || _ready) return;
        _ready = true;
        var clock = Stopwatch.StartNew();
        int count = 0;
        foreach (var p in typeof(Materials).GetProperties(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
            if (p.PropertyType == typeof(Shader) && p.GetValue(null) is Shader shader) { shader.GetRid(); count++; }
        // The engine writes a shader for each kind of plain material too: those of the eyes, lashes, teeth and shadow. They
        // last as long as something holds a material of the kind.
        Keep(Parts.Eye(new LookData.Appearance(), 0.012f, true));
        _kept.Add(Materials.Lashes());
        _kept.Add(FigureShade.Material.Value);
        _kept.Add(new StandardMaterial3D { VertexColorUseAsAlbedo = true, Roughness = 0.45f, CullMode = BaseMaterial3D.CullModeEnum.Disabled });
        _kept.Add(new StandardMaterial3D { Roughness = 0.9f });
        // The skin's fine relief is worked out on every core for some seconds the first time a version of the game runs:
        // begun now, beside the loading, not under the first people.
        SkinRelief.Begin();
        RenderingServer.ForceSync();
        GD.Print($"People: {count} shaders ready in {clock.ElapsedMilliseconds} ms");
    }
}

using System.Collections.Generic;
using Godot;

namespace Hearth.Build;

/// <summary>
/// The building kit (assets.ts): the Blender glTF pieces under <c>res://models/building/</c>
/// (copied from <c>src/building/assets</c> by <c>tools/sync-models.sh</c>). Each file is loaded
/// once and instanced on demand. Godot turns the dots in Blender names into underscores, so
/// <c>Wall.kit.clapboard</c> is the node <c>Wall_kit_clapboard</c>. A missing file is null and
/// the view falls back to a mesh it builds itself, as the web build does.
/// </summary>
public sealed class BuildKit
{
    public const string Folder = "res://models/building/";
    /// <summary>The Sculta-authored props (by room: <c>living/rug</c>), synced from public/models/props. A stem not in the kit is looked for here.</summary>
    public const string PropFolder = "res://models/props/";

    /// <summary>Unit wall: 1 m long along +X, 2.4 m tall, 0.22 m thick (KIT_WALL).</summary>
    public const float WallLength = 1f, WallHeight = 2.4f, WallThickness = 0.22f;
    /// <summary>Door kit fills a 1 m by 2.05 m opening; window kit a 1 m square from its sill.</summary>
    public const float DoorWidth = 1f, DoorHeight = 2.05f, WindowWidth = 1f, WindowHeight = 1f;
    /// <summary>Return stair kit (KIT_RETURN).</summary>
    public const float ReturnRun = 1.8f, ReturnRise = 1.6f, ReturnWidth = 1.7f;
    /// <summary>Floor modules are 0.5 m squares centred on the origin.</summary>
    public const float FloorModule = 0.5f;
    /// <summary>Gable kit along +X, eaves at y = 0, depth centred on Z (KIT_ROOF).</summary>
    public const float RoofLength = 1f, RoofDepth = 4f, RoofRise = 1.2f;

    static BuildKit? _shared;
    public static BuildKit Shared => _shared ??= new BuildKit();

    readonly Dictionary<string, PackedScene?> _scenes = new();
    readonly Dictionary<string, Material?> _materials = new();
    readonly Dictionary<string, (Mesh Mesh, Transform3D At)?> _meshes = new();

    public bool Has(string stem) => Scene(stem) != null;

    /// <summary>Where the audit, which runs without an import, takes the models from.</summary>
    internal static System.Func<string, PackedScene?>? Source;
    /// <summary>Those being read beside the game (<see cref="Ask"/>).</summary>
    readonly HashSet<string> _asked = new();

    static string PathOf(string stem)
    {
        var path = Folder + stem + ".glb";
        return ResourceLoader.Exists(path) ? path : PropFolder + stem + ".glb";
    }

    /// <summary>Has a kit file read on another thread. True once it can be made without a wait, or is not there at all.</summary>
    public bool Ask(string stem)
    {
        if (_scenes.ContainsKey(stem)) return true;
        var path = PathOf(stem);
        if (_asked.Contains(stem)) return ResourceLoader.LoadThreadedGetStatus(path) != ResourceLoader.ThreadLoadStatus.InProgress;
        if (!ResourceLoader.Exists(path) || ResourceLoader.LoadThreadedRequest(path, "PackedScene") != Error.Ok) return true;
        _asked.Add(stem);
        return false;
    }

    PackedScene? Scene(string stem)
    {
        People.MainThread.Only(stem);
        if (_scenes.TryGetValue(stem, out var found)) return found;
        if (Source != null) return _scenes[stem] = Source(stem);
        var path = PathOf(stem);
        // (One that is still being read is waited for: whoever needs it now cannot do without.)
        var scene = _asked.Remove(stem) ? ResourceLoader.LoadThreadedGet(path) as PackedScene
            : ResourceLoader.Exists(path) ? ResourceLoader.Load<PackedScene>(path) : null;
        _scenes[stem] = scene;
        return scene;
    }

    /// <summary>How many bytes the imported model takes: another number means another version of it (0 when it is missing).</summary>
    public static long SizeOf(string stem)
    {
        var path = Folder + stem + ".glb";
        if (!ResourceLoader.Exists(path)) path = PropFolder + stem + ".glb";
        using var from = new ConfigFile();
        if (from.Load(path + ".import") != Error.Ok) return 0;
        using var file = FileAccess.Open(from.GetValue("remap", "path", "").AsString(), FileAccess.ModeFlags.Read);
        return file == null ? 0 : (long)file.GetLength();
    }

    /// <summary>A fresh instance of a kit file (its glTF scene root), or null when it is missing.</summary>
    public Node3D? Make(string stem)
    {
        var scene = Scene(stem);
        if (scene == null) return null;
        var root = scene.Instantiate<Node3D>();
        root.Name = stem.Replace("-", "_").Replace("/", "_");
        return root;
    }

    /// <summary>The first mesh of a kit file and its transform under the file's root (for MultiMesh floors).</summary>
    public (Mesh Mesh, Transform3D At)? FirstMesh(string stem)
    {
        if (_meshes.TryGetValue(stem, out var found)) return found;
        (Mesh, Transform3D)? result = null;
        var root = Make(stem);
        if (root != null)
        {
            foreach (var node in Walk(root))
            {
                if (node is MeshInstance3D { Mesh: not null } mesh)
                {
                    var at = Transform3D.Identity;
                    for (Node? n = mesh; n != null && n != root; n = n.GetParent())
                        if (n is Node3D n3) at = n3.Transform * at;
                    result = (mesh.Mesh, at);
                    break;
                }
            }
            root.Free();
        }
        _meshes[stem] = result;
        return result;
    }

    /// <summary>A material by its Blender name in a kit file (the roof's Shingle, the floor tile's Grout).</summary>
    public Material? MaterialNamed(string stem, string name)
    {
        var key = stem + "/" + name;
        if (_materials.TryGetValue(key, out var found)) return found;
        Material? result = null;
        var root = Make(stem);
        if (root != null)
        {
            foreach (var node in Walk(root))
            {
                if (node is not MeshInstance3D { Mesh: not null } mesh) continue;
                for (var i = 0; i < mesh.Mesh.GetSurfaceCount() && result == null; i++)
                {
                    var material = mesh.Mesh.SurfaceGetMaterial(i);
                    if (material != null && (material.ResourceName == name || material.ResourceName == name.Replace(".", "_"))) result = material;
                }
                if (result != null) break;
            }
            root.Free();
        }
        _materials[key] = result;
        return result;
    }

    /// <summary>The node and every node under it, depth first.</summary>
    public static IEnumerable<Node> Walk(Node root)
    {
        var stack = new Stack<Node>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            var node = stack.Pop();
            yield return node;
            for (var i = node.GetChildCount() - 1; i >= 0; i--) stack.Push(node.GetChild(i));
        }
    }

    /// <summary>The first node under <paramref name="root"/> whose name ends with <paramref name="suffix"/> (dots read as underscores).</summary>
    public static Node3D? FindSuffix(Node root, string suffix)
    {
        var want = suffix.Replace(".", "_");
        foreach (var node in Walk(root))
            if (node != root && node is Node3D n3 && n3.Name.ToString().EndsWith(want)) return n3;
        return null;
    }

    /// <summary>Every mesh under the node.</summary>
    public static IEnumerable<MeshInstance3D> Meshes(Node root)
    {
        foreach (var node in Walk(root))
            if (node is MeshInstance3D mesh) yield return mesh;
    }
}

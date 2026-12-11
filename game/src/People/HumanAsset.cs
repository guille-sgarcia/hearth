using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace Hearth.People;

/// <summary>One baked MakeHuman target: a run of sparse entries in the target pool.</summary>
public sealed record HumanTarget(string Name, string Group, int Offset, int Count, float Scale);

/// <summary>
/// The baked MakeHuman human (CC0), <c>models/human.bin</c>: see docs/human-asset.md.
/// Port of <c>parseHumanAsset</c> in src/view/figure/human.ts. Load once with <see cref="Load"/>;
/// after that <see cref="Shared"/> returns the cached asset.
/// </summary>
public sealed class HumanAsset
{
    public int Welded, Render, Triangles;
    public string[] Bones = [];
    public int[] Parents = [];
    public string[] Joints = [];
    public string[] Regions = [];
    public HumanTarget[] Targets = [];
    /// <summary>Welded rest positions (metres), welded x 3.</summary>
    public float[] Positions = [];
    /// <summary>Render vertex -> welded vertex.</summary>
    public ushort[] Remap = [];
    public float[] Uvs = [];
    /// <summary>Per render vertex: index into <see cref="Regions"/>.</summary>
    public byte[] Region = [];
    /// <summary>Triangles over render vertices.</summary>
    public ushort[] Index = [];
    /// <summary>Per welded vertex, 4 bone indices and 4 byte weights summing to 255.</summary>
    public byte[] SkinIndex = [], SkinWeight = [];
    public float[] JointBase = [];
    public ushort[] TargetIndex = [];
    public short[] TargetDelta = [];
    /// <summary>Per target, how far it moves every joint point (metres).</summary>
    public float[] TargetJoints = [];
    public Dictionary<string, ushort[]> Landmarks = new();
    public Dictionary<string, int> TargetByName = new();
    public Dictionary<string, int> Joint = new();

    public int RegionId(string name) => Array.IndexOf(Regions, name);

    static HumanAsset? _shared;
    public static HumanAsset Shared => _shared ?? throw new InvalidOperationException("human asset not loaded: call HumanAsset.Load first");

    /// <summary>Read the asset once (Godot path such as res://models/human.bin, or a file path).</summary>
    public static HumanAsset Load(string path = "res://models/human.bin")
    {
        if (_shared is not null) return _shared;
        byte[] bytes = path.StartsWith("res://") || path.StartsWith("user://")
            ? Godot.FileAccess.GetFileAsBytes(path)
            : File.ReadAllBytes(path);
        if (bytes.Length == 0) throw new IOException($"human.bin: could not read {path} (run game/tools/sync-models.sh)");
        _shared = Parse(bytes);
        return _shared;
    }

    public static HumanAsset Parse(byte[] bytes)
    {
        if (Encoding.ASCII.GetString(bytes, 0, 8) != "HEARTHMH") throw new InvalidDataException("human.bin: not a Hearth human asset");
        uint version = BitConverter.ToUInt32(bytes, 8);
        if (version != 1) throw new InvalidDataException($"human.bin: unsupported version {version}");
        int jsonLength = (int)BitConverter.ToUInt32(bytes, 12);
        using var doc = JsonDocument.Parse(new ReadOnlyMemory<byte>(bytes, 16, jsonLength));
        var h = doc.RootElement;
        int start = 16 + (jsonLength + 3) / 4 * 4;
        var chunks = h.GetProperty("chunks");
        T[] Chunk<T>(string name) where T : struct
        {
            var c = chunks.GetProperty(name);
            int offset = c[0].GetInt32(), length = c[1].GetInt32();
            return MemoryMarshal.Cast<byte, T>(new ReadOnlySpan<byte>(bytes, start + offset, length)).ToArray();
        }
        static string[] Strings(JsonElement e) { var o = new string[e.GetArrayLength()]; int i = 0; foreach (var s in e.EnumerateArray()) o[i++] = s.GetString()!; return o; }

        var a = new HumanAsset
        {
            Welded = h.GetProperty("welded").GetInt32(),
            Render = h.GetProperty("render").GetInt32(),
            Triangles = h.GetProperty("triangles").GetInt32(),
            Bones = Strings(h.GetProperty("bones")),
            Joints = Strings(h.GetProperty("joints")),
            Regions = Strings(h.GetProperty("regions")),
        };
        var parents = new List<int>();
        foreach (var p in h.GetProperty("parents").EnumerateArray()) parents.Add(p.GetInt32());
        a.Parents = parents.ToArray();
        var targets = new List<HumanTarget>();
        foreach (var t in h.GetProperty("targets").EnumerateArray())
            targets.Add(new HumanTarget(t.GetProperty("name").GetString()!, t.GetProperty("group").GetString()!, t.GetProperty("offset").GetInt32(), t.GetProperty("count").GetInt32(), (float)t.GetProperty("scale").GetDouble()));
        a.Targets = targets.ToArray();
        for (int i = 0; i < a.Targets.Length; i++) a.TargetByName[a.Targets[i].Name] = i;
        for (int i = 0; i < a.Joints.Length; i++) a.Joint[a.Joints[i]] = i;

        a.Positions = Chunk<float>("positions");
        a.Remap = Chunk<ushort>("remap");
        a.Uvs = Chunk<float>("uvs");
        a.Region = Chunk<byte>("region");
        a.Index = Chunk<ushort>("index");
        a.SkinIndex = Chunk<byte>("skinIndex");
        a.SkinWeight = Chunk<byte>("skinWeight");
        a.JointBase = Chunk<float>("jointBase");
        a.TargetIndex = Chunk<ushort>("targetIndex");
        a.TargetDelta = Chunk<short>("targetDelta");
        a.TargetJoints = Chunk<float>("targetJoints");
        var pool = Chunk<ushort>("landmarks");
        foreach (var lm in h.GetProperty("landmarks").EnumerateObject())
        {
            int offset = lm.Value[0].GetInt32(), count = lm.Value[1].GetInt32();
            a.Landmarks[lm.Name] = pool.AsSpan(offset, count).ToArray();
        }
        return a;
    }

    // ------------------------------------------------------------ shared tables, built once

    int[]? _nbStart, _nbList;
    /// <summary>Welded vertex neighbours, compressed rows: <c>start[v]..start[v+1]</c> into list.</summary>
    public (int[] start, int[] list) Neighbours()
    {
        if (_nbStart is not null) return (_nbStart, _nbList!);
        int n = Welded;
        var sets = new HashSet<int>[n];
        for (int v = 0; v < n; v++) sets[v] = new HashSet<int>(8);
        for (int t = 0; t < Index.Length; t += 3)
        {
            int a = Remap[Index[t]], b = Remap[Index[t + 1]], c = Remap[Index[t + 2]];
            sets[a].Add(b); sets[a].Add(c);
            sets[b].Add(a); sets[b].Add(c);
            sets[c].Add(a); sets[c].Add(b);
        }
        var start = new int[n + 1];
        for (int v = 0; v < n; v++) start[v + 1] = start[v] + sets[v].Count;
        var list = new int[start[n]];
        for (int v = 0; v < n; v++) { int i = start[v]; foreach (var u in sets[v]) list[i++] = u; }
        _nbStart = start; _nbList = list;
        return (start, list);
    }

    float[]? _faceSkin;
    /// <summary>Per welded vertex, how much it is the head's skin (head-bone weight squared; 0 in the sockets and mouth).</summary>
    public float[] FaceSkin()
    {
        if (_faceSkin is not null) return _faceSkin;
        var hit = new float[Welded];
        int head = Array.IndexOf(Bones, "head");
        for (int v = 0; v < Welded; v++)
        {
            float w = 0;
            for (int k = 0; k < 4; k++) if (SkinIndex[v * 4 + k] == head) w += SkinWeight[v * 4 + k] / 255f;
            hit[v] = w * w;
        }
        int rHead = RegionId("head"), rBody = RegionId("body");
        for (int r = 0; r < Remap.Length; r++)
            if (Region[r] != rHead && Region[r] != rBody) hit[Remap[r]] = 0;
        return _faceSkin = hit;
    }

    /// <summary>Weight of bone b at welded vertex v, 0..1.</summary>
    public float BoneWeight(int v, int b)
    {
        float w = 0;
        for (int k = 0; k < 4; k++) if (SkinIndex[v * 4 + k] == b) w += SkinWeight[v * 4 + k] / 255f;
        return w;
    }
}

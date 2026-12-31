using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Godot;

namespace Hearth.People;

/// <summary>
/// The full meshes of a figure, in memory only while someone might see them. They are most of what a figure holds on the
/// card (its face moves alone are a copy of the body each), and from <see cref="NearReach"/> on none of it is drawn: the
/// lighter copies are. A figure the cache has on disk comes without them; they are read on a worker when the camera comes
/// near and let go when it has been away a while. Until they are in, the lighter copies are drawn close by too.
/// </summary>
public partial class Figure
{
    /// <summary>A mesh with lighter copies: its node, the first of those, and what a live morph needs of it.</summary>
    readonly List<(MeshInstance3D Node, int Number, PackedMesh? Packed)> _near = new();
    string? _nearPath;
    bool _nearIn = true;
    Task<ArrayMesh?[]?>? _nearLoad;
    ulong _nearSeen;
    static readonly SemaphoreSlim OneAtATime = new(1);
    /// <summary>The game is closing: read no more back.</summary>
    public static volatile bool Closing;
    /// <summary>None is being read back.</summary>
    public static bool NoneReading => OneAtATime.CurrentCount > 0;

    /// <summary>From how close the full meshes are fetched: some way before the camera is where they take over.</summary>
    public static float NearReach => FigureMesh.NoLods ? float.PositiveInfinity : Reach(1) + 5;
    /// <summary>How much further off, and for how long, before they are let go.</summary>
    const float NearSlack = 4;
    const ulong NearHold = 4000;

    /// <summary>The full meshes are on their way.</summary>
    public bool NearPending => _nearLoad is not null;
    /// <summary>The full meshes are in.</summary>
    public bool NearIn => _nearIn;
    /// <summary>They could not be read back: only a new cut has them.</summary>
    public bool NearLost { get; private set; }

    void Near(MeshInstance3D node, FigureCut cut, int number, ArrayMesh mesh)
    {
        // (One with no first copy stays: the second is not made to be seen from as close as the full meshes are let go.)
        if (cut.LightMesh(number, 0) is null) return;
        _near.Add((node, number, MeshSource.LaidWith(mesh)));
        if (mesh.GetSurfaceCount() > 0) return;
        node.Mesh = null;
        _nearIn = false;
        _light[node][0].VisibilityRangeBegin = 0;
    }

    /// <summary>
    /// Told each frame how far off the camera is (0 for someone always wanted whole, such as the one with a portrait):
    /// fetches the full meshes, puts them on when they are read, or lets them go.
    /// </summary>
    public void KeepNear(float away)
    {
        if (_nearLoad is { IsCompleted: true } done) { _nearLoad = null; Lay(done); }
        var now = Godot.Time.GetTicksMsec();
        if (away < NearReach + NearSlack) _nearSeen = now;
        if (!_nearIn) { if (away < NearReach) Fetch(); return; }
        if (_nearPath is null || _live is not null || now - _nearSeen < NearHold || _near.Count == 0) return;
        // (The cut that made them may still be writing them.)
        if (!File.Exists(_nearPath)) { _nearSeen = now; return; }
        _nearIn = false;
        foreach (var (node, _, _) in _near)
        {
            _light[node][0].VisibilityRangeBegin = 0;
            var mesh = node.Mesh;
            node.Mesh = null;
            // (Nothing else holds it, but what this side keeps of it would hold the card's memory until the next collection.)
            mesh?.Dispose();
        }
    }

    /// <summary>A live morph is made from the full meshes: true once they are in.</summary>
    bool NearReady()
    {
        KeepNear(0);
        return _nearIn || NearLost;
    }

    void Fetch()
    {
        if (_nearLoad is not null || NearLost || _nearPath is not { } path) return;
        _nearLoad = Beside.Run(Task.Run(() =>
        {
            Quiet.Here();
            OneAtATime.Wait();
            try { return Closing ? null : FigureCache.TakeNear(path); }
            finally { OneAtATime.Release(); }
        }));
    }

    void Lay(Task<ArrayMesh?[]?> read)
    {
        if (!read.IsCompletedSuccessfully || read.Result is not { } meshes) { NearLost = true; return; }
        foreach (var (node, number, packed) in _near)
        {
            if (number >= meshes.Length || meshes[number] is not { } mesh) { NearLost = true; continue; }
            if (packed is not null) MeshSource.Lay(mesh, packed);
            node.Mesh = mesh;
            _light[node][0].VisibilityRangeBegin = node == Body ? Reach(1) : PieceFrom(node);
        }
        _nearIn = true;
        // (A figure read from disk had nothing to look these up in until now.)
        foreach (var (worn, at) in _onFace) FindMoves(worn, at);
        // (A mesh comes with its shapes at rest: the face and the hands as they are.)
        Array.Fill(_sent, -1);
        for (int i = 0; i < _face.Length; i++) Express((HumanMove)i, _face[i]);
        if (_left is { } left && _right is { } right) { (_left, _right) = (null, null); Hands(left, right); }
    }
}

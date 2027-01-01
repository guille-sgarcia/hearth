using System.Collections.Generic;
using Godot;
using Hearth.Core.Building;

namespace Hearth.View;

/// <summary>What a piece out on a slope stands on. While it is there no blades of grass grow in its place (<see cref="Tufts"/>).</summary>
public sealed partial class Footstone : Node3D
{
    static readonly HashSet<Footstone> Laid = new();
    /// <summary>Another number whenever one is laid or taken up.</summary>
    public static int Changes { get; private set; }

    public readonly Stand Stand;
    public Footstone(Stand stand) => Stand = stand;
    public Footstone() { }

    public static IEnumerable<Footstone> All => Laid;

    public override void _EnterTree() { Laid.Add(this); Changes++; }
    public override void _ExitTree() { Laid.Remove(this); Changes++; }
}

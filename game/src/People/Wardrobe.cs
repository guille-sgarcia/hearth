using System;
using System.Collections.Generic;
using Godot;

namespace Hearth.People;

/// <summary>A garment, shoe or hair mesh ready to skin to the figure's skeleton.</summary>
public sealed record SkinnedPiece(string Name, ArrayMesh Mesh, Material Material);

/// <summary>What the clothes and shoes give the figure.</summary>
public sealed class Dressing
{
    public readonly List<SkinnedPiece> Meshes = new();
    /// <summary>True where skin is well under cloth and need not be drawn (body metres).</summary>
    public Func<float, float, float, bool>? Covered;
    /// <summary>Sole points (rest body space) and their bones.</summary>
    public Vector3[] Soles = [];
    public int[] SoleBones = [];
    /// <summary>Solid things (garment fields) the hair must lie outside of, body metres.</summary>
    public readonly List<Field> Solids = new();
    /// <summary>The body's distance field (body metres), once made.</summary>
    public Field? BodyField;
    public Func<float, float, float, int[], float[], int>? Weigh;
    /// <summary>Bones the clothes add to the skeleton (a skirt's hem), indexed from Bone.Count on.</summary>
    public readonly List<ExtraBone> Bones = new();
    /// <summary>What swings those bones each frame.</summary>
    public readonly List<HairSwing> Swings = new();
}

/// <summary>Dresses a shaped person: the clothes (Outfit), the shoes (Shoes) and the sole points.</summary>
public static class Wardrobe
{
    public static Dressing Dress(ShapedPerson person)
    {
        var d = new Dressing();
        Outfit.Cut(person, d);
        Shoes.Make(person, d);
        if (d.Soles.Length == 0) SkinSoles(person, d);
        return d;
    }

    /// <summary>The bare feet's soles: the lowest skin of each foot (SOLE_BAND).</summary>
    static void SkinSoles(ShapedPerson person, Dressing d)
    {
        var P = person.Human.Positions;
        var soles = new List<Vector3>(); var bones = new List<int>();
        for (int v = 0; v < person.Human.Asset.Welded; v++)
        {
            int b = person.Major[v];
            if ((b == Bone.FootL || b == Bone.FootR) && P[v * 3 + 1] < 0.03f + person.Lift && (v % 3 == 0))
            {
                soles.Add(new Vector3(P[v * 3], P[v * 3 + 1], P[v * 3 + 2]));
                bones.Add(b);
            }
        }
        d.Soles = soles.ToArray();
        d.SoleBones = bones.ToArray();
    }
}

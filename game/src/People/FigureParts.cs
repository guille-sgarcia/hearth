using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Hearth.Core.Sim.Look;
using Hearth.People.LookData;

namespace Hearth.People;

/// <summary>
/// Everything a figure is made of before any Godot resource exists: the shaped body, its clothes, shoes
/// and hair as arrays, and the pose with its measuring sets. <see cref="Figure"/> makes the scene from
/// it; the motion meter and the tests skin it on the CPU.
/// </summary>
public sealed class FigureParts
{
    public required ShapedPerson Person;
    public required Posing Posing;
    public readonly Dressing Outfit = new();
    public HairBuild? Hair;
    /// <summary>Per welded body point: well under cloth, not drawn (null: nothing hidden).</summary>
    public bool[]? Hidden;

    public static FigureParts Of(Appearance look)
    {
        var person = PersonShape.ShapeKept(look, PersonShape.ShoeLift(look.ShoeStyle));
        return new FigureParts
        {
            Person = person,
            Posing = new Posing(person.Plan) { Skirted = look.BottomStyle is "skirt" or "mini" || People.Outfit.Gown(look.TopStyle), Short = look.BottomStyle == "mini" && !People.Outfit.Gown(look.TopStyle), Mouth = Lips(person) },
        };
    }

    static Godot.Vector3 Lips(ShapedPerson p)
    {
        var at = Godot.Vector3.Zero; var P = p.Human.Positions; var loop = p.Human.Asset.Landmarks["lipLoop"];
        foreach (var v in loop) at += new Godot.Vector3(P[v * 3], P[v * 3 + 1], P[v * 3 + 2]) / loop.Length;
        // (That is their inner edge. What meets in a kiss, and what a cup goes to, stands further out: full lips more than thin ones.)
        float front = at.Z; for (int v = 0; v < p.Human.Asset.Welded; v++) if (MathF.Abs(P[v * 3]) < 0.006f && MathF.Abs(P[v * 3 + 1] - at.Y) < 0.007f) front = MathF.Max(front, P[v * 3 + 2]);
        at.Z += (front - at.Z) * 0.16f;
        return at;
    }

    /// <summary>Cut the clothes, the shoes and the hair, side by side.</summary>
    public FigureParts Dress(Action<string>? mark = null)
    {
        var look = Person.Look;
        Outfit.Bones.AddRange(HalfJoints.Bones(Person.Plan.Joints));
        Outfit.Swings.Add(new HalfJoints(Posing));
        BodyFields.For(Person, Outfit);
        mark?.Invoke("body field");
        int hairBase = Bone.Count + People.Outfit.BoneCount(look);
        var hairTask = Task.Run(() => { using (Prof.Lap("hair (worker)")) return HairBuilder.Build(Person, Outfit, hairBase); });
        using (Prof.Lap("outfit (worker)")) Wardrobe.Dress(Person, Outfit);
        if (Outfit.Bones.Count != People.Outfit.BoneCount(look)) throw new InvalidOperationException("the clothes' bone count changed");
        mark?.Invoke("outfit");
        Hair = hairTask.Result;
        mark?.Invoke("hair");
        if (Outfit.Covered is { } covered)
        {
            var P = Person.Human.Positions;
            Hidden = new bool[Person.Human.Asset.Welded];
            // (Never a hand, nor a bare forearm: nothing here is a glove, but on a boy whose hands hang by his hips the shorts' own cover had a corner of
            // each, and there was a hole in the back of the hand.)
            bool bare = look.TopStyle is "tee" or "tank" or "dress";
            for (int v = 0; v < Hidden.Length; v++)
                Hidden[v] = !(Person.Major[v] is Bone.HandL or Bone.HandR || bare && Person.Major[v] is Bone.ForeL or Bone.ForeR) && covered(P[v * 3], P[v * 3 + 1], P[v * 3 + 2]);
        }
        Posing.Room = new ArmRoom(Person);
        Posing.Sets = BodySets.Of(Person, Outfit.Soles, Outfit.SoleBones);
        return this;
    }

    /// <summary>Whether a triangle of the body is drawn (one with all its points well under cloth is not).</summary>
    public bool Shows(int triangle)
    {
        if (Hidden is not { } hidden) return true;
        var a = Person.Human.Asset;
        return !(hidden[a.Remap[a.Index[triangle * 3]]] && hidden[a.Remap[a.Index[triangle * 3 + 1]]] && hidden[a.Remap[a.Index[triangle * 3 + 2]]]);
    }

    /// <summary>The bones the clothes and the hair add, in order from <see cref="Bone.Count"/> on.</summary>
    public List<ExtraBone> ExtraBones()
    {
        var extra = new List<ExtraBone>(Outfit.Bones);
        if (Hair is not null) extra.AddRange(Hair.Bones);
        return extra;
    }

    public IEnumerable<SkinnedPiece> Pieces()
    {
        foreach (var p in Outfit.Meshes) yield return p;
        if (Hair is not null) foreach (var p in Hair.Meshes) yield return p;
    }
}

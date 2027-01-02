using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.People;
using Hearth.People.LookData;
using Xunit;

namespace Hearth.Tests.Anim;

/// <summary>What a look puts on the head is really there: beards, piercings, each ear's own earring, hats.</summary>
public class FaceWearTests
{
    static FigureParts Dressed(string look)
    {
        BodiesInMotionTests.Person("jeans");
        return FigureParts.Of(Appearance.FromJson(look)).Dress();
    }

    static Vector3[] Skin(FigureParts parts)
    {
        var P = parts.Person.Human.Positions;
        return Enumerable.Range(0, parts.Person.Human.Asset.Welded).Select((v) => new Vector3(P[v * 3], P[v * 3 + 1], P[v * 3 + 2])).ToArray();
    }

    static MeshData? Piece(FigureParts parts, string name) => parts.Pieces().SingleOrDefault((p) => p.Name == name)?.Data;

    [Theory]
    [InlineData("masculine")]
    [InlineData("feminine")]
    public void ABeardGrowsWhereItsStyleSaysAndNowhereElse(string frame)
    {
        foreach (var style in new[] { "stubble", "moustache", "goatee", "strap", "sideburns", "short", "full" })
        {
            var look = Appearance.FromJson("{\"frame\":\"" + frame + "\",\"hair\":\"crop\",\"facialHair\":\"" + style + "\"}");
            BodiesInMotionTests.Person("jeans");
            var person = PersonShape.ShapeKept(look, 0);
            var beard = new Beard(person); var spots = new FaceSpots(person);
            float On(float x, float y) => beard.Cover(spots.Front(x, y).At);
            string at = $"{frame} {style}: ";
            Assert.True(On(0, (spots.LipTop + spots.LipLow) / 2) < 0.05f, at + "on the lips");
            Assert.True(On(0, spots.Tip.Y) < 0.05f, at + "on the nose");
            Assert.True(On(0, spots.EyeY + 0.04f) < 0.05f, at + "on the forehead");
            Assert.True(On(0.03f, spots.EyeY - 0.022f) < 0.05f, at + "under the eye");
            bool lip = style is not ("strap" or "sideburns"), chin = style is not ("moustache" or "sideburns");
            float onLip = On(0.012f, (spots.LipEdge(0.012f, true) + spots.NoseBase) / 2 + 0.001f), onChin = On(0, spots.Chin + 0.006f);
            Assert.True(lip ? onLip > 0.5f : onLip < 0.1f, $"{at}lip {onLip}");
            Assert.True(chin ? onChin > 0.5f : onChin < 0.1f, $"{at}chin {onChin}");
        }
    }

    [Fact]
    public void ALongerBeardIsHairOnTheSkinAndMovesWithTheMouth()
    {
        Assert.Null(Piece(Dressed("{\"frame\":\"masculine\",\"facialHair\":\"stubble\"}"), "beard"));
        var parts = Dressed("{\"frame\":\"masculine\",\"hair\":\"crop\",\"facialHair\":\"full\"}");
        var beard = Piece(parts, "beard")!;
        var skin = Skin(parts);
        Assert.InRange(beard.Index.Length / 3, 4000, 40000);
        Assert.Equal(beard.Verts.Length, beard.Follow!.Length);
        for (int v = 0; v < beard.Verts.Length; v += 37)
        {
            float off = beard.Verts[v].DistanceTo(skin[beard.Follow[v]]);
            Assert.True(off < 0.04f, $"point {v % 6} of a hair is {off * 1000:0} mm from its own skin");
            // (Its root is the first of its three rows of two: it is on the skin, and follows as near a point of it as any.)
            if (v % 6 >= 2) continue;
            float near = skin.Min(p => p.DistanceTo(beard.Verts[v]));
            Assert.True(near < 0.012f && off < near + 0.004f * Style.Head, $"a hair's root is {off * 1000:0} mm from its own skin and {near * 1000:0} mm from any");
        }
    }

    [Theory]
    [InlineData("noseL", "stud", 1)]
    [InlineData("noseR", "ring", -1)]
    [InlineData("septum", "ring", 0)]
    [InlineData("septum", "stud", 0)]
    [InlineData("browPierceL", "stud", 1)]
    [InlineData("browPierceR", "ring", -1)]
    [InlineData("lipPierce", "stud", 0)]
    [InlineData("lipPierce", "ring", 0)]
    [InlineData("lipPierce", "side", 1)]
    public void APiercingGoesThroughTheSkinWhereItBelongs(string key, string item, int side)
    {
        foreach (var frame in new[] { "feminine", "masculine" })
        {
            var parts = Dressed("{\"frame\":\"" + frame + "\",\"hair\":\"crop\",\"" + key + "\":\"" + item + "\"}");
            var metal = Piece(parts, "piercings")!;
            var spots = new FaceSpots(parts.Person); var skin = Skin(parts);
            var mid = metal.Verts.Aggregate(Vector3.Zero, (a, b) => a + b) / metal.Verts.Length;
            string at = $"{frame} {key} {item} at {mid}: ";
            if (side == 0) Assert.True(MathF.Abs(mid.X) < 0.006f, at + "not on the middle");
            else Assert.True(mid.X * side > 0.006f, at + "on the wrong side");
            var (lo, hi) = key.StartsWith("brow", StringComparison.Ordinal) ? (spots.EyeY + 0.006f, spots.EyeY + 0.035f)
                : key == "lipPierce" ? (spots.LipLow - 0.009f, spots.MouthY + 0.003f) : (spots.NoseBase - 0.011f, spots.Tip.Y + 0.008f);
            Assert.True(mid.Y > lo && mid.Y < hi, $"{at}height not in {lo:0.0000}..{hi:0.0000}");
            float near = metal.Verts.Min((p) => skin.Min((q) => q.DistanceTo(p))), far = metal.Verts.Max((p) => skin.Min((q) => q.DistanceTo(p)));
            Assert.True(near < 0.003f && far < 0.012f, $"{at}{near * 1000:0.0}..{far * 1000:0.0} mm off the skin");
            // Some of it stands out in front, where it is seen.
            Assert.True(metal.Verts.Any((p) => !Inside(parts, p)), at + "buried");
            Assert.NotNull(metal.Follow);
        }
    }

    static bool Inside(FigureParts parts, Vector3 p) => parts.Outfit.BodyField!.Sample(p.X, p.Y, p.Z) < 0;

    [Fact]
    public void EachEarWearsItsOwn()
    {
        var parts = Dressed("{\"hair\":\"tie\",\"earL\":\"drop\",\"earR\":\"chain\",\"earLColor\":\"#d4b26a\",\"earRColor\":\"#c9ccd2\"}");
        var left = Piece(parts, "earrings")!; var right = Piece(parts, "earring right")!;
        Assert.True(left.Verts.All((v) => v.X > 0)); Assert.True(right.Verts.All((v) => v.X < 0));
        // Both hang below the lobe.
        var spots = new FaceSpots(parts.Person);
        float dropped = spots.Lobe.Y - left.Verts.Min((v) => v.Y), chained = spots.Lobe.Y - right.Verts.Min((v) => v.Y);
        Assert.True(dropped > 0.008f && chained > 0.015f, $"{dropped * 1000:0.0} and {chained * 1000:0.0} mm below the lobe");
        // One ear alone, and none on the other.
        var one = Dressed("{\"hair\":\"tie\",\"earL\":\"none\",\"earR\":\"huggie\"}");
        Assert.True(one.Pieces().Where((p) => p.Name.StartsWith("earring", StringComparison.Ordinal)).All((p) => p.Data!.Verts.All((v) => v.X < 0)));
    }

    [Theory]
    [InlineData("helix")]
    [InlineData("cuff")]
    [InlineData("tragus")]
    public void AnUpperEarPieceIsOnTheEar(string item)
    {
        var parts = Dressed("{\"hair\":\"tie\",\"earUpL\":\"" + item + "\",\"earUpR\":\"" + item + "\"}");
        var metal = Piece(parts, "ear rings")!;
        var spots = new FaceSpots(parts.Person); var skin = Skin(parts);
        foreach (var side in new[] { 1, -1 })
        {
            var mine = metal.Verts.Where((v) => v.X * side > 0).ToArray();
            Assert.NotEmpty(mine);
            var mid = mine.Aggregate(Vector3.Zero, (a, b) => a + b) / mine.Length;
            Assert.True(mid.Y > spots.Lobe.Y + 0.008f && mid.Y < spots.Lobe.Y + 0.06f * Style.Head, $"{item} at {mid}, lobe {spots.Lobe}");
            Assert.True(mine.Min((p) => skin.Min((q) => q.DistanceTo(p))) < 0.003f, item);
            Assert.Contains(mine, (p) => !Inside(parts, p));
        }
    }

    [Theory]
    [InlineData("knit", "tie")]
    [InlineData("cap", "crop")]
    [InlineData("brim", "long")]
    [InlineData("knit", "curls")]
    public void AHatIsOutsideTheHeadAndTheHairIsUnderIt(string style, string hair)
    {
        var parts = Dressed("{\"hair\":\"" + hair + "\",\"hat\":\"" + style + "\"}");
        var hat = Piece(parts, "hat")!;
        int inside = hat.Verts.Count((v) => Inside(parts, v));
        Assert.True(inside < hat.Verts.Length / 100, $"{inside} of {hat.Verts.Length} points of the hat are in the head");
        // Straight up from the middle of the crown there is hat, and no hair above it.
        float top = hat.Verts.Max((v) => v.Y);
        var skin = Skin(parts);
        Assert.InRange(top - skin.Max((q) => q.Y), 0.002f, 0.045f);
        var hatAt = new Hat3(hat);
        foreach (var piece in parts.Hair!.Meshes)
        {
            var hairs = piece.Data!.Verts;
            int out_ = hairs.Count(hatAt.Through);
            Assert.True(out_ < hairs.Length * 0.01f, $"{piece.Name}: {out_} of {hairs.Length} points through the {style}");
        }
        // It is worn over the forehead and clear of the eyes.
        Assert.True(hat.Verts.Where((v) => v.Z > parts.Person.EyeL.Z && MathF.Abs(v.X) < 0.02f).Min((v) => v.Y) > parts.Person.EyeL.Y + 0.012f);
    }

    /// <summary>The upper crown of a hat as the furthest it reaches by direction from its middle.</summary>
    sealed class Hat3
    {
        readonly Vector3 _c; readonly Dictionary<(int, int), float> _reach = new();
        readonly float _low;
        public Hat3(MeshData hat)
        {
            float top = hat.Verts.Max((v) => v.Y); var upper = hat.Verts.Where((v) => v.Y > top - 0.05f).ToArray();
            _c = new Vector3(0, top - 0.12f, upper.Average((v) => v.Z)); _low = top - 0.045f;
            foreach (var v in upper) { var (k, r) = Way(v); _reach[k] = MathF.Max(_reach.GetValueOrDefault(k), r); }
        }
        ((int, int), float) Way(Vector3 v) { var d = v - _c; float r = d.Length(); return (((int)MathF.Floor(d.X / r * 7), (int)MathF.Floor(d.Z / r * 7)), r); }
        public bool Through(Vector3 v)
        {
            if (v.Y < _low) return false;
            var (k, r) = Way(v);
            return !_reach.TryGetValue(k, out var most) || r > most + 0.001f;
        }
    }
}

using System.Linq;
using System.Numerics;
using Hearth.Core.View;
using Xunit;

namespace Hearth.Core.Tests.View;

public class CreasesTests
{
    static readonly Vector3[] Corners = Enumerable.Range(0, 8).Select((i) => new Vector3((i & 1) * 2 - 1, ((i >> 1) & 1) * 2 - 1, ((i >> 2) & 1) * 2 - 1)).ToArray();
    static readonly int[] Box = { 0, 2, 3, 0, 3, 1, 4, 5, 7, 4, 7, 6, 0, 1, 5, 0, 5, 4, 2, 6, 7, 2, 7, 3, 0, 4, 6, 0, 6, 2, 1, 3, 7, 1, 7, 5 };

    [Fact]
    public void ABoxWithSharedCornersGetsFlatFaces()
    {
        var cut = Creases.Split(Corners, Corners.Select(Vector3.Normalize).ToArray(), Box, 40)!;
        Assert.NotNull(cut);
        Assert.Equal(24, cut.From.Length);
        Assert.Equal(Box.Length, cut.Index.Length);
        for (var k = 0; k < Box.Length; k++) Assert.Equal(Box[k], cut.From[cut.Index[k]]);
        foreach (var normal in cut.Normal) Assert.Equal(1f, new[] { normal.X, normal.Y, normal.Z }.Max(System.MathF.Abs), 4);
        // Every face looks out, whichever way it is wound.
        for (var i = 0; i < cut.From.Length; i++) Assert.True(Vector3.Dot(cut.Normal[i], Corners[cut.From[i]]) > 0);
        var backwards = Box.Chunk(3).SelectMany((t) => new[] { t[0], t[2], t[1] }).ToArray();
        var other = Creases.Split(Corners, Corners.Select(Vector3.Normalize).ToArray(), backwards, 40)!;
        for (var i = 0; i < other.From.Length; i++) Assert.True(Vector3.Dot(other.Normal[i], Corners[other.From[i]]) > 0);
    }

    [Fact]
    public void ARoundPostStaysRoundAndItsEndsAreFlat()
    {
        const int sides = 16;
        var at = Enumerable.Range(0, sides * 2).Select((i) => new Vector3(System.MathF.Cos(i / 2 * System.MathF.Tau / sides), i % 2, System.MathF.Sin(i / 2 * System.MathF.Tau / sides))).ToList();
        var normal = at.Select((p) => Vector3.Normalize(new Vector3(p.X, p.Y > 0.5f ? 0.7f : -0.7f, p.Z))).ToList();
        var index = Enumerable.Range(0, sides).SelectMany((i) => new[] { i * 2, i * 2 + 1, (i * 2 + 3) % (sides * 2), i * 2, (i * 2 + 3) % (sides * 2), (i * 2 + 2) % (sides * 2) }).ToList();
        for (var i = 1; i < sides - 1; i++) index.AddRange(new[] { 1, i * 2 + 1, i * 2 + 3 });
        var cut = Creases.Split(at, normal, index, 40)!;
        for (var i = 0; i < cut.From.Length; i++)
        {
            var (n, p) = (cut.Normal[i], at[cut.From[i]]);
            if (System.MathF.Abs(n.Y) > 0.5f) Assert.Equal(1f, n.Y, 3);
            else Assert.True(Vector3.Dot(n, new Vector3(p.X, 0, p.Z)) > 0.99f);
        }
    }

    [Fact]
    public void AMeshThatIsRightIsLeftAlone()
    {
        var flat = new[] { new Vector3(0, 0, 0), new Vector3(1, 0, 0), new Vector3(0, 0, 1) };
        Assert.Null(Creases.Split(flat, Enumerable.Repeat(Vector3.UnitY, 3).ToArray(), new[] { 0, 1, 2 }, 40));
        Assert.Null(Creases.Split(flat, flat, System.Array.Empty<int>(), 40));
    }
}

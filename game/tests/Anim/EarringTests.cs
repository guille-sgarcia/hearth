using System;
using System.Linq;
using Godot;
using Hearth.People;
using Hearth.People.LookData;
using Xunit;

namespace Hearth.Tests.Anim;

/// <summary>Earrings hang at the lobes, outside the ear, where they can be seen.</summary>
public class EarringTests
{
    [Theory]
    [InlineData("studs")]
    [InlineData("hoops")]
    public void EarringsStandOutsideTheLobe(string kind)
    {
        BodiesInMotionTests.Person("jeans");
        var look = Appearance.FromJson("{\"hair\":\"tie\",\"earrings\":\"" + kind + "\"}");
        var parts = FigureParts.Of(look).Dress();
        var data = parts.Pieces().Single((p) => p.Name == "earrings").Data!;
        var P = parts.Person.Human.Positions;
        var skin = Enumerable.Range(0, P.Length / 3).Select((v) => new Vector3(P[v * 3], P[v * 3 + 1], P[v * 3 + 2])).ToArray();
        foreach (var side in new[] { 1, -1 })
        {
            var ring = data.Verts.Where((v) => v.X * side > 0).ToArray();
            Assert.NotEmpty(ring);
            var lobe = parts.Person.Human.Asset.Landmarks[side > 0 ? "earLobeL" : "earLobeR"].Select((v) => skin[v]).ToArray();
            var mid = lobe.Aggregate(Vector3.Zero, (a, b) => a + b) / lobe.Length;
            var near = ring.Min((r) => r.DistanceTo(mid));
            // How far the outermost part stands out from the skin around it.
            var most = ring.OrderByDescending((r) => r.X * side).First();
            var about = skin.Where((p) => p.X * side > 0 && new Vector2(p.Y - most.Y, p.Z - most.Z).Length() < 0.004f).Select((p) => p.X * side).DefaultIfEmpty(-1).Max();
            var text = $"{kind} side {side}: ring x {ring.Min((r) => r.X * side):0.0000}..{ring.Max((r) => r.X * side):0.0000} y {ring.Min((r) => r.Y):0.0000}..{ring.Max((r) => r.Y):0.0000} z {ring.Min((r) => r.Z):0.0000}..{ring.Max((r) => r.Z):0.0000}; lobe {mid}; skin there {about:0.0000}; near {near:0.0000}";
            Assert.True(near < 0.012f && most.X * side > about + 0.0008f, text);
        }
    }
}

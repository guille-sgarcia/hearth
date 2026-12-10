using System.Collections.Generic;
namespace Hearth.People;

public sealed class HairSwing { public void Tick(float dt, Person person) { } }
public sealed class HairBuild { public readonly List<SkinnedPiece> Meshes = new(); public HairSwing? Swing; }
public static class HairBuilder
{
    public static HairBuild? Build(ShapedPerson person, Dressing d) => null;
}

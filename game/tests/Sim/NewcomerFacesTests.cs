using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Creator;
using Hearth.Core.Menu;
using Hearth.Core.Sim;
using Hearth.Core.Sim.Look;
using Xunit;

namespace Hearth.Core.Tests.Sim;

/// <summary>Whoever the stories make has a face of their own from the first minute, and keeps it through a save.</summary>
[Collection("Walk field")]
public class NewcomerFacesTests
{
    static Dictionary<string, string?> Faces(World world) => world.Agents.Select((agent) => (agent.Id, agent.Look?.Person?.Head))
        .Concat((world.Life?.Family?.Infants ?? new()).Select((infant) => (infant.Id, infant.Look?.Person?.Head))).ToDictionary((one) => one.Id, (one) => one.Head);

    static void Kept(World world, Dictionary<string, string?> faces)
    {
        var back = Faces(SaveFormat.LoadWorld(SaveFormat.SaveWorld(world, "x")));
        Assert.All(faces, (one) => Assert.Equal(one.Value, back[one.Key]));
    }

    [Fact]
    public void EverybodyOfAFreshLaneHasAFaceTheLittleOnesToo()
    {
        var little = 0;
        for (var seed = 1; seed <= 20; seed++)
        {
            var world = Casts.CreateLane(seed);
            var faces = Faces(world);
            Assert.All(faces, (one) => Assert.True(Heads.Read(one.Value) != null, $"{one.Key} on lane {seed} has no face"));
            little += world.Life!.Family!.Infants.Count;
            Kept(world, faces);
        }
        Assert.True(little > 0, "no lane had a little one, so nothing was asked about them");
    }

    [Fact]
    public void AHouseholdOfOnesOwnHasFacesAndTheBabyTakesAfterItsParents()
    {
        var plan = HouseholdPlan.Fresh(4).Add(5, 31).Add(7, 2).Relate(0, 1, "partners").Relate(0, 2, "parent").Relate(1, 2, "parent");
        var world = NewGames.Begin(new NewGame(NewGames.CLASSIC, NewGames.CLASSIC_SEED) { Own = plan }, 0.5);
        var baby = Assert.Single(world.Life!.Family!.Infants);
        var parents = Family.PersonOf(world, baby.Id)!.Parents.Select((id) => Heads.Read(world.Agents.Single((agent) => agent.Id == id).Look!.Person.Head)!).ToList();
        Assert.Equal(2, parents.Count);
        var face = Heads.Read(baby.Look!.Person.Head)!;
        Assert.True(Enumerable.Range(0, Heads.PARTS).Count((part) => parents.Any((parent) => parent[part] == face[part])) >= Heads.PARTS - 1);
        Kept(world, Faces(world).Where((one) => one.Value != null).ToDictionary((one) => one.Key, (one) => one.Value));
    }
}

using System;
using System.Linq;
using Hearth.Core.Building;
using Hearth.Core.Sim;
using Hearth.Core.Tests.Sim;
using Xunit;

namespace Hearth.Core.Tests.Review;

/// <summary>What this review found: each of these fails on e4c9b680 and says what a player sees.</summary>
[Collection("Walk field")]
public class ReviewFoundTests : IDisposable
{
    public void Dispose() { BuildLife.ResetPublished(); Occupy.SetWalkField(null); }

    static World Lane(double seed)
    {
        var world = CrimeSample.Lane(seed);
        world.Town!.Costs = true;
        Crime.SetDark(world, "everyone");
        world.Clock.TimeScale = Time.PACE_SCALE[3];
        return world;
    }

    static void Hold(World world, Case item, string kind, string shows, double strength, string who, string? holder, string text)
    {
        var clue = Crime.Leave(world, new Clue { CaseId = item.Id, Kind = kind, Shows = shows, Strength = strength, Points = who, Maker = who, Holder = holder, Source = "review", Text = text, Place = item.Place, X = item.X, Z = item.Z, Spot = $"{item.Place}/ground", At = item.At });
        (clue.State, clue.FoundBy, clue.FoundAt) = ("found", Crime.TOWN, Life.Now(world));
    }

    /// <summary>Lane 950189 in small: the one who was attacked says whom they looked in the face, and somebody else goes to jail for it.</summary>
    [Fact]
    public void NobodyIsConvictedWhenTheVictimSawAnother()
    {
        var world = Lane(61);
        var item = Crime.Happened(world, "attempt", Kit.P(world, "nia").HomeChunkId, 10, -17, 0, "nia", "ren");
        Crime.Reported(world, item, "nia");
        Hold(world, item, "seen", "chance", 0.95, "ren", "nia", "It was Ren. I looked Ren in the face");
        Hold(world, item, "quarrel", "motive", 0.55, "ren", "nia", "Ren and I have been at odds for a long while");
        foreach (var (strength, holder) in new[] { (0.55, "nia"), (0.62, "soren"), (0.62, "hugo") }) Hold(world, item, "quarrel", "motive", strength, "maren", holder, "I saw Maren have a row with Nia");
        Hold(world, item, "seen", "chance", 0.6, "maren", "tess", "I saw somebody by Maple House. I took it for Maren");
        Hold(world, item, "print", "chance", 0.4, "maren", null, "Another hand print, by the door");
        item.Statements.Add(new Statement { Id = "s900", Who = "maren", TakenBy = Crime.TOWN, Topic = "where", Way = "calm", Text = "I was at home", Claims = Kit.P(world, "maren").HomeChunkId, At = Life.Now(world) });
        Detecting.Name(world, item.Id, "maren", Crime.TOWN);
        var (custody, refused) = Law.Arrest(world, item.Id, "maren", Crime.TOWN);
        Assert.Null(refused);
        while (item.Hearing is { Guilty: null }) SimLoop.Simulate(world, 1);
        Assert.False(custody!.State == "jail", $"Maren was found guilty with {item.Hearing?.Proof} although Nia had said: It was Ren. I looked Ren in the face");
    }
}

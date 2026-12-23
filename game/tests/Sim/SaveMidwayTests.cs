using System;
using System.Linq;
using Hearth.Core.Sim;
using Xunit;
using SimAction = Hearth.Core.Sim.Action;

namespace Hearth.Core.Tests.Sim;

/// <summary>A save made in the middle of something: loaded, it is gone on with as it would have been.</summary>
[Collection("Walk field")]
public class SaveMidwayTests
{
    static bool Doing(World world, string what) => world.Agents.Any((agent) => Channels.ActivitiesOf(agent).Any((a) => what switch
    {
        "walking" => a.Type == "go" && a.Waypoints!.Count > 2,
        "riding" => a.Type == "ride",
        "sitting down" => a.Type == "use" && a.Stage == "enter",
        "asleep" => a.Type == "use" && a.Stage == "hold" && a.Verb == "sleep",
        "at work" => a.Type == "shift",
        "talking" => a.Type == "talk" && a.Remaining > 0,
        _ => false,
    }));

    [Theory]
    [InlineData("walking")]
    [InlineData("riding")]
    [InlineData("sitting down")]
    [InlineData("asleep")]
    [InlineData("at work")]
    [InlineData("talking")]
    public void AWorldSavedInTheMiddleOfItGoesOnTheSame(string what)
    {
        try
        {
            BuildLife.ResetPublished();
            var world = Worlds.CreateLane(11);
            void Step(World w)
            {
                w.Clock.TimeScale = Time.PACE_SCALE[3];
                if (w.Agents.FirstOrDefault((a) => a.Role == "player") is { } me) w.Watch = new Watch { X = me.X, Z = me.Z };
                SimLoop.Simulate(w, 1);
            }
            var steps = 0;
            for (; steps < 4000 && !Doing(world, what); steps++) Step(world);
            Assert.True(Doing(world, what), $"nobody was {what} in {steps} steps");
            var text = SaveFormat.SaveWorld(world, "x");
            var copy = SaveFormat.LoadWorld(text);
            Assert.Null(Soak.Difference(text, SaveFormat.SaveWorld(copy, "x")));
            Assert.True(Doing(copy, what));
            for (var i = 0; i < 400; i++)
            {
                Step(world);
                Step(copy);
                if (i % 10 == 9 && Soak.Difference(SaveFormat.SaveWorld(world, "x"), SaveFormat.SaveWorld(copy, "x")) is { } parted) Assert.Fail($"{i + 1} steps on, at {Time.FormatClock(world.Clock.Minute)}: {parted}");
            }
        }
        finally
        {
            BuildLife.ResetPublished();
            Hearth.Core.Building.Occupy.SetWalkField(null);
        }
    }
}

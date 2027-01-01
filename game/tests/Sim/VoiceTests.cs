using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Sim;
using Xunit;

namespace Hearth.Core.Tests.Sim;

/// <summary>Whoever a story quotes sounds like themselves (<see cref="Voice"/>).</summary>
public class VoiceTests
{
    [Fact]
    public void AgeSpeaksFirstAndThenNature()
    {
        var world = Worlds.CreateLane(7);
        Life.Ensure(world);
        var one = world.Agents.First((agent) => agent.Id == "nia");
        string Of(double years, double sociable, double diligent, double playful, params string[] known)
        {
            one.AgeYears = years;
            one.Traits = new Traits { Sociability = sociable, Diligence = diligent, Playfulness = playful, Neatness = 0.5 };
            one.Life!.Traits = known.ToList();
            return Voice.Of(one);
        }
        Assert.Equal("child", Of(9, 0.9, 0.9, 0.9));
        Assert.Equal("teen", Of(15, 0.1, 0.9, 0.1));
        Assert.Equal(("gruff", "old"), (Of(70, 0.2, 0.5, 0.5), Of(70, 0.9, 0.5, 0.5)));
        Assert.Equal(("shy", "keen", "wag", "plain"), (Of(30, 0.1, 0.5, 0.5), Of(30, 0.5, 0.95, 0.4), Of(30, 0.6, 0.4, 0.95), Of(30, 0.6, 0.4, 0.4)));
        Assert.Equal(("shy", "keen"), (Of(30, 0.6, 0.4, 0.4, "anxious"), Of(30, 0.6, 0.4, 0.4, "ambitious")));
        // The line for the voice, or its nearest, or the plain one.
        Of(15, 0.5, 0.5, 0.5);
        Assert.Equal("c", Voice.Say(one, "p", ("child", "c"), ("old", "o")));
        Of(70, 0.1, 0.5, 0.5);
        Assert.Equal("o", Voice.Say(one, "p", ("child", "c"), ("old", "o")));
        Of(30, 0.6, 0.4, 0.4);
        Assert.Equal("p", Voice.Say(one, "p", ("child", "c"), ("old", "o")));
    }
}

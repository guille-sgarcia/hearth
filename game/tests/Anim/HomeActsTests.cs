using System;
using Hearth.Anim;
using Hearth.Core.Sim;
using Hearth.People;
using Xunit;

namespace Hearth.Tests.Anim;

/// <summary>What they do at home with things that answer: food gets less, the handset leaves its stand and comes back.</summary>
public class HomeActsTests
{
    /// <summary>A meal gets less with the bites, never more, and is gone at the end, whatever time there is for it.</summary>
    [Theory]
    [InlineData(4f)]
    [InlineData(20f)]
    public void AMealIsEaten(float seconds)
    {
        var acts = new ActPlayer(5); var shots = new OneShots();
        acts.Play(Acts.ById("eat"));
        float was = 0; bool some = false;
        for (float t = 0; t < seconds; t += 1 / 60f)
        {
            acts.Left = seconds - t;
            acts.Step(1 / 60f, shots, true); shots.Tick(1 / 60f);
            Assert.True(acts.Eaten >= was);
            was = acts.Eaten;
            some |= was is > 0.05f and < 0.95f;
        }
        Assert.True(some);
        Assert.InRange(was, 0.9f, 1);
        acts.Play(Acts.ById("sit"));
        Assert.Equal(0, acts.Eaten);
    }

    [Fact]
    public void OnePartOfAMealGoesAfterAnother()
    {
        for (float gone = 0; gone <= 1; gone += 0.01f)
            for (int i = 1; i < 3; i++) Assert.True(Person.Left(gone, i, 3) >= Person.Left(gone, i - 1, 3));
        Assert.Equal(1, Person.Left(0, 0, 3));
        Assert.Equal(0, Person.Left(1, 2, 3));
    }

    /// <summary>Taken, held and put back once each in a call of three seconds and of ten: it is on its stand at both ends.</summary>
    [Theory]
    [InlineData(3.3f)]
    [InlineData(10f)]
    public void TheHandsetGoesBackOnItsStand(float seconds)
    {
        var acts = new ActPlayer(2); var shots = new OneShots();
        acts.Play(Acts.ById("telephone"));
        int taken = 0, back = 0; bool had = false; float held = 0;
        for (float t = 0; t < seconds; t += 1 / 60f)
        {
            acts.Left = seconds - t;
            acts.Step(1 / 60f, shots, true); shots.Tick(1 / 60f);
            bool has = acts.Has && Array.IndexOf(acts.With, "receiver") >= 0;
            if (has && !had) taken++;
            if (!has && had) back++;
            if (has) held += 1 / 60f;
            had = has;
        }
        Assert.Equal((1, 1), (taken, back));
        Assert.True(held > seconds * 0.5f, $"{held} s of {seconds}");
    }
}

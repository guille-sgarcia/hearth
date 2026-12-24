using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using Hearth.Anim;
using Hearth.Core.Sim;
using Hearth.MotionTool;
using Hearth.People;
using Xunit;

namespace Hearth.Tests.Anim;

/// <summary>What people do has a body: the core's table answers for everything the sim can ask, names nothing the view lacks, and the clips keep the hands on what they work with and the feet on the floor.</summary>
public class ActsTests
{
    // ---- the table

    [Fact]
    public void EveryOfferHasAnAct()
    {
        var uses = Acts.Uses.ToList();
        Assert.True(uses.Count > 40, $"only {uses.Count} offers walked");
        foreach (var (fixture, clip, label) in uses)
            foreach (var roll in new[] { 0.1, 0.9 })
                Assert.True(Acts.ForUse(clip, fixture, label, roll).Id != "standing", $"\"{label}\" at a {fixture} ({clip}) has no body of its own");
    }

    [Fact]
    public void EveryTopicToneSightFeelingAndHappeningHasOne()
    {
        foreach (var topic in Topics.ALL)
            foreach (var roll in new[] { 0.1, 0.9 })
            {
                Assert.NotEqual("", Acts.Says(topic, roll).Clip);
                foreach (var how in Acts.REACTIONS) Assert.NotEqual("", Acts.Hears(topic, how, roll).Clip);
            }
        foreach (var kind in Acts.SIGHTS) Assert.NotEqual("", Acts.Sees(kind).Clip);
        foreach (var at in Acts.LINGERS) Assert.False(Acts.ForAction("linger", at).Still);
        foreach (var feels in Moods.EMOTIONS)
            foreach (var seated in new[] { false, true })
                Assert.False(Acts.Idle(feels, 1, seated).Still, feels);
        Assert.Equal("row", Acts.ForTone("fight", true)!.Id);
        Assert.Equal("arms folded", Acts.ForTone("fight", false)!.Id);
        Assert.Null(Acts.ForTone("chat", true));
    }

    [Fact]
    public void TheWeatherComesBeforeTheMoodAndTheMoodBeforeTheirNature()
    {
        var playful = new Traits { Playfulness = 0.9, Neatness = 0.5, Sociability = 0.5 };
        Assert.Equal("cold", Acts.Idle("cheerful", 1, false, true, -2, playful).Id);
        Assert.Equal("hot", Acts.Idle("tired", 1, false, true, 31, playful).Id);
        Assert.Equal("tired", Acts.Idle("tired", 1, false, false, -2, playful).Id);
        Assert.Equal("playful", Acts.Idle("content", 1, false, false, 15, playful).Id);
        Assert.Equal("easy", Acts.Idle("tired", 0.1, false).Id);
    }

    [Fact]
    public void EverythingTheTableNamesIsThere()
    {
        var (clips, tools, faces) = Acts.Named();
        foreach (var clip in clips) Assert.True(ActClips.All.ContainsKey(clip), $"no clip \"{clip}\"");
        foreach (var tool in tools) Assert.True(Tools.All.ContainsKey(tool), $"no tool \"{tool}\"");
        foreach (var face in faces) Assert.True(ActFaces.All.ContainsKey(face), $"no face \"{face}\"");
        string root = AppContext.BaseDirectory;
        while (!Directory.Exists(Path.Combine(root, "public/models"))) root = Path.GetDirectoryName(root)!;
        foreach (var tool in Tools.All.Values) Assert.True(File.Exists(Path.Combine(root, "public/models", tool.Model)), tool.Model);
        foreach (var act in MotionScript.Everyone())
        {
            foreach (var move in act.Moves) Assert.True(ActClips.For(move.Clip).Loop, $"{act.Id}: \"{move.Clip}\" is held, so it has to go round");
            foreach (var aside in act.Asides) Assert.False(ActClips.For(aside.Clip).Loop, $"{act.Id}: \"{aside.Clip}\" is played once");
        }
    }

    // ---- the clips

    [Fact]
    public void ClipsBeginAndEndAtNothingAndNeverJump()
    {
        var d = new PoseDelta(); var was = new PoseDelta();
        foreach (var clip in ActClips.All.Values)
        {
            int steps = (int)(clip.Seconds * 120);
            if (!clip.Loop)
            {
                foreach (var t in new[] { 0f, 1f }) { d.Clear(); clip.Sample(t, d); Assert.True(d.Rot.All(r => MathF.Abs(r) < 1e-3f) && d.Aims.All(a => a.W < 1e-3f), $"{clip.Name} at {t}"); }
            }
            for (int i = 0; i <= steps; i++)
            {
                d.Clear(); clip.Sample(i / (float)steps, d);
                if (i > 0)
                {
                    for (int r = 0; r < d.Rot.Length; r++) Assert.True(MathF.Abs(d.Rot[r] - was.Rot[r]) < 0.09f, $"{clip.Name} at {i / (float)steps:0.00}: bone {r / 3} turns {MathF.Abs(d.Rot[r] - was.Rot[r]):0.000} in 1/120 s");
                    // (No hand goes faster than 2.5 m/s to a place, and none is snatched there.)
                    for (int a = 0; a < d.Aims.Count; a++)
                    {
                        Assert.True((d.Aims[a].At - was.Aims[a].At).Length() < 2.5f / 120, $"{clip.Name} at {i / (float)steps:0.00}: a hand moves {(d.Aims[a].At - was.Aims[a].At).Length() * 1000:0} mm in 1/120 s");
                        Assert.True(MathF.Abs(d.Aims[a].W - was.Aims[a].W) < 0.06f, $"{clip.Name}: a hand snatched");
                    }
                }
                was.Clear(); was.Add(d, 1);
            }
        }
    }

    /// <summary>Hands on the spoon and the pan's handle, the plate's fork, the keys: within a finger of where the clip has them, on a grown body of any build.</summary>
    [Theory]
    [InlineData("jeans")]
    [InlineData("shirt")]
    [InlineData("skirt-heavy")]
    [InlineData("dress-slim")]
    public void HandsAreOnTheWork(string look)
    {
        var parts = BodiesInMotionTests.Person(look);
        foreach (var move in new[] { "stir", "chop", "fork and plate", "type", "write", "read", "rub hands", "brush teeth" })
        {
            var (hand, where) = Contact.Worst(parts, MotionScript.Find("do " + move));
            Assert.True(hand < 0.03f, $"{look} {move}: a hand is {hand * 1000:0} mm from its place ({where})");
        }
    }

    [Theory]
    [InlineData("jeans")]
    [InlineData("shirt")]
    public void FeetStayWhereTheyStandWhateverTheBodyDoes(string look)
    {
        var parts = BodiesInMotionTests.Person(look);
        foreach (var move in new[] { "stir", "smooth sheet", "sweep", "groove", "squat", "sway close", "square up", "shiver" })
        {
            float slid = Contact.Slid(parts, MotionScript.Find("do " + move));
            Assert.True(slid < 0.012f, $"{look} {move}: a foot slides {slid * 1000:0} mm");
        }
    }
}

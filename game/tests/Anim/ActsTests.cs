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
    public void CupboardStaysOpenUntilThePlateIsOut()
    {
        var moves = Acts.ById("dish from the cupboard").Moves;
        Assert.Equal(0f, Answers.Door(moves[0].Clip, 0));
        Assert.Equal(1f, Answers.Door(moves[0].Clip, 1));
        Assert.Contains("plate in hand", moves[1].With);
        Assert.Equal(1f, Answers.Door(moves[1].Clip, ActClips.For(moves[1].Clip).Has));
        Assert.Equal(0f, Answers.Door(moves[1].Clip, 1));
        Assert.Equal(0f, Answers.Door(moves[2].Clip, 0));
    }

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
        var root = Hearth.Core.Tests.Building.Gltf.RepoRoot();
        foreach (var tool in Tools.All.Values) Assert.True(File.Exists(tool.Model.StartsWith("building/") ? Path.Combine(root, "src/building/assets", tool.Model[9..]) : Path.Combine(root, "public/models", tool.Model)), tool.Model);
        foreach (var act in MotionScript.Everyone())
        {
            foreach (var move in act.Moves) Assert.True(ActClips.For(move.Clip).Loop, $"{act.Id}: \"{move.Clip}\" is held, so it has to go round");
            foreach (var aside in act.Asides) Assert.False(ActClips.For(aside.Clip).Loop, $"{act.Id}: \"{aside.Clip}\" is played once");
        }
    }

    /// <summary>Whatever act a use turns out to be, the things for it were among those read on the way.</summary>
    [Fact]
    public void WhatAnActIsDoneWithIsKnownWhenTheySetOff()
    {
        foreach (var (fixture, clip, label) in Acts.Uses)
            for (var roll = 0.05; roll < 1; roll += 0.1)
            {
                Assert.Contains(Acts.ForUse(clip, fixture, label, roll), Acts.At(fixture));
                Assert.Contains(Acts.ForUse(clip, fixture, label, roll), Acts.At(fixture, clip));
            }
        // (And not everything there is.)
        Assert.True(Acts.At("shower").SelectMany(a => a.Moves).SelectMany(m => m.With).Distinct().Count() < 4);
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
        foreach (var move in new[] { "stir", "chop", "fork and plate", "type", "write", "read", "rub hands", "brush teeth", "bike", "pull ups", "stretch down" })
        {
            var (hand, where) = Contact.Worst(parts, MotionScript.Find("do " + move));
            Assert.True(hand < 0.03f, $"{look} {move}: a hand is {hand * 1000:0} mm from its place ({where})");
        }
    }

    /// <summary>A child at a grown counter stands up to it: their chin stays over the top. A grown person bends as drawn.</summary>
    [Fact]
    public void AChildsFaceIsNotInTheSink()
    {
        var look = BodiesInMotionTests.Person("jeans").Person.Look.Clone(); look.SetExtra("years", 8);
        var child = FigureParts.Of(Growth.AsYoung(look)).Dress();
        foreach (var move in new[] { "rub hands", "chop", "stir" })
        {
            var m = new Mannequin(child); var p = m.Puppet; var script = MotionScript.Find("do " + move);
            float low = 9;
            for (int f = 0; f < 180; f++)
            {
                m.StepBody(script, f / 60f, 1 / 60f);
                var lips = p.Posing.Frames()[Bone.Head] * (p.Posing.Mouth - p.Plan.Joints[Bone.Head]);
                if (f > 60) low = MathF.Min(low, (lips.Y - p.Posing.FloorY) * p.Plan.Marks.Scale - p.Posing.Top);
            }
            Assert.True(low > 0.08f, $"{move}: a child's mouth is {low * 1000:0} mm over the counter");
        }
    }

    /// <summary>The game has a reader hold the book already: the reading still has the hand, and an umbrella still keeps it.</summary>
    [Fact]
    public void ABookAlreadyInHandIsReadLikeAnyOther()
    {
        var parts = BodiesInMotionTests.Person("jeans");
        Assert.True(Contact.Worst(parts, MotionScript.Find("do read"), p => (p.CarrySide, p.CarryKeeps) = (1, false)).Far < 0.03f);
        Assert.True(Contact.Worst(parts, MotionScript.Find("do read"), p => (p.CarrySide, p.CarryKeeps) = (1, true)).Far > 0.05f);
    }

    /// <summary>The spoon goes round inside the pan, the blade comes down through the carrot, the pen touches the paper, the fork the food and the brush the teeth, whoever holds them.</summary>
    [Theory]
    [InlineData("jeans")]
    [InlineData("shirt")]
    [InlineData("skirt-heavy")]
    [InlineData("dress-slim")]
    public void WhatTheyHoldReachesWhatItIsFor(string look)
    {
        var parts = BodiesInMotionTests.Person(look);
        (Vector3 Low, Vector3 High) At(string move, string tool, bool lips = false) => Contact.Reach(parts, MotionScript.Find("do " + move), tool, lips);
        void In(string what, float low, float high, float from, float to) => Assert.True(low >= from && high <= to, $"{look} {what}: {low * 1000:0}..{high * 1000:0} mm, wanted within {from * 1000:0}..{to * 1000:0}");

        var pan = Tools.For("pan");
        var (l, h) = At("stir", "spoon");
        In("spoon across the pan", l.X - pan.X, h.X - pan.X, -0.085f, 0.085f); In("spoon along it", l.Z - pan.Z, h.Z - pan.Z, -0.085f, 0.085f); In("spoon in the sauce", l.Y, h.Y, 0.02f, 0.075f);
        (l, h) = At("chop", "knife");
        Assert.True(l.Y is > 0.018f and < 0.045f, $"{look}: the blade comes down to {l.Y * 1000:0} mm over the counter, and the board is 22 thick"); In("knife over the carrot", l.X, h.X, -0.13f, -0.07f);
        (l, h) = At("write", "pen");
        Assert.True(l.Y is > -0.004f and < 0.014f, $"{look}: the pen comes down to {l.Y * 1000:0} mm over the desk");
        (l, h) = At("fork and plate", "fork");
        Assert.True(l.Y is > 0.004f and < 0.035f, $"{look}: the fork comes down to {l.Y * 1000:0} mm over the table"); In("fork on the plate", l.Z - Tools.For("plate").Z, h.Z - Tools.For("plate").Z, -0.09f, 0.09f);
        (l, h) = At("brush teeth", "toothbrush", true);
        In("brush across the lips", l.X, h.X, -0.045f, 0.02f); In("brush up the lips", l.Y, h.Y, -0.02f, 0.02f); In("brush off the lips", l.Z, h.Z, -0.01f, 0.025f);
    }

    /// <summary>A bite, a taste and a sip get to the mouth: the thing's own end, not the wrist.</summary>
    [Theory]
    [InlineData("jeans")]
    [InlineData("shirt")]
    [InlineData("skirt-heavy")]
    public void AForkASpoonAndACupGetToTheMouth(string look)
    {
        var parts = BodiesInMotionTests.Person(look);
        foreach (var (move, tool) in new[] { ("stir+taste", "spoon"), ("fork and plate+fork bite", "fork"), ("pick at plate+fork bite", "fork"), ("sip and stand+sip", "cup") })
        {
            float mid = 1.5f + ActClips.For(move[(move.IndexOf('+') + 1)..]).Seconds * 0.46f;
            var (low, high) = Contact.Reach(parts, MotionScript.Find("do " + move), tool, true, mid - 0.02f, mid + 0.02f);
            // (The middle of a cup's brim is half a cup off the lips.)
            var off = (low + high) / 2 - (tool == "cup" ? new Vector3(0, 0, 0.036f) : Vector3.Zero);
            Assert.True(off.Length() < 0.025f, $"{look} {move}: the {tool} is {off * 1000} mm from the mouth");
        }
    }

    [Fact]
    public void NobodyTastesFromAKnife()
    {
        Assert.False(Acts.Fits("taste", ["knife", "board"]));
        Assert.False(Acts.Fits("wipe brow", ["knife", "board"]));
        Assert.True(Acts.Fits("taste", ["spoon", "pan"]));
        // (And nothing is so fussy that it can never be played.)
        foreach (var act in MotionScript.Everyone())
            foreach (var aside in act.Asides) Assert.True(act.Moves.Any(m => Acts.Fits(aside.Clip, m.With)), $"{act.Id}: \"{aside.Clip}\" fits none of its moves");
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

using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Sim;
using Xunit;
using Xunit.Abstractions;

namespace Hearth.Core.Tests.Sim;

/// <summary>What comes up at each workplace belongs to it: its trade, its people, and now and then something that comes back days later.</summary>
[Collection("Walk field")]
public class WorkTradesTests
{
    readonly ITestOutputHelper output;
    public WorkTradesTests(ITestOutputHelper output) => this.output = output;

    static World Copy(World w) => SaveFormat.LoadWorld(SaveFormat.SaveWorld(w, "x"));

    internal static World At(string careerId, double seed = 5)
    {
        var w = Worlds.CreateLane(seed);
        Life.Ensure(w);
        Director.StateOf(w).NextAt = 1e9;
        w.Clock.Day = 9;
        w.Clock.Minute = 11 * 60;
        w.Life!.Minute = Math.Floor(Life.Now(w));
        var mira = w.Agents.First((a) => a.Id == "mira");
        Careers.TakeOn(w, mira, careerId);
        mira.Life!.Work!.At = careerId;
        (mira.Life.Work.Day, mira.Life.Work.Minutes, mira.Life.Work.Effort) = (9, 120, 60);
        return w;
    }

    /// <summary>A button says what is done, beginning with the doing: no sayings, no quotations, no jokes to be worked out ("File the slip under W").</summary>
    [Fact]
    public void EveryButtonSaysWhatIsDone()
    {
        var doing = ("Admit Advise Ask Bail Bake Bury Call Chase Climb Cut Dig Dye Feed Find Give Go Gossip Have Help Hide Hold Jump Keep Leave Let Lie Light Make Mend Offer Open Paint Print Pull Put Read Refuse Run Say See "
            + "Sell Send Serve Shout Show Shut Sign Stay Steady Suggest Take Talk Teach Tell Use Wait Wake Write").Split(' ').ToHashSet();
        foreach (var (id, _, _, answers, _) in WorkMoments.OfTrades())
            foreach (var label in answers)
            {
                Assert.True(doing.Contains(label.Split(' ')[0].TrimEnd(',')) && label.Split(' ').Length >= 3 && !label.StartsWith('"'), $"{id}: {label}");
                foreach (var gone in new[] { "under W", "do that", "Do the ", "A turn is", "Twelve is" }) Assert.DoesNotContain(gone, label);
            }
    }

    [Fact]
    public void EveryWorkplaceHasAtLeastSixOfItsOwnAndSomeOfThemComeBack()
    {
        var all = WorkMoments.OfTrades().ToList();
        Assert.Equal(all.Count, all.Select((moment) => moment.Id).Distinct().Count());
        foreach (var site in Workplaces.WORK_SITES)
        {
            var own = all.Where((moment) => moment.CareerId == site.CareerId).ToList();
            var crew = Careers.CrewOf(site.CareerId)!;
            Assert.True(own.Count >= 6, $"{site.Name} has {own.Count}");
            Assert.True(own.Count((moment) => moment.Returns) >= 3, $"{site.Name}: {own.Count((moment) => moment.Returns)} come back");
            Assert.All(own, (moment) => Assert.True(moment.Text.Contains(crew.Boss) || moment.Text.Contains(crew.Mate), $"{moment.Id} names nobody"));
            // Nobody from another workplace has wandered in.
            foreach (var other in Workplaces.WORK_SITES.Where((one) => one.Id != site.Id).Select((one) => Careers.CrewOf(one.CareerId)!))
                Assert.All(own, (moment) => { foreach (var name in new[] { other.Boss, other.Mate }) Assert.False(string.Join(" ", moment.Answers.Prepend(moment.Text)).Split(' ', '.', ',', '\'', '"').Contains(name), $"{moment.Id} has {name} in it"); });
        }
    }

    public static IEnumerable<object[]> Careers_() => Workplaces.WORK_SITES.Select((site) => new object[] { site.CareerId });

    [Theory]
    [MemberData(nameof(Careers_))]
    public void EveryAnswerIsCarriedOutAndWhatComesBackIsRemembered(string careerId)
    {
        var start = At(careerId);
        foreach (var moment in WorkMoments.OfTrades().Where((one) => one.CareerId == careerId))
        {
            foreach (var first in new[] { true, false })
            {
                var w = Copy(start);
                var me = w.Agents.First((a) => a.Id == "mira");
                var book = me.Life!.Work!;
                (book.Ask, book.AskUntil) = (moment.Id, Life.Now(w) + 60);
                var ask = WorkMoments.Of(w, me)!;
                foreach (var text in new[] { ask.Text, ask.First.Label, ask.First.Hint, ask.Second.Label, ask.Second.Hint }) Whole(text);
                var (ok, line) = WorkMoments.Take(w, me, first);
                Assert.True(ok);
                Whole(line);
                output.WriteLine($"{(first ? $"{ask.Text}\n" : "")}  [{(first ? ask.First : ask.Second).Label}: {(first ? ask.First : ask.Second).Hint}] {line}");
                if (w.Life!.Story!.Later.Count == 0) continue;
                var row = Assert.Single(w.Life.Story.Later);
                Assert.True(row.Due - Life.Now(w) > 1000);
                w = Copy(w);
                me = w.Agents.First((a) => a.Id == "mira");
                (w.Clock.Day, w.Clock.Minute) = (Math.Floor(row.Due / 1440), 18 * 60 - 2);
                w.Life!.Minute = Math.Floor(Life.Now(w));
                w.Life.Story!.Later[0].Due = Life.Now(w);
                for (var i = 0; i < 20 && w.Life.Story.Later.Count > 0; i++) SimLoop.Simulate(w, 10);
                var memory = me.Memory.LastOrDefault((m) => m.Kind == "work_story");
                Assert.True(memory != null, $"{moment.Id} is not remembered");
                Whole(memory!.Text);
                var told = w.Life.Log.Last((entry) => entry.About.Contains("mira") && entry.Text.Length > 20 && !entry.Text.Contains(" warned ")).Text;
                Whole(told);
                output.WriteLine($"      later: {told} ({memory.Text})");
            }
        }
    }

    static void Whole(string text)
    {
        Assert.False(string.IsNullOrWhiteSpace(text));
        foreach (var hole in new[] { "{", "}", "  ", ".." }) Assert.DoesNotContain(hole, text);
    }

    [Fact]
    public void WhoeverHasLeftHearsNothingMoreOfIt()
    {
        var w = At("bakery");
        var me = w.Agents.First((a) => a.Id == "mira");
        (me.Life!.Work!.Ask, me.Life.Work.AskUntil) = ("bakery.starter", Life.Now(w) + 60);
        Assert.True(WorkMoments.Take(w, me, true).Ok);
        Careers.TakeOn(w, me, "ferry");
        w.Life!.Story!.Later[0].Due = Life.Now(w);
        for (var i = 0; i < 20 && w.Life.Story.Later.Count > 0; i++) SimLoop.Simulate(w, 10);
        Assert.Empty(w.Life.Story.Later);
        Assert.Contains(w.Life.Log, (entry) => entry.Text.Contains("was not there to hear it"));
        Assert.DoesNotContain(me.Memory, (m) => m.Kind == "work_story");
    }

    [Fact]
    public void AMonthAtWorkIsMostlyTheTradesOwnAndRepeatsNothingSoon()
    {
        // The whole lane at work, its people answering for themselves.
        var w = Worlds.CreateLane(11);
        w.Clock.TimeScale = Time.PACE_SCALE[3];
        var came = new List<(string Who, string Id)>();
        var last = new Dictionary<string, string?>();
        while (w.Clock.Day < 26)
        {
            SimLoop.Simulate(w, 60);
            foreach (var agent in w.Agents)
            {
                var id = agent.Life?.Work?.Asks?.LastOrDefault();
                if (id == null || last.TryGetValue(agent.Id, out var was) && was == id) continue;
                last[agent.Id] = id;
                came.Add((agent.Id, id));
            }
        }
        var own = came.Count((row) => row.Id.Contains('.'));
        output.WriteLine($"{came.Count} came up, {own} of them the trade's own: {string.Join(", ", came.Select((row) => $"{row.Who} {row.Id}"))}");
        Assert.True(came.Count >= 20);
        Assert.True(own >= came.Count * 0.6);
        foreach (var who in came.GroupBy((row) => row.Who))
        {
            var ids = who.Select((row) => row.Id).ToList();
            for (var i = 0; i < ids.Count; i++) Assert.DoesNotContain(ids[i], ids.Skip(i + 1).Take(4));
        }
    }
}

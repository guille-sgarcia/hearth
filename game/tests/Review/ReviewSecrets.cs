using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Building;
using Hearth.Core.Sim;
using Hearth.Core.Tests.Sim;
using Hearth.Hud;
using Xunit;

namespace Hearth.Core.Tests.Review;

/// <summary>
/// Everything a player is shown on a lane where a resident plans and does it, from the first dark thought to six days after: every panel, card, talk,
/// refusal, pop-up, page of the journal and notice. <c>REVIEW_SECRETS="seed count"</c>. One line for each sentence about somebody, as a shape without names,
/// with whether that somebody did it: what is only ever said about the one who did gives them away.
/// </summary>
[Collection("Walk field")]
public class ReviewSecrets : IDisposable
{
    public void Dispose() { BuildLife.ResetPublished(); Occupy.SetWalkField(null); }

    [Fact]
    public void WhatIsSaidOfWhom()
    {
        if (Environment.GetEnvironmentVariable("REVIEW_SECRETS") is not { Length: > 0 } asked) return;
        var parts = asked.Split(' ').Select(int.Parse).ToArray();
        for (var seed = parts[0]; seed < parts[0] + parts[1]; seed++) One(seed);
    }

    static void One(int seed)
    {
        BuildLife.ResetPublished();
        var world = CrimeSample.NewGame(seed);
        world.Clock.TimeScale = Time.PACE_SCALE[3];
        while (world.Clock.Day < 6) SimLoop.Simulate(world, 1);
        var state = world.Life!.Crime!;
        var me = world.Agents.First((agent) => agent.Role == "player");
        // Every other lane: the one who does it lives with the player.
        var grown = world.Agents.Where((agent) => Grown.Is(agent) && agent != me).OrderBy((agent) => Life.Hash(world, agent.Id, "secret")).ToList();
        var doer = grown.First();
        if (seed % 2 == 0) { if (grown.Find((agent) => agent.HouseholdId == me.HouseholdId) is { } mate) doer = mate; else Life.Relocate(world, doer, me.HouseholdId); }
        var target = grown.FirstOrDefault((agent) => agent != doer && agent.HouseholdId != me.HouseholdId && agent.HouseholdId != doer.HouseholdId && !Plots.OnlyCarer(world, agent));
        if (target == null) { Kit.Out($"SEC {seed} nobody"); return; }
        doer.Life!.Traits = new() { "hot-headed", "grudge-holder" };
        // (The lane has another pair of enemies too, or being one would say it all.)
        CrimeMotiveTests.Feud(world, doer.Id, target.Id, 20);
        if (grown.Find((agent) => agent != doer && agent != target && agent.HouseholdId != target.HouseholdId) is { } rival) { CrimeMotiveTests.Feud(world, rival.Id, target.Id, 14); rival.Life!.Traits = new() { "grudge-holder", "hot-headed" }; }
        state.Grudges.Add(new Grudge { Who = doer.Id, Target = target.Id, Kind = "feud", Text = "a long feud", Heat = 95, Since = Life.Now(world), Eased = Life.Now(world) });
        state.Calm = 0;
        if (Plots.Begin(world, doer, target).Plan is not { } plan) { Kit.Out($"SEC {seed} no plan"); return; }
        var names = (world.Life.Family?.People ?? new()).ToDictionary((person) => person.Id, (person) => person.Name.Split(' ')[0]);
        foreach (var agent in world.Agents) names[agent.Id] = Life.First(agent);
        var said = new Dictionary<(string Who, string Shape), (string Where, string When, string Text)>();
        var notices = new List<string>();
        var begun = Life.Now(world);
        double done = -1, next = 0, offer = 0, real = 0;
        void Heard(string where, string text)
        {
            if (text.Length < 4) return;
            text = System.Text.RegularExpressions.Regex.Replace(text, "[Rr]aised-", "");
            foreach (var (id, name) in names)
            {
                if (id == me.Id || id == target.Id) continue;
                var here = System.Text.RegularExpressions.Regex.IsMatch(text, $@"\b{name}\b");
                // (Or it is said by them, or stands on their own card.)
                if (!here && !where.StartsWith($"<{id}>", StringComparison.Ordinal)) continue;
                var shape = Kit.Shape(world, names, text, id, target.Id);
                var key = (id, $"{(done < 0 ? "before" : "after")} {shape}");
                if (!said.ContainsKey(key)) said[key] = (where.Replace($"<{id}>", ""), $"{Math.Floor(world.Clock.Day):0} {Time.FormatClock(world.Clock.Minute)}", text);
            }
        }
        while (Life.Now(world) < begun + 24 * 1440)
        {
            var now = Life.Now(world);
            if (plan.State != "over") { plan.Doubt = Math.Min(plan.Doubt, 25); if (Brooding.GrudgeOf(world, doer.Id, target.Id) is { } hot) hot.Heat = 95; }
            if (done < 0 && plan.End is "killing" or "attempt" && plan.CaseId != null) done = Crime.CaseOf(world, plan.CaseId)!.At;
            if (done < 0 && plan.State == "over" || done >= 0 && (now - done > 6 * 1440 || Crime.CaseOf(world, plan.CaseId)?.State is null or "solved" or "charged" or "closed")) break;
            SimLoop.Simulate(world, 1);
            real += 1;
            if (!world.Agents.Contains(me) || me.Role != "player") break;
            foreach (var pop in Feedback.Take(world, real)) { Heard($"<{pop.AgentId}>pop", pop.Text); Heard($"<{pop.AgentId}>pop.note", pop.Note); }
            foreach (var line in Actions.TakeNotices(world)) { notices.Add($"{Math.Floor(world.Clock.Day):0} {Time.FormatClock(world.Clock.Minute)} {line}"); Heard("notice", line); }
            // Whatever anybody says to anybody, though the player would have to stand near.
            foreach (var agent in world.Agents) if (Chatter.ViewOf(world, agent) is { Line: { } spoken }) Heard($"<{agent.Id}>talk", spoken);
            if (now >= offer && world.Clock.Minute is > 480 and < 1320 && !Law.Kept(world, me.Id) && plan.State is not "moment")
            {
                // The player goes up to them one after another, and asks for all sorts of things.
                offer = now + 25;
                var n = (int)(now / 25);
                var them = grown.Where((agent) => world.Agents.Contains(agent)).ElementAtOrDefault(n % grown.Count);
                if (them != null && SocialModel.PostureOf(them) is not ("sleep" or "work") && Trail.PlaceOf(them) != Station.Id)
                {
                    (me.X, me.Z, me.Story) = (them.X + 0.7, them.Z, them.Story);
                    (me.Needs.Hunger, me.Needs.Energy) = (80, 80);
                    var menu = SocialOffers.SocialMenuOf(world, me, them);
                    if (menu.Offers.Count > 0) { var pick = menu.Offers[(n / grown.Count * 7 + n) % menu.Offers.Count]; Heard($"<{them.Id}>answer", SocialOffers.PerformSocial(world, me, them, pick.Id, ordered: true).Line); }
                }
            }
            if (now < next) continue;
            next = now + 12;
            if (HudCapture.Capture(world, me.Id) is { } hud)
            {
                foreach (var bond in hud.Bonds) foreach (var (where, text) in Kit.Words(bond)) Heard($"<{bond.AgentId}>bond.{where}", text);
                foreach (var (where, text) in Kit.Words(hud)) if (!where.StartsWith("Bonds", StringComparison.Ordinal)) Heard($"hud.{where}", text);
            }
            foreach (var other in world.Agents.ToList()) if (other != me && HudCapture.CardFor(world, me, "person:" + other.Id) is { } card) foreach (var (where, text) in Kit.Words(card)) Heard($"<{other.Id}>card.{where}", text);
            foreach (var note in world.Town?.Notes ?? new()) Heard("board", note.Text);
        }
        var item = Crime.CaseOf(world, plan.CaseId);
        Kit.Out($"SEC {seed} {(seed % 2 == 0 ? "housemate" : "neighbour")} {plan.End} {plan.Way} {item?.State} doer {doer.Id} target {target.Id} shapes {said.Count}");
        foreach (var ((who, shape), (where, when, text)) in said) Kit.Out($"SAID\t{seed}\t{(who == doer.Id ? "DOER" : "other")}\t{who}\t{where}\t{when}\t{shape}\t{text}");
        foreach (var line in notices) Kit.Out($"NOTE\t{seed}\t{doer.Id}\t{line}");
    }
}

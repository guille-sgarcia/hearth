using System;
using System.Linq;
using Hearth.Core.Sim;

namespace Hearth.Hud;

/// <summary>
/// Runs a HUD command on the world, as main.ts does when the sim is held and as the tick worker does
/// for its messages ("pace", "use", "stop", "drop", "stairs", "walk", "social", "dress", "duty") plus the
/// HUD's own world edits (tenure, switching household, money mode). Call it where the world lives (the
/// sim thread). View and app commands (<see cref="HudCommand.IsSim"/> false) are ignored here.
/// </summary>
public static class HudSimCommands
{
    /// <summary>Apply <paramref name="command"/>. Lines for the player go to <paramref name="notice"/>.</summary>
    public static void Apply(World world, HudCommand command, Action<string>? notice = null, Action<MoveProgress>? progress = null)
    {
        HudCapture.Invalidate(world);
        Agent? Find(string id) => world.Agents.FirstOrDefault((a) => a.Id == id);
        Agent? Player() => world.Agents.FirstOrDefault((a) => a.Role == "player");
        switch (command)
        {
            case JusticeRequest request when Find(request.AgentId) is { } reader &&
                (reader.Role == "player" || request is { Route: null, Action: null }):
                if (JusticeData.Apply(world, reader, request.Route, request.Action) is { } message) notice?.Invoke(message);
                break;
            case HudCommand.Pace pace:
                var scale = double.IsFinite(pace.Scale) && pace.Scale > 0 ? pace.Scale : 0;
                if (scale != world.Clock.TimeScale) Guide.Do(world, "pace");
                world.Clock.TimeScale = scale;
                break;
            // (A piece's card offers a better one of it under the things to do with it.)
            case HudCommand.Use { ActionId: HomePurse.OFFER } better when Find(better.AgentId) is { } agent:
                notice?.Invoke(HomePurse.Better(world, agent, better.ObjectId).Line);
                break;
            case HudCommand.Buy buy when Find(buy.AgentId) is { } agent:
            {
                var (_, line) = HomePurse.Buy(world, agent, buy.What, buy.Target);
                if (line.Length > 0) notice?.Invoke(line);
                break;
            }
            case HudCommand.Work asked when Find(asked.AgentId) is { } worker:
                if (WorkCapture.Apply(world, worker, asked.What, asked.Target) is { Length: > 0 } said) notice?.Invoke(said);
                break;
            case HudCommand.Use use when Find(use.AgentId) is { } agent:
                var used = Actions.QueueUse(world, agent, use.ObjectId, use.ActionId);
                if (!used.Ok && used.Reason != null) notice?.Invoke(used.Reason);
                break;
            case HudCommand.SeeTo see when Find(see.AgentId) is { } agent:
                if (NeedOrder.Send(world, agent, see.Need, see.Now) is { Ok: false, Reason: { } no }) notice?.Invoke(no);
                break;
            case HudCommand.Stop stop when (Find(stop.AgentId) ?? Believed.Unfound(world, stop.AgentId)) is { } agent && (Player() is not { } me || HouseholdSay.Shares(me, agent)):
                Pressed.Stop(world, agent, stop.Channel, stop.What);
                break;
            case HudCommand.Drop drop when Find(drop.AgentId) is { } agent:
                Actions.DropQueued(agent, Pressed.Place(agent, drop.Index, drop.What));
                break;
            case HudCommand.Stairs stairs when Find(stairs.AgentId) is { } agent:
                Actions.TakeStairs(world, agent, stairs.StairId);
                break;
            case HudCommand.Walk walk when Find(walk.AgentId) is { } agent:
                var walked = Actions.QueueWalk(world, agent, walk.X, walk.Z, walk.Story);
                if (!walked.Ok && walked.Reason != null) notice?.Invoke(walked.Reason);
                break;
            // Recheck on the simulation thread. Even if the reply changed, only a fresh press may order it.
            case HudCommand.AskAgain ask when Find(ask.AgentId) is { } agent:
            {
                var card = HudCapture.CardFor(world, agent, ask.Target);
                var item = card?.Items.Concat(card.Topics).FirstOrDefault(i => i.Id == ask.OfferId);
                notice?.Invoke(item == null ? ask.Reason : item.Refusal ?? "They’re ready now. Choose it again to ask.");
                break;
            }
            case HudCommand.Social social when Find(social.AgentId) is { } agent:
                Actions.OfferSocial(world, agent, social.TargetId, social.OfferId);
                break;
            case HudCommand.Raise raise when Find(raise.AgentId) is { } agent:
                Live.RaiseQueued(agent, Pressed.Place(agent, raise.Index, raise.What));
                break;
            case HudCommand.Autonomy autonomy when (Find(autonomy.AgentId) ?? Believed.Unfound(world, autonomy.AgentId)) is { } agent:
            {
                var level = autonomy.Level ?? Hearth.Core.Sim.Autonomy.Next(Hearth.Core.Sim.Autonomy.LevelOf(agent));
                if (Hearth.Core.Sim.Autonomy.Set(world, agent, level))
                    notice?.Invoke($"{agent.Name.Split(' ')[0]}: autonomy {Hearth.Core.Sim.Autonomy.Label(level).ToLowerInvariant()}");
                break;
            }
            case HudCommand.PinWant pin when Find(pin.AgentId) is { } agent:
                if (Believed.In(world, () => Wants.Pin(agent, pin.WantId)))
                {
                    var want = Believed.In(world, () => agent.Life?.Wants.FirstOrDefault((w) => w.Id == pin.WantId));
                    if (want != null) notice?.Invoke(want.Pinned ? $"Pinned: {want.Label}" : $"Unpinned: {want.Label}");
                }
                break;
            case HudCommand.Goal goal when (Find(goal.AgentId) ?? Believed.Unfound(world, goal.AgentId)) is { } agent:
                if (Believed.In(world, () => LifeGoals.Choose(world, agent, goal.Key)) && goal.Key != null)
                {
                    Guide.Do(world, "goal");
                    notice?.Invoke($"{agent.Name.Split(' ')[0]}'s goal: {Believed.In(world, () => LifeGoals.TitleOf(world, agent, goal.Key))}");
                }
                break;
            case HudCommand.Host host when Find(host.AgentId) is { } agent:
            {
                var (_, line) = LifeGoals.HostOne(world, agent);
                if (line.Length > 0) notice?.Invoke(line);
                break;
            }
            case HudCommand.Tried tried:
                Guide.Do(world, tried.Step);
                break;
            case HudCommand.EndGuide:
                Guide.Dismiss(world);
                break;
            case HudCommand.Dress dress when (Find(dress.AgentId) ?? Believed.Unfound(world, dress.AgentId)) is { } agent:
                Hearth.Core.Sim.Dress.ChangeInto(world, agent, dress.Occasion, "player");
                notice?.Invoke($"{agent.Name.Split(' ')[0]} changed");
                break;
            case HudCommand.Duty duty when Player() is { } player:
                Actions.PerformDuty(world, player, duty.Order);
                break;
            case HudCommand.StoryReply story:
                notice?.Invoke(Director.Answer(world, story.AskId, story.AnswerId).Line);
                break;
            case HudCommand.ChildReply reply:
                if (!Expect.Reply(world, reply.Answer)) notice?.Invoke("Not just now");
                break;
            case HudCommand.SocialReply answer:
                if (!SocialStories.Reply(world, answer.Until, answer.Yes)) notice?.Invoke("That moment has passed");
                break;
            case HudCommand.GoToMeeting meeting:
                if (!SocialStories.GoToIt(world, meeting.EventId)) notice?.Invoke("Can't get there just now");
                break;
            case HudCommand.NameChild named when Player() is { } me:
                if (Family.Rename(world, named.ChildId, named.Name)) notice?.Invoke($"{Family.NameOf(world, named.ChildId)} it is");
                break;
            case HudCommand.Span span:
                if (Lifespan.Set(world, span.Length)) notice?.Invoke($"Lifespan: {Lifespan.Label(span.Length).ToLowerInvariant()}");
                break;
            case HudCommand.ToSchool sent:
                if (Upbringing.Send(world, sent.AgentId)) notice?.Invoke($"{Family.NameOf(world, sent.AgentId)} is off to school");
                break;
            case HudCommand.SellPlot plot when Player() is { } seller:
            {
                var result = HomePlots.Sell(world, seller.HouseholdId, plot.Lot);
                notice?.Invoke(result.Detail ?? result.Reason ?? "");
                break;
            }
            case HudCommand.BuyPlot plot when Player() is { } buyer:
            {
                var result = HomePlots.Buy(world, buyer.HouseholdId, plot.Lot);
                notice?.Invoke(result.Detail ?? result.Reason ?? "");
                break;
            }
            case HudCommand.MoveHome move when Player() is { } mover:
            {
                var result = HomeHousing.MoveHome(world, mover.HouseholdId, move.Lot, move.Purchase, move.Sell, progress);
                notice?.Invoke(result.Detail ?? result.Reason ?? "");
                break;
            }
            case HudCommand.Tenure:
            {
                var player = Player();
                var home = world.Households.FirstOrDefault((h) => h.Id == player?.HouseholdId);
                if (home == null) break;
                var result = HomeHousing.SetTenure(world, home.Id, home.Tenure == "own" ? "rent" : "own");
                notice?.Invoke((result.Ok ? result.Detail : result.Reason) ?? "");
                break;
            }
            case HudCommand.SwitchHome switchHome:
            {
                var player = Player();
                if (switchHome.HouseholdId == null)
                {
                    var other = world.Households.FirstOrDefault((h) => h.Id != player?.HouseholdId);
                    if (other == null) break;
                    if (Believed.NobodyAnswers(world, other.Id) is { } shut) { notice?.Invoke(shut); break; }
                    var result = HomeHousing.SwitchHousehold(world, other.Id);
                    notice?.Invoke((result.Ok ? result.Detail : result.Reason) ?? "");
                    break;
                }
                if (Believed.NobodyAnswers(world, switchHome.HouseholdId) is { } quiet) { notice?.Invoke(quiet); break; }
                var played = Households.SwitchHousehold(world, switchHome.HouseholdId);
                var name = world.Households.FirstOrDefault((h) => h.Id == switchHome.HouseholdId)?.Name ?? "home";
                if (played != null) notice?.Invoke($"Playing {played.Name.Split(' ')[0]} at {name}");
                break;
            }
            case HudCommand.Money money:
                Jobs.SetMoneyMode(world, money.Mode == "tracked" ? "tracked" : "simple");
                notice?.Invoke(money.Mode == "tracked" ? "Tracked money: paid at the workplace" : "Simple money: one purse");
                break;
        }
    }
}

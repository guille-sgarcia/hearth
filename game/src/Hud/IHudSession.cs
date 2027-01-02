using System;
using Hearth.Core.Sim;

namespace Hearth.Hud;

/// <summary>
/// What the HUD needs from a running game: the latest <see cref="HudState"/> (a read-only copy of
/// the world as the HUD shows it), a way to send commands, and the notices the sim raises.
///
/// <para>A real session (<c>Play.PlaySession</c>) builds the state on the sim thread with
/// <see cref="HudCapture.Capture"/> (for example inside <c>SimThread.Post</c> a few times a second)
/// and runs sim commands there with <see cref="HudSimCommands.Apply"/>. The HUD never touches the
/// <see cref="World"/> itself, so it is safe however the sim is threaded.</para>
/// </summary>
public interface IHudSession
{
    /// <summary>The newest state, or null before the first. Read on the main thread every frame.</summary>
    HudState? State { get; }

    /// <summary>
    /// The thing whose action card is open ("objectId", "person:ID", "stair:ID", or <see cref="HudCapture.GroundTarget"/>), set by the
    /// HUD. Pass it to <see cref="HudCapture.Capture"/> so the state carries its <see cref="HudState.Card"/>.
    /// </summary>
    string? CardTarget { get; set; }

    /// <summary>
    /// Send a command, named as main.ts / hud.ts send them ("pace", "use", "stop", "drop", "stairs",
    /// "walk", "social", "dress", "duty", "tenure", "switchHome", "money", "save", "load", plus the view's
    /// "follow", "floor", "walls", "makeOver"). Sim commands go to <see cref="HudSimCommands.Apply"/>.
    /// </summary>
    void Post(HudCommand command);

    /// <summary>Switch to a household member by id. PlaySession queues this on the sim thread.</summary>
    void Control(string agentId);

    /// <summary>A line for the player: sim notices (<c>Actions.TakeNotices</c>), refused uses, save results.</summary>
    event Action<string>? Notice;

    /// <summary>A small line to show over someone (<see cref="Feedback"/>), already merged and paced.</summary>
    event Action<Pop>? Popped;
}

/// <summary>A command from the HUD. <see cref="Kind"/> is the name main.ts and the sim worker use.</summary>
public abstract record HudCommand(string Kind)
{
    /// <summary>True for the commands <see cref="HudSimCommands.Apply"/> runs on the world; the rest are the view's or the app's.</summary>
    public bool IsSim => this is not (Follow or Floor or Walls or MakeOver or Save or Load or Menu or Build or Homes or Look or Focus);

    /// <summary>Sim minutes per real second (<c>Time.PACE_SCALE</c>; 0 holds the day).</summary>
    public sealed record Pace(double Scale) : HudCommand("pace");
    /// <summary>Use an object: an offer id from its card.</summary>
    public sealed record Use(string AgentId, string ObjectId, string ActionId) : HudCommand("use");
    /// <summary>A need was pressed: go for the best thing for it (<see cref="NeedOrder"/>).</summary>
    public sealed record SeeTo(string AgentId, string Need, bool Now = false) : HudCommand("seeTo");
    /// <summary>Stop what the agent does now (or a household member's trip).</summary>
    /// <param name="Channel">Only this of several things they do at once ("posture", "hands", "attention"); empty: all of it.</param>
    /// <param name="What">What it stood on when it was pressed (<see cref="HudQueueItem.What"/>): over by the time this comes, nothing is stopped.</param>
    public sealed record Stop(string AgentId, string Channel = "", object? What = null) : HudCommand("stop");
    /// <summary>Take a waiting use off the agent's list.</summary>
    public sealed record Drop(string AgentId, int Index, object? What = null) : HudCommand("drop");
    public sealed record Stairs(string AgentId, string StairId) : HudCommand("stairs");
    public sealed record Walk(string AgentId, double X, double Z, double Story) : HudCommand("walk");
    public sealed record AskAgain(string AgentId, string Target, string OfferId, string Reason) : HudCommand("askAgain");
    public sealed record Social(string AgentId, string TargetId, string OfferId) : HudCommand("social");
    /// <summary>Move a waiting use one place up the list.</summary>
    public sealed record Raise(string AgentId, int Index, object? What = null) : HudCommand("raise");
    /// <summary>Set a household member's autonomy: "full", "low" or "off" (null: the next one round).</summary>
    public sealed record Autonomy(string AgentId, string? Level) : HudCommand("autonomy");
    /// <summary>Change into an occasion's outfit now (<c>LookSlots.OCCASIONS</c>).</summary>
    /// <summary>Pin a want so it stays (and counts double when met), or unpin it.</summary>
    public sealed record PinWant(string AgentId, string WantId) : HudCommand("pinWant");
    public sealed record Dress(string AgentId, string Occasion) : HudCommand("dress");
    public sealed record Duty(DutyOrder Order) : HudCommand("duty");
    /// <summary>Buy the played home, or go back to renting it.</summary>
    public sealed record SellPlot(string Lot) : HudCommand("sellPlot");
    public sealed record BuyPlot(string Lot) : HudCommand("buyPlot");
    public sealed record Homes() : HudCommand("homes");
    public sealed record MoveHome(string Lot, bool Purchase, bool Sell) : HudCommand("moveHome");
    public sealed record Tenure() : HudCommand("tenure");
    /// <summary>Play another household (null: the next one).</summary>
    public sealed record SwitchHome(string? HouseholdId) : HudCommand("switchHome");
    /// <summary>"simple" (one purse) or "tracked" (paid at the workplace).</summary>
    public sealed record Money(string Mode) : HudCommand("money");
    public sealed record Save() : HudCommand("save");
    /// <summary>Hold the day and open the pause menu.</summary>
    public sealed record Menu() : HudCommand("menu");
    public sealed record Load() : HudCommand("load");
    /// <summary>Take up a long-term goal (null: put the present one down).</summary>
    public sealed record Goal(string AgentId, string? Key) : HudCommand("goal");
    /// <summary>Ask people round to the played person's home.</summary>
    public sealed record Host(string AgentId) : HudCommand("host");
    /// <summary>Something the first-day guide asks for that only the view sees was done ("look", "needs", "build").</summary>
    public sealed record Buy(string AgentId, string What, string Target) : HudCommand("buy");
    /// <summary>The player did a thing the first day's guide asks for.</summary>
    public sealed record Tried(string Step) : HudCommand("tried");
    /// <summary>Put the first-day guide away for good.</summary>
    public sealed record EndGuide() : HudCommand("endGuide");
    /// <summary>Turn the camera to a place (an alert's person).</summary>
    public sealed record Look(double X, double Z, double Story) : HudCommand("look");
    /// <summary>Camera follows the controlled person.</summary>
    /// <param name="Near">Come near as well, when it is far off.</param>
    public sealed record Follow(bool On, bool Near = false) : HudCommand("follow");
    /// <summary>Look at the ground floor (0) or the upper floor (1).</summary>
    public sealed record Floor(int Story) : HudCommand("floor");
    /// <summary>The camera goes to someone and stays with them until it is sent elsewhere (a journal entry pressed).</summary>
    public sealed record Focus(string AgentId) : HudCommand("focus");
    /// <summary>"cut", "down" or "up".</summary>
    public sealed record Walls(string Mode) : HudCommand("walls");
    /// <summary>Open the person creator on a member (null: the controlled person).</summary>
    public sealed record MakeOver(string? AgentId) : HudCommand("makeOver");
    /// <summary>Open build mode on the household's house (main.ts's B key).</summary>
    public sealed record Build() : HudCommand("build");
    /// <summary>Answer a partner who would like a child: "pregnancy", "adoption", "later" or "no" (core/Sim/Family/Expect).</summary>
    public sealed record ChildReply(string Answer) : HudCommand("childReply");
    public sealed record SocialReply(double Until, bool Yes) : HudCommand("socialReply");
    public sealed record GoToMeeting(string EventId) : HudCommand("goToMeeting");
    /// <summary>Give a child of the household another first name.</summary>
    public sealed record NameChild(string ChildId, string Name) : HudCommand("nameChild");
    /// <summary>How long a life is: "short", "normal", "long" or "off".</summary>
    public sealed record Span(string Length) : HudCommand("span");
    /// <summary>Anything of the work panel's (WorkCapture.Apply): an answer at work, a way to go about it, a sale, a lesson.</summary>
    public sealed record Work(string AgentId, string What, string Target) : HudCommand("work");
    /// <summary>Answer what has come up (<c>HudState.Story</c>): its id, and which of its choices.</summary>
    public sealed record StoryReply(string AskId, string AnswerId) : HudCommand("storyReply");
    /// <summary>Send someone young off to school.</summary>
    public sealed record ToSchool(string AgentId) : HudCommand("toSchool");
}

/// <summary>A step in a case before the law, or what the player has settled about it.</summary>
public sealed record JusticeRequest(string AgentId, JusticeRoute? Route, JusticeAction? Action = null) : HudCommand("justice");

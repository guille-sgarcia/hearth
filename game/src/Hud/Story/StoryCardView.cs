using System.Linq;
using Godot;
using Hearth.Core.Sim;
using Hearth.Hud.Glass;
using Control = Godot.Control;

namespace Hearth.Hud;

/// <summary>
/// Something that has come up for the household (core/Sim/Story/Director): what it came of, what it is, and the ways to
/// answer it; or a goal that has come to a turning. It can be put by with its x, and is then one of the notices
/// (<see cref="AsideColumn"/>) until it is taken up again or its time is over. A partner's question and the day's work go first.
/// </summary>
public sealed class StoryCardView
{
    const float Width = 470;
    /// <summary>The second click of two in one place is not an answer to whatever has come up there since (milliseconds).</summary>
    const ulong Settling = 450;
    readonly GameHud hud;
    public GlassPanel Root { get; }
    /// <summary>It was put by, and waits still.</summary>
    public StoryCard? PutBy { get; private set; }
    string drawn = "", putBy = "", up = "";
    ulong shown;

    public StoryCardView(GameHud hud)
    {
        this.hud = hud;
        Root = new GlassPanel("", Width) { Name = "Story", Visible = false };
        Root.Closed += () => { putBy = up; Again(); };
    }

    /// <summary>The notice was pressed: the card is up again.</summary>
    internal void TakeUp()
    {
        putBy = "";
        Again();
        Nav.Into(Root.Body.GetChildren().OfType<GlassCard>().FirstOrDefault(), Root);
    }

    /// <summary>Another day was put in: nothing of the one before is left standing.</summary>
    internal void Forget()
    {
        (drawn, putBy, up, PutBy) = ("", "", "", null);
        Kit.Gone(Root);
    }

    void Again()
    {
        if (hud.State is not { } s) return;
        Paint(s);
        hud.aside.Paint(s);
        hud.LayoutFixed();
    }

    public void Paint(HudState s)
    {
        PutBy = s.Story is { } waits && waits.Id == putBy ? waits : null;
        var card = PutBy == null && s.Family?.Ask == null && (s.WorkAsk == null || hud.work.PutBy != null) ? s.Story : null;
        var next = card == null ? "" : $"{card.Id}|{card.Title}|{card.Cause}|{card.Text}|{card.By}|{string.Join("|", card.Choices.Select((choice) => choice.Id + choice.Label + choice.Hint))}";
        if (next == drawn) return;
        drawn = next;
        if (card == null)
        {
            Kit.Show(Root, false);
            return;
        }
        if (up != card.Id) (up, shown) = (card.Id, Godot.Time.GetTicksMsec());
        HudParts.Clear(Root.Body);
        Root.Title = card.Title;
        if (card.Cause.Length > 0) Root.Body.AddChild(Words(card.Cause, 18, 560, Kit.Soft, Root.Inner));
        Root.Body.AddChild(Words(card.Text, 19, 560, Kit.Ink, Root.Inner));
        foreach (var choice in card.Choices)
        {
            var face = Kit.Column(2);
            face.AddChild(Words(choice.Label, 20, 700, Kit.Ink, Root.Inner - 28));
            if (choice.Hint.Length > 0) face.AddChild(Words(choice.Hint, 18, 540, Kit.Soft, Root.Inner - 28));
            Root.Body.AddChild(new GlassCard(face, () =>
            {
                if (Godot.Time.GetTicksMsec() - shown >= Settling) hud.Post(new HudCommand.StoryReply(card.Id, choice.Id));
            }, choice.Hint) { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });
        }
        if (card.By.Length > 0) Root.Body.AddChild(Words(card.By, 18, 560, Kit.Soft, Root.Inner));
        Root.Rewind();
        Kit.Show(Root, true);
        Callable.From(hud.LayoutFixed).CallDeferred();
    }

    /// <summary>
    /// Wrapped words of one width, whether the scrollbar beside them is there or not. (As wide as the room they wrapped one way with the bar
    /// and another way without: the card grew, lost the bar, shrank and had it again, without end.)
    /// </summary>
    internal static Label Words(string text, int size, int weight, Color colour, float wide)
    {
        var label = Kit.Words(text, size, weight, colour, wrap: true, most: wide);
        label.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
        return label;
    }

    public void Layout()
    {
        if (!Root.Visible) return;
        // (Only how high it is: where it stands is GameHud.SeatQuestions.)
        var at = Root.Position;
        Root.Fit(at, Mathf.Min(620, hud.FrameSize.Y - 84 - 130));
        Root.Position = at;
    }
}

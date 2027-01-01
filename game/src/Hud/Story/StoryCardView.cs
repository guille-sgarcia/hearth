using System;
using System.Linq;
using Godot;
using Hearth.Core.Sim;
using static Hearth.Hud.HudParts;
using Control = Godot.Control;

namespace Hearth.Hud;

/// <summary>
/// Something that has come up for the household (core/Sim/Story/Director): what it came of, what it is, and the ways to
/// answer it; or a goal that has come to a turning. It can be put by and taken up again while it waits. One such card
/// shows at a time: a partner's question and the day's work go first.
/// </summary>
public sealed class StoryCardView
{
    const float Width = 430;
    readonly GameHud hud;
    /// <summary>The card, and what is left of it when it has been put by.</summary>
    public PanelContainer Root { get; }
    public Button Folded { get; }
    readonly VBoxContainer body;
    string drawn = "", putBy = "", up = "";
    ulong shown;
    Vector2 frame;

    public StoryCardView(GameHud hud)
    {
        this.hud = hud;
        Root = Make<PanelContainer>("Card", "Story");
        Root.Visible = false;
        body = Column(6);
        Root.AddChild(body);
        Folded = Button("MenuPill", "", () => { putBy = ""; drawn = ""; if (hud.State != null) Paint(hud.State); }, "Something is waiting for an answer");
        Folded.Name = "StoryFolded";
        Folded.Visible = false;
    }

    public void Paint(HudState s)
    {
        var card = s.Family?.Ask == null && s.WorkAsk == null ? s.Story : null;
        var next = card == null ? "" : $"{card.Id}|{card.Text}|{card.By}|{putBy == card.Id}|{string.Join("|", card.Choices.Select((choice) => choice.Id + choice.Label + choice.Hint))}";
        if (next == drawn) return;
        drawn = next;
        if (card == null)
        {
            Show(Root, false);
            Folded.Visible = false;
            return;
        }
        if (putBy == card.Id)
        {
            Show(Root, false);
            Folded.Text = card.Title;
            Folded.TooltipText = card.By.Length > 0 ? card.By : "Something is waiting for an answer";
            Folded.Visible = true;
            Place();
            return;
        }
        Folded.Visible = false;
        if (up != card.Id) (up, shown) = (card.Id, Godot.Time.GetTicksMsec());
        Clear(body);
        var top = Row(8);
        top.AddChild(HudIcons.Tile(card.Kind == "goal" ? "target" : "chat-circle-dots", 18, HudTheme.Green));
        var title = Text("CardTitle", card.Title);
        title.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        title.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        top.AddChild(title);
        top.AddChild(IconButton("CloseButton", "x", () => { putBy = card.Id; drawn = ""; if (hud.State != null) Paint(hud.State); }, card.By.Length > 0 ? $"Later. {card.By}" : "Later"));
        body.AddChild(top);
        body.AddChild(Wrapped("NoteLabel", card.Cause, Width - 40));
        body.AddChild(Wrapped("BodyLabel", card.Text, Width - 40));
        foreach (var choice in card.Choices)
        {
            var face = Column(1);
            face.AddChild(Wrapped("GoalTitle", choice.Label, Width - 76));
            face.AddChild(Wrapped("NoteLabel", choice.Hint, Width - 76));
            var button = Composed("GoalCard", face, () =>
            {
                // (The second click of two in one place is not an answer to whatever has come up there since.)
                if (Godot.Time.GetTicksMsec() - shown < 450) return;
                hud.Post(new HudCommand.StoryReply(card.Id, choice.Id));
            }, choice.Hint);
            button.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            body.AddChild(button);
        }
        if (card.By.Length > 0) body.AddChild(Wrapped("MetaLabel", card.By, Width - 40));
        Show(Root, true);
        Place();
        Later(Root, Place);
    }

    static Label Wrapped(string variation, string text, float width)
    {
        var label = Text(variation, text, wrap: true);
        label.CustomMinimumSize = new Vector2(width, 0);
        return label;
    }

    public void Layout(Vector2 size)
    {
        frame = size;
        Place();
    }

    void Place()
    {
        if (frame.X <= 0) return;
        Root.Size = new Vector2(Width, 0);
        Root.Size = new Vector2(Width, Root.GetCombinedMinimumSize().Y);
        Root.Position = new Vector2((frame.X - Root.Size.X) / 2, 114);
        Folded.Size = Folded.GetCombinedMinimumSize();
        Folded.Position = new Vector2((frame.X - Folded.Size.X) / 2, 114);
    }
}

using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.Core.Sim;
using Control = Godot.Control;
using static Hearth.Hud.HudParts;

namespace Hearth.Hud;

/// <summary>
/// The household's purse (core/Sim/Life/HomePurse), opened from the marks beside the name: what the last day
/// brought in and the coming morning takes, the day's extras, and the better pieces to be had for the home.
/// </summary>
public sealed class PursePanel
{
    const float Width = 340;
    readonly GameHud hud;
    public PanelContainer Root { get; }
    readonly VBoxContainer body;
    readonly ScrollContainer scroll;
    string stamp = "";

    public PursePanel(GameHud hud)
    {
        this.hud = hud;
        Root = Make<PanelContainer>("Sheet", "PursePanel");
        Root.Visible = false;
        var column = Column(8);
        Root.AddChild(column);
        var title = Text("PanelTitle", "The purse");
        column.AddChild(Header("coins", title, () => Toggle(false)));
        scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        body = Column(6);
        body.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        var margin = new MarginContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore };
        margin.AddThemeConstantOverride("margin_right", 12);
        margin.AddChild(body);
        scroll.AddChild(margin);
        column.AddChild(scroll);
    }

    public void Toggle(bool open)
    {
        if (open)
        {
            hud.ClosePopups(Root);
            stamp = "";
            if (hud.State != null) Fill(hud.State);
        }
        Show(Root, open, new Vector2(0, Root.Size.Y));
        if (open && KeyboardNav) Callable.From(() => FirstFocus(Root)?.GrabFocus()).CallDeferred();
    }

    public void Paint(HudState s)
    {
        if (Root.Visible) Fill(s);
    }

    void Fill(HudState s)
    {
        if (s.Purse is not { } purse) return;
        var next = string.Join("|", s.AgentId, purse.Earned, s.TenureLabel, s.RentNote, s.PurseLabel, s.Owned, string.Join(",", purse.Costs.Select((c) => $"{c.Id}{c.Marks}")),
            string.Join(",", purse.Better.Concat(purse.Extras).Select((b) => $"{b.Kind}{b.Target}{b.Label}{b.Marks}{b.Why.Length > 0}")));
        if (next == stamp) return;
        stamp = next;
        Clear(body);
        Line("Wages, the last day", purse.Earned, true);
        if (!s.Owned && s.Rent > 0) Line("Rent, tonight", s.Rent, false);
        foreach (var cost in purse.Costs) Line(cost.Label, cost.Marks, false);
        if (purse.Costs.Count > 0) body.AddChild(Text("FaintLabel", "Taken at six each morning. What the purse cannot meet is gone without, never owed.", wrap: true));
        if (s.RentNote.Length > 0) body.AddChild(Text("RentNote", s.RentNote));
        body.AddChild(Text("FaintLabel", s.PurseLabel));
        if (s.TenureLabel.Length > 0) body.AddChild(Button("PillButton", s.TenureLabel, () => hud.Post(new HudCommand.Tenure()), "Buy the home (it ends the rent; a house wants a little upkeep), or sell it and rent again"));
        if (purse.Extras.Count > 0)
        {
            body.AddChild(Text("SectionLabel", "Today"));
            foreach (var buy in purse.Extras) body.AddChild(Offer(s.AgentId, buy));
        }
        if (purse.Better.Count > 0)
        {
            body.AddChild(Text("SectionLabel", "For the home"));
            foreach (var buy in purse.Better) body.AddChild(Offer(s.AgentId, buy));
        }
        Callable.From(() => Layout(Root.GetParent<Control>().Size, hud.LeftShelf)).CallDeferred();
    }

    void Line(string label, double marks, bool gain)
    {
        var row = HudParts.Row(6);
        var name = Text("BodyLabel", label);
        name.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        row.AddChild(name);
        var value = Text("BodyLabel", $"{(marks == 0 ? "" : gain ? "+" : "−")}{marks}");
        value.AddThemeColorOverride("font_color", gain ? HudTheme.DutyGreen : HudTheme.RentRed);
        row.AddChild(value);
        body.AddChild(row);
    }

    Button Offer(string agentId, HomeBuy buy)
    {
        var face = Column(1);
        var head = HudParts.Row(6);
        var title = Text("GoalTitle", buy.Label, wrap: true);
        title.CustomMinimumSize = new Vector2(Width - 128, 0);
        title.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        head.AddChild(title);
        var price = Text("SectionLabel", $"{buy.Marks} marks");
        price.AddThemeColorOverride("font_color", HudTheme.Green);
        price.SizeFlagsVertical = Control.SizeFlags.ShrinkBegin;
        head.AddChild(price);
        face.AddChild(head);
        var note = Text("NoteLabel", buy.Why.Length > 0 ? $"{buy.Effect}. {buy.Why}" : buy.Effect, wrap: true);
        note.CustomMinimumSize = new Vector2(Width - 76, 0);
        face.AddChild(note);
        var card = Composed("GoalCard", face, () => hud.Post(new HudCommand.Buy(agentId, buy.Kind, buy.Target)), buy.Why.Length > 0 ? buy.Why : "Buy it");
        card.Disabled = buy.Why.Length > 0;
        if (card.Disabled) face.Modulate = new Color(1, 1, 1, 0.55f);
        card.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        return card;
    }

    public void Layout(Vector2 size, float shelf)
    {
        // Over the shelf, above the marks it opens from; the middle scrolls.
        var most = size.Y - shelf - 32;
        scroll.CustomMinimumSize = Vector2.Zero;
        var around = Root.GetCombinedMinimumSize().Y;
        scroll.CustomMinimumSize = new Vector2(0, Mathf.Clamp(body.GetCombinedMinimumSize().Y, 0, Mathf.Max(0, most - around)));
        var width = Mathf.Min(Width, size.X - 32);
        Root.Size = new Vector2(width, 0);
        Root.Size = new Vector2(width, Root.GetCombinedMinimumSize().Y);
        Root.Position = new Vector2(16, size.Y - shelf - 12 - Root.Size.Y);
    }
}

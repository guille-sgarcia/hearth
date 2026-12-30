using System.Linq;
using Godot;
using Hearth.Core.Sim;
using Hearth.Hud.Cloth;
using Control = Godot.Control;

namespace Hearth.Hud;

/// <summary>
/// The household's purse (core/Sim/Life/HomePurse), opened from the marks beside the name: what the last day
/// brought in and the coming morning takes, rent and bills, tenure (buy/rent home), the day's extras, and
/// the better pieces to be had for the home. Built from The Thread's kit (<see cref="LinenSheet"/>).
/// </summary>
public sealed class PursePanel
{
    const float Width = 440;
    readonly GameHud hud;
    public LinenSheet Root { get; }
    readonly Label marksLabel;
    readonly VBoxContainer body;
    readonly ScrollContainer scroll;
    string stamp = "";

    public PursePanel(GameHud hud)
    {
        this.hud = hud;
        Root = new LinenSheet(26) { Name = "PursePanel", Visible = false };
        var column = Kit.Column(10);
        Root.AddChild(column);

        var header = Kit.Row(10);
        header.AddChild(Kit.Icon("coins", 24, Kit.Ink));
        var title = Kit.Words("The purse", 27, 760, Kit.Ink);
        title.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        header.AddChild(title);
        marksLabel = Kit.Words("0", 22, 760, Kit.Ink, figures: true);
        header.AddChild(marksLabel);
        var close = new MiniButton("x", Kit.Ink) { Name = "Close", Tip = "Close" };
        close.Pressed += () => Toggle(false);
        header.AddChild(close);
        column.AddChild(header);
        column.AddChild(LinenSheet.Divider());

        body = Kit.Column(8);
        scroll = Fields.Scroll(body, 220);
        column.AddChild(scroll);
    }

    public bool Open => Kit.Shown(Root);

    public void Toggle(bool open)
    {
        if (open)
        {
            hud.ClosePopups(Root);
            stamp = "";
            if (hud.State != null) Fill(hud.State);
            hud.LayoutFixed();
        }
        Kit.Show(Root, open);
        if (open) Nav.Into(Root);
    }

    public void Paint(HudState s)
    {
        if (Open) Fill(s);
    }

    void Fill(HudState s)
    {
        if (s.Purse is not { } purse) return;
        marksLabel.Text = $"{s.Marks:0} marks";
        var next = string.Join("|", s.AgentId, s.Marks, purse.Earned, s.TenureLabel, s.RentNote, s.PurseLabel, s.Owned, s.Rent,
            string.Join(",", purse.Costs.Select((c) => $"{c.Id}{c.Marks}")),
            string.Join(",", purse.Better.Concat(purse.Extras).Select((b) => $"{b.Kind}{b.Target}{b.Label}{b.Marks}{b.Why.Length > 0}")));
        if (next == stamp) return;
        stamp = next;
        HudParts.Clear(body);

        var innerW = Width - 64;
        Line("Wages, the last day", purse.Earned, true);
        if (!s.Owned && s.Rent > 0) Line("Rent, tonight", s.Rent, false);
        foreach (var cost in purse.Costs) Line(cost.Label, cost.Marks, false);
        if (purse.Costs.Count > 0)
            body.AddChild(Kit.Words("Taken at six each morning. What the purse cannot meet is gone without, never owed.", 18, 540, Kit.Soft, wrap: true, most: innerW));

        if (s.RentNote.Length > 0)
        {
            var noteRow = Kit.Row(8);
            noteRow.AddChild(Kit.Icon("warning", 20, Kit.LowInk));
            noteRow.AddChild(Kit.Words(s.RentNote, 18, 660, Kit.LowInk, wrap: true, most: innerW - 30));
            body.AddChild(noteRow);
        }
        if (s.PurseLabel.Length > 0)
            body.AddChild(Kit.Words(s.PurseLabel, 18, 540, Kit.Soft, wrap: true, most: innerW));

        if (s.TenureLabel.Length > 0)
        {
            var tenure = new WovenLabel(s.TenureLabel, Kit.Town, 19, 660)
            {
                Icon = "house-line",
                High = 44,
                Tip = "Buy the home (it ends the rent; a house wants a little upkeep), or sell it and rent again",
            };
            tenure.Pressed += () => hud.Post(new HudCommand.Tenure());
            body.AddChild(tenure);
        }

        if (purse.Extras.Count > 0)
        {
            body.AddChild(LinenSheet.Divider());
            body.AddChild(Kit.Words("Today", 21, 720, Kit.Ink));
            foreach (var buy in purse.Extras) body.AddChild(Offer(s.AgentId, buy, innerW));
        }
        if (purse.Better.Count > 0)
        {
            body.AddChild(LinenSheet.Divider());
            body.AddChild(Kit.Words("For the home", 21, 720, Kit.Ink));
            foreach (var buy in purse.Better) body.AddChild(Offer(s.AgentId, buy, innerW));
        }
        Callable.From(hud.LayoutFixed).CallDeferred();
    }

    void Line(string label, double marks, bool gain)
    {
        var row = Kit.Row(8);
        var name = Kit.Words(label, 19, 560, Kit.Ink);
        name.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        row.AddChild(name);
        var sign = marks == 0 ? "" : gain ? "+" : "−";
        var value = Kit.Words($"{sign}{marks:0}", 19, 720, marks == 0 ? Kit.Soft : gain ? Kit.Plus : Kit.LowInk, figures: true);
        row.AddChild(value);
        body.AddChild(row);
    }

    ClothCard Offer(string agentId, HomeBuy buy, float innerW)
    {
        var face = Kit.Column(3);
        var head = Kit.Row(8);
        var title = Kit.Words(buy.Label, 20, 680, Kit.Ink, wrap: true, most: innerW - 124);
        title.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        head.AddChild(title);
        var price = Kit.Words($"{buy.Marks:0} marks", 18, 720, Kit.Plus, figures: true);
        price.SizeFlagsVertical = Control.SizeFlags.ShrinkBegin;
        head.AddChild(price);
        face.AddChild(head);
        var note = Kit.Words(buy.Why.Length > 0 ? $"{buy.Effect}. {buy.Why}" : buy.Effect, 18, 540, Kit.Soft, wrap: true, most: innerW - 34);
        face.AddChild(note);

        var card = new ClothCard(face, () => hud.Post(new HudCommand.Buy(agentId, buy.Kind, buy.Target)), buy.Why.Length > 0 ? buy.Why : "Buy it")
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        };
        card.Refuse(buy.Why.Length > 0 ? buy.Why : null);
        return card;
    }

    /// <summary>Above the bottom-left block, within the HUD frame (units).</summary>
    public void Place(Vector2 frame, float bottom)
    {
        var width = Mathf.Min(Width, frame.X - 68);
        var most = bottom - 24;
        scroll.CustomMinimumSize = Vector2.Zero;
        Root.Size = new Vector2(width, 0);
        var around = Root.GetCombinedMinimumSize().Y;
        var scrollH = Mathf.Min(body.GetCombinedMinimumSize().Y + 8, Mathf.Max(80, most - around));
        scroll.CustomMinimumSize = new Vector2(width - 52, scrollH);
        Root.Size = new Vector2(width, Root.GetCombinedMinimumSize().Y);
        Root.Position = new Vector2(34, bottom - Root.Size.Y).Round();
    }
}

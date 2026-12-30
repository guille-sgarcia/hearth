using System;
using System.Linq;
using Godot;
using Hearth.Core.Sim;
using Hearth.Hud.Cloth;
using Control = Godot.Control;

namespace Hearth.Hud;

/// <summary>
/// The household purse in The Thread's linen-sheet language: wages, rent and bills, home tenure (buy / sell)
/// on the left column, and today's treats and upgrades for the home on the right column.
/// </summary>
public sealed class PursePanel
{
    const float Width = 780, LeftWidth = 310, RightWidth = 390;
    readonly GameHud hud;
    public LinenSheet Root { get; }
    readonly Label marksLabel;
    readonly VBoxContainer ledger, offers;
    readonly Control seam;
    readonly ScrollContainer scroll;
    bool hasOffers;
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

        var split = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        split.AddThemeConstantOverride("separation", 20);
        ledger = Kit.Column(8);
        ledger.CustomMinimumSize = new Vector2(LeftWidth, 0);
        ledger.SizeFlagsVertical = Control.SizeFlags.ShrinkBegin;
        split.AddChild(ledger);

        seam = new ColorRect { Color = new Color(Kit.Seam, 0.55f), CustomMinimumSize = new Vector2(2, 0), MouseFilter = Control.MouseFilterEnum.Ignore };
        split.AddChild(seam);

        offers = Kit.Column(8);
        offers.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        scroll = Fields.Scroll(offers, 220);
        scroll.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        split.AddChild(scroll);
        column.AddChild(split);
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
        HudParts.Clear(ledger);
        HudParts.Clear(offers);

        Line("Wages, the last day", purse.Earned, true);
        if (!s.Owned && s.Rent > 0) Line("Rent, tonight", s.Rent, false);
        foreach (var cost in purse.Costs) Line(cost.Label, cost.Marks, false);
        if (purse.Costs.Count > 0)
            ledger.AddChild(Kit.Words("Taken at six each morning. What the purse cannot meet is gone without, never owed.", 18, 540, Kit.Soft, wrap: true, most: LeftWidth));

        if (s.RentNote.Length > 0)
        {
            var noteRow = Kit.Row(8);
            noteRow.AddChild(Kit.Icon("warning", 20, Kit.LowInk));
            noteRow.AddChild(Kit.Words(s.RentNote, 18, 660, Kit.LowInk, wrap: true, most: LeftWidth - 30));
            ledger.AddChild(noteRow);
        }
        if (s.PurseLabel.Length > 0)
            ledger.AddChild(Kit.Words(s.PurseLabel, 18, 540, Kit.Soft, wrap: true, most: LeftWidth));

        if (s.TenureLabel.Length > 0)
        {
            ledger.AddChild(LinenSheet.Divider());
            double buyCost = 0;
            if (s.TenureLabel.StartsWith("Buy") && s.TenureLabel.Split('·') is { Length: >= 2 } parts)
                double.TryParse(parts[^1].Trim(), System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out buyCost);
            var cantAfford = buyCost > 0 && s.Marks < buyCost;
            if (s.Marks <= 0.5)
                ledger.AddChild(Kit.Words("The purse is empty. Earn wages at work or sell a piece in build mode.", 18, 600, Kit.LowInk, wrap: true, most: LeftWidth));
            else if (cantAfford)
                ledger.AddChild(Kit.Words($"Need {Math.Ceiling(buyCost - s.Marks):0} more marks to buy this home.", 18, 560, Kit.Soft, wrap: true, most: LeftWidth));

            var tenure = new WovenLabel(s.TenureLabel, cantAfford ? Kit.Undyed : Kit.Town, 19, 660)
            {
                Icon = "house-line",
                High = 44,
                Tip = cantAfford
                    ? $"Need {Math.Ceiling(buyCost - s.Marks):0} more marks to buy the home"
                    : "Buy the home (it ends the rent; a house wants a little upkeep), or sell it and rent again",
            };
            tenure.Refuse(cantAfford ? $"Need {Math.Ceiling(buyCost - s.Marks):0} more marks" : null);
            tenure.Pressed += () => hud.Post(new HudCommand.Tenure());
            ledger.AddChild(tenure);
        }

        var innerW = RightWidth - 20;
        if (purse.Extras.Count > 0)
        {
            offers.AddChild(Kit.Words("Today", 21, 720, Kit.Ink));
            foreach (var buy in purse.Extras) offers.AddChild(Offer(s.AgentId, buy, innerW));
        }
        if (purse.Better.Count > 0)
        {
            if (purse.Extras.Count > 0) offers.AddChild(LinenSheet.Divider());
            offers.AddChild(Kit.Words("For the home", 21, 720, Kit.Ink));
            foreach (var buy in purse.Better) offers.AddChild(Offer(s.AgentId, buy, innerW));
        }
        hasOffers = purse.Extras.Count > 0 || purse.Better.Count > 0;
        seam.Visible = hasOffers;
        scroll.Visible = hasOffers;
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
        ledger.AddChild(row);
    }

    ClothCard Offer(string agentId, HomeBuy buy, float innerW)
    {
        var face = Kit.Column(2);
        var head = Kit.Row(8);
        var title = Kit.Words(buy.Label, 19, 680, Kit.Ink, wrap: true, most: innerW - 116);
        title.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        head.AddChild(title);
        var price = Kit.Words($"{buy.Marks:0} marks", 18, 720, Kit.Plus, figures: true);
        price.SizeFlagsVertical = Control.SizeFlags.ShrinkBegin;
        head.AddChild(price);
        face.AddChild(head);
        var note = Kit.Words(buy.Why.Length > 0 ? $"{buy.Effect}. {buy.Why}" : buy.Effect, 18, 540, Kit.Soft, wrap: true, most: innerW - 28);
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
        var wantW = hasOffers ? Width : LeftWidth + 56;
        var width = Mathf.Min(wantW, frame.X - 68);
        var most = bottom - 24;
        if (hasOffers)
        {
            scroll.CustomMinimumSize = Vector2.Zero;
            Root.Size = new Vector2(width, 0);
            var around = Root.GetCombinedMinimumSize().Y - ledger.GetCombinedMinimumSize().Y;
            var need = Mathf.Max(ledger.GetCombinedMinimumSize().Y, offers.GetCombinedMinimumSize().Y + 8);
            var scrollH = Mathf.Min(need, Mathf.Max(140, most - around - 16));
            scroll.CustomMinimumSize = new Vector2(Mathf.Max(220, width - LeftWidth - 96), scrollH);
        }
        Root.Size = new Vector2(width, Mathf.Min(most, Root.GetCombinedMinimumSize().Y));
        Root.Position = new Vector2(34, bottom - Root.Size.Y).Round();
    }
}

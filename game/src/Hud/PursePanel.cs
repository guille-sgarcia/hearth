using System;
using System.Linq;
using Godot;
using Hearth.Core.Sim;
using Hearth.Hud.Glass;
using Control = Godot.Control;

namespace Hearth.Hud;

/// <summary>
/// The household purse (<see cref="GlassPanel"/>, 492 units wide, single scrolling column):
/// wages, rent and bills, home tenure (buy / sell), and today's treats and upgrades for the home.
/// </summary>
public sealed class PursePanel
{
    readonly GameHud hud;
    public GlassPanel Root { get; }
    readonly Label marksLabel;
    string stamp = "";

    public PursePanel(GameHud hud)
    {
        this.hud = hud;
        Root = new GlassPanel("The purse", GlassPanel.Wide) { Name = "PursePanel", Visible = false };
        Root.Closed += () => Toggle(false);

        marksLabel = Kit.Words("0 marks", 19, 700, Kit.White, figures: true);
        Kit.Lit(marksLabel, true);
        Root.OnHeading(marksLabel);
    }

    public bool Open => Kit.Shown(Root);

    public void Toggle(bool open)
    {
        if (open)
        {
            hud.ClosePopups(Root);
            stamp = "";
            if (hud.State != null) Fill(hud.State);
            Root.Rewind();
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

        var body = Root.Body;
        var innerW = Root.Inner;
        using var kept = Nav.Keep(Root);
        HudParts.Clear(body);

        var ledger = Kit.Column(6);
        Line(ledger, "Wages, the last day", purse.Earned, true);
        if (!s.Owned && s.Rent > 0) Line(ledger, "Rent, tonight", s.Rent, false);
        foreach (var cost in purse.Costs) Line(ledger, cost.Label, cost.Marks, false);
        if (purse.Costs.Count > 0)
            ledger.AddChild(Kit.Words(!s.Owned && s.Rent > 0 ? "The rent goes at midnight; what is short of it stays owed. The rest goes at six in the morning; what the purse cannot meet is gone without." : "Taken at six each morning. What the purse cannot meet is gone without, never owed.", 18, 540, Kit.Soft, wrap: true, most: innerW));

        if (s.RentNote.Length > 0)
        {
            var noteRow = Kit.Row(8);
            noteRow.AddChild(Kit.Icon("warning", 19, Kit.LowInk));
            noteRow.AddChild(Kit.Words(s.RentNote, 18, 660, Kit.LowInk, wrap: true, most: innerW - 30));
            ledger.AddChild(noteRow);
        }
        if (s.PurseLabel.Length > 0)
            ledger.AddChild(Kit.Words(s.PurseLabel, 18, 540, Kit.Soft, wrap: true, most: innerW));

        if (s.TenureLabel.Length > 0)
        {
            double buyCost = 0;
            if (s.TenureLabel.StartsWith("Buy") && s.TenureLabel.Split('·') is { Length: >= 2 } parts)
                double.TryParse(parts[^1].Trim(), System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out buyCost);
            var cantAfford = buyCost > 0 && s.Marks < buyCost;
            if (s.Marks <= 0.5)
                ledger.AddChild(Kit.Words("The purse is empty. Earn wages at work or sell a piece in build mode.", 18, 600, Kit.LowInk, wrap: true, most: innerW));
            else if (cantAfford)
                ledger.AddChild(Kit.Words($"Need {Math.Ceiling(buyCost - s.Marks):0} more marks to buy this home.", 18, 560, Kit.Soft, wrap: true, most: innerW));

            var tenure = new Pill(s.TenureLabel, Kit.Clear, 18, 660)
            {
                Icon = "house-line",
                High = 42,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                Tip = cantAfford
                    ? $"Need {Math.Ceiling(buyCost - s.Marks):0} more marks to buy the home"
                    : "Buy the home (it ends the rent; a house wants a little upkeep), or sell it and rent again",
            };
            tenure.Refuse(cantAfford ? $"Need {Math.Ceiling(buyCost - s.Marks):0} more marks" : null);
            tenure.Pressed += () => hud.Post(new HudCommand.Tenure());
            ledger.AddChild(tenure);
        }
        body.AddChild(ledger);

        if (purse.Extras.Count > 0)
        {
            body.AddChild(GlassSheet.Divider());
            body.AddChild(Kit.Words("Today", 20, 720, Kit.Ink));
            foreach (var buy in purse.Extras) body.AddChild(Offer(s.AgentId, buy, innerW));
        }
        if (purse.Better.Count > 0)
        {
            body.AddChild(GlassSheet.Divider());
            body.AddChild(Kit.Words("For the home", 20, 720, Kit.Ink));
            foreach (var buy in purse.Better) body.AddChild(Offer(s.AgentId, buy, innerW));
        }
        Callable.From(hud.LayoutFixed).CallDeferred();
    }

    static void Line(VBoxContainer into, string label, double marks, bool gain)
    {
        var row = Kit.Row(8);
        var name = Kit.Words(label, 18, 560, Kit.Ink);
        name.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        row.AddChild(name);
        var sign = marks == 0 ? "" : gain ? "+" : "−";
        var value = Kit.Words($"{sign}{marks:0}", 18, 720, marks == 0 ? Kit.Soft : gain ? Kit.Plus : Kit.LowInk, figures: true);
        row.AddChild(value);
        into.AddChild(row);
    }

    GlassCard Offer(string agentId, HomeBuy buy, float innerW)
    {
        var face = Kit.Column(2);
        var head = Kit.Row(8);
        var title = Kit.Words(buy.Label, 18, 680, Kit.Ink, wrap: true, most: innerW - 116);
        title.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        head.AddChild(title);
        var price = Kit.Words($"{buy.Marks:0} marks", 18, 720, Kit.Plus, figures: true);
        price.SizeFlagsVertical = Control.SizeFlags.ShrinkBegin;
        head.AddChild(price);
        face.AddChild(head);
        var note = Kit.Words(buy.Why.Length > 0 ? $"{buy.Effect}. {buy.Why}" : buy.Effect, 18, 540, Kit.Soft, wrap: true, most: innerW - 28);
        face.AddChild(note);

        var card = new GlassCard(face, () => hud.Post(new HudCommand.Buy(agentId, buy.Kind, buy.Target)), buy.Why.Length > 0 ? buy.Why : "Buy it")
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        };
        card.Refuse(buy.Why.Length > 0 ? buy.Why : null);
        return card;
    }

    /// <summary>Above the bottom-left block, within the HUD frame (units).</summary>
    public void Place(Vector2 frame, float bottom)
    {
        var width = Mathf.Min(GlassPanel.Wide, frame.X - 44);
        Root.Fit(new Vector2(22 + width, bottom), Mathf.Max(220, bottom - 24));
    }
}

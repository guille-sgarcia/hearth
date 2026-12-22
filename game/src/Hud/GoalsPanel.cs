using System;
using System.Linq;
using Godot;
using Hearth.Core.Sim;
using Control = Godot.Control;
using static Hearth.Hud.HudParts;

namespace Hearth.Hud;

/// <summary>
/// The household's long-term goals (core/Sim/Life/LifeGoals): whose, the goal they hold with its steps as they
/// stand, the perks they have, the ones on offer with why each suits them, and having people round. Opened
/// from the life panel. Changing a goal keeps what was done toward the old one, and says so.
/// </summary>
public sealed class GoalsPanel
{
    const float Width = 372;
    readonly GameHud hud;
    public PanelContainer Root { get; }
    readonly Label title;
    readonly HFlowContainer people;
    readonly VBoxContainer body;
    readonly ScrollContainer scroll;
    readonly Label hosting;
    readonly Button host;
    string? shown;
    string stamp = "";

    public GoalsPanel(GameHud hud)
    {
        this.hud = hud;
        Root = Make<PanelContainer>("Sheet", "Goals");
        Root.Visible = false;
        var column = Column(8);
        Root.AddChild(column);
        var header = Row(8);
        title = Text("PanelTitle", "Goals");
        title.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        header.AddChild(title);
        var close = Button("CloseButton", "Close", () => Toggle(false), "Close (Esc)");
        close.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        header.AddChild(close);
        column.AddChild(header);
        people = new HFlowContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        people.AddThemeConstantOverride("h_separation", 6);
        column.AddChild(people);
        scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        body = Column(8);
        body.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        // (Clear of the scrollbar.)
        var margin = new MarginContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore };
        margin.AddThemeConstantOverride("margin_right", 12);
        margin.AddChild(body);
        scroll.AddChild(margin);
        column.AddChild(scroll);
        column.AddChild(new HSeparator { MouseFilter = Control.MouseFilterEnum.Ignore });
        var foot = Row(8);
        hosting = Text("NoteLabel", "", wrap: true);
        hosting.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        hosting.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        foot.AddChild(hosting);
        host = Button("SheetButton", "Have people round", () => { if (hud.State is { } s) hud.Post(new HudCommand.Host(s.AgentId)); },
            $"Supper at home for the neighbours they know: the food comes out of the purse. This evening, or tomorrow when it is late");
        foot.AddChild(host);
        column.AddChild(foot);
    }

    /// <summary>Open it on someone (null: the played person).</summary>
    public void Toggle(bool open, string? agentId = null)
    {
        if (open)
        {
            hud.ClosePopups(Root);
            shown = agentId ?? hud.State?.AgentId;
            stamp = "";
            if (hud.State != null) Fill(hud.State);
        }
        Show(Root, open, new Vector2(0, 0));
        if (open && KeyboardNav) Callable.From(() => FirstFocus(Root)?.GrabFocus()).CallDeferred();
    }

    string barStamp = "";
    VBoxContainer? steps;

    public void Paint(HudState s)
    {
        if (Root.Visible) Fill(s);
    }

    void Fill(HudState s)
    {
        var aim = s.Aims.FirstOrDefault((a) => a.AgentId == shown) ?? s.Aims.FirstOrDefault();
        if (aim == null) return;
        shown = aim.AgentId;
        // Bars and buttons apart: a step that moves on must not take the button from under the pointer.
        var bars = string.Join("|", aim.AgentId, aim.Key, string.Join(",", aim.Steps.Select((t) => $"{t.Label}{t.Done}{Whole(t.Have)}/{t.Need}")));
        var next = string.Join("|", aim.AgentId, aim.Key, aim.Finished,
            string.Join(",", aim.Perks.Select((p) => p.Id)), string.Join(",", aim.Offers.Select((o) => $"{o.Key}{o.Done}{o.Why}")), s.Hosting, string.Join(",", s.Aims.Select((a) => a.AgentId)));
        if (next == stamp && bars == barStamp) return;
        var same = next == stamp;
        (stamp, barStamp) = (next, bars);
        if (same && steps != null)
        {
            Clear(steps);
            foreach (var step in aim.Steps) steps.AddChild(StepRow(step));
            Callable.From(() => Layout(Root.GetParent<Control>().Size, 92)).CallDeferred();
            return;
        }

        people.Visible = s.Aims.Count > 1;
        Clear(people);
        foreach (var other in s.Aims)
        {
            var id = other.AgentId;
            var button = Button("SheetButton", other.Name, () => { shown = id; stamp = ""; if (hud.State != null) Fill(hud.State); }, toggle: true);
            button.SetPressedNoSignal(id == shown);
            people.AddChild(button);
        }

        Clear(body);
        if (aim.Key.Length > 0)
        {
            var now = Column(5);
            now.AddChild(Text("CardTitle", aim.Title, wrap: true));
            steps = Column(5);
            foreach (var step in aim.Steps) steps.AddChild(StepRow(step));
            now.AddChild(steps);
            var drop = Button("PillButton", "Put it down for now", () => hud.Post(new HudCommand.Goal(aim.AgentId, null)), "What is done stays done; take it up again whenever");
            drop.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
            now.AddChild(drop);
            body.AddChild(now);
        }
        else body.AddChild(Text("BodyLabel", aim.Finished > 0 ? $"{aim.Name} got there. What now?" : $"What does {aim.Name} want from life here?", wrap: true));
        if (aim.Perks.Count > 0)
        {
            body.AddChild(Text("SectionLabel", "GAINED"));
            foreach (var perk in aim.Perks) body.AddChild(Text("NoteLabel", $"{perk.Label}: {char.ToLowerInvariant(perk.Effect[0])}{perk.Effect[1..]}", wrap: true));
        }
        body.AddChild(Text("SectionLabel", aim.Key.Length > 0 ? "OR TURN TO" : "TO CHOOSE FROM"));
        foreach (var offer in aim.Offers) body.AddChild(OfferCard(aim, offer));
        if (aim.Key.Length > 0) body.AddChild(Text("FaintLabel", "Nothing done toward a goal is lost by changing.", wrap: true));

        hosting.Text = s.Hosting.Length > 0 ? s.Hosting : $"Supper at home, {s.HostCost} marks for the food.";
        host.Disabled = s.Hosting.Length > 0;
        Callable.From(() => Layout(Root.GetParent<Control>().Size, 92)).CallDeferred();
    }

    static string Whole(double value) => Math.Round(value, 1).ToString(System.Globalization.CultureInfo.InvariantCulture);

    static Control StepRow(StepStand step)
    {
        var row = Column(2);
        var line = Row(6);
        var label = Text("BodyLabel", (step.Done ? "✓ " : "○ ") + step.Label, wrap: true);
        label.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        if (step.Done) label.AddThemeColorOverride("font_color", HudTheme.InkA(0.5f));
        line.AddChild(label);
        var tail = Text("MetaLabel", step.Done ? step.Reward : step.Need > 1 ? $"{Whole(step.Have)} of {Whole(step.Need)}" : "");
        tail.SizeFlagsVertical = Control.SizeFlags.ShrinkBegin;
        line.AddChild(tail);
        row.AddChild(line);
        if (!step.Done)
        {
            var bar = Make<ProgressBar>("NeedBar");
            bar.ShowPercentage = false;
            bar.MaxValue = 1;
            bar.Step = 0.001;
            bar.Value = step.Need > 0 ? step.Have / step.Need : 0;
            bar.CustomMinimumSize = new Vector2(0, 4);
            bar.MouseFilter = Control.MouseFilterEnum.Ignore;
            row.AddChild(bar);
            if (step.Reward.Length > 0)
            {
                var perk = Perks.ALL.FirstOrDefault((p) => p.Label == step.Reward);
                row.AddChild(Text("FaintLabel", perk != null ? $"Brings {char.ToLowerInvariant(perk.Label[0])}{perk.Label[1..]}: {char.ToLowerInvariant(perk.Effect[0])}{perk.Effect[1..]}" : $"Brings {step.Reward}", wrap: true));
            }
        }
        return row;
    }

    Button OfferCard(HudAim aim, GoalOffer offer)
    {
        var face = Column(1);
        face.AddChild(Text("GoalTitle", offer.Title, wrap: true));
        face.AddChild(Text("NoteLabel", offer.Why, wrap: true));
        face.AddChild(Text("FaintLabel", $"First: {char.ToLowerInvariant(offer.Steps[Math.Min(offer.Done, offer.Steps.Count - 1)][0])}{offer.Steps[Math.Min(offer.Done, offer.Steps.Count - 1)][1..]}", wrap: true));
        foreach (var label in face.GetChildren().OfType<Label>()) label.CustomMinimumSize = new Vector2(Width - 90, 0);
        var card = Composed("GoalCard", face, () => hud.Post(new HudCommand.Goal(aim.AgentId, offer.Key)), string.Join("\n", offer.Steps.Select((step, i) => $"{i + 1}. {step}")));
        card.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        return card;
    }

    public void Layout(Vector2 size, float shelf)
    {
        // Beside the life panel, down to the shelf at most; the middle scrolls.
        var x = hud.life.Root.Visible ? 16 + hud.life.Root.Size.X + 12 : 16;
        var width = Mathf.Min(Width, size.X - x - 16);
        var most = size.Y - shelf - 16 - 16;
        scroll.CustomMinimumSize = Vector2.Zero;
        var around = Root.GetCombinedMinimumSize().Y;
        scroll.CustomMinimumSize = new Vector2(0, Mathf.Clamp(body.GetCombinedMinimumSize().Y, 0, Mathf.Max(0, most - around)));
        Root.Size = new Vector2(width, 0);
        Root.Size = new Vector2(width, Root.GetCombinedMinimumSize().Y);
        Root.Position = new Vector2(x, 16);
    }
}

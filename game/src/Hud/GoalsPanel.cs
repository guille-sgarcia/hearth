using System;
using System.Collections.Generic;
using Godot;
using Hearth.Core.Sim;
using Hearth.Hud.Glass;
using Control = Godot.Control;

namespace Hearth.Hud;

/// <summary>The selected person's goals, and the household's invitation (always sent by the played person).</summary>
public sealed class GoalsPanel : InfoPanel
{
    readonly Picture portrait = new(52);
    readonly Label person = Kit.Words("", 22, 740, wrap: true);
    readonly MiniButton prev, next;
    readonly Pill wants;
    readonly VBoxContainer progress = Kit.Column(9);
    readonly Label title = Kit.Words("", 24, 740, wrap: true);
    readonly List<StepRow> steps = new();
    readonly VBoxContainer perks = Kit.Column(6);
    readonly List<(Label Text, PerkDef Perk)> benefits = new();
    readonly Label choose = Kit.Words("", 21, 720);
    readonly List<OfferRow> offers = new();
    readonly Pill host = new("Have people round", Kit.Green) { Name = "Host", Icon = "users" };
    readonly Label cost = Kit.Words("", 18, 600, wrap: true);
    string agent = "", hosting = "";
    double price = double.NaN;
    HudAim? painted;
    bool fromMood;

    public GoalsPanel(GameHud hud) : base(hud, "Goals", "Goals")
    {
        var who = Kit.Row(6);
        Root.Top.AddChild(who);
        prev = new MiniButton("caret-left", Kit.IconInk) { Tip = "Previous person" };
        next = new MiniButton("caret-right", Kit.IconInk) { Tip = "Next person" };
        prev.Pressed += () => Move(-1);
        next.Pressed += () => Move(1);
        who.AddChild(prev);
        who.AddChild(portrait.Head);
        person.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        who.AddChild(person);
        who.AddChild(next);
        wants = LifePanel.Button("Wants", "star", () => hud.life.OpenWants());
        who.AddChild(wants);

        Root.Body.AddChild(progress);
        progress.AddChild(title);
        var drop = LifePanel.Button("Put it down for now", "minus", () => hud.Post(new HudCommand.Goal(agent, null)));
        drop.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
        progress.AddChild(drop);
        progress.AddChild(Kit.Words("Changing a goal keeps the progress you’ve made.", 18, 560, wrap: true));
        Root.Body.AddChild(perks);
        Root.Body.AddChild(choose);
        for (int i = 0; i < 5; i++) AddOffer();

        var invite = Kit.Column(5);
        host.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
        host.Pressed += () =>
        {
            if (hud.State is { } s) hud.Post(new HudCommand.Host(s.AgentId));
        };
        cost.HorizontalAlignment = HorizontalAlignment.Center;
        invite.AddChild(host);
        invite.AddChild(cost);
        Root.Foot.AddChild(invite);
    }

    protected override Control ButtonOnTray => hud.GoalsButton;

    internal void ReturnToWants()
    {
        Toggle(true);
        Nav.Into(wants, Root.Body);
    }

    public void FromMood()
    {
        fromMood = true;
        Toggle(true);
    }

    public override bool Back()
    {
        if (!Root.Deep) return false;
        hud.life.Toggle(true);
        return true;
    }

    protected override void Reset()
    {
        agent = hud.State?.AgentId ?? "";
        Root.Deep = fromMood;
        fromMood = false;
    }

    void Move(int by)
    {
        if (hud.State is not { Aims.Count: > 1 } s) return;
        int i = s.Aims.FindIndex(a => a.AgentId == agent);
        agent = s.Aims[(i + by + s.Aims.Count) % s.Aims.Count].AgentId;
        Root.Rewind();
        Fill(s);
        Fit();
    }

    void AddOffer()
    {
        var row = new OfferRow();
        row.Card.Pressed += () =>
        {
            if (row.Offer is { } choice) hud.Post(new HudCommand.Goal(agent, choice.Key));
        };
        offers.Add(row);
        Root.Body.AddChild(row.Card);
    }

    protected override void Fill(HudState s)
    {
        if (s.Aims.Count == 0) { Toggle(false); return; }
        var aim = s.Aims[0];
        foreach (var a in s.Aims) if (a.AgentId == agent) { aim = a; break; }
        agent = aim.AgentId;
        portrait.Set(s, agent);
        if (painted?.Name != aim.Name) Say(person, aim.Name);
        prev.Visible = next.Visible = s.Aims.Count > 1;
        wants.Visible = agent == s.AgentId && s.Life is { Wants.Count: > 0 } or { Fears.Count: > 0 };
        progress.Visible = aim.Key.Length > 0;
        if (painted?.Title != aim.Title) Say(title, aim.Title);
        for (int i = 0; i < aim.Steps.Count; i++)
        {
            if (steps.Count == i)
            {
                var step = new StepRow();
                steps.Add(step);
                progress.AddChild(step.Row);
                progress.MoveChild(step.Row, i + 1);
            }
            steps[i].Set(aim.Steps[i]);
        }
        for (int i = aim.Steps.Count; i < steps.Count; i++) steps[i].Row.Visible = false;
        perks.Visible = aim.Perks.Count > 0;
        for (int i = 0; i < aim.Perks.Count; i++)
        {
            var perk = aim.Perks[i];
            if (benefits.Count == i)
            {
                var line = Kit.Words($"{perk.Label} · {perk.Effect}", wrap: true);
                benefits.Add((line, perk));
                perks.AddChild(line);
            }
            var (text, previous) = benefits[i];
            if (previous != perk)
            {
                text.Text = $"{perk.Label} · {perk.Effect}";
                benefits[i] = (text, perk);
            }
            text.Visible = true;
        }
        for (int i = aim.Perks.Count; i < benefits.Count; i++) benefits[i].Text.Visible = false;
        if (painted?.Key != aim.Key || painted.Offers.Count != aim.Offers.Count)
            Say(choose, aim.Offers.Count == 0 ? "" : progress.Visible ? "Or turn to" : "Pick a goal");
        while (aim.Offers.Count > offers.Count) AddOffer();
        for (int i = 0; i < offers.Count; i++) offers[i].Set(i < aim.Offers.Count ? aim.Offers[i] : null);
        painted = aim;
        if (hosting != s.Hosting || price != s.HostCost)
        {
            (hosting, price) = (s.Hosting, s.HostCost);
            cost.Text = hosting.Length > 0 ? hosting : $"Supper at home · {price} marks";
            host.Refuse(hosting.Length > 0 ? hosting : null);
        }
    }

    protected override float Limit(float available)
    {
        if (!choose.Visible) return available;
        float height = Chrome + choose.GetCombinedMinimumSize().Y;
        if (progress.Visible) height += progress.GetCombinedMinimumSize().Y + 10;
        if (perks.Visible) height += perks.GetCombinedMinimumSize().Y + 10;
        foreach (var row in offers)
        {
            if (!row.Card.Visible) break;
            float end = height + 10 + row.Card.GetCombinedMinimumSize().Y;
            if (end > available) return row == offers[0] ? available : height;
            height = end;
        }
        return Mathf.Min(height, available);
    }

    sealed class OfferRow
    {
        public readonly GlassCard Card;
        public GoalOffer? Offer { get; private set; }
        readonly Heading heading = new(Kit.Icon("target", 28, Kit.IconInk));

        public OfferRow()
        {
            heading.Row.AddChild(Kit.Icon("caret-right", 20, Kit.IconInk));
            Card = new GlassCard(heading.Row) { Visible = false };
        }

        public void Set(GoalOffer? offer)
        {
            if (Offer == offer) return;
            // Captures recreate the step list even when every line is unchanged.
            if (Offer != null && offer != null && Offer.Key == offer.Key && Offer.Title == offer.Title &&
                Offer.Why == offer.Why && Offer.Done == offer.Done && SameSteps(Offer.Steps, offer.Steps)) return;
            Offer = offer;
            Card.Visible = offer != null;
            if (offer == null) return;
            var first = offer.Steps.Count == 0 ? "" : $"First: {offer.Steps[Math.Min(offer.Done, offer.Steps.Count - 1)]}";
            heading.Set(offer.Title, first);
            Card.Tip = $"{offer.Why}\n{string.Join("\n", offer.Steps)}";
        }

        static bool SameSteps(IReadOnlyList<string> a, IReadOnlyList<string> b)
        {
            if (a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++) if (a[i] != b[i]) return false;
            return true;
        }
    }

    sealed class StepRow
    {
        public readonly VBoxContainer Row = Kit.Column(4);
        readonly Label text = Kit.Words("", wrap: true);
        readonly Bar bar = new Bar(12).Plain();
        StepStand? last;

        public StepRow()
        {
            Row.AddChild(text);
            Row.AddChild(bar);
        }

        public void Set(StepStand step)
        {
            Row.Visible = true;
            if (step == last) return;
            last = step;
            text.Text = $"{(step.Done ? "✓" : $"{step.Have:0.#}/{step.Need:0.#}")}  {step.Label}  {step.Reward}";
            bar.Share = (float)(step.Have / Math.Max(1, step.Need));
        }
    }
}

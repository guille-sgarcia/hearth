using System.Linq;
using Godot;
using Hearth.Hud.Cloth;
using Control = Godot.Control;
using static Hearth.Hud.LifePanel;

namespace Hearth.Hud;

public sealed class GoalsPanel(GameHud hud)
{
    public LinenSheet Root { get; } = new() { Name = "Goals", Visible = false, CustomMinimumSize = new Vector2(634, 0) };
    string? shown;
    bool fromMood;
    public void FromMood() { Toggle(true); fromMood = true; }
    public bool Back()
    {
        if (!Root.Visible || !fromMood) return false;
        hud.life.Toggle(true);
        return true;
    }
    string stamp = "";

    public void Toggle(bool open, string? agentId = null)
    {
        Root.Visible = open;
        if (!open) { fromMood = false; return; }
        hud.ClosePopups(Root);
        shown = agentId ?? hud.State?.AgentId;
        stamp = "";
        if (hud.State != null) Paint(hud.State);
        Nav.Into(Root);
    }

    public void Paint(HudState s)
    {
        if (!Root.Visible) return;
        var aim = s.Aims.FirstOrDefault(a => a.AgentId == shown) ?? s.Aims.FirstOrDefault();
        if (aim == null) { Toggle(false); return; }
        var next = $"{aim.AgentId}|{aim.Key}|{aim.Finished}|{s.Hosting}|{string.Join("/", aim.Steps)}|{string.Join("/", aim.Offers)}|{string.Join("/", aim.Perks)}";
        if (next == stamp) return;
        stamp = next;
        foreach (Node child in Root.GetChildren()) { Root.RemoveChild(child); child.QueueFree(); }
        var column = Kit.Column(10);
        Root.AddChild(column);
        var top = Kit.Row(10);
        top.AddChild(Button("Mood", "caret-left", () => hud.life.Toggle(true)));
        var title = Kit.Words($"{aim.Name} · Goals", 27, 760, Kit.Ink, most: 355);
        title.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        top.AddChild(title);
        top.AddChild(Button("Close", "x", () => Toggle(false)));
        column.AddChild(top);
        var body = Kit.Column(hud.FrameSize.Y < 950 ? 5 : 8);
        void Line(string text, int size = 19) => body.AddChild(Kit.Words(text, size, size > 19 ? 740 : 560, Kit.Ink, most: 540, wrap: true));
        if (s.Aims.Count > 1)
        {
            var people = new HFlowContainer();
            foreach (var a in s.Aims)
            {
                var b = Button(a.Name, "", () => Toggle(true, a.AgentId), Kit.Wool(s.People.TryGetValue(a.AgentId, out var p) ? p.Wool : null));
                b.Most = 200;
                b.On = a == aim;
                people.AddChild(b);
            }
            body.AddChild(people);
        }
        if (aim.Key.Length > 0)
        {
            Line(aim.Title, 24);
            foreach (var step in aim.Steps)
            {
                Line($"{(step.Done ? "✓" : $"{step.Have:0.#}/{step.Need:0.#}")}  {step.Label}  {step.Reward}");
                var bar = new Yarn(Kit.Plus, 5) { CustomMinimumSize = new Vector2(0, 8) };
                bar.Drop(new Vector2(0, 4), new Vector2(540 * Mathf.Clamp((float)(step.Have / System.Math.Max(1, step.Need)), 0, 1), 4));
                body.AddChild(bar);
            }
            body.AddChild(Button("Put it down for now", "minus", () => hud.Post(new HudCommand.Goal(aim.AgentId, null))));
            Line("Changing a goal keeps the progress you’ve made.");
        }
        foreach (var perk in aim.Perks) Line($"{perk.Label} · {perk.Effect}");
        Line(aim.Key.Length > 0 ? "Or turn to" : "Pick a goal", 22);
        foreach (var offer in aim.Offers)
        {
            var b = Button("", "target", () => hud.Post(new HudCommand.Goal(aim.AgentId, offer.Key)));
            var lines = Kit.Column(2);
            lines.AddChild(Kit.Words(offer.Title, 21, 740, Kit.Ink, most: 466));
            lines.AddChild(Kit.Words(offer.Why, 18, 560, Kit.Soft, most: 466));
            if (offer.Steps.Count > 0) lines.AddChild(Kit.Words($"First: {offer.Steps[System.Math.Min(offer.Done, offer.Steps.Count - 1)]}", 18, 580, Kit.Ink, most: 466));
            b.Add(lines);
            b.High = 90;
            b.Tip = string.Join("\n", offer.Steps);
            body.AddChild(b);
        }
        column.AddChild(Fields.Scroll(body, Mathf.Min(536, hud.FrameSize.Y - 380)));
        var host = Button("Have people round", "users", () => hud.Post(new HudCommand.Host(s.AgentId)), Kit.Butter);
        host.Add(Kit.Words(s.Hosting.Length > 0 ? s.Hosting : $"Supper at home · {s.HostCost} marks", 18, 560, Kit.Ink, most: 303));
        if (s.Hosting.Length > 0) host.Refuse(s.Hosting);
        column.AddChild(host);
        Layout(hud.FrameSize, 148);
        if (Nav.On) Nav.Into(body);
    }

    public void Layout(Vector2 size, float shelf)
    {
        if (!Root.Visible) return;
        Root.Size = Root.GetCombinedMinimumSize();
        Root.Position = new Vector2(34, size.Y - shelf - 12 - Root.Size.Y);
    }
}

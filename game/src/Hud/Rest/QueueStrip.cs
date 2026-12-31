using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.Hud.Glass;
using Control = Godot.Control;

namespace Hearth.Hud.Rest;

/// <summary>
/// Over the person panel: what they are at (its icon, words, how far along, and a stop), then what waits, an icon each. Pressing one of
/// those opens the list of what waits, where each can be moved up or dropped.
/// </summary>
public sealed partial class QueueStrip : Control
{
    const int Most = 4;
    readonly GameHud hud;
    readonly GlassSheet strip = new(8) { Glaze = Glaze.Panel with { Radius = 34 }, Name = "ActionQueue" };
    readonly HBoxContainer row = Kit.Row(8);
    /// <summary>The list of what waits.</summary>
    public GlassPanel Waits { get; } = new("What waits", 430) { Name = "Waits", Visible = false };
    readonly List<RoundButton> rounds = new();
    Bar? bar;
    double whole;
    string key = "";

    public QueueStrip(GameHud hud)
    {
        this.hud = hud;
        Name = "Queue";
        MouseFilter = MouseFilterEnum.Ignore;
        AddChild(strip);
        strip.AddChild(row);
        strip.MinimumSizeChanged += Lay;
        Waits.Closed += () => Toggle(false);
        Visible = false;
    }

    public QueueStrip() : this(null!) { }

    public void Toggle(bool open)
    {
        if (open) { hud.ClosePopups(Waits); hud.LayoutFixed(); }
        Kit.Show(Waits, open);
        foreach (var r in rounds) r.On = open;
        if (open) Nav.Into(Waits.Body);
        else if (Waits.IsAncestorOf(GetViewport().GuiGetFocusOwner() ?? this)) Nav.Into(rounds.FirstOrDefault());
    }

    public void Paint(HudState s)
    {
        var next = string.Join("|", s.Queue.Select((q) => $"{q.Kind}:{q.AgentId}:{q.Index}:{q.Label}:{q.Place}:{q.Disabled}:{q.Raisable}:{q.Duration}"));
        if (next != key)
        {
            key = next;
            Fill(s);
        }
        if (bar != null && s.Queue.FirstOrDefault((q) => q.Kind == "stop") is { } now) bar.Share = (float)Math.Clamp(1 - now.Remaining / whole, 0, 1);
    }

    void Fill(HudState s)
    {
        HudParts.Clear(row);
        rounds.Clear();
        bar = null;
        Visible = s.Queue.Count > 0;
        var now = s.Queue.FirstOrDefault((q) => q.Kind == "stop");
        if (now != null)
        {
            row.AddChild(new RoundButton(HudIcons.Action("", now.Label), 52, "") { On = true, FocusMode = FocusModeEnum.None, MouseFilter = MouseFilterEnum.Ignore });
            var words = Kit.Column(1);
            words.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            var line = Kit.Row(8);
            line.AddChild(Kit.Words(now.Label, 20, 700, most: 11 * Kit.SizeOf(20)));
            if (now.Place.Length > 0 && now.Place != now.Label) line.AddChild(Kit.Words(now.Place, 18, 560, Kit.Soft, most: 6.7f * Kit.SizeOf(18)));
            words.AddChild(line);
            if (now.Duration > 0)
            {
                whole = Math.Max(1, Math.Max(now.Duration, now.Remaining));
                words.AddChild(bar = new Bar(9) { SizeFlagsHorizontal = SizeFlags.ExpandFill });
                bar.CustomMinimumSize = new Vector2(150, 9);
            }
            row.AddChild(words);
            if (!now.Disabled)
            {
                var stop = new MiniButton("x", Kit.IconInk) { Name = "Stop", Tip = $"Stop · {now.Hint}" };
                stop.Pressed += () => hud.Post(new HudCommand.Stop(now.AgentId));
                row.AddChild(stop);
            }
            else row.AddChild(new Control { CustomMinimumSize = new Vector2(8, 0), MouseFilter = MouseFilterEnum.Ignore });
        }
        var waiting = s.Queue.Where((q) => q.Kind != "stop").ToList();
        foreach (var q in waiting.Take(waiting.Count > Most ? Most - 1 : Most))
        {
            var round = new RoundButton(HudIcons.Action("", q.Label), 52, $"Then: {q.Label}{(q.Place.Length > 0 && q.Place != q.Label ? " · " + q.Place : "")} · press to move or drop", () => Toggle(!Kit.Shown(Waits)));
            rounds.Add(round);
            row.AddChild(round);
        }
        if (waiting.Count > Most)
        {
            var rest = new Pill($"+{waiting.Count - Most + 1}", Kit.Clear, 20, 700) { High = 52, Pad = 14, Tip = "All that waits" };
            rest.Pressed += () => Toggle(!Kit.Shown(Waits));
            row.AddChild(rest);
        }
        HudParts.Clear(Waits.Body);
        foreach (var q in waiting)
        {
            var line = Kit.Row(10);
            var icon = Kit.Icon(HudIcons.Action("", q.Label), 24, Kit.IconInk);
            icon.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            line.AddChild(icon);
            var words = Kit.Column(0);
            words.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            words.AddChild(Kit.Words(q.Label, 20, 660, most: 230));
            if (q.Place.Length > 0 && q.Place != q.Label) words.AddChild(Kit.Words(q.Place, 18, 560, Kit.Soft, most: 230));
            line.AddChild(words);
            if (q.Raisable)
            {
                var up = new MiniButton("caret-up", Kit.IconInk) { Name = "Raise", Tip = "Sooner" };
                up.Pressed += () => hud.Post(new HudCommand.Raise(q.AgentId, q.Index));
                line.AddChild(up);
            }
            if (!q.Disabled)
            {
                var drop = new MiniButton("x", Kit.IconInk) { Name = "Drop", Tip = $"Drop · {q.Hint}" };
                drop.Pressed += () => hud.Post(new HudCommand.Drop(q.AgentId, q.Index));
                line.AddChild(drop);
            }
            var card = new GlassSheet(6) { Glaze = Glaze.Card };
            card.Pad(12, 4);
            card.AddChild(line);
            Waits.Body.AddChild(card);
        }
        if (waiting.Count == 0 && Kit.Shown(Waits)) Toggle(false);
        foreach (var r in rounds) r.On = Kit.Shown(Waits);
        Lay();
    }

    void Lay()
    {
        var size = Visible ? strip.GetCombinedMinimumSize() : Vector2.Zero;
        if (strip.Size != size) strip.Size = size;
        if (Size != size) Size = size;
    }
}

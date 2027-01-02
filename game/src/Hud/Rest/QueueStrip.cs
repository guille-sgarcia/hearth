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
    /// <summary>How far along each thing they do now is, by its channel.</summary>
    readonly List<(Bar Bar, string Channel, double Whole)> bars = new();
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
        else if (GetViewport().GuiGetFocusOwner() is not { } on || Waits.IsAncestorOf(on)) Nav.Into(rounds.FirstOrDefault(), hud.Portrait);
    }

    public void Paint(HudState s)
    {
        var next = string.Join("|", s.Queue.Select((q) => $"{q.Kind}:{q.AgentId}:{q.Index}:{q.Label}:{q.Place}:{q.Disabled}:{q.Raisable}:{q.Duration}:{q.Channel}:{q.Which}"));
        if (next != key)
        {
            key = next;
            Fill(s);
        }
        foreach (var (bar, channel, whole) in bars)
            if (s.Queue.FirstOrDefault((q) => q.Kind == "stop" && q.Channel == channel) is { } now) bar.Share = (float)Math.Clamp(1 - now.Remaining / whole, 0, 1);
    }

    void Fill(HudState s)
    {
        using var kept = Nav.Keep(strip);
        using var held = Nav.Keep(Waits);
        HudParts.Clear(row);
        rounds.Clear();
        bars.Clear();
        Visible = s.Queue.Count > 0;
        var now = s.Queue.Where((q) => q.Kind == "stop").ToList();
        // (One thing stands in the row itself; a meal, the chair under it and the talk over it stand under each other, each with its own x.)
        var several = now.Count > 1;
        var into = several ? Kit.Column(6) : (BoxContainer)row;
        if (several) row.AddChild(into);
        foreach (var run in now)
        {
            var line = several ? Kit.Row(8) : row;
            if (several) into.AddChild(line);
            Running(run, line, several);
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
                up.Pressed += () => hud.Post(new HudCommand.Raise(q.AgentId, q.Index, q.What));
                line.AddChild(up);
            }
            if (!q.Disabled)
            {
                var drop = new MiniButton("x", Kit.IconInk) { Name = "Drop", Tip = $"Drop · {q.Hint}" };
                drop.Pressed += () => hud.Post(new HudCommand.Drop(q.AgentId, q.Index, q.What));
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

    void Running(HudQueueItem now, HBoxContainer into, bool several)
    {
        into.AddChild(new RoundButton(HudIcons.Action("", now.Label), several ? 40 : 52, "") { On = true, FocusMode = FocusModeEnum.None, MouseFilter = MouseFilterEnum.Ignore });
        var words = Kit.Column(1);
        words.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        words.SizeFlagsHorizontal = several ? SizeFlags.ExpandFill : SizeFlags.Fill;
        var line = Kit.Row(8);
        line.AddChild(Kit.Words(now.Label, 20, 700, most: 11 * Kit.SizeOf(20)));
        if (now.Place.Length > 0 && now.Place != now.Label) line.AddChild(Kit.Words(now.Place, 18, 560, Kit.Soft, most: 6.7f * Kit.SizeOf(18)));
        words.AddChild(line);
        if (now.Duration > 0)
        {
            var bar = new Bar(several ? 7 : 9) { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            words.AddChild(bar);
            bar.CustomMinimumSize = new Vector2(150, several ? 7 : 9);
            bars.Add((bar, now.Channel, Math.Max(1, Math.Max(now.Duration, now.Remaining))));
        }
        into.AddChild(words);
        if (now.Disabled)
        {
            into.AddChild(new Control { CustomMinimumSize = new Vector2(8, 0), MouseFilter = MouseFilterEnum.Ignore });
            return;
        }
        var stop = new MiniButton("x", Kit.IconInk) { Name = "Stop", Tip = several ? $"{(now.Hint == "Stop" ? $"Stop: {now.Label}" : now.Hint)} · the rest goes on" : $"Stop · {now.Hint}" };
        stop.Pressed += () => hud.Post(new HudCommand.Stop(now.AgentId, now.Channel, now.What));
        into.AddChild(stop);
    }

    void Lay()
    {
        var size = Visible ? strip.GetCombinedMinimumSize() : Vector2.Zero;
        if (strip.Size != size) strip.Size = size;
        if (Size != size) Size = size;
    }
}

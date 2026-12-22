using System;
using System.Linq;
using Godot;
using Hearth.Core.Sim;
using Control = Godot.Control;
using static Hearth.Hud.HudParts;

namespace Hearth.Hud;

/// <summary>
/// src/hud/action-menu.ts: the paper card beside an object, a person or a stair listing what can be
/// done (greyed with the reason when taken, empty or already listed), the one-line "Go here" card on
/// the floor, and the queue of pills over the shelf — what the played person does now (Stop) and
/// has waiting (Drop). A household member's card says what they are doing, with a Stop of its own.
/// </summary>
public sealed class ActionCard
{
    readonly GameHud hud;
    public PanelContainer Root { get; }
    /// <summary>The queue's pills: one row centred over the prompt, wrapping clear of the duty board when narrow.</summary>
    public HFlowContainer Queue { get; }
    readonly VBoxContainer column;
    string? target;
    string key = "";
    string queueKey = "";
    HudCard? shown;

    public ActionCard(GameHud hud)
    {
        this.hud = hud;
        Root = Make<PanelContainer>("ActionCard", "ActionCard");
        Root.Visible = false;
        column = Column(1);
        Root.AddChild(column);
        Queue = new HFlowContainer { Name = "ActionQueue", Alignment = FlowContainer.AlignmentMode.Center, MouseFilter = Control.MouseFilterEnum.Ignore };
        Queue.AddThemeConstantOverride("h_separation", Gap);
        Queue.AddThemeConstantOverride("v_separation", Gap);
    }

    public string? Target => target;

    public void Open(string id, Vector3? point, int story)
    {
        target = point is { } p ? HudCapture.GroundTarget(p.X, p.Y, p.Z, story) : id;
        key = "";
        if (hud.Session != null) hud.Session.CardTarget = target;
        hud.ClosePopups(Root);
    }

    public void Close()
    {
        target = null;
        shown = null;
        key = "";
        if (hud.Session != null) hud.Session.CardTarget = null;
        Show(Root, false);
    }

    public void Paint(HudState s)
    {
        PaintQueue(s);
        if (target == null) return;
        var card = s.Card;
        if (card == null || card.Target != target)
        {
            // The session has not caught up with the target yet, or the thing is gone.
            if (card == null && shown != null) Close();
            return;
        }
        shown = card;
        var next = $"{card.Title}|{card.Note}|{string.Join(",", card.Items.Select((i) => $"{i.Id}:{i.Label}:{i.Disabled}"))}|{string.Join("/", card.Memo)}|{string.Join("/", card.Standing.Select((r) => r.Label + r.Reason))}|{string.Join(",", card.Topics.Select((t) => t.Label))}|{card.Autonomy}|{card.Doing?.Label}:{card.Doing?.Place}";
        if (next == key) return;
        key = next;
        Clear(column);
        var here = card.Kind == "ground";
        Root.CustomMinimumSize = new Vector2(here ? 112 : 196, 0);
        if (!here)
        {
            var title = Text("CardTitle", card.Title);
            var pad = new MarginContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            pad.AddThemeConstantOverride("margin_left", 6);
            pad.AddThemeConstantOverride("margin_right", 6);
            pad.AddThemeConstantOverride("margin_top", 2);
            var head = Column(2);
            head.AddChild(title);
            if (card.Note.Length > 0)
            {
                var note = Text("NoteLabel", card.Note, wrap: true);
                note.AddThemeFontOverride("font", ItalicNote());
                head.AddChild(note);
            }
            if (card.Memo.Count > 0)
            {
                // Where the pair stands, then what the played person remembers of them.
                var memo = Column(1);
                var gap = new MarginContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
                gap.AddThemeConstantOverride("margin_top", 2);
                gap.AddThemeConstantOverride("margin_bottom", 4);
                for (var i = 0; i < card.Memo.Count; i++)
                {
                    var line = Text(i == 0 && !IsMemory(card.Memo[i]) ? "SectionLabel" : "MetaLabel", card.Memo[i]);
                    if (IsMemory(card.Memo[i])) line.AddThemeColorOverride("font_color", card.Memo[i][0] == '−' ? HudTheme.RentRed : card.Memo[i][0] == '+' ? HudTheme.DutyGreen : HudTheme.InkA(0.62f));
                    memo.AddChild(line);
                }
                gap.AddChild(memo);
                head.AddChild(gap);
            }
            if (card.Standing.Count > 0) head.AddChild(JournalPanel.StandingList(card.Standing));
            pad.AddChild(head);
            column.AddChild(pad);
        }
        foreach (var item in card.Items)
        {
            var actionId = item.Id;
            var button = Button("CardItem", item.Label, () => Choose(card, actionId), item.Hint.Length > 0 ? item.Hint : null);
            button.Alignment = HorizontalAlignment.Left;
            button.Disabled = item.Disabled;
            button.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            column.AddChild(button);
        }
        if (card.Topics.Count > 0) column.AddChild(TopicRow(card));
        if (card.Doing is { } doing) column.AddChild(DoingRow(doing));
        if (card.Autonomy.Length > 0)
        {
            var who = card.Target[SocialOffers.PERSON_TARGET.Length..];
            var row = Row(6);
            var pad = new MarginContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            pad.AddThemeConstantOverride("margin_left", 8);
            pad.AddThemeConstantOverride("margin_top", 4);
            row.AddChild(Text("MetaLabel", "Autonomy"));
            var toggle = Button("PillButton", card.Autonomy, () => hud.Post(new HudCommand.Autonomy(who, null)),
                "Full: they look after themselves. Low: only pressing needs. Off: they wait for you.");
            row.AddChild(toggle);
            pad.AddChild(row);
            column.AddChild(pad);
        }
        Root.Size = Root.GetCombinedMinimumSize();
        // A wrapped note measures its height at the width it had; once the card has its width, fit again.
        Callable.From(() => { Root.Size = Vector2.Zero; Root.Size = Root.GetCombinedMinimumSize(); }).CallDeferred();
        if (!Root.Visible)
        {
            Show(Root, true, new Vector2(0, 0));
            if (KeyboardNav) Callable.From(() => FirstFocus(Root)?.GrabFocus()).CallDeferred();
        }
    }

    /// <summary>"Talk about": the topics the played person can raise, as small pills that wrap.</summary>
    Control TopicRow(HudCard card)
    {
        var pad = new MarginContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        pad.AddThemeConstantOverride("margin_left", 8);
        pad.AddThemeConstantOverride("margin_right", 6);
        pad.AddThemeConstantOverride("margin_top", 6);
        pad.AddThemeConstantOverride("margin_bottom", 2);
        var box = Column(4);
        box.AddChild(Text("SectionLabel", "TALK ABOUT"));
        var flow = new HFlowContainer { MouseFilter = Control.MouseFilterEnum.Ignore, CustomMinimumSize = new Vector2(180, 0) };
        flow.AddThemeConstantOverride("h_separation", 4);
        flow.AddThemeConstantOverride("v_separation", 4);
        foreach (var topic in card.Topics)
        {
            var id = topic.Id;
            flow.AddChild(Button("TopicPill", topic.Label, () => Choose(card, id)));
        }
        box.AddChild(flow);
        pad.AddChild(box);
        return pad;
    }

    /// <summary>"Now": what a household member is doing, and a button to call it off.</summary>
    Control DoingRow(HudQueueItem doing)
    {
        var pad = new MarginContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        pad.AddThemeConstantOverride("margin_left", 8);
        pad.AddThemeConstantOverride("margin_right", 6);
        pad.AddThemeConstantOverride("margin_top", 6);
        var row = Row(8);
        var said = Column(0);
        said.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        said.AddChild(Text("SectionLabel", "NOW"));
        said.AddChild(Text("MetaLabel", doing.Place.Length > 0 ? $"{doing.Label} · {doing.Place}" : doing.Label));
        row.AddChild(said);
        var stop = Button("PillButton", "Stop", () => hud.Post(new HudCommand.Stop(doing.AgentId)), doing.Hint);
        stop.SizeFlagsVertical = Control.SizeFlags.ShrinkEnd;
        row.AddChild(stop);
        pad.AddChild(row);
        return pad;
    }

    static bool IsMemory(string line) => line.Length > 1 && line[1] == ' ' && line[0] is '+' or '−' or '·';

    static FontVariation? italic;
    static FontVariation ItalicNote()
    {
        if (italic != null) return italic;
        italic = HudTheme.Face(false, 380);
        italic.VariationTransform = new Transform2D(1, 0, 0.18f, 1, 0, 0);
        return italic;
    }

    void Choose(HudCard card, string actionId)
    {
        var agent = hud.State?.AgentId ?? "";
        HudCommand command = card.Kind switch
        {
            "ground" => new HudCommand.Walk(agent, card.X, card.Z, card.Story),
            "stair" => new HudCommand.Stairs(agent, card.Target[HudCapture.STAIR_PREFIX.Length..]),
            "person" => new HudCommand.Social(agent, card.Target[SocialOffers.PERSON_TARGET.Length..], actionId),
            _ => new HudCommand.Use(agent, card.Target, actionId),
        };
        hud.Post(command);
        Close();
    }

    /// <summary>Keep the card beside its thing as the camera moves (every frame).</summary>
    public void Place()
    {
        if (shown == null || !Root.Visible) return;
        var size = Root.GetParent<Control>().Size;
        var scale = hud.AppliedScale;
        Vector2? Spot(double x, double y, double z) => hud.Project?.Invoke(new Vector3((float)x, (float)y, (float)z)) / scale;
        float left, right, top;
        var card = shown;
        if (card.Kind == "object")
        {
            left = float.MaxValue; right = float.MinValue; top = float.MaxValue;
            var seen = false;
            var (s, c) = Math.SinCos(card.Yaw);
            foreach (var (lx, lz) in new[] { (card.HalfX, card.HalfZ), (card.HalfX, -card.HalfZ), (-card.HalfX, card.HalfZ), (-card.HalfX, -card.HalfZ) })
            {
                var wx = card.X + lx * c - lz * s;
                var wz = card.Z + lx * s + lz * c;
                foreach (var y in new[] { 0.2, 1.05 })
                {
                    if (Spot(wx, y, wz) is not { } p) continue;
                    seen = true;
                    left = Math.Min(left, p.X);
                    right = Math.Max(right, p.X);
                    top = Math.Min(top, p.Y);
                }
            }
            if (!seen) { Root.Modulate = new Color(1, 1, 1, 0); return; }
        }
        else
        {
            if (Spot(card.X, card.Y, card.Z) is not { } p) { Root.Modulate = new Color(1, 1, 1, 0); return; }
            var lift = card.Kind == "ground" ? 18 : card.Kind == "stair" ? 40 : 36;
            left = p.X; right = p.X; top = p.Y - lift;
        }
        const float margin = 8;
        var gap = card.Kind == "object" ? 22 : card.Kind == "ground" ? 14 : 26;
        var width = Root.Size.X;
        var x = right + gap;
        if (x + width > size.X - margin) x = left - width - gap;
        var yTop = Math.Min(size.Y - Root.Size.Y - 100, Math.Max(margin, top));
        var target = Avoid(new Rect2(new Vector2(Math.Max(margin, x), yTop), Root.Size), size, margin);
        // Glide rather than jump as the view turns.
        Root.Position = Root.Position.DistanceTo(target) > 200 ? target : Root.Position.Lerp(target, 0.45f);
    }

    /// <summary>
    /// Moves the card off the action queue and the workplace board, which sit over the shelf: up above
    /// what it covers if it fits there, else to whichever side has room.
    /// </summary>
    Vector2 Avoid(Rect2 rect, Vector2 size, float margin)
    {
        foreach (var other in new Control?[] { Queue, hud.duty?.Root })
        {
            if (other is not { Visible: true } || other.Modulate.A < 0.05f) continue;
            var keep = new Rect2(other.Position, other.Size).Grow(6);
            if (!rect.Intersects(keep)) continue;
            if (keep.Position.Y - rect.Size.Y >= margin)
                rect.Position = new Vector2(rect.Position.X, keep.Position.Y - rect.Size.Y);
            else
            {
                var leftRoom = keep.Position.X - margin;
                var rightRoom = size.X - margin - keep.End.X;
                rect.Position = new Vector2(rightRoom >= rect.Size.X || rightRoom > leftRoom ? keep.End.X : keep.Position.X - rect.Size.X, rect.Position.Y);
                rect.Position = new Vector2(Math.Clamp(rect.Position.X, margin, Math.Max(margin, size.X - margin - rect.Size.X)), rect.Position.Y);
            }
        }
        return rect.Position;
    }

    void PaintQueue(HudState s)
    {
        var next = string.Join("|", s.Queue.Select((q) => $"{q.Kind}:{q.AgentId}:{q.Index}:{q.Label}:{q.Place}:{q.Disabled}:{q.Raisable}"));
        if (next == queueKey) return;
        queueKey = next;
        Clear(Queue);
        foreach (var item in s.Queue)
        {
            var face = Column(0);
            var stop = item.Kind == "stop";
            var label = Text("QueueLabel", item.Label + (stop && !item.Disabled ? "  ×" : item.Kind == "drop" ? "  −" : ""));
            if (stop) label.AddThemeColorOverride("font_color", HudTheme.Cream);
            face.AddChild(label);
            if (item.Place.Length > 0 && item.Place != item.Label)
            {
                var place = Text("QueuePlace", item.Place);
                if (stop) place.AddThemeColorOverride("font_color", new Color(HudTheme.Cream, 0.66f));
                face.AddChild(place);
            }
            var agent = item.AgentId;
            var index = item.Index;
            System.Action press = stop ? () => hud.Post(new HudCommand.Stop(agent)) : () => hud.Post(new HudCommand.Drop(agent, index));
            var button = Composed(stop ? "QueueStop" : "QueuePill", face, press, item.Hint);
            button.Disabled = item.Disabled;
            button.SizeFlagsVertical = Control.SizeFlags.ShrinkEnd;
            if (item.Raisable)
            {
                // A small arrow before a waiting use moves it up the list.
                var up = Button("QueueRaise", "‹", () => hud.Post(new HudCommand.Raise(agent, index)), "Do this sooner");
                up.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
                Queue.AddChild(up);
            }
            Queue.AddChild(button);
            button.Modulate = new Color(1, 1, 1, 0);
            button.CreateTween().TweenProperty(button, "modulate:a", 1f, Ease);
        }
        Queue.Visible = s.Queue.Count > 0;
    }

    const int Gap = 6;

    /// <summary>
    /// Centres the queue over the prompt. When it would run into the duty board (six household pills at
    /// 1280 px did), it keeps to the room right of the board and wraps onto more rows.
    /// </summary>
    public void Layout(Vector2 size, float shelf, float prompt)
    {
        var widths = new System.Collections.Generic.List<float>();
        float rowHeight = 0;
        foreach (var child in Queue.GetChildren())
            if (child is Control c && c.Visible)
            {
                var m = c.GetCombinedMinimumSize();
                widths.Add(m.X);
                rowHeight = Mathf.Max(rowHeight, m.Y);
            }
        float one = widths.Sum() + Gap * Mathf.Max(0, widths.Count - 1);
        float left = 16, right = size.X - 16;
        var duty = hud.duty?.Root;
        if (duty is { Visible: true } && (size.X + one) / 2 > duty.Position.X && (size.X - one) / 2 < duty.Position.X + duty.Size.X + 12)
            left = duty.Position.X + duty.Size.X + 12;
        // (And clear of the alerts and the guide, bottom right.)
        if (hud.aside is { Showing: true } aside && (size.X + one) / 2 > aside.Root.Position.X - 12) right = aside.Root.Position.X - 12;
        var room = Mathf.Max(80, right - left);
        // Greedy rows, as the flow container lays them out.
        int rows = widths.Count > 0 ? 1 : 0;
        float line = 0, widest = 0;
        foreach (var w in widths)
        {
            var next = line == 0 ? w : line + Gap + w;
            if (next > room && line > 0)
            {
                rows++;
                widest = Mathf.Max(widest, line);
                line = w;
            }
            else line = next;
        }
        widest = Mathf.Max(widest, line);
        var height = rows * rowHeight + Gap * Mathf.Max(0, rows - 1);
        Queue.Size = new Vector2(widest + 1, height);
        var x = left > 16 || right < size.X - 16 ? left + (room - widest) / 2 : (size.X - widest) / 2;
        Queue.Position = new Vector2(x, size.Y - shelf - 14 - prompt - 10 - height);
    }
}

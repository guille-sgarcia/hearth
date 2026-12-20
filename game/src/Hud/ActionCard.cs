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
/// the floor, and the queue of pills over the shelf — what runs now (Stop), household trips (Stop) and
/// waiting uses (Drop).
/// </summary>
public sealed class ActionCard
{
    readonly GameHud hud;
    public PanelContainer Root { get; }
    public HBoxContainer Queue { get; }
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
        Queue = Row(6);
        Queue.Name = "ActionQueue";
        Queue.Alignment = BoxContainer.AlignmentMode.Center;
        Queue.MouseFilter = Control.MouseFilterEnum.Ignore;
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
        var next = $"{card.Title}|{card.Note}|{string.Join(",", card.Items.Select((i) => $"{i.Id}:{i.Label}:{i.Disabled}"))}|{string.Join("/", card.Memo)}|{string.Join(",", card.Topics.Select((t) => t.Label))}|{card.Autonomy}";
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

    public void Layout(Vector2 size, float shelf, float prompt)
    {
        var w = Queue.GetCombinedMinimumSize();
        Queue.Size = w;
        Queue.Position = new Vector2((size.X - w.X) / 2, size.Y - shelf - 14 - prompt - 10 - w.Y);
    }
}

using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.Core.Sim;
using Hearth.Hud.Cloth;
using Control = Godot.Control;

namespace Hearth.Hud;

/// <summary>The letter stays by the town. All other notices follow their person or piece.</summary>
public sealed partial class AsideColumn : VBoxContainer
{
    readonly GameHud hud;
    readonly HashSet<string> put = new(), told = new();
    readonly List<(Alert Alert, WovenLabel Label)> alerts = new();
    readonly List<(HudHelp Help, WovenLabel Label, Yarn String)> needs = new();
    readonly List<Rect2> keeps = new();
    readonly TextureRect tangle = Picture("thread/tangle", 94, 68, Kit.Low);
    public Control World { get; } = new() { Name = "Trouble", MouseFilter = MouseFilterEnum.Ignore };
    string eventId = "";
    WovenLabel? eventLine;
    Yarn? cord;
    float cordWidth;
    readonly List<(Vector2 From, Vector2 To)> ends = new();
    readonly List<Label> values = new();
    readonly List<TextureRect> cameras = new();
    public bool Covers(Rect2 box) => World.Visible && needs.Any(n => n.Label.GetRect().Intersects(box));
    readonly List<TextureRect> arrows = new();
    string stamp = "", passed = "";
    public event System.Action? Alerted;
    public float Headroom(string id) => id == hud.State?.AgentId && hud.State.Life?.Mood < -25 && !Kit.Still && tangle.Visible && Head(id) is { } p ? Mathf.Max(0, p.Y - tangle.Position.Y + 8) : 0;
    public bool Showing => question.Visible || GetChildCount() > 1;

    static TextureRect Picture(string name, float w, float h, Color tint) => new()
    {
        Texture = Kit.Picture(name), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
        Size = new Vector2(w, h), SelfModulate = tint, MouseFilter = MouseFilterEnum.Ignore,
    };

    public AsideColumn(GameHud hud)
    {
        this.hud = hud;
        Name = "Aside";
        MouseFilter = MouseFilterEnum.Ignore;
        AddThemeConstantOverride("separation", 12);
        AddChild(question);
        World.AddChild(tangle);
        tangle.Visible = false;
        tangle.MouseFilter = MouseFilterEnum.Stop;
        tangle.MouseDefaultCursorShape = CursorShape.PointingHand;
        tangle.GuiInput += e =>
        {
            if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
            {
                tangle.AcceptEvent();
                hud.ToggleFeelings();
            }
        };
        tangle.PivotOffset = tangle.Size / 2;
    }

    public AsideColumn() : this(null!) { }

    static void Clear(Node node)
    {
        foreach (Node child in node.GetChildren()) { node.RemoveChild(child); child.QueueFree(); }
    }

    void Dismiss(string id)
    {
        put.Add(id);
        stamp = "";
        if (hud.State != null) Paint(hud.State);
    }

    // Invites have their own lifetime. A camera move or a new alert must not replace a focused answer.
    QuestionView? pending;
    MeetingReminder? reminder;
    string? work;
    bool showRent;
    Control? rent;
    WovenLabel? switcher;
    double? answered;
    readonly LinenSheet question = new(22) { Name = "ResidentQuestion", Visible = false };
    Label? countdown;
    int minutes;
    string sender = "";
    (bool Yes, bool No) bindings;

    void Ask(HudState s)
    {
        var now = s.Day * 1440 + s.Minute;
        var keys = s.Question == null ? default : (Hearth.Menu.Prefs.Keys.ActionOf("Y") == null, Hearth.Menu.Prefs.Keys.ActionOf("X") == null);
        if (s.Question != pending || keys != bindings || s.Reminder != reminder || s.WorkReminder != work)
        {
            if (pending is { } prior && prior.To == s.AgentId && prior.Until <= now && answered != prior.Until)
                hud.Toast($"{sender}’s question has passed without an answer.");
            bindings = keys;
            if (pending != s.Question || reminder != s.Reminder || work != s.WorkReminder) showRent = false;
            pending = s.Question;
            reminder = s.Reminder;
            work = s.WorkReminder;
            answered = null;
            Clear(question);
            countdown = null;
            minutes = -1;
            question.Visible = pending != null || work != null;
            if (pending == null && (reminder != null || work != null))
            {
                var details = Kit.Column(9);
                if (work != null) details.AddChild(Kit.Words(work, 20, 620, Kit.Ink, most: 330, wrap: true));
                if (reminder is { } meeting)
                {
                    details.AddChild(Kit.Words(meeting.Line, 20, 620, Kit.Ink, most: 330, wrap: true));
                    details.AddChild(LifePanel.Button("Go to it", "check-circle", () => hud.Post(new HudCommand.GoToMeeting(meeting.EventId)), Kit.Butter));
                }
                question.AddChild(details);
                question.Visible = true;
            }
            if (pending is not { } q) return;
            var who = s.People.GetValueOrDefault(q.From);
            sender = who?.First ?? q.Line.Split(':')[0];
            var cloth = Kit.Wool(who?.Wool);
            var rows = Kit.Column(9);
            if (work != null) rows.AddChild(Kit.Words(work, 20, 620, Kit.Ink, most: 330, wrap: true));
            var name = new WovenLabel(sender, cloth, 22, 740) { Icon = "chats", Most = 180 }.Plain();
            countdown = Kit.Words("", 18, 580, name.Words, figures: true);
            name.Add(countdown);
            rows.AddChild(name);
            var line = q.Line.StartsWith(sender + ":") ? q.Line[(sender.Length + 1)..].Trim() : q.Line;
            rows.AddChild(Kit.Words(line, 20, 620, Kit.Ink, most: 330, wrap: true));
            var choices = Kit.Row(10);
            var yes = LifePanel.Button("Yes", "check-circle", () => Reply(q, true), Kit.Butter);
            var no = LifePanel.Button("No", "x", () => Reply(q, false));
            yes.Name = "Accept";
            no.Name = "Decline";
            yes.SizeFlagsHorizontal = no.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            if (bindings.Yes) yes.Add(new KeyCap("Y", Kit.Ink));
            if (bindings.No) no.Add(new KeyCap("X", Kit.Ink));
            choices.AddChild(yes);
            choices.AddChild(no);
            rows.AddChild(choices);
            question.AddChild(rows);
            Alerted?.Invoke();
        }
        if (pending == null || countdown == null) return;
        var left = System.Math.Max(1, (int)System.Math.Ceiling(pending.Until - now));
        if (left == minutes) return;
        minutes = left;
        countdown.Text = $"{left} min left";
    }

    void Reply(QuestionView q, bool yes)
    {
        if (pending != q || answered.HasValue) return;
        answered = q.Until;
        hud.Post(new HudCommand.SocialReply(q.Until, yes));
        question.Visible = false;
        hud.LayoutFixed();
    }

    public bool AnswerKey(InputEvent e)
    {
        if (pending is not { } q || !question.IsVisibleInTree() || hud.Muted || hud.CardOpen ||
            GetViewport().GuiGetFocusOwner() is LineEdit or TextEdit) return false;
        if (e is InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.Y or JoyButton.X } pad)
            Reply(q, pad.ButtonIndex == JoyButton.Y);
        else if (e is InputEventKey { Pressed: true, Echo: false, ShiftPressed: false, CtrlPressed: false, AltPressed: false, MetaPressed: false, Keycode: Key.Y or Key.X } key && Hearth.Menu.Prefs.ActionOf(e) == null)
            Reply(q, key.Keycode == Key.Y);
        else return false;
        return true;
    }

    public void Paint(HudState s)
    {
        Ask(s);
        var low = s.Life?.AllCauses.FirstOrDefault(c => c.Value < 0);
        tangle.TooltipText = low?.Evidence?.Text ?? low?.Label ?? "See how they feel";
        var ids = s.Alerts.Select(a => a.Id).ToHashSet();
        put.RemoveWhere(id => !ids.Contains(id));
        told.RemoveWhere(id => !ids.Contains(id));
        var live = s.Alerts.Where(a => !put.Contains(a.Id))
            .OrderByDescending(a => a.Urgent).Take(3).ToList();
        if (live.Count(a => told.Add(a.Id)) > 0) Alerted?.Invoke();
        var item = s.Town.Events.FirstOrDefault(e => e.State == "planned" && e.Id != passed &&
            (e.Day - s.Day) * 1440 + e.Start - s.Minute is > 0 and <= 30);
        var next = $"{s.AgentId}|{item?.Id}|{s.Question}|{s.Reminder}|{s.WorkReminder}|{string.Join("/", live.Select(a => a.Id + a.Text))}|{string.Join("/", s.Help.Select(h => h.ObjectId + h.Offer + h.Need.Id))}";
        if (next == stamp)
        {
            for (int i = 0; i < values.Count; i++)
            {
                var n = s.Help[i].Need;
                var text = $"{n.Label} {n.Value:0}";
                if (values[i].Text != text) { values[i].Text = text; lastLayout = null; }
            }
            return;
        }
        rent = switcher = null;
        stamp = next;
        lastLayout = null;
        foreach (Node child in GetChildren())
        {
            if (child == question) continue;
            RemoveChild(child);
            child.QueueFree();
        }
        var retain = eventLine != null && item != null && eventId == item.Id;
        foreach (Node child in World.GetChildren())
        {
            if (child == tangle || retain && (child == eventLine || child == cord)) continue;
            World.RemoveChild(child);
            child.QueueFree();
        }
        alerts.Clear();
        needs.Clear();
        if (!retain) { eventLine = null; cord = null; }
        ends.Clear();
        arrows.Clear();
        cameras.Clear();
        values.Clear();
        foreach (var a in live)
        {
            if (a.Id == "rent") { Letter(a, s); continue; }
            var b = new WovenLabel(a.Text, Kit.Wool(s.People.GetValueOrDefault(a.AgentId)?.Wool))
                { High = 46, Icon = a.Urgent ? "warning" : "door-open", Most = 320, Tip = "Go there" };
            b.Pressed += () =>
            {
                if (hud.State?.Alerts.FirstOrDefault(x => x.Id == a.Id) is not { } current) return;
                hud.Post(new HudCommand.Look(current.X, current.Z, current.Story));
                if (a.AgentId != hud.State.AgentId) hud.OpenCard(SocialOffers.PERSON_TARGET + a.AgentId);
                if (a.Id.StartsWith("guest:")) Dismiss(a.Id);
            };
            b.Add("x", "Dismiss", () => Dismiss(a.Id));
            World.AddChild(b);
            alerts.Add((a, b));
        }
        foreach (var h in s.Help)
        {
            var yarn = new Yarn(Kit.Low, 6);
            var b = new WovenLabel(h.Verb, Kit.Low, 25, 760) { Name = "Need_" + h.Need.Id, High = 54, Warn = true, Pad = 25, Most = 225 };
            b.Add(Kit.Icon("warning", 22, Kit.Ink));
            values.Add(Kit.Words($"{h.Need.Label} {h.Need.Value:0}", 19, 680, Kit.Ink));
            b.Add(values[^1]);
            cameras.Add(Kit.Icon("video-camera", 22, Kit.Ink));
            b.Add(cameras[^1]);
            var direction = Kit.Icon("caret-right", 22, Kit.Ink);
            direction.Visible = false;
            arrows.Add(direction);
            ends.Add((Vector2.Inf, Vector2.Inf));
            b.Add(direction);
            b.Pressed += () =>
            {
                if (h.ObjectId == "") hud.Post(new HudCommand.Build());
                else if (direction.Visible) hud.Post(new HudCommand.Look(h.X, h.Z, h.Story));
                else hud.Post(new HudCommand.Use(s.AgentId, h.ObjectId, h.Offer));
            };
            World.AddChild(yarn);
            World.MoveChild(yarn, 0);
            World.AddChild(b);
            needs.Add((h, b, yarn));
        }
        if (!retain && item != null)
        {
            eventId = item.Id;
            var b = new WovenLabel("", Kit.Town) { High = 76, Icon = "music-notes" }.Plain();
            var eventText = Kit.Column(0);
            eventText.AddChild(Kit.Words(item.Title, 24, 760, Kit.Cream, most: 405));
            eventText.AddChild(Kit.Words(item.When, 18, 600, Kit.Cream, most: 405));
            b.Add(eventText);
            var go = LifePanel.Button("Go", "person-simple-walk", () => hud.Post(new HudCommand.Walk(s.AgentId, item.X, item.Z, 0)), Kit.Butter);
            go.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            b.Add(go);
            go.MouseFilter = MouseFilterEnum.Stop;
            b.Add("x", "Dismiss", () => { passed = item.Id; Paint(s); });
            Bunting(hud.FrameSize.X);
            World.AddChild(eventLine = b);
            b.Visible = false;
            Kit.Show(b, true, new Vector2(0, -70), .5f);
        }
        hud.LayoutFixed();
    }

    void Bunting(float width)
    {
        cord?.QueueFree();
        cordWidth = width;
        var start = new Vector2(width * .08f, -8);
        var end = new Vector2(width - start.X, -8);
        cord = new Yarn(Kit.UndyedYarn, 4)
        {
            Points = Yarn.Bezier(start, new Vector2(width * .32f, 134), new Vector2(width * .68f, 134), end),
        };
        World.AddChild(cord);
        World.MoveChild(cord, 0);
        Color[] colors = [Kit.Linen, Kit.Wool("fern"), Kit.Wool("berry"), Kit.Wool("mist"), Kit.Wool("citron")];
        var count = (int)((end.X - start.X) / 56);
        for (int i = 0; i < count; i++)
        {
            var (at, angle) = cord.Along((i + .5f) / count);
            if (Mathf.Abs(at.X - width / 2) < 236) continue;
            var flag = Picture("paper/pennant", 58, 60, colors[i % colors.Length]);
            flag.PivotOffset = new Vector2(29, 0);
            flag.Position = at - flag.PivotOffset;
            flag.Rotation = angle;
            cord.AddChild(flag);
        }
        cord.Visible = false;
        Kit.Show(cord, true, new Vector2(0, -70), .5f);
    }

    static LinkButton Link(string text, System.Action action)
    {
        var link = new LinkButton { Text = text, CustomMinimumSize = new Vector2(0, 44) };
        foreach (var state in new[] { "font_color", "font_hover_color", "font_focus_color", "font_pressed_color" })
            link.AddThemeColorOverride(state, Kit.Ink);
        link.AddThemeFontSizeOverride("font_size", 19);
        link.Pressed += action;
        return link;
    }

    void Letter(Alert a, HudState s)
    {
        var letter = new Control { CustomMinimumSize = new Vector2(372, 226), PivotOffset = new Vector2(186, 113), RotationDegrees = -1.5f };
        letter.AddChild(Picture("paper/envelope", 372, 226, Colors.White));
        var seal = Picture("paper/seal", 48, 48, Kit.Town);
        seal.Position = new Vector2(162, 43);
        letter.AddChild(seal);
        var coin = Kit.Icon("coins", 24, Kit.Cream);
        coin.Position = new Vector2(174, 55);
        coin.Size = new Vector2(24, 24);
        letter.AddChild(coin);
        var body = Kit.Column(6);
        body.AddChild(Kit.Words(a.Text.Split(',')[0], 21, 740, Kit.Ink, most: 322));
        body.AddChild(Kit.Words($"The purse holds {s.Marks:0} marks.", 18, 580, Kit.Ink));
        var actions = Kit.Row(8);
        actions.AddChild(Link("Open the purse", () => hud.purse.Toggle(true)));
        actions.AddChild(Link("Later", () => Dismiss(a.Id)));
        body.AddChild(actions);
        letter.AddChild(body);
        body.Position = new Vector2(25, 98);
        var holder = new Control { CustomMinimumSize = new Vector2(378, 238) };
        holder.AddChild(new ColorRect { Color = new Color(0, 0, 0, .18f), Position = new Vector2(4, 8), Size = letter.CustomMinimumSize, RotationDegrees = letter.RotationDegrees, PivotOffset = letter.PivotOffset });
        holder.AddChild(letter);
        AddChild(holder);
        rent = holder;
        switcher = LifePanel.Button("", "coins", () => { showRent = !showRent; hud.LayoutFixed(); });
        switcher.Name = "OtherNotice";
        AddChild(switcher);
    }

    public void Place(Vector2 corner)
    {
        var asking = (pending != null || reminder != null || work != null) && !answered.HasValue;
        var compact = asking && rent != null && Kit.Narrow(hud.FrameSize);
        question.Visible = asking && !(compact && showRent);
        if (rent != null && switcher != null)
        {
            rent.Visible = !compact || showRent;
            switcher.Visible = compact;
            switcher.Text = showRent ? (pending != null ? "+1  Question" : reminder != null ? "+1  Meeting" : "+1  Work") : "+1  Rent";
        }
        Size = GetCombinedMinimumSize();
        Position = corner - Size;
    }

    Vector2? Head(string id) => hud.HeadOf(id) * (hud.OldScale / hud.AppliedScale);

    public int LayoutKey => lastLayout ?? 0;
    int? lastLayout;
    public void Follow()
    {
        if (hud.State is not { } s) return;
        var dark = s.Life?.Mood < -25 && !Kit.Still;
        var show = !hud.CardOpen && !hud.Muted && (dark || needs.Count + alerts.Count > 0 || eventLine != null);
        if (World.Visible != show) World.Visible = show;
        if (!show) { lastLayout = null; return; }
        var size = hud.FrameSize;
        var screen = new Rect2(Vector2.Zero, size);
        var player = Head(s.AgentId);
        if (tangle.Visible) tangle.RotationDegrees = 6 * Mathf.Sin(Godot.Time.GetTicksMsec() * Mathf.Tau / 2400);
        var layout = new System.HashCode();
        layout.Add(stamp);
        layout.Add(size);
        layout.Add(player?.Round());
        layout.Add(hud.ViewedFloor?.Invoke());
        layout.Add(hud.card.Queue.GetRect());
        layout.Add(hud.life.Root.Visible);
        layout.Add(hud.goals.Root.Visible);
        layout.Add(GetRect());
        layout.Add(dark);
        foreach (var (h, _, _) in needs)
        {
            var point = hud.TopOf?.Invoke(h.ObjectId) ?? new Vector3((float)h.X, (float)h.Story * 2.8f + 1, (float)h.Z);
            layout.Add(hud.Project?.Invoke(point)?.Round());
        }
        foreach (var (alert, _) in alerts) layout.Add(Head(alert.AgentId)?.Round());
        var signature = layout.ToHashCode();
        if (lastLayout == signature) return;
        lastLayout = signature;
        keeps.Clear();
        var scale = hud.OldScale / hud.AppliedScale;
        foreach (var r in hud.Standing()) keeps.Add(new Rect2(r.Position * scale, r.Size * scale).Grow(12));
        if (hud.card.Rows > 0) keeps.Add(hud.card.Queue.GetRect().Grow(12));
        if (player is { } face) keeps.Add(new Rect2(face.X - 55, face.Y - 6, 110, 126));
        void Put(Control part, Vector2 at, Rect2 area)
        {
            var dest = CardPlace.Nearest(new Rect2(at, part.Size), keeps, area);
            if (part.Position.DistanceSquaredTo(dest) > .25f) part.Position = dest;
            keeps.Add(part.GetRect().Grow(12));
        }
        if (eventLine is { } b)
        {
            if (cordWidth != size.X) Bunting(size.X);
            if (cord != null) cord.Visible = !Kit.Narrow(size) || pending == null;
            b.Size = b.GetCombinedMinimumSize();
            Put(b, new Vector2((size.X - b.Size.X) / 2, 66), screen);
        }
        tangle.Visible = dark && player.HasValue;
        if (tangle.Visible)
        {
            Put(tangle, player!.Value - new Vector2(47, 80), screen);
        }
        for (int i = 0; i < needs.Count; i++)
        {
            var (h, label, yarn) = needs[i];
            var missing = h.ObjectId == "";
            var top = hud.TopOf?.Invoke(h.ObjectId) ?? new Vector3((float)h.X, (float)h.Story * 2.8f + 1, (float)h.Z);
            var p = hud.Project?.Invoke(top) / hud.AppliedScale ?? new Vector2(size.X / 2, size.Y * 2);
            var stairs = hud.ViewedFloor is { } floor && floor() != h.Story;
            var edge = !missing && (stairs || !screen.Grow(-24).HasPoint(p));
            cameras[i].Visible = edge;
            label.Icon = missing ? "hammer" : HudIcons.Action(h.Offer, h.Verb);
            label.Text = edge ? h.Place : h.Verb;
            var direction = arrows[i];
            direction.Visible = edge;
            if (edge)
            {
                var delta = p - size / 2;
                var arrow = stairs ? (h.Story > 0 ? "up" : "down") : Mathf.Abs(delta.X) > Mathf.Abs(delta.Y)
                    ? (delta.X > 0 ? "right" : "left") : delta.Y > 0 ? "down" : "up";
                direction.Texture = HudIcons.Get(stairs ? "upstairs" : "caret-" + arrow);
                direction.FlipV = stairs && h.Story < hud.ViewedFloor?.Invoke();
            }
            label.Size = label.GetCombinedMinimumSize();
            var at = missing ? new Vector2(34, size.Y - 278) : edge ? CardPlace.Edge(size, p, label.Size) : p - new Vector2(label.Size.X / 2, label.Size.Y + 24);
            Put(label, at, edge ? screen : screen.Grow(-24));
            yarn.Visible = player.HasValue && !missing;
            if (player is { } arm && yarn.Visible)
            {
                var right = label.GetRect().GetCenter().X > arm.X;
                var from = arm + new Vector2(right ? 45 : -45, 105);
                var to = label.Position + new Vector2(right ? 4 : label.Size.X - 4, 27);
                if (ends[i].From.DistanceSquaredTo(from) >= 1 || ends[i].To.DistanceSquaredTo(to) >= 1)
                {
                    ends[i] = (from, to);
                    yarn.Hang(from, to, -.1f);
                }
            }
        }
        foreach (var (alert, label) in alerts)
        {
            var p = Head(alert.AgentId) ?? hud.Project?.Invoke(new Vector3((float)alert.X, 2, (float)alert.Z)) / hud.AppliedScale ?? new Vector2(size.X * 2, size.Y / 2);
            label.Size = label.GetCombinedMinimumSize();
            Put(label, screen.HasPoint(p) ? p - new Vector2(label.Size.X / 2, label.Size.Y + 14) : CardPlace.Edge(size, p, label.Size), screen);
        }
    }
}

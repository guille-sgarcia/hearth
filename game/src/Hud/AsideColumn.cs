using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.Core.Sim;
using Hearth.Hud.Glass;
using Control = Godot.Control;

namespace Hearth.Hud;

/// <summary>
/// What wants an answer or an eye, as cards under the house bar: a question, the rent, somebody in need or at the door, something about to
/// begin. Each has the head of whom it is about, its words, and at most two answers. What a low need could be seen to with is said on the
/// thing itself (<see cref="World"/>).
/// </summary>
public sealed partial class AsideColumn : VBoxContainer
{
    readonly GameHud hud;
    readonly HashSet<string> put = new(), told = new();
    readonly List<(HudHelp Help, Pill Label)> needs = new();
    readonly List<Rect2> keeps = new();
    public Control World { get; } = new() { Name = "Trouble", MouseFilter = MouseFilterEnum.Ignore };
    public bool Covers(Rect2 box) => World.Visible && needs.Any(n => n.Label.Visible && n.Label.GetRect().Intersects(box));
    readonly List<TextureRect> arrows = new();
    string stamp = "", passed = "";
    public event System.Action? Alerted;
    public bool Showing => question.Visible || cards.Count > 0;

    /// <summary>As wide as all of them are; how many stand there before the rest is folded away.</summary>
    const float Wide = 430;
    const int Most = 3;
    readonly List<Control> cards = new();
    readonly Pill rest = new("", Kit.Clear) { Name = "OtherNotice", Icon = "bell", SizeFlagsHorizontal = SizeFlags.ShrinkEnd };
    bool all;

    public AsideColumn(GameHud hud)
    {
        this.hud = hud;
        Name = "Aside";
        MouseFilter = MouseFilterEnum.Ignore;
        AddThemeConstantOverride("separation", 10);
        AddChild(question);
        var both = Kit.Column(10);
        question.AddChild(both);
        both.AddChild(asked);
        both.AddChild(notes);
        AddChild(rest);
        rest.Visible = false;
        rest.Pressed += () => { all = !all; hud.LayoutFixed(); };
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
    (string Title, string Words)? work;
    double? answered;
    readonly GlassSheet question = new(16) { Name = "ResidentQuestion", Visible = false };
    readonly VBoxContainer asked = Kit.Column(0), notes = Kit.Column(10);
    Label? countdown;
    int minutes;
    string sender = "";
    (bool Yes, bool No) bindings;

    void Ask(HudState s)
    {
        var now = s.Day * 1440 + s.Minute;
        var keys = s.Question == null ? default : (Hearth.Menu.Prefs.Keys.ActionOf("Y") == null, Hearth.Menu.Prefs.Keys.ActionOf("X") == null);
        // (What they are to be reminded of stands on the same card, under the question; it changes without touching the answers.)
        (string, string)? duty = s.WorkReminder is { } told ? KitRules.Work(told, s.Minute) : null;
        if (s.Question != pending || s.Reminder != reminder || duty != work)
        {
            (reminder, work) = (s.Reminder, duty);
            Remind(s.Question != null);
        }
        if (s.Question != pending || keys != bindings)
        {
            if (pending is { } prior && prior.To == s.AgentId && prior.Until <= now && answered != prior.Until)
                hud.Toast($"{sender}’s question has passed without an answer.");
            bindings = keys;
            pending = s.Question;
            answered = null;
            Clear(asked);
            asked.Visible = pending != null;
            countdown = null;
            minutes = -1;
            if (pending is not { } q) return;
            var who = s.People.GetValueOrDefault(q.From);
            sender = who?.First ?? q.Line.Split(':')[0];
            countdown = Kit.Words("", 18, 600, Kit.Soft, figures: true);
            var line = q.Line.StartsWith(sender + ":") ? q.Line[(sender.Length + 1)..].Trim() : q.Line;
            var yes = Answer("Yes", "check-circle", () => Reply(q, true), main: true);
            var no = Answer("No", "x", () => Reply(q, false));
            yes.Name = "Accept";
            no.Name = "Decline";
            if (bindings.Yes) yes.Add(new KeyCap("Y", Kit.Ink));
            if (bindings.No) no.Add(new KeyCap("X", Kit.Ink));
            asked.AddChild(Inside(new HeadRound(72).Of(q.From).Plain(), sender, line, countdown, yes, no));
            Alerted?.Invoke();
        }
        if (pending == null || countdown == null) return;
        var left = System.Math.Max(1, (int)System.Math.Ceiling(pending.Until - now));
        if (left == minutes) return;
        minutes = left;
        countdown.Text = $"{left} min left";
    }

    /// <summary>Another day was put in: the one before asks nothing any more, and what waits in this one is news.</summary>
    internal void Forget()
    {
        (pending, answered, stamp) = (null, null, "");
        told.Clear();
        Clear(asked);
        asked.Visible = false;
        countdown = null;
    }

    /// <summary>Somebody waits for an answer, and not for ever: this must be in sight.</summary>
    internal bool Asks => pending != null && !answered.HasValue;
    bool Reminds => reminder != null || work != null;

    /// <summary>Work and a meeting on one card: by themselves with a picture, as short lines when a question stands over them or there are two.</summary>
    void Remind(bool under)
    {
        Clear(notes);
        notes.Visible = Reminds;
        var lines = new List<(string Icon, string Title, string Words, Pill? Go)>();
        if (work is { } duty) lines.Add(("briefcase", duty.Title, duty.Words, null));
        if (reminder is { } meeting)
        {
            var parts = meeting.Line.Split(" · ", 2);
            var go = Answer("Go to it", "person-simple-walk", () => hud.Post(new HudCommand.GoToMeeting(meeting.EventId)), main: !under);
            go.Name = "GoToMeeting";
            lines.Add(("clock", parts[0], parts.Length > 1 ? parts[1] : "", go));
        }
        if (!under && lines.Count == 1)
        {
            var (icon, title, words, go) = lines[0];
            notes.AddChild(Inside(Disc(icon), title, words, null, go == null ? [] : [go]));
            return;
        }
        foreach (var (icon, title, words, go) in lines)
        {
            if (under || notes.GetChildCount() > 0) notes.AddChild(GlassSheet.Divider());
            var row = Kit.Row(12);
            row.AddChild(Kit.Icon(icon, 26, Kit.IconInk));
            var column = Kit.Column(0);
            (column.SizeFlagsHorizontal, column.SizeFlagsVertical) = (SizeFlags.ExpandFill, SizeFlags.ShrinkCenter);
            var most = Wide - 32 - 38 - (go == null ? 0 : go.GetCombinedMinimumSize().X + 12);
            column.AddChild(Kit.Words(title, 20, 720, wrap: true, most: most));
            if (words.Length > 0) column.AddChild(Kit.Words(words, 18, 560, Kit.Soft, wrap: true, most: most));
            row.AddChild(column);
            if (go != null) { go.SizeFlagsVertical = SizeFlags.ShrinkCenter; row.AddChild(go); }
            notes.AddChild(row);
        }
    }

    void Reply(QuestionView q, bool yes)
    {
        if (pending != q || answered.HasValue) return;
        answered = q.Until;
        hud.Post(new HudCommand.SocialReply(q.Until, yes));
        asked.Visible = false;
        hud.LayoutFixed();
    }

    public bool AnswerKey(InputEvent e)
    {
        if (pending is not { } q || !asked.IsVisibleInTree() || hud.Muted || hud.CardOpen ||
            Nav.Typing(GetViewport())) return false;
        if (e is InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.Y or JoyButton.X } pad)
            Reply(q, pad.ButtonIndex == JoyButton.Y);
        else if (e is InputEventKey { Pressed: true, Echo: false, ShiftPressed: false, CtrlPressed: false, AltPressed: false, MetaPressed: false, Keycode: Key.Y or Key.X } key && Hearth.Menu.Prefs.ActionOf(e) == null)
            Reply(q, key.Keycode == Key.Y);
        else return false;
        return true;
    }

    static Pill Answer(string text, string icon, System.Action press, bool main = false)
    {
        var pill = new Pill(text, main ? Kit.Green : Kit.Clear, 20, 680) { Icon = icon, High = 44, Pad = 16, IconSize = 22 };
        pill.Pressed += press;
        return pill;
    }

    /// <summary>A picture, a title with something small after it, words, and the answers under them.</summary>
    static Control Inside(Control picture, string title, string words, Control? after, params Pill[] answers)
    {
        var row = Kit.Row(14);
        picture.SizeFlagsVertical = SizeFlags.ShrinkBegin;
        row.AddChild(picture);
        var column = Kit.Column(4);
        column.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        const float inner = Wide - 32 - 72 - 14;
        var top = Kit.Row(8);
        var name = Kit.Words(title, 21, 740, wrap: true, most: after == null ? inner : inner - 126);
        name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        top.AddChild(name);
        if (after != null) { after.SizeFlagsVertical = SizeFlags.ShrinkBegin; top.AddChild(after); }
        column.AddChild(top);
        if (words.Length > 0) column.AddChild(Kit.Words(words, 19, 560, wrap: true, most: inner));
        if (answers.Length > 0)
        {
            column.AddChild(new Control { CustomMinimumSize = new Vector2(0, 2), MouseFilter = MouseFilterEnum.Ignore });
            var line = Kit.Row(10);
            foreach (var a in answers) line.AddChild(a);
            column.AddChild(line);
        }
        row.AddChild(column);
        return row;
    }

    /// <summary>A disc with an icon, where a notice is about no person.</summary>
    static Control Disc(string icon) => new RoundButton(icon, 72, "") { MouseFilter = MouseFilterEnum.Ignore, FocusMode = FocusModeEnum.None };

    void Card(string name, Control inside)
    {
        var card = new GlassSheet(16) { Name = name, CustomMinimumSize = new Vector2(Wide, 0) };
        card.AddChild(inside);
        cards.Add(card);
        AddChild(card);
        MoveChild(rest, -1);
    }

    static List<Control> Presses(Control card) => card.FindChildren("*", recursive: true, owned: false).OfType<BaseButton>().Where(b => b.FocusMode == FocusModeEnum.All).Cast<Control>().ToList();

    public void Paint(HudState s)
    {
        Ask(s);
        var ids = s.Alerts.Select(a => a.Id).ToHashSet();
        put.RemoveWhere(id => !ids.Contains(id));
        told.RemoveWhere(id => !ids.Contains(id));
        // (What the played person lacks is on their own tile and on the orange pill.)
        var live = s.Alerts.Where(a => !put.Contains(a.Id) && !(a.AgentId == s.AgentId && (a.Id.StartsWith("hunger:") || a.Id.StartsWith("energy:")))).OrderByDescending(a => a.Urgent).Take(6).ToList();
        if (live.Count(a => told.Add(a.Id)) > 0) Alerted?.Invoke();
        var item = s.Town.Events.FirstOrDefault(e => e.State == "planned" && e.Id != passed && e.Id != s.Reminder?.EventId &&
            (e.Day - s.Day) * 1440 + e.Start - s.Minute is > 0 and <= 30);
        // (Something that came up and was put by: it waits for its answer here.)
        var waiting = hud.story.PutBy;
        var atWork = hud.work.PutBy;
        var next = $"{s.AgentId}|{atWork?.Id}|{hud.work.PutByTitle}|{waiting?.Id}|{waiting?.By}|{item?.Id}|{s.Question != null}|{s.Reminder}|{s.WorkReminder}|{string.Join("/", live.Select(a => a.Id + a.Text + (a.Id == "rent" ? $"{s.Marks:0}" : "")))}|{string.Join("/", s.Help.Select(h => h.ObjectId + h.Offer + h.Need.Id))}";
        if (next == stamp)
        {
            return;
        }
        stamp = next;
        lastLayout = null;
        // (The keyboard or the pad may be on one of them: it goes on from the same place on the new ones.)
        // (Not after a click: Space would press whatever the focus was put on.)
        var held = Nav.On ? GetViewport()?.GuiGetFocusOwner() : null;
        var (which, place) = (held == null ? -1 : cards.FindIndex(c => c.IsAncestorOf(held)), 0);
        if (which >= 0) place = Presses(cards[which]).IndexOf(held!);
        foreach (var card in cards) { RemoveChild(card); card.QueueFree(); }
        cards.Clear();
        Clear(World);
        needs.Clear();
        arrows.Clear();
        foreach (var a in live)
        {
            var later = new MiniButton("x", Kit.IconInk) { Name = "Dismiss", Tip = "Dismiss" };
            later.Pressed += () => Dismiss(a.Id);
            if (a.Id == "rent")
            {
                Card("Rent", Inside(Disc("coins"), a.Text.Split(',')[0], $"The purse holds {s.Marks:0} marks.", null,
                    Answer("Open the purse", "coins", () => hud.purse.Toggle(true), main: true), Answer("Later", "clock", () => Dismiss(a.Id))));
                continue;
            }
            Control picture;
            if (a.AgentId.Length > 0)
            {
                var head = new HeadRound(72).Of(a.AgentId).Plain();
                head.Badge(a.Urgent ? "warning" : "bell", a.Urgent);
                picture = head;
            }
            else picture = Disc(a.Urgent ? "warning" : "bell");
            var go = Answer("Go there", "video-camera", () =>
            {
                if (hud.State?.Alerts.FirstOrDefault(x => x.Id == a.Id) is not { } current) return;
                hud.Post(new HudCommand.Look(current.X, current.Z, current.Story));
                if (a.AgentId != hud.State.AgentId) hud.OpenCard(SocialOffers.PERSON_TARGET + a.AgentId);
                if (a.Id.StartsWith("guest:")) Dismiss(a.Id);
            });
            go.Tip = $"{a.Text} · go there";
            Card("Alert", Inside(picture, a.Text, "", later, go));
        }
        if (item != null)
        {
            var later = new MiniButton("x", Kit.IconInk) { Name = "Dismiss", Tip = "Dismiss" };
            later.Pressed += () => { passed = item.Id; Paint(hud.State!); };
            Card("Soon", Inside(Disc("music-notes"), item.Title, item.When, later,
                Answer("Go", "person-simple-walk", () => hud.Post(new HudCommand.Walk(s.AgentId, item.X, item.Z, 0)), main: true)));
        }
        if (atWork != null)
        {
            var up = Answer("Answer it", "briefcase", hud.work.TakeUp, main: true);
            up.Name = "WorkFolded";
            Card("WorkWaits", Inside(Disc("briefcase"), hud.work.PutByTitle, atWork.By, null, up));
        }
        if (waiting != null)
        {
            var up = Answer("Answer it", "chat-circle-dots", hud.story.TakeUp, main: true);
            up.Name = "StoryFolded";
            Card("StoryWaits", Inside(Disc(waiting.Kind == "goal" ? "target" : "chat-circle-dots"), waiting.Title, waiting.By, null, up));
        }
        foreach (var h in s.Help)
        {
            var b = new Pill(KitRules.Plea(h.Need.Id, h.Verb, h.ObjectId == ""), Kit.Low, 21, 700) { Name = "Need_" + h.Need.Id, High = 50, Warn = true, Pad = 20, Most = 340 };
            var direction = Kit.Icon("caret-right", 22, Kit.Ink);
            direction.Visible = false;
            arrows.Add(direction);
            b.Add(direction);
            b.Pressed += () =>
            {
                if (h.ObjectId == "") hud.Post(new HudCommand.Build());
                else if (direction.Visible) hud.Post(new HudCommand.Look(h.X, h.Z, h.Story));
                else hud.Post(new HudCommand.Use(s.AgentId, h.ObjectId, h.Offer));
            };
            World.AddChild(b);
            needs.Add((h, b));
        }
        hud.LayoutFixed();
        if (which < 0) return;
        var same = cards.Where(c => c.Visible).ElementAtOrDefault(System.Math.Min(which, System.Math.Max(0, cards.Count(c => c.Visible) - 1)));
        if (same != null && Presses(same) is { Count: > 0 } there) there[System.Math.Clamp(place, 0, there.Count - 1)].GrabFocus();
        else hud.NeedsButton.GrabFocus();
    }

    /// <summary>Its upper right corner goes there, and it reaches no lower than <paramref name="bottom"/>: what has no room is counted on a pill.</summary>
    public void Place(Vector2 corner, float bottom, bool beside = false)
    {
        // (Beside an open panel only what waits for an answer; a reminder alone is counted with the rest.)
        // In a narrow window the reminder under an answer can cover the speaker's head.
        var foldReminder = Reminds && beside && (!Asks || hud.FrameSize.X < 1600);
        var kept = foldReminder && !all;
        notes.Visible = Reminds && !kept;
        question.Visible = Asks || Reminds && !kept;
        var room = bottom - corner.Y - (question.Visible ? question.GetCombinedMinimumSize().Y + 10 : 0);
        // (Three in all with the question; beside an open panel the question alone.)
        var most = beside ? 0 : Most - (question.Visible ? 1 : 0);
        var shown = 0;
        foreach (var card in cards)
        {
            var high = card.GetCombinedMinimumSize().Y + 10;
            var fits = (shown < most || all) && (room >= high || shown == 0 && !question.Visible && !beside);
            if (card.Visible != fits) card.Visible = fits;
            if (!fits) { room = 0; continue; }
            room -= high;
            shown++;
        }
        var left = cards.Count - shown + (kept ? 1 : 0);
        if (cards.Count + (foldReminder ? 1 : 0) <= most) all = false;
        rest.Visible = left > 0 || all;
        rest.Text = all && left == 0 ? "Fewer" : $"+{left} more";
        Size = GetCombinedMinimumSize();
        Position = corner - new Vector2(Size.X, 0);
    }

    Vector2? Head(string id) => hud.HeadOf(id) * (hud.OldScale / hud.AppliedScale);

    public int LayoutKey => lastLayout ?? 0;
    int? lastLayout;
    /// <summary>Between a need's pill and what stands on the frame: as much as from there to the screen's edge.</summary>
    const float Air = 22;
    public void Follow()
    {
        if (hud.State is not { } s) return;
        var show = !hud.CardOpen && !hud.Muted && needs.Count > 0;
        if (World.Visible != show) World.Visible = show;
        if (!show) { lastLayout = null; return; }
        var size = hud.FrameSize;
        var screen = new Rect2(Vector2.Zero, size);
        var player = Head(s.AgentId);
        var layout = new System.HashCode();
        layout.Add(stamp);
        layout.Add(size);
        layout.Add(player?.Round());
        layout.Add(hud.ViewedFloor?.Invoke());
        layout.Add(hud.queue.GetRect());
        layout.Add(hud.life.Root.Visible);
        layout.Add(hud.goals.Root.Visible);
        layout.Add(GetRect());
        foreach (var (h, _) in needs)
        {
            var point = hud.TopOf?.Invoke(h.ObjectId) ?? new Vector3((float)h.X, (float)h.Story * 2.8f + 1, (float)h.Z);
            layout.Add(hud.Project?.Invoke(point)?.Round());
        }
        var signature = layout.ToHashCode();
        if (lastLayout == signature) return;
        lastLayout = signature;
        keeps.Clear();
        var scale = hud.OldScale / hud.AppliedScale;
        foreach (var r in hud.Standing()) keeps.Add(new Rect2(r.Position * scale, r.Size * scale).Grow(Air));
        if (hud.queue.Visible) keeps.Add(hud.queue.GetRect().Grow(Air));
        if (player is { } face) keeps.Add(new Rect2(face.X - 55, face.Y - 6, 110, 126));
        void Put(Control part, Vector2 at, Rect2 area)
        {
            var dest = CardPlace.Nearest(new Rect2(at, part.Size), keeps, area);
            if (part.Position.DistanceSquaredTo(dest) > .25f) part.Position = dest;
            keeps.Add(part.GetRect().Grow(12));
        }
        for (int i = 0; i < needs.Count; i++)
        {
            var (h, label) = needs[i];
            var missing = h.ObjectId == "";
            var top = hud.TopOf?.Invoke(h.ObjectId) ?? new Vector3((float)h.X, (float)h.Story * 2.8f + 1, (float)h.Z);
            var p = hud.Project?.Invoke(top) / hud.AppliedScale ?? new Vector2(size.X / 2, size.Y * 2);
            var stairs = hud.ViewedFloor is { } floor && floor() != h.Story;
            var edge = !missing && (stairs || !screen.Grow(-24).HasPoint(p));
            label.Icon = missing ? "hammer" : HudIcons.Action(h.Offer, h.Verb);
            label.Tip = missing ? "Build one" : edge ? $"{h.Place} · press to look there" : $"{h.Place} · press and they go";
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
            var at = missing ? new Vector2(22, size.Y - 420) : edge ? CardPlace.Edge(size, p, label.Size) : p - new Vector2(label.Size.X / 2, label.Size.Y + 24);
            Put(label, at, screen.Grow(edge ? -22 : -24));
        }
    }
}

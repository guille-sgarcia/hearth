using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.Core.Sim;
using Hearth.Hud.Cloth;
using Control = Godot.Control;

namespace Hearth.Hud;

/// <summary>The offers stay where the player pressed. Only the loose end of the yarn follows the target.</summary>
public sealed class ActionCard
{
    readonly GameHud hud;
    public Control Root { get; } = new() { Name = "ActionCard", Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore };
    public Control Queue { get; } = new() { Name = "ActionQueue", MouseFilter = Control.MouseFilterEnum.Ignore };
    public string? Target { get; private set; }
    HudCard? shown;
    string key = "", queueKey = "";
    bool topics, refused, about, more;
    Vector2 origin, player, last, frame;
    readonly List<(Yarn Thread, Vector2 End, bool Sheet)> threads = new();
    readonly List<Rect2> keeps = new();
    readonly List<WovenLabel> pills = new();
    WovenLabel? overflow;
    ScrollContainer? waiting;
    VBoxContainer? stack;
    public bool Expanded => more && waiting is { Visible: true };
    public int Rows { get; private set; }
    public ActionCard(GameHud hud) => this.hud = hud;

    public void Open(string id, Vector3? point, int story)
    {
        Close();
        Target = point is { } p ? HudCapture.GroundTarget(p.X, p.Y, p.Z, story) : id;
        if (hud.Session != null) hud.Session.CardTarget = Target;
        hud.ClosePopups(Root);
    }

    public void Close()
    {
        if (Root.Visible) hud.PersonShade(null);
        Root.Visible = topics = refused = about = false;
        shown = null;
        Target = null;
        key = "";
        if (hud.Session != null) hud.Session.CardTarget = null;
    }

    public bool Back()
    {
        if (more)
        {
            more = false;
            hud.LayoutFixed();
            Nav.Into(overflow);
            return true;
        }
        if (!Root.Visible || !(topics || refused || about)) return false;
        if (about) about = false;
        else if (refused) refused = false;
        else topics = false;
        Draw();
        return true;
    }

    static void Clear(Control part)
    {
        foreach (Node c in part.GetChildren()) { part.RemoveChild(c); c.QueueFree(); }
    }

    string Person => person;
    string person = "";
    Vector2? Head(string id) => hud.HeadOf(id) * (hud.OldScale / hud.AppliedScale);
    Vector2? Spot(HudCard c) => (c.Kind == "person" ? Head(Person) : null) ??
        hud.Project?.Invoke((c.Kind == "object" ? hud.TopOf?.Invoke(c.Target) : null) ?? new Vector3((float)c.X, (float)c.Y, (float)c.Z)) / hud.AppliedScale;

    public void Paint(HudState s)
    {
        PaintQueue(s);
        if (Target == null) return;
        if (s.Card is not { } c || c.Target != Target)
        {
            if (shown != null && s.Card == null) Close();
            return;
        }
        var fresh = shown == null;
        shown = c;
        person = c.Kind == "person" ? c.Target[SocialOffers.PERSON_TARGET.Length..] : "";
        var next = $"{c.Title}|{c.Note}|{string.Join("/", c.Items.Concat(c.Topics))}|{string.Join("/", c.Memo)}|{string.Join("/", c.Standing)}|{c.Autonomy}|{c.Doing}";
        if (!fresh && next == key) return;
        key = next;
        if (fresh) Freeze();
        Draw();
    }

    void Freeze()
    {
        frame = hud.FrameSize;
        origin = Spot(shown!) ?? frame / 2;
        player = Head(hud.State!.AgentId) ?? origin;
        var radius = frame * .3f;
        hud.PersonShade(new Rect2((origin + player) / 2 - radius, radius * 2));
    }

    Rect2 Protect(string id, Vector2 fallback)
    {
        if (hud.FaceAt?.Invoke(id) is not { } face || hud.Project?.Invoke(face) is not { } p ||
            hud.Project?.Invoke(face + Vector3.Up * .32f) is not { } top)
            return new Rect2(fallback.X - 73, fallback.Y - 38, 146, 165);
        var radius = Mathf.Max(48, p.DistanceTo(top) / hud.AppliedScale + 24);
        return new Rect2(p / hud.AppliedScale - Vector2.One * radius, Vector2.One * radius * 2);
    }

    void Draw()
    {
        if (shown is not { } c || hud.State is not { } s) return;
        Clear(Root);
        Root.Visible = true;
        last = Vector2.Inf;
        threads.Clear();
        keeps.Clear();
        var scale = hud.OldScale / hud.AppliedScale;
        foreach (var k in hud.Standing()) keeps.Add(new Rect2(k.Position * scale, k.Size * scale).Grow(10));
        if (Rows > 0) keeps.Add(Queue.GetRect().Grow(10));
        keeps.Add(Protect(s.AgentId, player));
        if (Person.Length > 0) keeps.Add(Protect(Person, origin));
        var bounds = new Rect2(34, 24, frame.X - 68, frame.Y - 48);
        var narrow = Kit.Narrow(frame);
        var wool = s.People.GetValueOrDefault(Person)?.Wool;
        var cloth = Kit.Wool(wool);
        var bond = s.Bonds.FirstOrDefault(b => b.AgentId == Person);
        var relation = string.Join(" · ", new[] { c.Memo.FirstOrDefault(), bond?.Word }.Where(x => !string.IsNullOrEmpty(x)));
        var right = Mathf.Abs(origin.X - frame.X / 2) < frame.X * .12f && origin.X != player.X
            ? player.X < origin.X : origin.X < frame.X / 2;
        var side = right ? 1 : -1;
        var middle = (origin + player) / 2;
        var room = right ? frame.X - Math.Max(origin.X, player.X) : Math.Min(origin.X, player.X);
        var sheetWidth = Mathf.Clamp(room - 117, 586, 694);
        var cellWidth = (sheetWidth - 80) / 2;

        void Put(Control part, Vector2 pos)
        {
            Root.AddChild(part);
            part.Size = part.GetCombinedMinimumSize();
            part.Position = CardPlace.Nearest(new Rect2(pos, part.Size), keeps, bounds);
            keeps.Add(part.GetRect().Grow(8));
        }

        if (c.Kind != "ground")
        {
            var strip = Kit.Row(0);
            strip.Theme = Kit.Theme();
            strip.AddChild(new WovenLabel(c.Title, cloth, 24, 750) { High = 52, Most = narrow ? 186 : 216 }.Plain());
            var activity = c.Doing is { } job ? string.Join(" · ", new[] { job.Label, job.Place }.Where(t => t.Length > 0)) : c.Note;
            if (activity.Length > 0) strip.AddChild(new WovenLabel(activity, Kit.Undyed) { High = 52, Most = 306 }.Plain());
            if (c.Doing is { } doing)
            {
                var stop = new WovenLabel("Stop", Kit.Undyed) { Icon = "stop", High = 52, Tip = doing.Hint };
                stop.Pressed += () => hud.Post(new HudCommand.Stop(doing.AgentId));
                strip.AddChild(stop);
            }
            var stripWidth = strip.GetCombinedMinimumSize().X;
            var left = middle.X - stripWidth / 2;
            if (narrow && c.Kind == "person")
                left = right ? Math.Min(left, frame.X - sheetWidth - stripWidth - 54) : Math.Max(left, 54 + sheetWidth);
            Put(strip, new Vector2(left, Math.Min(origin.Y, player.Y) - 110));
        }

        var actions = new List<WovenLabel>();
        WovenLabel Add(string title, string icon, System.Action press, Color? tint = null)
        {
            var button = new WovenLabel(title, tint ?? cloth) { Theme = Kit.Theme(), Icon = icon, Most = 340 };
            button.Pressed += press;
            actions.Add(button);
            return button;
        }
        if (topics) Add("Talk about", "caret-left", () => Back(), Kit.WoolQueued(wool));
        else if (c.Topics.Count > 0) Add("Talk", "chats", () => { topics = true; refused = false; Draw(); });
        var items = (topics ? c.Topics : c.Items).OrderBy(i => i.Id != "chat").ToList();
        var no = items.Where(i => !string.IsNullOrEmpty(i.Refusal)).ToList();
        void Offer(HudCardItem item, bool refusal)
        {
            var button = Add(item.Label, HudIcons.Action(item.Id, item.Label), () => Choose(c, item.Id), refusal ? Kit.Night : cloth);
            button.Tip = item.Hint;
            if (item.Label.EndsWith(" marks") && item.Label.LastIndexOf(" · ", StringComparison.Ordinal) is var cut && cut > 0)
            {
                button.Text = item.Label[..cut];
                button.Note = item.Label[(cut + 3)..];
            }
            if (item.Disabled) button.Refuse(item.Hint.Length > 0 ? item.Hint : c.Note);
            if (refusal) button.Add(Kit.Words(item.Refusal!, 18, 560, Kit.Refusal, most: sheetWidth - 352));
        }
        foreach (var item in items.Except(no))
        {
            if (!topics && c.Topics.Count > 0 && item.Id == "chat") continue;
            Offer(item, false);
        }
        if (topics && c.Items.FirstOrDefault(i => i.Id == "chat" && i.Refusal == null) is { } chat)
            Offer(chat with { Label = "Just talk" }, false);
        int fold = actions.Count;
        if (no.Count > 0)
        {
            var line = Add($"Not now  {no.Count}", refused ? "caret-up" : "caret-down", () => { refused = !refused; Draw(); }, Kit.Night);
            if (!refused) line.Add(Kit.Words($"{no[0].Label} · {no[0].Refusal}", 18, 560, Kit.Refusal, most: Math.Min(365, sheetWidth - 302)));
            else foreach (var item in no) Offer(item, true);
        }
        var hasAbout = Person.Length > 0 && (c.Memo.Count + c.Standing.Count > 0 || c.Autonomy.Length > 0 || relation.Length > 0);
        var fan = actions.Count <= 9 && (topics || c.Items.Count <= 9) && !(hasAbout && narrow);
        var places = new List<Vector2>();
        var y = Mathf.Clamp(origin.Y + 82 - actions.Count * 30, 24, Math.Max(24, frame.Y - actions.Count * 60 - 30));
        for (int i = 0; i < actions.Count; i++)
        {
            var size = actions[i].GetCombinedMinimumSize();
            var t = actions.Count == 1 ? 0 : i * 2f / (actions.Count - 1) - 1;
            var p = new Vector2(origin.X + side * (330 - 130 * t * t) - (right ? 0 : size.X), y + i * 60 + (i >= fold ? 8 : 0));
            var rect = new Rect2(p, size);
            if (!bounds.Encloses(rect) || keeps.Any(k => k.Intersects(rect))) fan = false;
            places.Add(p);
        }
        void Tie(Vector2 end, bool sheet, bool loose)
        {
            var thread = new Yarn(loose ? Kit.Basting : Kit.WoolYarn(wool), 4, loose ? Strand.Basting : Strand.Yarn);
            Root.AddChild(thread);
            Root.MoveChild(thread, 0);
            threads.Add((thread, end, sheet));
        }
        Control? focus = null;
        if (fan)
        {
            for (int i = 0; i < actions.Count; i++)
            {
                var b = actions[i];
                Put(b, places[i]);
                Tie(b.Position + new Vector2(right ? 4 : b.Size.X - 4, 22), false, i >= fold);
                b.Visible = false;
                Kit.Show(b, true, new Vector2(-side * 8, 0), .12f, .024f * i);
            }
            if (hasAbout)
            {
                var paper = new LinenSheet { CustomMinimumSize = new Vector2(372, 0) };
                paper.AddChild(About(c, relation));
                Put(paper, new Vector2(player.X - (right ? 520 : -148), origin.Y));
            }
        }
        else
        {
            var paper = new LinenSheet(24) { CustomMinimumSize = new Vector2(sheetWidth, 0) };
            var rows = Kit.Column(8);
            rows.Theme = Kit.Theme();
            if (hasAbout)
            {
                var head = new WovenLabel(relation.Length > 0 ? relation : c.Title, Kit.Linen, 21, 720) { Most = sheetWidth - 425, Icon = about ? "caret-up" : "caret-down" };
                head.Add(Kit.Words($"What {s.Name.Split(' ')[0]} remembers", 18, 620, Kit.Soft, most: 245));
                head.Pressed += () => { about = !about; Draw(); };
                rows.AddChild(head);
                if (about)
                {
                    var details = About(c, "");
                    rows.AddChild(details);
                    focus = details;
                }
            }
            HBoxContainer? pair = null;
            for (int i = 0; i < actions.Count; i++)
            {
                var b = actions[i];
                if (i >= fold) { b.Most = i == fold ? 135 : 166; rows.AddChild(b); continue; }
                if (i % 2 == 0) { pair = Kit.Row(12); rows.AddChild(pair); }
                if (b.Note.EndsWith(" marks"))
                {
                    var price = b.Note.Split(' ')[0];
                    b.Note = "";
                    b.Add(Kit.Icon("coins", 18, b.Words));
                    b.Add(Kit.Words(price, 18, 640, b.Words));
                    b.Most = cellWidth - 141;
                }
                else b.Most = cellWidth - 76;
                b.CustomMinimumSize = new Vector2(cellWidth, 44);
                pair!.AddChild(b);
            }
            var limit = Math.Min(522, frame.Y - 304);
            // When the two heads divide a narrow window, fit the grid above or below them.
            var natural = rows.GetCombinedMinimumSize().Y;
            var trial = new Rect2(new Vector2(right ? frame.X - sheetWidth - 38 : 38, 36), new Vector2(sheetWidth, Math.Min(natural, limit) + 48));
            for (; limit > 150; limit -= 52)
            {
                trial.Size = new Vector2(sheetWidth, Math.Min(natural, limit) + 48);
                var pos = CardPlace.Nearest(trial, keeps, bounds);
                if (!keeps.Any(k => k.Intersects(new Rect2(pos, trial.Size)))) break;
            }
            if (natural > limit)
            {
                var scroll = Fields.Scroll(rows, limit);
                paper.AddChild(scroll);
                if (refused && no.Count > 0)
                {
                    var first = actions[fold + 1];
                    Callable.From(() =>
                    {
                        if (GodotObject.IsInstanceValid(scroll) && scroll.IsInsideTree()) scroll.EnsureControlVisible(first);
                    }).CallDeferred();
                }
            }
            else paper.AddChild(rows);
            Put(paper, new Vector2(right ? frame.X - sheetWidth - 38 : 38, Math.Max(36, origin.Y - 184)));
            Tie(new Vector2(paper.Position.X > origin.X ? paper.Position.X : paper.GetRect().End.X, paper.Position.Y + 76), true, false);
        }
        Place();
        foreach (var t in threads) t.Thread.DrawOn();
        var enabled = actions.Where(b => !b.Disabled).ToArray();
        if (fan)
        {
            for (int i = 0; i < enabled.Length; i++)
            {
                if (i > 0) enabled[i].FocusNeighborTop = enabled[i].GetPathTo(enabled[i - 1]);
                if (i + 1 < enabled.Length) enabled[i].FocusNeighborBottom = enabled[i].GetPathTo(enabled[i + 1]);
            }
        }
        if (refused && no.Count > 0) focus = actions[fold + 1];
        Nav.Into(focus, enabled.FirstOrDefault(), Root);
    }

    Control About(HudCard c, string relation)
    {
        var rows = Kit.Column(7);
        if (relation.Length > 0) rows.AddChild(Kit.Words(relation, 22, 720, Kit.Ink, most: 320));
        foreach (var text in c.Memo.Skip(1).Concat(c.Standing.Select(r => $"{r.Label} · {r.Reason}")))
        {
            var signed = text.StartsWith('+') || text.StartsWith('−');
            var line = Kit.Row(7);
            if (signed)
                line.AddChild(Kit.Icon(text.StartsWith('+') ? "plus" : "minus", 21, text.StartsWith('+') ? Kit.Plus : Kit.Minus));
            line.AddChild(Kit.Words(signed ? text[1..].TrimStart() : text, 18, 600, Kit.Ink, most: signed ? 292 : 320));
            rows.AddChild(line);
        }
        if (c.Autonomy.Length > 0)
        {
            rows.AddChild(LinenSheet.Divider());
            rows.AddChild(Kit.Words("Acts on their own", 19, 720, Kit.Ink));
            var id = Person;
            rows.AddChild(new Segments(["Full", "Low", "Off"], c.Autonomy, level => hud.Post(new HudCommand.Autonomy(id, level.ToLowerInvariant()))));
            rows.AddChild(Kit.Words("Off · Only what you order", 18, 560, Kit.Soft));
        }
        return rows;
    }

    public void Place()
    {
        if (!Root.Visible || shown == null) return;
        if (frame != hud.FrameSize) { Freeze(); Draw(); return; }
        if (Spot(shown) is not { } p) return;
        if (p.DistanceSquaredTo(origin) > 480 * 480) { Close(); return; }
        if (p.DistanceSquaredTo(last) < 1) return;
        last = p;
        foreach (var (thread, end, sheet) in threads)
        {
            var start = p + (sheet ? new Vector2(0, -18) : new Vector2(Math.Sign(end.X - p.X) * 44, Person == "" ? 0 : 100));
            thread.Hang(start, end, sheet ? .05f : 0);
        }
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

    readonly Dictionary<WovenLabel, (Yarn Thread, double Start, int Index)> running = new();

    void PaintQueue(HudState s)
    {
        var next = s.Wool + string.Join("|", s.Queue.Select(q => $"{q.Kind}:{q.AgentId}:{q.Index}:{q.Label}:{q.Place}:{q.Disabled}:{q.Raisable}"));
        if (next != queueKey)
        {
            queueKey = next;
            Clear(Queue);
            pills.Clear();
            running.Clear();
            more = false;
            stack = Kit.Column(9);
            waiting = Fields.Scroll(stack, 0);
            waiting.Visible = false;
            Queue.AddChild(waiting);
            foreach (var q in s.Queue)
            {
                var stop = q.Kind == "stop";
                var b = new WovenLabel("", stop ? Kit.Wool(s.Wool) : Kit.WoolQueued(s.Wool))
                    { High = stop ? 68 : 58, Icon = HudIcons.Action("", q.Label), Tip = q.Hint, Pad = 14 }.Plain();
                var face = Kit.Column(0);
                face.AddChild(Kit.Words(q.Label, 20, 640, b.Words, most: 204));
                if (q.Place.Length > 0 && q.Place != q.Label) face.AddChild(Kit.Words(q.Place, 18, 540, b.Words, most: 204));
                b.Add(face);
                if (q.Raisable) b.Add("caret-up", "Raise in queue", () => hud.Post(new HudCommand.Raise(q.AgentId, q.Index)));
                if (!q.Disabled) b.Add("x", stop ? "Stop" : "Drop", () => hud.Post(stop ? new HudCommand.Stop(q.AgentId) : new HudCommand.Drop(q.AgentId, q.Index)));
                if (stop && q.Remaining > 0)
                {
                    var thread = new Yarn(Kit.Butter, 5);
                    b.AddChild(thread);
                    running[b] = (thread, q.Remaining, pills.Count);
                }
                Queue.AddChild(b);
                pills.Add(b);
            }
            overflow = new WovenLabel("", Kit.WoolQueued(s.Wool)) { High = 58, Pad = 12 };
            overflow.Pressed += () => { more = !more; hud.LayoutFixed(); Nav.Into(more ? stack : overflow, overflow); };
            Queue.AddChild(overflow);
            Queue.Visible = pills.Count > 0;
        }
        foreach (var (b, bar) in running)
        {
            var fraction = Math.Clamp(1 - s.Queue[bar.Index].Remaining / bar.Start, 0, 1);
            bar.Thread.Drop(new Vector2(20, 59), new Vector2(21 + (b.GetCombinedMinimumSize().X - 44) * (float)fraction, 59));
        }
    }

    public void Layout(float left, float right, float bottom)
    {
        Rows = 0;
        if (overflow == null || waiting == null || stack == null || pills.Count == 0) { Queue.Size = Vector2.Zero; return; }
        float width = 0, high = 68;
        int count = 0;
        foreach (var b in pills)
        {
            var measured = b.GetCombinedMinimumSize();
            if (count > 0 && (Kit.Narrow(hud.FrameSize) || width + measured.X + (count + 1 < pills.Count ? 109 : 0) > right - left)) break;
            width += measured.X + 9;
            count++;
        }
        overflow.Visible = count < pills.Count;
        if (overflow.Visible)
        {
            overflow.Text = $"+{pills.Count - count}";
            overflow.Icon = more ? "caret-down" : "caret-up";
            overflow.Size = overflow.GetCombinedMinimumSize();
            width += overflow.Size.X + 9;
        }
        waiting.Visible = more && overflow.Visible;
        float x = 0;
        for (int i = 0; i < pills.Count; i++)
        {
            var b = pills[i];
            Control parent = i < count ? Queue : stack;
            if (b.GetParent() != parent)
            {
                b.Reparent(parent, false);
                if (parent == stack) stack.MoveChild(b, i - count);
            }
        }
        if (waiting.Visible)
        {
            var extent = stack.GetCombinedMinimumSize();
            var height = Math.Min(extent.Y, bottom - 112);
            waiting.Size = new Vector2(extent.X + 22, height);
            width = Math.Max(width, waiting.Size.X + 9);
            waiting.Position = new Vector2(width - 9 - waiting.Size.X, 0);
            high += height + 9;
        }
        for (int i = 0; i < count; i++)
        {
            var b = pills[i];
            b.Size = b.GetCombinedMinimumSize();
            b.Position = new Vector2(x, high - b.Size.Y);
            x += b.Size.X + 9;
        }
        overflow.Position = new Vector2(x, high - 58);
        Queue.Size = new Vector2(width - 9, high);
        Queue.Position = new Vector2(left, bottom - high);
        Rows = high > 68 ? 2 : 1;
    }
}

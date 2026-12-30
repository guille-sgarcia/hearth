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
    string group = "";
    int page;
    Vector3 anchor;
    ulong lost;
    bool refused, about, more;
    Vector2 origin, player, last, frame;
    readonly List<(Yarn Thread, Vector2 End, bool Sheet)> threads = new();
    readonly List<Rect2> keeps = new();
    readonly List<WovenLabel> pills = new();
    WovenLabel? overflow;
    ScrollContainer? waiting;
    VBoxContainer? stack;
    internal void ShowRefusals() { refused = true; Draw(); }
    internal void UnfoldQueue() { more = true; hud.LayoutFixed(); }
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
        page = 0;
        group = "";
        Root.Visible = refused = about = false;
        shown = null;
        Target = null;
        key = "";
        if (hud.Session != null) hud.Session.CardTarget = null;
    }

    internal Control? Waiting => waiting;
    internal void FoldQueue()
    {
        more = false;
        hud.LayoutFixed();
        Nav.Into(overflow);
    }

    public bool Back()
    {
        if (!Root.Visible || !(group.Length > 0 || refused || about)) return false;
        if (about) about = false;
        else if (refused) refused = false;
        else if (page > 0) page--;
        else group = "";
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
        var next = $"{c.Title}|{c.Note}|{string.Join("/", c.Items.Concat(c.Topics))}|{string.Join("/", c.Memories)}|{c.Kin}|{c.Stage}|{c.Feeling}|{string.Join("/", c.Traits)}|{string.Join("/", c.Standing)}|{c.Autonomy}|{c.Doing}|{c.LatestDecision?.At}|{c.LatestDecision?.Kind}|{c.LatestDecision?.Note}";
        if (!fresh && next == key) return;
        key = next;
        if (fresh) { anchor = new((float)c.X, (float)c.Y, (float)c.Z); lost = 0; Freeze(); }
        Draw();
    }

    void Freeze()
    {
        frame = hud.FrameSize;
        origin = Spot(shown!) ?? frame / 2;
        player = Head(hud.State!.AgentId) ?? origin;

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
        var relation = c.Kin.Length > 0 ? c.Kin
            : (c.Stage is "" or "Acquaintance") && c.Autonomy.Length > 0 ? "Housemate"
            : c.Stage.Length > 0 ? c.Stage : bond?.Word ?? "";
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
            if (c.Doing == null && (c.Kin.Length > 0 || relation == "Housemate"))
                activity = string.Join(" · ", new[] { relation }.Concat(activity.Split(" · ").Skip(1)));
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
            var stripY = Math.Min(origin.Y, player.Y) - 110;
            if (stripY < bounds.Position.Y) stripY = Math.Max(origin.Y, player.Y) + 138;
            Put(strip, new Vector2(left, stripY));
        }

        var actions = new List<WovenLabel>();
        WovenLabel Add(string title, string icon, System.Action press, Color? tint = null)
        {
            var button = new WovenLabel(title, tint ?? cloth) { Theme = Kit.Theme(), Icon = icon, Most = 340 };
            button.Pressed += press;
            actions.Add(button);
            return button;
        }
        var people = Person.Length > 0;
        var smallTalk = c.Topics.FirstOrDefault(t => t.Id == Chatter.TOPIC_PREFIX + "small_talk");
        var menu = new FanOffers(c);
        var no = group == "" ? menu.Refused : new List<HudCardItem>();
        void Branch(string name, string icon)
        {
            var label = Add(name == "Talk" ? "Talk about…" : name, icon, () => { group = name; page = 0; refused = false; Draw(); });
            label.Add(Kit.Icon("caret-right", 18, label.Words));
        }
        if (group.Length > 0) Add(group, "caret-left", () => Back(), Kit.WoolQueued(wool));
        else if (menu.Talk.Count > 0) Branch("Talk", "chats");
        void Offer(HudCardItem item)
        {
            var title = item.Id switch
            {
                "chat" => smallTalk == null ? "Small talk" : "Let them choose a topic", "lie" => "Tell a lie", "favour" => "Ask for help",
                "gift" => "Small gift · 3 marks", "present" => item.Label.Replace("Give a real present", "Give a present"),
                "keep_secret" => "Keep a secret", "betray_secret" => "Tell their secret",
                _ => item.Label
            };
            var cut = title.EndsWith(" marks") ? title.LastIndexOf(" · ", StringComparison.Ordinal) : -1;
            var button = Add(cut > 0 ? title[..cut] : title, item.Id is "gift" or "present" ? "gift" : HudIcons.Action(item.Id, title), () => { if (!item.Disabled) Choose(c, item.Id); });
            button.Tip = item.Hint.Length > 0 ? item.Hint : item.Label;
            if (cut > 0) button.Note = title[(cut + 3)..];
            if (item == smallTalk) button.Name = "QuickChat";
            if (item.Disabled) { button.Tip = item.Hint.Length > 0 ? item.Hint : c.Note; button.Ground = Kit.Off;
                button.Pressed += () => { Close(); hud.Toast(button.Tip); }; }
        }
        if (group == "")
        {
            foreach (var item in menu.Quick) Offer(item);
            if (menu.Gifts.Count > 0) Branch("Gifts", "gift");
            if (menu.Romance.Count > 0) Branch("Romance", "heart");
            if (menu.More.Count > 0) Branch("More…", "dots-three-outline");
        }
        else
        {
            var entries = group switch { "Talk" => menu.Talk, "Gifts" => menu.Gifts, "Romance" => menu.Romance, _ => menu.More };
            page = Math.Min(page, Math.Max(0, (entries.Count - 1) / 6));
            foreach (var item in entries.Skip(page * 6).Take(6)) Offer(item);
            if (entries.Count > (page + 1) * 6) Add("Next", "caret-right", () => { page++; Draw(); });
        }
        int fold = actions.Count;
        if (no.Count > 0)
        {
            var line = Add($"Not now  {no.Count}", refused ? "caret-up" : "caret-down", () => { refused = !refused; Draw(); }, Kit.Night);
            line.Name = "Refusals";
            line.Tip = $"{no[0].Label} · {no[0].Refusal}";
            if (!narrow && !refused && line.Tip.Length <= 26) line.Add(Kit.Words(line.Tip, 18, 560, Kit.Refusal, most: 218));
        }
        var hasAbout = people;
        var fan = actions.Count <= 8 && (!people || origin.X > 95 && origin.X < frame.X - 95 && origin.Y > 100 && origin.Y < frame.Y - 124);
        var places = new List<Vector2>();
        var y = Mathf.Clamp(origin.Y + 82 - actions.Count * 30, 24, Math.Max(24, frame.Y - actions.Count * 60 - (people ? (no.Count > 0 ? 295 : 222) : 30)));
        for (int i = 0; i < actions.Count; i++)
        {
            var size = actions[i].GetCombinedMinimumSize();
            var t = actions.Count == 1 ? 0 : i * 2f / (actions.Count - 1) - 1;
            var p = new Vector2(origin.X + side * ((narrow ? 242 : 320) - 90 * t * t) - (right ? 0 : size.X), y + i * 60 + (i >= fold ? 8 : 0));
            var rect = new Rect2(p, size);
            if (people && p.Y + size.Y < frame.Y - 140)
            {
                p.X = Mathf.Clamp(p.X, 36, frame.X - size.X - 36);
                foreach (var obstacle in keeps)
                    if (obstacle.Intersects(new Rect2(p, size)))
                        p.X = right ? obstacle.End.X + 12 : obstacle.Position.X - size.X - 12;
                if (right ? p.X < origin.X + 65 : p.X + size.X > origin.X - 65) fan = false;
                rect.Position = p;
            }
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
        Control Drawer(WovenLabel header)
        {
            var block = Kit.Column(0);
            block.AddChild(header);
            var drawer = Kit.Column(0);
            var pinned = new List<(Control Section, Control Heading)>();
            foreach (var choices in no.GroupBy(item => item.Refusal!))
            {
                var shared = choices.Count() > 1;
                var options = drawer;
                if (shared)
                {
                    // Reserve a row and draw the heading above it. Added last, it
                    // also shields covered choices from a click while scrolling.
                    var section = new MarginContainer();
                    drawer.AddChild(section);
                    options = Kit.Column(0);
                    section.AddChild(options);
                    var reason = new WovenLabel("", Kit.Night) { Pad = 12, High = 54 }.Plain();
                    reason.Add(Kit.Words(choices.Key, 18, 660, Kit.Refusal, most: 352, wrap: true));
                    reason.Name = "RefusalReason";
                    reason.SizeFlagsVertical = Control.SizeFlags.ShrinkBegin;
                    reason.MouseFilter = Control.MouseFilterEnum.Stop;
                    section.AddChild(reason);
                    var space = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
                    options.AddChild(space);
                    void Reserve() => space.CustomMinimumSize = new Vector2(0, Math.Max(54, reason.Size.Y));
                    Reserve();
                    reason.Resized += Reserve;
                    pinned.Add((section, reason));
                }
                foreach (var item in choices)
                {
                    var row = new WovenLabel("", Kit.Night) { Name = "AskAgain", Tip = choices.Key, High = 54, Pad = 12 };
                    var label = shared ? item.Label : $"{item.Label} · {choices.Key}";
                    row.Add(Kit.Words(label, 18, 600, shared ? row.Words : Kit.Refusal, most: 352, wrap: true));
                    row.Pressed += () =>
                    {
                        hud.Post(new HudCommand.AskAgain(s.AgentId, c.Target, item.Id, choices.Key));
                        Close();
                    };
                    options.AddChild(row);
                    focus ??= row;
                }
            }
            if (no.Count + pinned.Count <= 3) block.AddChild(drawer);
            else
            {
                var scroll = Fields.Scroll(drawer, 162);
                scroll.Name = "RefusalChoices";
                block.AddChild(scroll);
                void Pin(double top)
                {
                    foreach (var (section, heading) in pinned)
                    {
                        var offset = Math.Clamp((float)top - section.Position.Y, 0, Math.Max(0, section.Size.Y - heading.Size.Y));
                        heading.Position = new Vector2(0, offset);
                    }
                }
                scroll.GetVScrollBar().ValueChanged += Pin;
                foreach (var (section, _) in pinned)
                    ((MarginContainer)section).SortChildren += () => Pin(scroll.ScrollVertical);
            }
            return block;
        }
        if (fan)
        {
            for (int i = 0; i < actions.Count; i++)
            {
                var b = actions[i];
                if (i == fold && refused)
                {
                    var drawer = Drawer(b);
                    var pos = places[i];
                    if (!right) pos.X += b.GetCombinedMinimumSize().X - drawer.GetCombinedMinimumSize().X;
                    Put(drawer, pos);
                    Tie(drawer.Position + new Vector2(right ? 4 : drawer.Size.X - 4, 22), false, true);
                    continue;
                }
                Put(b, places[i]);
                Tie(b.Position + new Vector2(right ? 4 : b.Size.X - 4, 22), false, i >= fold);
                b.Visible = false;
                Kit.Show(b, true, new Vector2(-side * 8, 0), .12f, .024f * i);
            }
            if (hasAbout)
            {
                var at = new Vector2(player.X - (right ? 520 : -148), origin.Y);
                if (narrow && !about)
                {
                    var toggle = new WovenLabel(relation.Length > 0 ? relation : "About", Kit.Linen) { Icon = "caret-down", Most = 312 };
                    toggle.Pressed += () => { about = true; Draw(); };
                    Put(toggle, at);
                }
                else
                {
                    var paper = new LinenSheet { CustomMinimumSize = new Vector2(372, 0) };
                    paper.AddChild(About(c, relation));
                    Put(paper, at);
                }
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
                if (i >= fold) { b.Most = i == fold ? 135 : 166; rows.AddChild(refused ? Drawer(b) : b); continue; }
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

        Nav.Into(focus, enabled.FirstOrDefault(), Root);
    }

    Control About(HudCard c, string relation)
    {
        var rows = Kit.Column(7);
        if (relation.Length > 0) rows.AddChild(Kit.Words(relation, 22, 720, Kit.Ink, most: 320));
        foreach (var text in new[] { c.Feeling.Length == 0 ? "" : $"Seems {c.Feeling}", string.Join(" · ", c.Traits) }.Where(x => x.Length > 0).Concat(c.Memories).Concat(c.Standing.Select(r => $"{r.Label} · {r.Reason}")))
        {
            var signed = text.StartsWith('+') || text.StartsWith('−');
            var line = Kit.Row(7);
            if (signed)
                line.AddChild(LifePanel.Sign(text.StartsWith('+')));
            line.AddChild(Kit.Words(signed ? text[1..].TrimStart() : text, 18, 600, Kit.Ink, most: signed ? 292 : 320, wrap: true));
            rows.AddChild(line);
        }
        // Use captured evidence, including the original teller after a memory fades.
        if (hud.State is { } state && c.LatestDecision is { } reaction &&
            (reaction.Causes.Count > 0 || !string.IsNullOrWhiteSpace(reaction.Note)))
        {
            var actor = state.People.GetValueOrDefault(reaction.ActorId)?.First ?? reaction.ActorId;
            var verb = reaction.Kind switch
            {
                "away" => "looked away", "refuse" => "said no", "door" => "kept the door closed",
                "argue" => "argued", "feud" => "fell out", "rift" => "asked for space",
                "peace" => "made peace", "triangle" => "spoke up", "jealous" => "felt jealous",
                "reconcile" => "tried again", _ => "broke up"
            };
            var facts = reaction.Reasons(id => state.People.GetValueOrDefault(id)?.First ?? id);
            var detail = Kit.Words(string.Join("\n", facts), 18, 560, Kit.Ink, most: 320, wrap: true);
            detail.Visible = false;
            var why = LifePanel.Button($"Why {actor} {verb}", "chats", () => detail.Visible = !detail.Visible);
            rows.AddChild(why);
            rows.AddChild(detail);
        }
        if (c.Autonomy.Length > 0)
        {
            rows.AddChild(LinenSheet.Divider());
            rows.AddChild(Kit.Words("Acts on their own", 19, 720, Kit.Ink));
            var id = Person;
            rows.AddChild(new Segments(["Full", "Low", "Off"], c.Autonomy, level => hud.Post(new HudCommand.Autonomy(id, level.ToLowerInvariant()))));
            rows.AddChild(Kit.Words(c.Autonomy.ToLowerInvariant() switch { "off" => "Only what you order", "low" => "Looks after needs", _ => "Acts freely" }, 18, 560, Kit.Soft));
        }
        return rows;
    }

    public void Place()
    {
        if (!Root.Visible || shown == null) return;
        if (frame != hud.FrameSize) { Freeze(); Draw(); return; }
        if (Person.Length > 0 && (anchor.DistanceSquaredTo(new((float)shown.X, (float)shown.Y, (float)shown.Z)) > 36 || anchor.Y != (float)shown.Y)) { Close(); return; }
        if (Spot(shown) is not { } p)
        {
            var now = Godot.Time.GetTicksMsec();
            if (lost == 0) lost = now;
            if (now - lost > 500) Close();
            return;
        }
        lost = 0;
        if (p.DistanceSquaredTo(last) < 1) return;
        last = p;
        if (Person.Length > 0)
        {
            var radius = frame * .38f;
            var centre = (p + (Head(hud.State!.AgentId) ?? player)) / 2;
            hud.PersonShade(new Rect2(centre - radius, radius * 2));
        }
        foreach (var (thread, end, sheet) in threads)
        {
            var start = p + (sheet ? new Vector2(0, 60) : new Vector2(Math.Sign(end.X - p.X) * 44, Person == "" ? 0 : 100));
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

    readonly Dictionary<WovenLabel, MiniButton> raises = new();
    readonly Dictionary<WovenLabel, (Yarn Thread, double Start, int Index)> running = new();

    void PaintQueue(HudState s)
    {
        var next = s.Wool + string.Join("|", s.Queue.Select(q => $"{q.Kind}:{q.AgentId}:{q.Index}:{q.Label}:{q.Place}:{q.Disabled}:{q.Raisable}:{q.Duration}"));
        if (next != queueKey)
        {
            queueKey = next;
            Clear(Queue);
            pills.Clear();
            running.Clear();
            raises.Clear();
            more = false;
            stack = Kit.Column(9);
            waiting = Fields.Scroll(stack, 0);
            waiting.Visible = false;
            Queue.AddChild(waiting);
            hud.TrackLayer(waiting);
            foreach (var q in s.Queue)
            {
                var stop = q.Kind == "stop";
                var b = new WovenLabel("", stop ? Kit.Wool(s.Wool) : Kit.WoolQueued(s.Wool))
                    { High = stop ? 68 : 58, Icon = HudIcons.Action("", q.Label), Tip = q.Hint, Pad = 14 }.Plain();
                var face = Kit.Column(0);
                face.AddChild(Kit.Words(q.Label, 20, 640, b.Words, most: 204));
                if (q.Place.Length > 0 && q.Place != q.Label) face.AddChild(Kit.Words(q.Place, 18, 540, b.Words, most: 204));
                face.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
                b.Add(face);
                if (q.Raisable) raises[b] = b.Add("caret-left", "Raise in queue", () => hud.Post(new HudCommand.Raise(q.AgentId, q.Index)));
                if (!q.Disabled) b.Add("x", stop ? "Stop" : "Drop", () => hud.Post(stop ? new HudCommand.Stop(q.AgentId) : new HudCommand.Drop(q.AgentId, q.Index)));
                if (stop && q.Duration > 0)
                {
                    var thread = new Yarn(Kit.Butter, 5);
                    var track = new Yarn(Kit.Basting, 4);
                    track.Drop(new Vector2(20, 59), new Vector2(b.GetCombinedMinimumSize().X - 23, 59));
                    var front = b.GetChildren().OfType<KitButton.FaceOf>().First();
                    front.AddChild(track);
                    front.AddChild(thread);
                    running[b] = (thread, Math.Max(q.Duration, q.Remaining), pills.Count);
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
            bar.Thread.Visible = fraction > 0;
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
            if (count > 0 && (width + measured.X + (count + 1 < pills.Count ? 109 : 0) > right - left)) break;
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
                if (raises.TryGetValue(b, out var raise)) raise.Icon = parent == stack ? "caret-up" : "caret-left";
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

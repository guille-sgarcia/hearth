using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.Core.Sim;
using Hearth.Hud.Glass;
using Hearth.Hud.Rest;
using Control = Godot.Control;

namespace Hearth.Hud;

/// <summary>
/// What there is to do with the thing or the person that was clicked: a ring of pills round it, its name over it
/// (<see cref="RingOffers"/> says which, <see cref="ChoiceRing"/> where). The ring stays where the player pressed; it lies on neither
/// face nor on what stands on the screen, and moves as a whole when it must. Only where no ring fits is it a list.
/// </summary>
public sealed class ActionCard
{
    readonly GameHud hud;
    public Control Root { get; } = new() { Name = "ActionCard", Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore };
    public string? Target { get; private set; }
    HudCard? shown;
    RingOffers offers = null!;
    string key = "", ring = "", drawn = "";
    int page;
    Vector3 anchor;
    ulong lost;
    bool about;
    Vector2 origin, last, frame;
    Vector2? player;
    readonly List<Rect2> keeps = new();
    readonly List<ChoiceRing.Box> bodies = new();
    /// <summary>From here on <see cref="keeps"/> are faces.</summary>
    int faces;
    ChoiceRing.Seat? seat;
    int seatKey;
    ulong moved;
    double letters;
    readonly GlassPanel paper = new("") { Name = "AboutPanel", Visible = false };

    public ActionCard(GameHud hud)
    {
        this.hud = hud;
        paper.Closed += () => { about = false; Draw(); };
        // (It hangs in the ring only while it is open.)
        Root.TreeExiting += () => { if (!paper.IsInsideTree()) paper.Free(); };
    }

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
        Drop();
        page = 0;
        ring = drawn = "";
        Root.Visible = about = false;
        shown = null;
        Target = null;
        key = "";
        seat = null;
        moved = 0;
        behind = false;
        if (hud.Session != null) hud.Session.CardTarget = null;
    }

    /// <summary>Turns to the first ring that holds something refused; false when nothing is (scripts).</summary>
    internal bool ShowRefusals()
    {
        if (shown == null || offers?.Refused() is not { } at) return false;
        (ring, page) = at;
        Draw();
        return true;
    }

    /// <summary>One ring back; false on the first.</summary>
    public bool Back()
    {
        if (!Root.Visible || !(ring.Length > 0 || page > 0 || about)) return false;
        if (about) about = false;
        else if (page > 0) page--;
        else ring = "";
        Draw();
        return true;
    }

    /// <summary>Turns to a ring by its name (a preview).</summary>
    internal void Turn(string to)
    {
        if (shown == null || !offers.Has(to)) return;
        (ring, page) = (to, 0);
        Draw();
    }

    /// <summary>What is wrong with where the choices stand, for scripts: no ring, or a face under it. Null when nothing is.</summary>
    /// <param name="form">"round": a ring; "clear": a ring or a list.</param>
    internal string? Misplaced(string form)
    {
        if (!Root.Visible || coming != null || Root.GetChildren().OfType<Control>().FirstOrDefault((c) => c != paper) is not { } layer) return "no choices are open";
        if (form == "round" && layer.HasNode("RingList")) return "it is a list";
        foreach (var part in layer.GetChildren().OfType<Control>())
            foreach (var face in keeps.Skip(faces))
                if (part.Visible && part.GetRect().Intersects(face)) return $"{part.Name} lies on a face";
        return null;
    }

    static void Clear(Control part, Node? but = null)
    {
        foreach (Node c in part.GetChildren())
        {
            part.RemoveChild(c);
            if (c != but) c.QueueFree();
        }
    }

    string person = "";
    Vector2? Head(string id) => hud.HeadOf(id) * (hud.OldScale / hud.AppliedScale);
    Vector3 World(HudCard c) => (c.Kind == "object" ? hud.TopOf?.Invoke(c.Target) : null) ?? new Vector3((float)c.X, (float)c.Y, (float)c.Z);
    Vector2? Spot(HudCard c) => (c.Kind == "person" ? Head(person) : null) ?? hud.Project?.Invoke(World(c)) / hud.AppliedScale;

    public void Paint(HudState s)
    {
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
        // (One that is being made is finished first: what changed meanwhile comes with the next look at the world.)
        if (!fresh && next == key) return;
        if (!fresh && coming != null) { behind = true; return; }
        key = next;
        offers = new RingOffers(c);
        if (ring.Length > 0 && !offers.Has(ring)) (ring, page) = ("", 0);
        if (fresh) { anchor = new((float)c.X, (float)c.Y, (float)c.Z); lost = 0; Freeze(); }
        Draw();
    }

    void Freeze()
    {
        frame = hud.FrameSize;
        letters = Menu.Prefs.Now.TextSize;
        origin = Spot(shown!) ?? frame / 2;
        player = Head(hud.State!.AgentId);
    }

    static ChoiceRing.Box Of(Rect2 r) => new(r.Position.X, r.Position.Y, r.Size.X, r.Size.Y);
    static Rect2 Round(Vector2 middle, float half) => new(middle - Vector2.One * half, Vector2.One * half * 2);
    // (Three ways, so that a head seen from above is not a dot.)
    static readonly Vector3[] Ways = [Vector3.Up * .3f, Vector3.Right * .22f, Vector3.Back * .22f];

    /// <summary>Half a head as it is drawn there, with a little air. <paramref name="at"/> is its place in pixels.</summary>
    float Half(Vector3 face, Vector2 at)
    {
        var half = 0f;
        foreach (var way in Ways) if (hud.Project?.Invoke(face + way) is { } p) half = Mathf.Max(half, at.DistanceTo(p));
        return Mathf.Max(14, half / hud.AppliedScale);
    }

    /// <summary>The face of somebody, with air round it; null when they are not in the picture.</summary>
    Rect2? Protect(string id, Vector2? fallback, float least)
    {
        if (hud.FaceAt?.Invoke(id) is not { } face) return fallback is { } f ? new Rect2(f.X - 60, f.Y - 30, 120, 130) : null;
        return hud.Project?.Invoke(face) is { } p ? Round(p / hud.AppliedScale, Mathf.Max(least, Half(face, p))) : null;
    }

    /// <summary>Everybody else in the picture: nobody's face is covered who is about as near as what was clicked; bodies, and faces far behind, only where nothing is free.</summary>
    void See(HudCard c)
    {
        if (hud.Project is not { } project || hud.Bodies is not { } all) return;
        var spot = (person.Length > 0 ? hud.FaceAt?.Invoke(person) : null) ?? World(c);
        var near = project(spot) is { } there ? Half(spot, there) * .6f : 0;
        var window = new Rect2(Vector2.Zero, frame);
        foreach (var (id, face, feet) in all())
        {
            if (project(face) is not { } p) continue;
            var half = Half(face, p);
            var head = p / hud.AppliedScale;
            var foot = (project(feet) ?? p) / hud.AppliedScale;
            if (!window.Intersects(new Rect2(head, Vector2.Zero).Expand(foot).Grow(half))) continue;
            bodies.AddRange(KitRules.Body(head.X, head.Y, foot.X, foot.Y, half));
            if (id == person || id == hud.State!.AgentId) continue;
            if (half >= near) keeps.Add(Round(head, half));
            else bodies.Add(Of(Round(head, half)));
        }
    }

    /// <summary>A ring on its way: its parts are made a few a frame, unseen, and take the place of the last ones together.</summary>
    sealed class Coming(HudCard card, List<RingEntry> entries)
    {
        public readonly HudCard Card = card;
        public readonly List<RingEntry> Entries = entries;
        public readonly List<Pill> Pills = new();
        public readonly Control Layer = new() { Name = "Ring", Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore };
        public Control? Crown;
        public bool Crowned = card.Kind == "ground";
    }
    Coming? coming;
    /// <summary>Something changed while one was being made: looked at again when it is up (with the day held no other look comes).</summary>
    bool behind;
    internal bool Changing => coming != null;

    void Drop()
    {
        if (coming is not { } gone) return;
        coming = null;
        Root.RemoveChild(gone.Layer);
        gone.Layer.QueueFree();
    }

    void Draw()
    {
        if (shown is not { } c || hud.State == null) return;
        Drop();
        coming = new Coming(c, offers.Ring(ring, page));
        Root.AddChild(coming.Layer);
    }

    /// <summary>Makes its next parts for three milliseconds of this frame; with all of them there it goes up.</summary>
    void Grow(Coming to)
    {
        var from = Godot.Time.GetTicksUsec();
        var made = false;
        while (to.Pills.Count < to.Entries.Count || !to.Crowned)
        {
            made = true;
            if (to.Pills.Count < to.Entries.Count)
            {
                var pill = Make(to.Card, to.Entries[to.Pills.Count], to.Pills.Count == 0);
                to.Pills.Add(pill);
                to.Layer.AddChild(pill);
            }
            else
            {
                to.Crowned = true;
                to.Layer.AddChild(to.Crown = Crown(to.Card));
            }
            GD.Print($"[up] part {to.Pills.Count} {to.Crowned} {Godot.Time.GetTicksUsec() - from} us"); //TMP
            if (Godot.Time.GetTicksUsec() - from > 3000) return;
        }
        // (What stands where is worked out in a frame of its own.)
        if (made) return;
        // (Not while one of the old ones is held down: the press would be lost.)
        if (Root.Visible && Root.FindChildren("*", "BaseButton", true, false).OfType<BaseButton>().Any((b) => b.ButtonPressed)) return;
        coming = null;
        Up(to);
        if (behind && hud.State is { } s) { behind = false; Paint(s); }
    }

    void Up(Coming to)
    {
        if (hud.State is not { } s) return;
        var t0 = Godot.Time.GetTicksUsec(); ulong t1 = 0, t2 = 0, t3 = 0; //TMP
        var (c, entries, pills, crown, layer) = (to.Card, to.Entries, to.Pills, to.Crown, to.Layer);
        var held = Nav.Keep(Root);
        var under = Root.Visible && Root.GetViewport().GuiGetHoveredControl() is { } on && Root.IsAncestorOf(on);
        foreach (Node old in Root.GetChildren())
        {
            if (old == layer) continue;
            Root.RemoveChild(old);
            if (old != paper) old.QueueFree();
        }
        Root.Visible = layer.Visible = true;
        last = Vector2.Inf;
        keeps.Clear();
        bodies.Clear();
        var scale = hud.OldScale / hud.AppliedScale;
        foreach (var k in hud.Standing()) keeps.Add(new Rect2(k.Position * scale, k.Size * scale).Grow(8));
        if (hud.queue.Visible) keeps.Add(hud.queue.GetRect().Grow(8));
        if (about)
        {
            Root.AddChild(paper);
            paper.Visible = true;
            paper.Title = c.Title;
            Clear(paper.Body);
            paper.Body.AddChild(About(c));
            var corner = hud.PanelCorner;
            paper.Fit(corner, corner.Y - 24);
            keeps.Add(paper.GetRect().Grow(10));
        }
        // What the ring's place hangs on but for the people, who never stand quite still.
        var still = new HashCode();
        foreach (var k in keeps) still.Add(k);
        faces = keeps.Count;
        var mine = Protect(s.AgentId, player, 0);
        var middle = origin;
        var clear = c.Kind == "ground" ? 6f : 44f;
        if (person.Length > 0 && Protect(person, origin, 44) is { } theirs)
        {
            keeps.Add(theirs);
            middle = theirs.GetCenter();
            clear = theirs.Size.X / 2;
        }
        if (mine is { } own) keeps.Add(own);
        See(c);

        t1 = Godot.Time.GetTicksUsec(); //TMP
        var room = new Rect2(16, 16, frame.X - 32, frame.Y - 32);
        var over = crown?.GetCombinedMinimumSize() ?? Vector2.Zero;
        var sizes = new List<(float, float)>();
        foreach (var p in pills) sizes.Add((p.GetCombinedMinimumSize().X, p.GetCombinedMinimumSize().Y));
        // (Again as it was, after something small changed: nothing comes in anew, and the ring stays where it is.)
        var turned = $"{c.Target}|{ring}|{page}";
        var fresh = drawn != turned;
        drawn = turned;
        foreach (var size in sizes) still.Add(size);
        still.Add(over);
        still.Add(frame);
        still.Add(turned);
        var now = still.ToHashCode();
        t2 = Godot.Time.GetTicksUsec(); //TMP
        // (Under the pointer it stays, with the same pills and nothing new in its way; only its name takes another width.)
        if (!fresh && under && now != seatKey && seat is { } had && had.Pills.Count == sizes.Count &&
            !sizes.Where((size, i) => size != (had.Pills[i].W, had.Pills[i].H)).Any() &&
            !keeps.Take(faces).Any((k) => had.Pills.Exists((b) => b.Meets(Of(k)))))
            seat = had with { Crown = new(had.X - over.X / 2, had.Crown.Y + had.Crown.H - over.Y, over.X, over.Y) };
        else if (fresh || seat == null || now != seatKey)
        {
            (float, float)? other = person.Length > 0 && mine is { } face ? (face.GetCenter().X, face.GetCenter().Y) : null;
            seat = ChoiceRing.Best(sizes, middle.X, middle.Y, clear, entries[^1].Item == null || entries[^1].Item?.Id == RingOffers.LEAVE,
                [.. keeps.Select(Of)], bodies, Of(room), (over.X, over.Y), other, c.Kind == "object" ? 80 : 0, person.Length > 0);
            seatKey = now;
        }
        t3 = Godot.Time.GetTicksUsec(); //TMP
        if (seat is { } at)
        {
            if (c.Kind == "object")
            {
                var disc = new RoundButton(HudIcons.Action(entries.FirstOrDefault((e) => e.Item != null)?.Item?.Id ?? "", c.Title), 80, ring.Length > 0 || page > 0 ? "Back" : "Close",
                    () => { if (!Back()) Close(); }) { Name = "Middle", FocusMode = Control.FocusModeEnum.None };
                layer.AddChild(disc);
                (disc.Position, disc.Size) = (new Vector2(at.X - 40, at.Y - 40).Round(), new Vector2(80, 80));
                if (fresh) Kit.Show(Hidden(disc), true, Vector2.Zero, .1f);
            }
            for (var i = 0; i < pills.Count; i++)
            {
                var (p, box) = (pills[i], at.Pills[i]);
                (p.Position, p.Size) = (new Vector2(box.X, box.Y).Round(), new Vector2(box.W, box.H));
                if (fresh) Kit.Show(Hidden(p), true, (new Vector2(at.X, at.Y) - p.GetRect().GetCenter()) * .22f, .12f, .008f * i);
            }
            if (crown != null) (crown.Position, crown.Size) = (new Vector2(at.Crown.X, at.Crown.Y).Round(), over);
        }
        else List(pills, crown, layer, middle);
        GD.Print($"[up] {c.Title} faces {t1 - t0} sizes {t2 - t1} seat {t3 - t2} rest {Godot.Time.GetTicksUsec() - t3} us, bodies {bodies.Count}, ring {seat != null}"); //TMP
        Place();
        if (held.Had && !fresh) held.Dispose();
        // (Only a ring that has just come takes the keyboard: with the focus gone on to a notice, a change in the ring does not call it back.)
        else if (fresh || Root.GetViewport().GuiGetFocusOwner() == null) Nav.Into(pills.FirstOrDefault((p) => !p.Disabled), Root);
    }

    int readied;
    /// <summary>
    /// Makes a part of a ring that nobody sees and lets go of it, another each time: the first press on a person would otherwise wait
    /// for all of them at once. False when there is no more to make.
    /// </summary>
    internal bool Prepare()
    {
        if (readied > 5 || shown != null || hud.State == null) return readied <= 5;
        List<HudCardItem> items = [new("chat", "Chat", false, ""), new("joke", "Joke", false, ""), new("gift", "Gift · 4 marks", false, ""), new("insult", "Insult", true, "Not now")];
        var c = new HudCard("", "person", "Somebody", "Sitting", items, 0, 0, 0, 0, 0, 0) { Stage = "Friend" };
        Control? made = null;
        switch (readied++)
        {
            case 0:
                // (What only a drawn ring runs is compiled beside the game.)
                Warm.Compile(typeof(ActionCard), typeof(RingOffers), typeof(ChoiceRing), typeof(KitRules), typeof(Dimmer), typeof(Nav), typeof(Kit),
                    typeof(Pill), typeof(RoundButton), typeof(HeadRound), typeof(Likeness), typeof(GlassPanel), typeof(GlassCard), typeof(Snap),
                    // (And what opens for the first time later: the panels, the menu behind Escape, the building tools.)
                    typeof(InfoPanel), typeof(HouseholdMenus), typeof(NeedsPanel), typeof(LifePanel), typeof(GoalsPanel), typeof(JournalPanel), typeof(FamilyPanel),
                    typeof(Hearth.Menu.MenuLayer), typeof(Hearth.Menu.GameMenus), typeof(Hearth.Build.BuildHud), typeof(Hearth.Build.BuildMode), typeof(Hearth.Build.Thumbs));
                new RingOffers(c).Ring("", 0);
                break;
            case 1:
                List<ChoiceRing.Box> faces = [new(300, 200, 260, 160), new(340, 340, 120, 120), new(500, 340, 120, 120)], body = KitRules.Body(560, 400, 560, 700, 50);
                ChoiceRing.Best([(120, 56), (120, 56), (120, 56)], 400, 400, 60, true, faces, body, new(16, 16, 1400, 900), (200, 80), (560, 400), 0, true);
                ChoiceRing.Beside(300, 500, 400, 400, faces, body, new(16, 16, 1400, 900));
                break;
            case 2: made = Make(c, new RingEntry(items[0].Label, items[0]), true); break;
            case 3: made = Make(c, new RingEntry(items[3].Label, items[3]), false); break;
            case 4: made = Crown(c); break;
            case 5: made = new RoundButton("chats", 80, "Close"); break;
        }
        if (made == null) return true;
        Root.AddChild(made);
        made.Size = made.GetCombinedMinimumSize();
        Root.RemoveChild(made);
        made.QueueFree();
        return true;
    }

    static Control Hidden(Control part) { part.Visible = false; return part; }

    /// <summary>Where there is no room for a ring: the same pills under each other.</summary>
    void List(List<Pill> pills, Control? crown, Control layer, Vector2 middle)
    {
        var sheet = new GlassSheet(18) { Name = "RingList" };
        var rows = Kit.Column(8);
        if (crown != null)
        {
            // (On the list's own glass it is written dark, and stays over the choices when they scroll.)
            layer.RemoveChild(crown);
            crown.QueueFree();
        }
        foreach (var p in pills)
        {
            layer.RemoveChild(p);
            rows.AddChild(p);
        }
        var column = Kit.Column(10);
        if (crown != null) column.AddChild(Crown(shown!, plain: true));
        var high = rows.GetCombinedMinimumSize().Y;
        var most = Mathf.Max(120, Mathf.Min(high, frame.Y - 200 - column.GetCombinedMinimumSize().Y));
        column.AddChild(high > most ? Fields.Scroll(rows, most) : rows);
        sheet.AddChild(column);
        layer.AddChild(sheet);
        sheet.Size = sheet.GetCombinedMinimumSize();
        var at = ChoiceRing.Beside(sheet.Size.X, sheet.Size.Y, middle.X, middle.Y, [.. keeps.Select(Of)], bodies, Of(new Rect2(16, 16, frame.X - 32, frame.Y - 32)));
        sheet.Position = new Vector2(at.X, at.Y).Round();
    }

    /// <summary>The name over the ring; under it what they are and are at, what can be stopped, and what is known of them.</summary>
    /// <param name="plain">On a sheet of glass, not over the street: in dark letters, from the left.</param>
    Control Crown(HudCard c, bool plain = false)
    {
        Label Over(string text, int size, int weight) => plain ? Kit.Words(text, size == 34 ? 24 : size, weight, size == 34 ? Kit.Ink : Kit.Soft, most: 330) : Kit.Over(text, size, weight, most: 420);
        var side = plain ? HorizontalAlignment.Left : HorizontalAlignment.Center;
        var s = hud.State!;
        var column = Kit.Column(2);
        column.Name = "Crown";
        var name = Over(c.Title, 34, plain ? 750 : 760);
        name.HorizontalAlignment = side;
        column.AddChild(name);
        var relation = c.Kin.Length > 0 ? c.Kin
            : (c.Stage is "" or "Acquaintance") && c.Autonomy.Length > 0 ? "Housemate"
            : c.Stage.Length > 0 ? c.Stage : s.Bonds.FirstOrDefault((b) => b.AgentId == person)?.Word ?? "";
        var me = s.Name.Split(' ')[0];
        var line = person.Length > 0
            ? KitRules.Beside(c.Kin, relation.Length > 0 ? relation : c.Note.Split(" · ")[0], c.Doing?.Label ?? c.Note.Split(" · ").ElementAtOrDefault(1) ?? "", c.Doing?.Place == me)
            : string.Join(" · ", new[] { relation, c.Note }.Where((t) => t.Length > 0));
        if (line.Length > 0)
        {
            var words = Over(line, 20, 640);
            words.HorizontalAlignment = side;
            column.AddChild(words);
        }
        var row = Kit.Row(8);
        row.Alignment = plain ? BoxContainer.AlignmentMode.Begin : BoxContainer.AlignmentMode.Center;
        if (person.Length > 0)
        {
            var more = new Pill($"About {c.Title.Split(' ')[0]}", Kit.Clear, 18, 660) { Name = "About", Icon = "book-open-text", IconSize = 20, High = 40, Pad = 14, On = about, Tip = "What they are like, and what is remembered between you" };
            more.Pressed += () => { about = !about; Draw(); };
            row.AddChild(more);
        }
        // (Not beside "Step away", which ends the same talk.)
        if (c.Doing is { } running && !c.Items.Exists((i) => i.Id == RingOffers.LEAVE))
        {
            var stop = new Pill("Stop", Kit.Clear, 18, 660) { Icon = "stop", IconSize = 20, High = 40, Pad = 14, Tip = running.Hint };
            stop.Pressed += () => hud.Post(new HudCommand.Stop(running.AgentId));
            row.AddChild(stop);
        }
        if (row.GetChildCount() > 0)
        {
            column.AddChild(new Control { CustomMinimumSize = new Vector2(0, 2), MouseFilter = Control.MouseFilterEnum.Ignore });
            column.AddChild(row);
        }
        else row.QueueFree();
        return column;
    }

    /// <summary>A pill of the ring. The likeliest is green; one that is refused or cannot be is pale and says why under its words.</summary>
    Pill Make(HudCard c, RingEntry entry, bool first)
    {
        const float high = 56;
        // (Larger letters, wider pills: a choice is read whole.)
        var most = 260 * Mathf.Max(1, (float)Menu.Prefs.Now.TextSize);
        if (entry.Item is not { } item)
        {
            var way = new Pill(entry.Label, Kit.Clear, 23, 660) { High = high, Pad = 26, Icon = entry.Back ? "caret-left" : entry.Opens switch { _ when entry.Label.StartsWith("More") => "dots-three-outline", RingOffers.FRIENDLY => "hand-heart", RingOffers.TALK => "chats", RingOffers.ROMANCE => "heart", RingOffers.MEAN => "smiley-angry", _ => "" } };
            way.Pressed += () => { (ring, page) = (entry.Opens, entry.Page); Draw(); };
            return way;
        }
        var title = RingOffers.Title(item, c.Topics.Count > 0);
        // (What it costs stands behind it, smaller.)
        var cut = title.EndsWith(" marks") ? title.LastIndexOf(" · ", StringComparison.Ordinal) : -1;
        var icon = item.Id is "gift" or "present" ? "gift" : HudIcons.Action(item.Id, title);
        var refused = !string.IsNullOrEmpty(item.Refusal);
        if (refused || item.Disabled)
        {
            var why = refused ? item.Refusal! : item.Hint.Length > 0 ? item.Hint : c.Note;
            var pale = new Pill("", Kit.Off) { Name = refused ? "AskAgain" : "Shut", High = high, Icon = icon, Pad = 18, Tip = $"{title} · {why}" };
            var lines = Kit.Column(0);
            lines.Alignment = BoxContainer.AlignmentMode.Center;
            var name = Kit.Row(8);
            name.Alignment = BoxContainer.AlignmentMode.Center;
            name.AddChild(Kit.Words(cut > 0 ? title[..cut] : title, 20, 640, Kit.Soft, most: most));
            // (What it costs, above all where that is why it cannot be.)
            if (cut > 0) name.AddChild(Kit.Words(title[(cut + 3)..], 18, 640, Kit.Soft));
            lines.AddChild(name);
            // (The reason is read whole, on as many lines as it needs.)
            foreach (var line in Broken(why, most)) lines.AddChild(Kit.Words(line, 18, 560, Kit.Soft));
            pale.High = Mathf.Max(high, lines.GetCombinedMinimumSize().Y + 14);
            pale.Add(lines);
            pale.Pressed += () =>
            {
                if (refused) hud.Post(new HudCommand.AskAgain(hud.State!.AgentId, c.Target, item.Id, item.Refusal!));
                Close();
                if (!refused && why.Length > 0) hud.Toast(why);
            };
            return pale;
        }
        var pill = new Pill(cut > 0 ? title[..cut] : title, first ? Kit.Green : Kit.Clear, 23, 660) { High = high, Pad = 26, Icon = icon, Most = most, Tip = item.Hint.Length > 0 ? item.Hint : item.Label };
        if (cut > 0) pill.Note = title[(cut + 3)..];
        if (item.Id == Chatter.TOPIC_PREFIX + "small_talk") pill.Name = "QuickChat";
        pill.Pressed += () => Choose(c, item.Id);
        return pill;
    }

    internal static List<string> Broken(string text, float most)
    {
        var probe = Kit.Words("", 18, 560);
        var lines = KitRules.Lines(text, most, (part) => { probe.Text = part; return Kit.WidthOf(probe); });
        probe.Free();
        return lines;
    }

    Control About(HudCard c)
    {
        var rows = Kit.Column(9);
        const float wide = GlassPanel.Wide - 60;
        foreach (var text in new[] { c.Kin.Length > 0 ? c.Kin : c.Stage, c.Feeling.Length == 0 ? "" : $"Seems {c.Feeling}", string.Join(" · ", c.Traits) }.Where((x) => x.Length > 0).Concat(c.Memories).Concat(c.Standing.Select((r) => $"{r.Label} · {r.Reason}")))
        {
            var signed = text.StartsWith('+') || text.StartsWith('−');
            var line = Kit.Row(9);
            if (signed) line.AddChild(LifePanel.Sign(text.StartsWith('+')));
            line.AddChild(Kit.Words(signed ? text[1..].TrimStart() : text, 19, 600, Kit.Ink, most: signed ? wide - 40 : wide, wrap: true));
            rows.AddChild(line);
        }
        // Use captured evidence, including the original teller after a memory fades.
        if (hud.State is { } state && c.LatestDecision is { } reaction &&
            (reaction.Causes.Count > 0 || !string.IsNullOrWhiteSpace(reaction.Note)))
        {
            var actor = state.DecisionName(reaction.ActorId);
            var target = state.DecisionName(reaction.TargetId);
            var facts = reaction.Reasons(state.DecisionName);
            var detail = Kit.Words(string.Join("\n", facts), 18, 560, Kit.Ink, most: wide, wrap: true);
            detail.Visible = false;
            var why = LifePanel.Button(reaction.Title(actor, target), "chats", () => detail.Visible = !detail.Visible);
            rows.AddChild(why);
            rows.AddChild(detail);
        }
        if (c.Autonomy.Length > 0)
        {
            rows.AddChild(GlassSheet.Divider());
            rows.AddChild(Kit.Words("Acts on their own", 20, 720, Kit.Ink));
            var id = person;
            rows.AddChild(new Segments(["Full", "Low", "Off"], c.Autonomy, (level) => hud.Post(new HudCommand.Autonomy(id, level.ToLowerInvariant()))));
            rows.AddChild(Kit.Words(c.Autonomy.ToLowerInvariant() switch { "off" => "Only what you order", "low" => "Looks after needs", _ => "Acts freely" }, 18, 560, Kit.Soft));
        }
        return rows;
    }

    /// <summary>Every frame: it closes when they have walked off or are out of sight; the ground darkens softly round two people.</summary>
    public void Place()
    {
        if (coming is { } to) { Grow(to); return; }
        if (!Root.Visible || shown == null) return;
        if (frame != hud.FrameSize || letters != Menu.Prefs.Now.TextSize) { Freeze(); Draw(); return; }
        if (person.Length > 0 && (anchor.DistanceSquaredTo(new((float)shown.X, (float)shown.Y, (float)shown.Z)) > 36 || anchor.Y != (float)shown.Y)) { Close(); return; }
        if (Spot(shown) is not { } p)
        {
            var now = Godot.Time.GetTicksMsec();
            if (lost == 0) lost = now;
            if (now - lost > 500) Close();
            return;
        }
        lost = 0;
        if (p.DistanceSquaredTo(last) < 1)
        {
            // The view has come to rest somewhere else: the ring goes after it, once, and not from under the pointer.
            if (moved == 0 || Godot.Time.GetTicksMsec() - moved < 250) return;
            if (!Nav.On && Root.GetViewport().GuiGetHoveredControl() is { } on && Root.IsAncestorOf(on)) return;
            moved = 0;
            if (p.DistanceTo(origin) < 40) return;
            origin = p;
            seat = null;
            Draw();
            return;
        }
        // (Also where the view moved on while the ring was being made.)
        if (last.IsFinite() || p.DistanceTo(origin) >= 40) moved = Godot.Time.GetTicksMsec();
        last = p;
        if (person.Length > 0)
        {
            var radius = frame * .38f;
            var centre = (p + (Head(hud.State!.AgentId) ?? player ?? p)) / 2;
            hud.PersonShade(new Rect2(centre - radius, radius * 2));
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
}

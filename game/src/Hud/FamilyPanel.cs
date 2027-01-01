using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.Core.Sim;
using Hearth.Hud.Glass;
using Control = Godot.Control;

namespace Hearth.Hud;

/// <summary>One generation per row. The tree can be centred on anyone, care always belongs to the played home.</summary>
public sealed class FamilyPanel : InfoPanel
{
    public GlassPanel Ask { get; } = new("A child?", 430) { Name = "ChildAsk", Stays = true, Visible = false };
    HudAsk? asked;
    readonly Heading home = new(Kit.Icon("house", 34, Kit.IconInk));
    readonly Segments tabs;
    const int CareGap = 8;
    readonly VBoxContainer care = Kit.Column(CareGap), tree = Kit.Column(24), settings = Kit.Column(8);
    readonly List<StoryRow> coming = new();
    readonly List<Duty> duties = new();
    readonly List<GridContainer> generations = new();
    readonly List<Relative> relatives = new();
    readonly Dictionary<string, Relative> shown = new();
    readonly Dictionary<string, Pill> spans = new();
    readonly Label alone = Kit.Words("No family on the lane yet. A couple can talk about having a child, or adopting one.", wrap: true);
    readonly Pill look, lifespan;
    readonly TextField edit = new("Name", wide: 180) { MaxLength = 16, SelectAllOnFocus = true };
    readonly HBoxContainer rename = Kit.Row(8);
    readonly Stack<string> trail = new();
    HudFamily? last;
    IReadOnlyList<HudMember> members = Array.Empty<HudMember>();
    HudKin? drawn;
    string? person, requested, naming;
    string player = "";

    public FamilyPanel(GameHud hud) : base(hud, "Family", "Family")
    {
        Root.Top.AddChild(home.Row);
        tabs = new Segments(["At home", "Family tree"], "At home", tab =>
        {
            if (tab == "At home")
            {
                trail.Clear();
                person = hud.State?.AgentId;
            }
            ShowSettings(false);
        });
        Root.Top.AddChild(tabs);
        Root.Body.AddChild(rename);
        edit.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        edit.TextSubmitted += Done;
        rename.AddChild(edit);
        rename.AddChild(LifePanel.Button("Call them that", "check-circle", () => Done(edit.Text)));
        Root.Body.AddChild(care);
        Root.Body.AddChild(tree);
        Root.Body.AddChild(alone);
        tree.Draw += Connect;
        tree.SortChildren += tree.QueueRedraw;
        Root.Body.AddChild(settings);
        var options = new HFlowContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        options.AddThemeConstantOverride("h_separation", 6);
        settings.AddChild(options);
        foreach (var span in Lifespan.SPANS)
        {
            var pill = LifePanel.Button(Lifespan.Label(span), "", () => hud.Post(new HudCommand.Span(span)));
            pill.Tip = span switch
            {
                "short" => "Half the days: a childhood in a fortnight",
                "long" => "Twice the days",
                "off" => "Nobody grows older, but little ones still grow up to school age",
                _ => "A childhood in four weeks, a life in about six months",
            };
            options.AddChild(pill);
            spans.Add(span, pill);
        }
        var actions = Kit.Row(8);
        actions.Alignment = BoxContainer.AlignmentMode.Center;
        lifespan = LifePanel.Button("Lifespan", "clock", () => { ShowSettings(true); Nav.Into(settings); });
        actions.AddChild(lifespan);
        look = LifePanel.Button("See them", "eye", () =>
        {
            if (person == null) return;
            Toggle(false);
            hud.Post(new HudCommand.Focus(person));
        }, Kit.Green);
        actions.AddChild(look);
        Root.Foot.AddChild(actions);
        rename.Visible = settings.Visible = false;
    }

    protected override Control ButtonOnTray => hud.FamilyButton;

    public void Toggle(bool on, string? around)
    {
        requested = around;
        Toggle(on);
    }

    protected override void Reset()
    {
        person = requested ?? hud.State?.AgentId;
        tabs.Chosen = requested == null ? "At home" : "Family tree";
        requested = naming = null;
        trail.Clear();
        settings.Visible = false;
        Root.Title = "Family";
        Root.Foot.Visible = true;
    }

    void ShowSettings(bool on)
    {
        Root.Title = on ? "Lifespan" : "Family";
        settings.Visible = on;
        Root.Foot.Visible = !on;
        Root.Rewind();
        if (hud.State != null) Fill(hud.State);
        Fit();
    }

    public override bool Back()
    {
        if (settings.Visible) { ShowSettings(false); Nav.Into(lifespan); return true; }
        if (naming != null) { naming = null; ShowSettings(false); Nav.Into(care); return true; }
        if (!trail.TryPop(out var before)) return false;
        var old = person;
        Centre(before);
        if (old != null && shown.TryGetValue(old, out var row)) Nav.Into(row.Card);
        return true;
    }

    void Centre(string id)
    {
        person = id;
        Root.Rewind();
        if (hud.State != null) Fill(hud.State);
        Fit();
        Nav.Into(shown.GetValueOrDefault(id)?.Card, tree);
    }

    void Done(string text)
    {
        if (naming == null) return;
        hud.Post(new HudCommand.NameChild(naming, text));
        naming = null;
        ShowSettings(false);
        Nav.Into(care);
    }

    protected override void Fill(HudState s)
    {
        if (s.Family is not { } family) { Toggle(false); return; }
        if (person == null || !family.Kin.ContainsKey(person)) person = s.AgentId;
        var kin = family.Kin.GetValueOrDefault(person);
        home.Set(family.Home, family.Beds);
        if (last == null || player != s.AgentId || !members.SequenceEqual(s.Members) || !last.Little.SequenceEqual(family.Little)
            || !last.Pupils.SequenceEqual(family.Pupils) || !last.Coming.SequenceEqual(family.Coming))
            Care(s, family);
        members = s.Members;
        if (last?.Span != family.Span)
            foreach (var (span, pill) in spans) pill.On = span == family.Span;
        last = family;
        player = s.AgentId;
        if (naming != null && !family.Little.Any(child => child.Id == naming)) naming = null;
        Root.Deep = settings.Visible || naming != null || trail.Count > 0;
        rename.Visible = naming != null && !settings.Visible;
        tabs.Visible = !settings.Visible && naming == null;
        care.Visible = tabs.Visible && tabs.Chosen == "At home";
        tree.Visible = !settings.Visible && naming == null && !care.Visible;
        if (tree.Visible && !ReferenceEquals(kin, drawn))
        {
            Tree(s, kin);
            drawn = kin;
        }
        home.Row.Visible = !tree.Visible || !tabs.Visible;
        alone.Visible = tree.Visible && shown.Count == 1;
        look.Visible = person != s.AgentId && shown.GetValueOrDefault(person)?.Cell is { Gone: false, Little: false, Note: not "moved away" };
    }

    void Care(HudState s, HudFamily family)
    {
        int n = 0;
        foreach (var text in family.Coming)
        {
            if (n == coming.Count)
            {
                var line = new StoryRow();
                coming.Add(line);
                care.AddChild(line.Card);
                care.MoveChild(line.Card, n);
            }
            coming[n++].Set(s, null, text, "", "calendar-heart", "");
        }
        for (; n < coming.Count; n++) coming[n].Card.Visible = false;
        int at = 0;
        void Resident(HudMember member)
        {
            var row = Next();
            row.Child = null;
            row.Pupil = family.Pupils.Find(p => p.Id == member.Id);
            var name = s.People.GetValueOrDefault(member.Id)?.First ?? member.Name;
            var you = member.Id == s.AgentId;
            var detail = row.Pupil?.Line ?? (you ? "" : HouseholdMenus.Doing(member.Doing));
            if (row.Pupil != null && int.TryParse(detail, out _)) (name, detail) = ($"{name}, {detail}", "");
            row.Set(you ? $"{name} · You" : name, detail,
                row.Pupil?.CanSend == true ? "Send to school" : "");
            row.Face.Set(s, member.Id);
        }
        foreach (var member in s.Members) if (member.Id == s.AgentId) Resident(member);
        // A crying child's action must be above the fold, even at the largest type.
        foreach (var child in family.Little.OrderByDescending(c => c.Need.Length > 0).ThenByDescending(c => c.Crying))
        {
            var row = Next();
            row.Child = child;
            row.Pupil = null;
            row.Set($"{child.Name}, {child.Age}", child.How, child.Need.Length == 0 ? "" : child.NeedLabel);
        }
        foreach (var member in s.Members) if (member.Id != s.AgentId) Resident(member);
        for (; at < duties.Count; at++) duties[at].Card.Visible = false;

        Duty Next()
        {
            if (at == duties.Count)
            {
                var duty = new Duty(this);
                duties.Add(duty);
                care.AddChild(duty.Card);
            }
            return duties[at++];
        }
    }

    protected override float Limit(float available)
    {
        if (!care.Visible) return available;
        var height = Chrome;
        bool first = true;
        for (int i = 0; i < care.GetChildCount(); i++)
        {
            var row = care.GetChild<Control>(i);
            if (!row.Visible) continue;
            float next = height + (first ? 0 : CareGap) + row.GetCombinedMinimumSize().Y;
            if (next > available) return first ? available : height;
            height = next;
            first = false;
        }
        return available;
    }

    /// <summary>Someone at home: a card with their round, how they are, and what can be done for them.</summary>
    sealed class Duty
    {
        public readonly GlassCard Card;
        public HudLittle? Child;
        public HudPupil? Pupil;
        public readonly Picture Face = new(52);
        readonly Heading words;
        readonly Pill help, name;
        readonly HFlowContainer actions = new() { MouseFilter = Control.MouseFilterEnum.Ignore };

        public Duty(FamilyPanel panel)
        {
            words = new Heading(Face.Head);
            var box = Kit.Column(8);
            box.AddChild(words.Row);
            actions.AddThemeConstantOverride("h_separation", 6);
            actions.AddThemeConstantOverride("v_separation", 6);
            box.AddChild(actions);
            // (The card itself is only read; its buttons are pressed.)
            Card = new GlassCard(box) { MouseFilter = Control.MouseFilterEnum.Ignore };
            help = LifePanel.Button("", "hand-heart", () =>
            {
                if (Child is { } child)
                {
                    panel.hud.Post(new HudCommand.Use(panel.player, child.CotId, child.Need));
                    panel.Toggle(false);
                }
                else if (Pupil != null) panel.hud.Post(new HudCommand.ToSchool(Pupil.Id));
            }, Kit.Green);
            name = LifePanel.Button("Rename", "", () =>
            {
                if (Child == null) return;
                panel.naming = Child.Id;
                panel.edit.Text = Child.Name;
                panel.ShowSettings(false);
                panel.edit.GrabFocus();
                panel.edit.SelectAll();
            });
            actions.AddChild(help);
            actions.AddChild(name);
        }

        public void Set(string title, string detail, string action)
        {
            var crying = Child?.Crying == true;
            Face.Head.Sign(Child != null ? "baby" : "").Badge(crying ? "warning" : "", crying);
            words.Set(title, detail);
            name.Visible = Child != null;
            help.Text = action;
            help.Visible = action.Length > 0;
            actions.Visible = help.Visible || name.Visible;
            // A card without buttons is a stop itself, so that the pad can scroll the list; with them, they are.
            var held = Card.HasFocus();
            Card.FocusMode = actions.Visible ? Control.FocusModeEnum.None : Control.FocusModeEnum.All;
            Card.Visible = true;
            if (held && actions.Visible) Nav.Into(help, name);
        }
    }

    sealed class Relative
    {
        public readonly GlassCard Card;
        public TreeCell? Cell;
        readonly Picture face = new(52);
        readonly Label name = Kit.Words("", 20, 720, wrap: true), note = Kit.Words("", 19, 560, wrap: true);

        public Relative(FamilyPanel panel)
        {
            var box = Kit.Column(3);
            face.Head.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
            name.HorizontalAlignment = note.HorizontalAlignment = HorizontalAlignment.Center;
            box.AddChild(face.Head);
            box.AddChild(name);
            box.AddChild(note);
            Card = new GlassCard(box, () =>
            {
                if (Cell == null || Cell.Id == panel.person) return;
                if (panel.person != null) panel.trail.Push(panel.person);
                panel.Centre(Cell.Id);
            }) { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            Card.Resized += panel.tree.QueueRedraw;
        }

        public void Set(HudState s, TreeCell cell, bool centre)
        {
            Cell = cell;
            Card.Name = $"Kin_{cell.Id}";
            var drawn = s.People.ContainsKey(cell.Id);
            face.Head.Sign(drawn ? "" : cell.Little ? "baby" : "users");
            if (drawn) face.Set(s, cell.Id);
            Say(name, cell.Name);
            Say(note, cell.Word.Length == 0 ? cell.Note : $"{cell.Word} · {cell.Note}");
            Card.On = centre;
            Card.Tip = centre ? cell.Name : $"Family around {cell.Name}";
            Card.Visible = true;
        }

        public Vector2 Edge(bool bottom) => Card.Position + Card.GetParent<Control>().Position +
            new Vector2(Card.Size.X / 2, bottom ? Card.Size.Y : 0);
    }

    void Tree(HudState state, HudKin? kin)
    {
        shown.Clear();
        int row = 0, slot = 0;
        foreach (var group in kin?.Rows ?? Array.Empty<List<TreeCell>>())
        {
            if (row == generations.Count)
            {
                var grid = new GridContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
                grid.AddThemeConstantOverride("h_separation", 8);
                grid.AddThemeConstantOverride("v_separation", 8);
                grid.SortChildren += tree.QueueRedraw;
                generations.Add(grid);
                tree.AddChild(grid);
            }
            var line = generations[row++];
            line.Columns = Math.Min(3, group.Count);
            line.Visible = true;
            foreach (var cell in group)
            {
                if (slot == relatives.Count) relatives.Add(new Relative(this));
                var item = relatives[slot++];
                if (item.Card.GetParent() != line)
                {
                    item.Card.GetParent()?.RemoveChild(item.Card);
                    line.AddChild(item.Card);
                }
                line.MoveChild(item.Card, -1);
                item.Set(state, cell, cell.Id == person);
                shown[cell.Id] = item;
            }
        }
        for (; slot < relatives.Count; slot++) relatives[slot].Card.Visible = false;
        for (; row < generations.Count; row++) generations[row].Visible = false;
        tree.QueueRedraw();
    }

    void Connect()
    {
        foreach (var child in shown.Values)
        foreach (var id in child.Cell!.Parents)
        {
            if (!shown.TryGetValue(id, out var parent)) continue;
            var start = parent.Edge(true);
            var end = child.Edge(false);
            if (end.Y <= start.Y) continue;
            var y = child.Card.GetParent<Control>().Position.Y - 12;
            tree.DrawLine(start, new Vector2(start.X, y), Kit.IconInk, 2, true);
            tree.DrawLine(new Vector2(start.X, y), new Vector2(end.X, y), Kit.IconInk, 2, true);
            tree.DrawLine(new Vector2(end.X, y), end, Kit.IconInk, 2, true);
        }
    }

    // The partner's question is independent of whether the family tree is open.
    /// <summary>Another day was put in: what was asked in the one before is not asked any more.</summary>
    public void Forget()
    {
        asked = null;
        Kit.Gone(Ask);
    }

    public void CheckQuestion(HudAsk? ask)
    {
        if (ask == asked) return;
        asked = ask;
        if (ask == null) { Kit.Show(Ask, false); return; }
        HudParts.Clear(Ask.Body);
        Ask.Body.AddChild(Kit.Words(ask.Text, 19, 560, wrap: true, most: Ask.Inner));
        if (!ask.Room) Ask.Body.AddChild(Kit.Words("There is no room for another bed at home yet.", 18, 560, Kit.Soft, wrap: true, most: Ask.Inner));
        void Reply(string text, string answer, string tip, Container row, bool main = false)
        {
            var pill = new Pill(text, main ? Kit.Green : Kit.Clear, 20, 680) { High = 44, Pad = 16, Tip = tip };
            pill.Pressed += () => hud.Post(new HudCommand.ChildReply(answer));
            row.AddChild(pill);
        }
        // (With large letters the answers go on to another line.)
        HFlowContainer Answers()
        {
            var row = new HFlowContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            row.AddThemeConstantOverride("h_separation", 8);
            row.AddThemeConstantOverride("v_separation", 8);
            Ask.Body.AddChild(row);
            return row;
        }
        var yes = Answers();
        Reply("Have a baby", "pregnancy", "A baby in about three days", yes, main: true);
        Reply("Adopt", "adoption", "A child comes home in about two days", yes);
        var no = Answers();
        Reply("Not yet", "later", "They may ask again in a few days", no);
        Reply("No", "no", "It will sting", no);
        Kit.Show(Ask, true);
        Callable.From(hud.LayoutFixed).CallDeferred();
    }

    public void ClickedAt(Vector2 point)
    {
        if (Open && !Root.GetGlobalRect().HasPoint(point) && !hud.FamilyButton.GetGlobalRect().HasPoint(point)) Toggle(false);
    }

    public void Layout()
    {
        Fit();
        if (!Ask.Visible) return;
        // (Only how high it is: where it stands is GameHud.SeatQuestions.)
        var at = Ask.Position;
        Ask.Fit(at, 440);
        Ask.Position = at;
    }
}

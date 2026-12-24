using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.Core.Sim;
using Control = Godot.Control;
using static Hearth.Hud.HudParts;

namespace Hearth.Hud;

/// <summary>
/// Families in the HUD (core/Sim/Family). <see cref="Root"/>: the household's little ones and pupils, who is on the
/// way, the tree around one person (press anyone to stand them in the middle), and how long a life is.
/// <see cref="Ask"/>: the small card when a partner asks for a child, there until it is answered.
/// </summary>
public sealed partial class FamilyPanel
{
    const float Width = 560, AskWidth = 340;

    readonly GameHud hud;
    public PanelContainer Root { get; }
    public PanelContainer Ask { get; }
    readonly VBoxContainer home, tree, foot, askBody;
    readonly ScrollContainer scroll;
    readonly Label about;
    readonly Button look;
    string? person;
    string drawn = "", asked = "";
    string? naming;
    Vector2 frame;
    float shelf;

    public FamilyPanel(GameHud hud)
    {
        this.hud = hud;
        Root = Make<PanelContainer>("Sheet", "Family");
        Root.Visible = false;
        var column = Column(10);
        Root.AddChild(column);
        var head = Row(8);
        var title = Text("PanelTitle", "Family");
        title.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        head.AddChild(title);
        var close = Button("CloseButton", "Close", () => Toggle(false), "Close (Esc)");
        close.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        head.AddChild(close);
        column.AddChild(head);
        scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, SizeFlagsVertical = Control.SizeFlags.ExpandFill, FollowFocus = true };
        var margin = new MarginContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore };
        margin.AddThemeConstantOverride("margin_right", 10);
        var body = Column(12);
        margin.AddChild(body);
        scroll.AddChild(margin);
        column.AddChild(scroll);
        home = Column(6);
        body.AddChild(home);
        var middle = Row(8);
        about = Text("SectionLabel");
        about.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        middle.AddChild(about);
        look = Button("MenuPill", "See them", () => { if (person != null) { Toggle(false); hud.Post(new HudCommand.Focus(person)); } });
        middle.AddChild(look);
        body.AddChild(middle);
        tree = Column(0);
        body.AddChild(tree);
        foot = Column(4);
        column.AddChild(foot);

        Ask = Make<PanelContainer>("Card", "ChildAsk");
        Ask.Visible = false;
        askBody = Column(6);
        Ask.AddChild(askBody);
    }

    public void Toggle(bool on, string? around = null)
    {
        if (on)
        {
            hud.ClosePopups(Root);
            person = around ?? hud.State?.AgentId;
            drawn = "";
            if (hud.State != null) Fill(hud.State);
            scroll.ScrollVertical = 0;
        }
        else naming = null;
        Show(Root, on, new Vector2(Root.Size.X, Root.Size.Y));
        if (on && KeyboardNav) Callable.From(() => FirstFocus(Root)?.GrabFocus()).CallDeferred();
    }

    public void Paint(HudState s)
    {
        PaintAsk(s.Family?.Ask);
        if (Root.Visible) Fill(s);
    }

    // ---- "shall we?"

    void PaintAsk(HudAsk? ask)
    {
        var key = ask == null ? "" : ask.Text + ask.Room;
        if (key == asked) return;
        asked = key;
        if (ask == null) { Show(Ask, false); return; }
        Clear(askBody);
        askBody.AddChild(Text("CardTitle", "A child?"));
        askBody.AddChild(Text("BodyLabel", ask.Text, wrap: true));
        if (!ask.Room) askBody.AddChild(Text("NoteLabel", "There is no room for another bed at home yet.", wrap: true));
        void Say(string text, string answer, string tip, HBoxContainer row) => row.AddChild(Button("MenuPill", text, () => hud.Post(new HudCommand.ChildReply(answer)), tip));
        var yes = Row(6);
        Say("Have a baby", "pregnancy", "A baby in about three days", yes);
        Say("Adopt", "adoption", "A child comes home in about two days", yes);
        askBody.AddChild(yes);
        var no = Row(6);
        Say("Not yet", "later", "They may ask again in a few days", no);
        Say("No", "no", "It will sting", no);
        askBody.AddChild(no);
        Show(Ask, true);
        Place();
    }

    // ---- the panel

    void Fill(HudState s)
    {
        if (s.Family is not { } family) return;
        if (person == null || !family.Kin.ContainsKey(person)) person = s.AgentId;
        var kin = family.Kin.TryGetValue(person, out var one) ? one : null;
        var next = string.Join("|", person, naming, family.Home, family.Beds, family.Span, string.Join(",", family.Coming), string.Join(",", family.Little), string.Join(",", family.Pupils),
            kin == null ? "" : string.Join("/", kin.Rows.Select((row) => string.Join(",", row.Select((cell) => cell.Id + cell.Word + cell.Note)))));
        // (Not while a name is being typed.)
        if (next == drawn || naming != null && drawn.Length > 0 && drawn.Contains($"|{naming}|")) return;
        drawn = next;
        Clear(home);
        Clear(tree);
        Clear(foot);
        home.AddChild(Text("CardTitle", family.Home));
        home.AddChild(Text("NoteLabel", family.Beds, wrap: true));
        foreach (var line in family.Coming) home.AddChild(Text("BodyLabel", line, wrap: true));
        foreach (var little in family.Little) home.AddChild(Little(s.AgentId, little));
        foreach (var pupil in family.Pupils) home.AddChild(Pupil(pupil));

        about.Text = kin == null ? "" : person == s.AgentId ? $"AROUND {kin.Name.ToUpperInvariant()}" : kin.Name.ToUpperInvariant();
        look.Visible = kin != null && person != s.AgentId && kin.Rows.SelectMany((row) => row).Any((cell) => cell.Id == person && !cell.Gone && !cell.Little && cell.Note != "moved away");
        if (kin != null)
        {
            tree.AddChild(new TreeView(kin.Rows, person!, (id) => { person = id; Fill(s); scroll.ScrollVertical = 0; }));
            if (kin.Rows.Sum((row) => row.Count) == 1) tree.AddChild(Text("NoteLabel", "No family on the lane yet. A couple can talk about having a child, or adopting one.", wrap: true));
        }

        var spans = Row(4);
        var label = Text("SectionLabel", "LIFESPAN");
        label.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        label.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        spans.AddChild(label);
        foreach (var span in Lifespan.SPANS)
        {
            var pill = Button("TopicPill", Lifespan.Label(span), () => hud.Post(new HudCommand.Span(span)), span switch
            {
                "short" => "Half the days: a childhood in a fortnight",
                "long" => "Twice the days",
                "off" => "Nobody grows older, but little ones still grow up to school age",
                _ => "A childhood in four weeks, a life in about six months",
            }, toggle: true);
            pill.SetPressedNoSignal(span == family.Span);
            spans.AddChild(pill);
        }
        foot.AddChild(spans);
        Place();
    }

    Control Little(string playing, HudLittle little)
    {
        var row = Row(8);
        var words = Column(0);
        words.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        if (naming == little.Id)
        {
            var edit = new LineEdit { Text = little.Name, MaxLength = 16, CustomMinimumSize = new Vector2(150, 0), SelectAllOnFocus = true };
            void Done(string text)
            {
                naming = null;
                drawn = "";
                hud.Post(new HudCommand.NameChild(little.Id, text));
            }
            edit.TextSubmitted += Done;
            row.AddChild(edit);
            row.AddChild(Button("MenuPill", "Call them that", () => Done(edit.Text)));
            Callable.From(() => { if (GodotObject.IsInstanceValid(edit) && edit.IsInsideTree()) edit.GrabFocus(); }).CallDeferred();
            return row;
        }
        words.AddChild(Text("GoalTitle", $"{little.Name}, {little.Age}"));
        var how = Text("MetaLabel", char.ToUpperInvariant(little.How[0]) + little.How[1..]);
        if (little.Crying) how.AddThemeColorOverride("font_color", HudTheme.RentRed);
        words.AddChild(how);
        row.AddChild(words);
        if (little.Need.Length > 0)
            row.AddChild(Centred(Button("MenuPill", little.NeedLabel, () => { hud.Post(new HudCommand.Use(playing, little.CotId, little.Need)); Toggle(false); }, "Go and see to them")));
        row.AddChild(Centred(Button("MenuPill", "Rename", () => { naming = little.Id; drawn = ""; if (hud.State != null) Fill(hud.State); })));
        return row;
    }

    Control Pupil(HudPupil pupil)
    {
        var row = Row(8);
        var words = Column(0);
        words.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        words.AddChild(Text("GoalTitle", pupil.Name));
        words.AddChild(Text("MetaLabel", pupil.Line));
        row.AddChild(words);
        if (pupil.CanSend) row.AddChild(Centred(Button("MenuPill", "Send to school", () => hud.Post(new HudCommand.ToSchool(pupil.Id)))));
        return row;
    }

    static Button Centred(Button button)
    {
        button.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        return button;
    }

    void Place() => Callable.From(() => { if (frame.X > 0) Layout(frame, shelf); }).CallDeferred();

    public void ClickedAt(Vector2 point)
    {
        if (Root.Visible && !Root.GetGlobalRect().HasPoint(point) && !hud.FamilyButton.GetGlobalRect().HasPoint(point)) Toggle(false);
    }

    public void Layout(Vector2 size, float shelfHeight)
    {
        (frame, shelf) = (size, shelfHeight);
        var w = Mathf.Min(Width, size.X - 32);
        scroll.CustomMinimumSize = Vector2.Zero;
        Root.Size = new Vector2(w, 0);
        var around = Root.GetCombinedMinimumSize().Y;
        var inner = scroll.GetChild<Control>(0).GetCombinedMinimumSize().Y;
        Root.Size = new Vector2(w, Mathf.Min(around + inner, size.Y - shelf - 28));
        Root.Position = new Vector2(size.X - 16 - w, size.Y - shelf - 12 - Root.Size.Y);
        var aw = Mathf.Min(AskWidth, size.X - 32);
        Ask.Size = new Vector2(aw, 0);
        Ask.Size = new Vector2(aw, Ask.GetCombinedMinimumSize().Y);
        // (Upper middle, under the notices: the queue has the row over the shelf.)
        Ask.Position = new Vector2((size.X - aw) / 2, 96);
    }

    /// <summary>The generations, one row each, and the lines from parents to children.</summary>
    sealed partial class TreeView : Control
    {
        const float CellW = 116, CellH = 46, GapX = 10, GapY = 26;
        readonly IReadOnlyList<List<TreeCell>> rows = Array.Empty<List<TreeCell>>();
        readonly string middle = "";
        readonly Dictionary<string, Button> cells = new();

        public TreeView() { }

        public TreeView(IReadOnlyList<List<TreeCell>> rows, string middle, Action<string> pick)
        {
            (this.rows, this.middle) = (rows, middle);
            MouseFilter = MouseFilterEnum.Ignore;
            SizeFlagsHorizontal = SizeFlags.ExpandFill;
            foreach (var cell in rows.SelectMany((row) => row))
            {
                var face = Column(0);
                var name = Text("GoalTitle", cell.Name);
                name.HorizontalAlignment = HorizontalAlignment.Center;
                name.ClipText = true;
                var note = Text("MetaLabel", string.Join(" · ", new[] { cell.Word, cell.Note }.Where((part) => part.Length > 0)));
                note.HorizontalAlignment = HorizontalAlignment.Center;
                note.ClipText = true;
                face.AddChild(name);
                face.AddChild(note);
                var id = cell.Id;
                var card = Button("GoalCard", "", () => pick(id), $"{cell.Name}{(cell.Word.Length > 0 ? $", {cell.Word}" : "")}{(cell.Note.Length > 0 ? $", {cell.Note}" : "")}");
                card.AddChild(face);
                face.SetAnchorsPreset(LayoutPreset.FullRect);
                face.OffsetTop = 5;
                face.OffsetLeft = 4;
                face.OffsetRight = -4;
                if (cell.Gone) card.Modulate = new Color(1, 1, 1, 0.55f);
                if (cell.Id == middle) card.SetPressedNoSignal(true);
                cells[cell.Id] = card;
                AddChild(card);
            }
            Resized += Arrange;
            Arrange();
        }

        void Arrange()
        {
            var width = Mathf.Max(Size.X, 300);
            var fit = Math.Max(1, (int)((width + GapX) / (CellW + GapX)));
            float y = 0;
            foreach (var row in rows)
            {
                foreach (var line in row.Chunk(fit))
                {
                    var wide = line.Length * (CellW + GapX) - GapX;
                    var x = (width - wide) / 2;
                    foreach (var cell in line)
                    {
                        var card = cells[cell.Id];
                        card.Position = new Vector2(x, y);
                        card.Size = new Vector2(CellW, CellH);
                        x += CellW + GapX;
                    }
                    y += CellH + (line.Length == fit ? 6 : 0);
                }
                y += GapY;
            }
            var tall = Mathf.Max(0, y - GapY) + 2;
            if (!Mathf.IsEqualApprox(CustomMinimumSize.Y, tall)) CustomMinimumSize = new Vector2(0, tall);
            QueueRedraw();
        }

        public override void _Draw()
        {
            var tone = HudTheme.InkA(0.34f);
            // One line down from each pair (or lone parent), a bar over their children, and one down to each.
            foreach (var family in rows.SelectMany((row) => row).Where((cell) => cell.Parents.Any(cells.ContainsKey))
                .GroupBy((cell) => string.Join("|", cell.Parents.Where(cells.ContainsKey).OrderBy((id) => id, StringComparer.Ordinal))))
            {
                var from = family.Key.Split('|').Select((id) => cells[id]).ToList();
                var kids = family.Select((cell) => cells[cell.Id]).ToList();
                var bottom = from.Max((card) => card.Position.Y + CellH);
                var top = kids.Min((card) => card.Position.Y);
                if (top <= bottom) continue;
                var bar = bottom + (top - bottom) * 0.5f;
                var xs = from.Concat(kids).Select((card) => card.Position.X + CellW / 2).ToList();
                foreach (var card in from) DrawLine(new Vector2(card.Position.X + CellW / 2, card.Position.Y + CellH), new Vector2(card.Position.X + CellW / 2, bar), tone, 1.5f, true);
                DrawLine(new Vector2(xs.Min(), bar), new Vector2(xs.Max(), bar), tone, 1.5f, true);
                foreach (var card in kids) DrawLine(new Vector2(card.Position.X + CellW / 2, bar), new Vector2(card.Position.X + CellW / 2, card.Position.Y), tone, 1.5f, true);
            }
        }
    }
}

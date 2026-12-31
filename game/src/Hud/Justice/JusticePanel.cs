using System;
using System.Collections.Generic;
using Godot;
using Hearth.Hud.Glass;
using Control = Godot.Control;

namespace Hearth.Hud;

/// <summary>One retained sheet. The current route is the only file requested from the simulation.</summary>
public sealed class JusticePanel : InfoPanel
{
    readonly Stack<(JusticeRoute Route, Control? Focus)> back = new();
    readonly List<StoryRow> rows = new();
    readonly List<Pill> buttons = new();
    readonly Picture face = new(62);
    readonly TextureRect icon = Kit.Icon("book", 36, Kit.IconInk);
    readonly Heading head;
    readonly Label meter = Kit.Words("", 19, 720, wrap: true);
    readonly Bar bar = new Bar(12).Plain();
    readonly ColorRect courtMark = new() { Color = Kit.Ink, MouseFilter = Control.MouseFilterEnum.Ignore };
    readonly Label advice = Kit.Words("", 19, 660, wrap: true);
    readonly Segments duty;
    readonly Label message = Kit.Words("", 19, 600, Kit.LowInk, wrap: true);
    readonly HFlowContainer actions = new() { Alignment = FlowContainer.AlignmentMode.Center, MouseFilter = Control.MouseFilterEnum.Ignore };
    JusticeRoute? route;
    JusticePage? drawn;
    string? owner;
    Control? restore, opener;
    bool focus, sample;
    JusticePage? still;
    StoryOptionsRow? options;

    public JusticePanel(GameHud hud) : base(hud, "Journal", "Justice")
    {
        head = new Heading(face.Head, large: true);
        head.Row.AddChild(icon);
        head.Row.MoveChild(icon, 0);
        Root.Top.AddChild(head.Row);
        Root.Top.AddChild(meter);
        Root.Top.AddChild(bar);
        bar.AddChild(courtMark);
        Root.Top.AddChild(advice);
        duty = new Segments([JusticeData.Own, JusticeData.Help], "", Assign)
            { Alignment = BoxContainer.AlignmentMode.Center };
        Root.Top.AddChild(duty);
        Root.Top.AddChild(message);
        actions.AddThemeConstantOverride("h_separation", 6);
        actions.AddThemeConstantOverride("v_separation", 6);
        Root.Foot.AddChild(actions);
        for (int i = 0; i < 6; i++) AddRow();
    }

    protected override Control ButtonOnTray => hud.JournalButton;

    void Assign(string choice)
    {
        if (drawn?.Assignment is not { } current) return;
        // Only light a change after the station has accepted it.
        duty.Chosen = current.Text;
        if (choice != current.Text) Press(current);
    }

    internal void ClickedAt(Vector2 point)
    {
        if (Open && !sample && !Root.GetGlobalRect().HasPoint(point)) Toggle(false);
    }

    internal void Start(string page, Control source)
    {
        back.Clear();
        opener = source;
        restore = null;
        owner = hud.State?.AgentId;
        Request(new(page));
    }

    void Request(JusticeRoute next)
    {
        if (owner == null) return;
        route = next;
        focus = true;
        if (!Open)
        {
            Root.Title = "Journal";
            Root.Deep = true;
            Root.Top.Visible = Root.Foot.Visible = false;
            foreach (var row in rows) row.Card.Visible = false;
            if (options != null) options.Row.Visible = false;
        }
        hud.Post(new JusticeRequest(owner, next));
        if (!Open) Toggle(true);
    }

    protected override void Closed()
    {
        if (!sample && owner != null) hud.Post(new JusticeRequest(owner, null));
        owner = null;
        route = null;
        still = drawn = null;
        sample = false;
    }

    public override bool Back()
    {
        if (sample) return false;
        if (back.TryPop(out var previous))
        {
            restore = previous.Focus;
            Request(previous.Route);
        }
        else
        {
            hud.pages.Toggle(true);
            Nav.Into(opener, hud.pages.Root);
        }
        return true;
    }

    void Press(JusticeLine line)
    {
        if (sample || line.Refused != null || owner == null || drawn == null || drawn.Route != route) return;
        if (line.Open != null)
        {
            back.Push((drawn.Route, hud.GetViewport().GuiGetFocusOwner()));
            restore = null;
            Request(line.Open);
        }
        else if (line.Send != null)
        {
            hud.Post(new JusticeRequest(owner, route, line.Send));
            if (line.Send.Verb == "drop") Toggle(false);
            else if (line.Send.Verb == "step") Back();
        }
    }

    void AddRow()
    {
        int i = rows.Count;
        var row = new StoryRow();
        row.Card.Pressed += () => { if (drawn != null && i < drawn.Lines.Count) Press(drawn.Lines[i]); };
        rows.Add(row);
        Root.Body.AddChild(row.Card);
    }

    protected override void Fill(HudState state)
    {
        if (!sample && owner != state.AgentId) { Toggle(false); return; }
        var page = sample ? still : state.Justice?.Page;
        if (page == null || page.Route != route)
        {
            if (!sample && (state.Justice == null || drawn != null && drawn.Route == route)) Toggle(false);
            return;
        }
        if (ReferenceEquals(page, drawn)) return;
        var last = drawn;
        drawn = page;
        Root.Title = sample ? $"{page.Title} · Sample" : page.Title;
        Root.Deep = !sample;
        bool settings = page.Route.Page == "options";
        if (options != null) options.Row.Visible = settings;
        head.Row.Visible = !settings;
        face.Head.Visible = page.Person != null && state.People.ContainsKey(page.Person);
        icon.Visible = !face.Head.Visible;
        if (face.Head.Visible) face.Set(state, page.Person!);
        else icon.Texture = HudIcons.Get(page.Icon);
        head.Set(page.Head, page.Note);
        Say(meter, page.Meter);
        bar.Visible = page.Share != null;
        if (page.Share is { } share) bar.Share = (float)share;
        courtMark.Visible = page.CourtMark != null;
        if (page.CourtMark is { } mark)
        {
            courtMark.AnchorLeft = courtMark.AnchorRight = (float)mark;
            courtMark.AnchorBottom = 1;
            courtMark.OffsetLeft = courtMark.OffsetTop = -2;
            courtMark.OffsetRight = courtMark.OffsetBottom = 2;
        }
        Say(advice, page.Advice);
        duty.Visible = page.Assignment != null;
        if (page.Assignment != null) duty.Chosen = page.Assignment.Text;
        Say(message, page.Message ?? "");
        Root.Top.Visible = !settings;
        for (int i = 0; i < page.Lines.Count; i++)
        {
            if (i == rows.Count) AddRow();
            var line = page.Lines[i];
            if (last != null && i < last.Lines.Count && last.Lines[i] == line) continue;
            var row = rows[i];
            row.Set(state, line.Person, line.Text, line.Note, line.Icon, line.Open != null || line.Send != null ? line.Text : "");
            row.Card.Refuse(line.Refused);
        }
        for (int i = page.Lines.Count; i < rows.Count; i++) rows[i].Card.Visible = false;
        for (int i = 0; i < page.Foot.Count; i++)
        {
            var line = page.Foot[i];
            if (buttons.Count == i)
            {
                int slot = i;
                var pill = LifePanel.Button(line.Text, line.Icon, () =>
                {
                    if (drawn != null && slot < drawn.Foot.Count) Press(drawn.Foot[slot]);
                });
                buttons.Add(pill);
                actions.AddChild(pill);
            }
            var button = buttons[i];
            button.Visible = true;
            button.Text = line.Text;
            button.Icon = line.Icon;
            button.Tip = line.Note;
            button.Ground = line.Send?.Verb == "drop" ? Kit.Green : Kit.Clear;
            button.Refuse(line.Refused);
        }
        for (int i = page.Foot.Count; i < buttons.Count; i++) buttons[i].Visible = false;
        Root.Foot.Visible = page.Foot.Count != 0;
        if (focus)
        {
            focus = false;
            Root.Rewind();
            Fit();
            Nav.Into(restore, Root.Body, Root);
            restore = null;
        }
    }

    protected override float Limit(float available)
    {
        if (drawn == null || drawn.Lines.Count == 0) return available;
        var height = Chrome;
        for (int i = 0; i < drawn.Lines.Count && i < rows.Count; i++)
        {
            float next = height + (i > 0 ? 10 : 0) + rows[i].Card.GetCombinedMinimumSize().Y;
            if (next > available) return i == 0 ? available : height;
            height = next;
        }
        return available;
    }

#if DEBUG
    // Opt-in, read-only contact sheets: no preview command ever reaches a running simulation.
    readonly Queue<JusticePage> deck = new();
    internal bool Preview()
    {
        if (System.Environment.GetEnvironmentVariable("HEARTH_JUSTICE_SHEETS") is not { Length: > 0 } folder) return false;
        if (!Array.Exists(OS.GetCmdlineUserArgs(), arg => arg.StartsWith("--script=", StringComparison.Ordinal))) return false;
        if (deck.Count == 0)
        {
            var json = System.IO.File.ReadAllText(System.IO.Path.Combine(folder, "hearth-justice-views.json"));
            foreach (var (key, page) in System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, JusticePage>>(json)!)
                if (key != "empty") deck.Enqueue(page);
            deck.Enqueue(new(new("options"), "Options", "", "", "book"));
        }
        still = deck.Dequeue();
        if (still.Route.Page == "options" && options == null)
        {
            options = new StoryOptionsRow(new("mine", true), _ => { });
            Root.Body.AddChild(options.Row);
        }
        route = still.Route;
        sample = focus = true;
        if (!Open) Toggle(true);
        else if (hud.State != null) Fill(hud.State);
        return true;
    }
#endif
}

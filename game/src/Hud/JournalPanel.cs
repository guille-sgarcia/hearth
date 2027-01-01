using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.Hud.Glass;
using Control = Godot.Control;
using static Hearth.Hud.HudParts;

namespace Hearth.Hud;

/// <summary>
/// The household journal (core/Sim/Life/Journal). <see cref="Recap"/> is the small card at the day's end:
/// it says the one thing that mattered most, opens to the whole of the recap, and goes by itself if nobody touches it.
/// <see cref="Root"/> keeps the past days, newest first, with a summary over each full week; the pills
/// narrow it to one person, and pressing a line sends the camera to whoever it is about.
/// </summary>
public sealed class JournalPanel : InfoPanel
{
    /// <summary>How long an untouched recap stays (real seconds).</summary>
    const double RecapStays = 45;
    const float RecapWidth = 340;

    public PanelContainer Recap { get; }
    readonly VBoxContainer recapLines;
    readonly HBoxContainer people = Kit.Row(6);
    readonly ScrollContainer names = new()
    {
        HorizontalScrollMode = ScrollContainer.ScrollMode.Auto,
        VerticalScrollMode = ScrollContainer.ScrollMode.Disabled,
        FollowFocus = true
    };
    readonly HBoxContainer navigation = Kit.Row(8);
    readonly List<(Pill Button, string? Id)> filters = new();
    readonly List<(string Title, string Note, IReadOnlyList<HudJournalLine> Lines)> days = new();
    readonly List<StoryRow> entries = new();
    readonly Heading date = new(Kit.Icon("calendar-dots", 32, Kit.IconInk));
    readonly MiniButton older = new("caret-left", Kit.IconInk) { Name = "Older", Tip = "Earlier" };
    readonly MiniButton newer = new("caret-right", Kit.IconInk) { Name = "Newer", Tip = "Later" };
    readonly Label empty = Kit.Words("", wrap: true);
    readonly Pill story, memories;
    readonly Pill plan, warning, custody, police;
    int index;
    readonly Label recapTitle;
    readonly Button read;
    HudJournal? drawn;
    string? person, requested, player;
    int offered = -1;
    bool waiting, open;
    double left;
    HudJournalDay? page;

    public JournalPanel(GameHud hud) : base(hud, "Journal", "JournalSheet")
    {
        // Only the selected day is laid out, even in a save with years of history.
        navigation.Name = "Dates";
        older.Pressed += () => Turn(1);
        newer.Pressed += () => Turn(-1);
        Root.OnHeading(older);
        date.Row.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        navigation.AddChild(date.Row);
        Root.OnHeading(newer);
        Root.Top.AddChild(navigation);
        names.AddChild(people);
        Fields.Airy(names);
        Root.Body.Name = "Journal";
        Root.Body.AddChild(names);
        Root.Body.AddChild(empty);
        for (int i = 0; i < 6; i++) AddEntry();
        var links = Kit.Row(8);
        links.Alignment = BoxContainer.AlignmentMode.Center;
        story = LifePanel.Button("Life story", "book", () => hud.life.FromJournal("Life story"));
        memories = LifePanel.Button("Memories", "heart", () => hud.life.FromJournal("Memories"));
        links.AddChild(story);
        links.AddChild(memories);
        Root.Foot.AddChild(links);
        var stories = new HFlowContainer { MouseFilter = Control.MouseFilterEnum.Ignore, Alignment = FlowContainer.AlignmentMode.Center };
        Pill Link(string label, string icon, string page)
        {
            var pill = new Pill(label, Kit.Clear, 18, 660) { Icon = icon, IconSize = 20, Pad = 12 };
            pill.Pressed += () => hud.justice.Start(page, pill);
            stories.AddChild(pill);
            return pill;
        }
        plan = Link("Dark thoughts", "book", "plan");
        warning = Link("A warning", "warning", "warning");
        custody = Link("Custody", "clock", "custody");
        police = Link("Police", "briefcase", "desk");
        Root.Foot.AddChild(stories);

        Recap = Make<PanelContainer>("Card", "Recap");
        Recap.Visible = Recap.MouseForcePassScrollEvents = false;
        var card = Column(6);
        Recap.AddChild(card);
        var top = Row(6);
        top.AddChild(HudIcons.Icon("moon", 20, HudTheme.Green));
        recapTitle = Text("CardTitle");
        recapTitle.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        top.AddChild(recapTitle);
        var away = IconButton("NavButton", "x", Dismiss, "Put it away; it stays in the journal");
        top.AddChild(away);
        card.AddChild(top);
        recapLines = Column(5);
        card.AddChild(recapLines);
        var foot = Row(6);
        read = Button("MenuPill", "", () => { open = true; DrawRecap(); });
        foot.AddChild(read);
        foot.AddChild(Button("MenuPill", "Journal", () => { Dismiss(); Toggle(true); }, "The days before"));
        card.AddChild(foot);
    }

    // ---- the evening's card

    /// <summary>Show the newest page's recap (a preview's <c>--open=recap</c>, <c>--read</c>).</summary>
    public void Offer(HudJournal? from, bool all = false)
    {
        page = from?.Days.FirstOrDefault();
        if (page == null || page.Lines.All((line) => !line.Top)) return;
        open = all;
        left = RecapStays;
        DrawRecap();
        Show(Recap, true);
    }

    void DrawRecap()
    {
        if (page == null) return;
        Clear(recapLines);
        var lines = page.Lines.Where((line) => line.Top).ToList();
        recapTitle.Text = page.Title.Split(" · ")[0] + ", looking back";
        foreach (var line in open ? lines : lines.OrderByDescending((line) => line.Weight).Take(1)) recapLines.AddChild(Text("BodyLabel", line.Text, wrap: true));
        read.Visible = !open && lines.Count > 1;
        read.Text = $"Read the other {lines.Count - 1}";
        if (open) left = double.MaxValue;
        Place();
    }

    /// <summary>How far up from the shelf the evening's card reaches, for what else sits in that corner (0 when it is away).</summary>
    public float RecapTaken => Recap.Visible ? Recap.Size.Y + 8 : 0;

    void Dismiss() => Show(Recap, false);

    public void Tick(double delta)
    {
        if (waiting && !hud.AnyPopup)
        {
            waiting = false;
            Offer(hud.State?.Journal);
        }
        if (!Recap.Visible) return;
        // Nobody asked for it: it steps aside for whatever is opened, and leaves in its own time.
        if (hud.AnyPopup) { Dismiss(); return; }
        if (Recap.GetGlobalRect().HasPoint(Recap.GetGlobalMousePosition())) return;
        left -= delta;
        if (left <= 0) Dismiss();
    }

    // ---- the pages

    protected override Control ButtonOnTray => hud.JournalButton;

    public void Return(bool toMemories)
    {
        var before = index;
        Toggle(true, person);
        if (before < days.Count && hud.State is { } state)
        {
            index = before;
            Draw(state);
        }
        Nav.Into(toMemories ? memories : story, Root.Body);
    }

    public void Toggle(bool on, string? about)
    {
        requested = about;
        Toggle(on);
    }

    protected override void Reset()
    {
        if (Recap.Visible) Dismiss();
        if (person != requested) player = null;
        person = requested;
        requested = null;
        names.ScrollHorizontal = 0;
        if (index != 0) { index = 0; player = null; }
    }

    public void ClickedAt(Vector2 point)
    {
        if (Open && !Root.GetGlobalRect().HasPoint(point) && !hud.JournalButton.GetGlobalRect().HasPoint(point)) Toggle(false);
    }

    public void CheckRecap(HudJournal? journal)
    {
        if (journal == null) { offered = 0; return; }
        // A new evening: the card, once (not for a day already told when the game was loaded or begun).
        if (offered >= 0 && journal.Offered == offered + 1) waiting = true;
        offered = journal.Offered;
    }

    protected override void Fill(HudState state)
    {
        Root.Foot.Visible = state.Life != null;
        plan.Visible = state.Justice?.Plan == true;
        warning.Visible = state.Justice?.Warning == true;
        custody.Visible = state.Justice?.Custody == true;
        police.Visible = state.Justice?.Police == true;
        plan.GetParent<Control>().Visible = plan.Visible || warning.Visible || custody.Visible || police.Visible;
        if (ReferenceEquals(drawn, state.Journal) && player == state.AgentId) return;
        drawn = state.Journal;
        player = state.AgentId;
        var title = index > 0 && index < days.Count ? days[index].Title : null;
        days.Clear();
        int count = 0;
        if (drawn is { } journal)
        {
            var named = new HashSet<string>();
            void Add(string title, string note, IReadOnlyList<HudJournalLine> lines)
            {
                bool fits = false;
                foreach (var line in lines)
                {
                    foreach (var id in line.Who) named.Add(id);
                    fits |= Fits(line);
                }
                if (fits || person == null && note.Length > 0 && lines.Count == 0) days.Add((title, note, lines));
            }
            Add("Today", "", journal.Today);
            var weeks = journal.Weeks.ToDictionary(w => w.Week);
            void Week(HudJournalWeek week) => Add($"Week {week.Week}", person == null ? week.Tally : "", week.Lines);
            foreach (var day in journal.Days)
            {
                if (weeks.Remove(day.Week, out var week)) Week(week);
                Add(day.Title, day.Home, day.Lines);
            }
            foreach (var week in weeks.Values) Week(week);
            if (named.Count > 0 || person != null) Filter(count++, null, "Everyone");
            foreach (var one in journal.People)
                if (named.Contains(one.Id) || person == one.Id) Filter(count++, one.Id, one.Name);
        }
        for (int i = count; i < filters.Count; i++) filters[i].Button.Visible = false;
        names.Visible = count > 1;
        index = title == null ? 0 : Math.Max(0, days.FindIndex(day => day.Title == title));
        Draw(state);
    }

    void Filter(int slot, string? id, string name)
    {
        if (slot == filters.Count)
        {
            var pill = LifePanel.Button(name, "", () =>
            {
                person = filters[slot].Id;
                index = 0;
                player = null;
                Root.Rewind();
                if (hud.State != null) Fill(hud.State);
            });
            filters.Add((pill, id));
            people.AddChild(pill);
        }
        var button = filters[slot].Button;
        filters[slot] = (button, id);
        button.Text = name;
        button.On = person == id;
        button.Visible = true;
    }

    bool Fits(HudJournalLine line) => person == null || line.Who.Contains(person);

    void Turn(int by)
    {
        if (hud.State == null || index + by < 0 || index + by >= days.Count) return;
        index += by;
        Root.Rewind();
        Draw(hud.State);
        Nav.Into(by > 0 ? older : newer, by > 0 ? newer : older, Root.Body);
    }

    void AddEntry()
    {
        var entry = new StoryRow();
        entry.Card.Pressed += () =>
        {
            if (entry.Who == null || entry.Card.Tip.Length == 0) return;
            Toggle(false);
            hud.Post(new HudCommand.Focus(entry.Who));
        };
        entries.Add(entry);
        Root.Body.AddChild(entry.Card);
    }

    protected override float Limit(float available)
    {
        float height = Chrome + (names.Visible ? names.GetCombinedMinimumSize().Y + 10 : 0);
        for (int i = 0; i < entries.Count && entries[i].Card.Visible; i++)
        {
            float next = height + (i > 0 ? 10 : 0) + entries[i].Card.GetCombinedMinimumSize().Y;
            if (next > available) return i == 0 ? available : height;
            height = next;
        }
        return available;
    }

    void Draw(HudState state)
    {
        int used = 0;
        bool today = days.Count == 0 || days[index].Title == "Today";
        Root.Top.Visible = !today;
        older.Visible = newer.Visible = days.Count > 1;
        older.Disabled = index + 1 >= days.Count;
        newer.Disabled = index == 0;
        if (days.Count == 0)
        {
            date.Set("Today", "");
            Say(empty, person == null ? "Nothing written yet. The first page comes at the end of the day." : "Nothing about them yet.");
        }
        else
        {
            empty.Visible = false;
            var day = days[index];
            date.Set(day.Title, day.Note);
            foreach (var line in day.Lines)
            {
                if (!Fits(line)) continue;
                var who = person ?? line.Who.FirstOrDefault(id => id != player && state.People.ContainsKey(id)) ?? line.Who.FirstOrDefault();
                if (used == entries.Count) AddEntry();
                var entry = entries[used++];
                var name = who == null ? null : drawn?.People.FirstOrDefault(p => p.Id == who)?.Name;
                entry.Set(state, who, line.Text, line.Time, line.Top ? "star" : "book-open-text", name == null ? "" : $"See {name}");
            }
        }
        for (int i = used; i < entries.Count; i++) entries[i].Card.Visible = false;
        Fit();
    }

    // ---- where they go

    Vector2 frame;
    float shelf;

    void Place() => Callable.From(() => { if (frame.X > 0) Layout(frame, shelf); }).CallDeferred();

    public void Layout(Vector2 size, float shelfHeight)
    {
        (frame, shelf) = (size, shelfHeight);
        Fit();
        if (!Recap.Visible) return;
        var rw = Mathf.Min(RecapWidth, size.X - 32);
        Recap.Size = new Vector2(rw, 0);
        Recap.Size = new Vector2(rw, Recap.GetCombinedMinimumSize().Y);
        Recap.Position = new Vector2(size.X - 16 - rw, size.Y - shelf - 12 - Recap.Size.Y);
    }
}

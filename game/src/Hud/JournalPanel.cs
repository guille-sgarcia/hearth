using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Control = Godot.Control;
using static Hearth.Hud.HudParts;

namespace Hearth.Hud;

/// <summary>
/// The household journal (core/Sim/Life/Journal). <see cref="Recap"/> is the small card at the day's end:
/// it says the one thing that mattered most, opens to the whole of the recap, and goes by itself if nobody touches it.
/// <see cref="Root"/> keeps the past days, newest first, with a summary over each full week; the pills
/// narrow it to one person, and pressing a line sends the camera to whoever it is about.
/// </summary>
public sealed class JournalPanel
{
    /// <summary>How long an untouched recap stays (real seconds).</summary>
    const double RecapStays = 45;
    const float Width = 400, RecapWidth = 340;

    readonly GameHud hud;
    public PanelContainer Root { get; }
    public PanelContainer Recap { get; }
    readonly HFlowContainer people;
    readonly VBoxContainer list, recapLines;
    readonly ScrollContainer scroll;
    readonly Label recapTitle;
    readonly Button read;
    HudJournal? journal;
    string? person;
    long drawn = -1;
    int offered = -1;
    bool waiting, open;
    double left;
    HudJournalDay? page;

    public JournalPanel(GameHud hud)
    {
        this.hud = hud;
        Root = Make<PanelContainer>("Sheet", "JournalSheet");
        Root.Visible = false;
        var column = Column(10);
        Root.AddChild(column);
        var title = Text("PanelTitle", "Journal");
        column.AddChild(Header("book-open-text", title, () => Toggle(false)));
        people = new HFlowContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        people.AddThemeConstantOverride("h_separation", 4);
        people.AddThemeConstantOverride("v_separation", 4);
        column.AddChild(people);
        scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, SizeFlagsVertical = Control.SizeFlags.ExpandFill, FollowFocus = true };
        list = Column(14);
        list.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        scroll.AddChild(list);
        column.AddChild(scroll);

        Recap = Make<PanelContainer>("Card", "Recap");
        Recap.Visible = false;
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

    /// <summary>A line with a tick before it, or an open ring while it waits.</summary>
    internal static HBoxContainer Marked(bool done, Label label)
    {
        var row = Row(8);
        var mark = HudIcons.Icon(done ? "check-circle" : "ring", 16, done ? HudTheme.Green : HudTheme.InkA(0.45f));
        mark.SizeFlagsVertical = Control.SizeFlags.ShrinkBegin;
        row.AddChild(mark);
        label.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        row.AddChild(label);
        return row;
    }

    /// <summary>"Good cook" and why, for the person card and the life panel.</summary>
    public static Control StandingList(IReadOnlyList<HudStanding> said)
    {
        var column = Column(1);
        foreach (var one in said)
        {
            var label = Text("SectionLabel", one.Label);
            label.AddThemeColorOverride("font_color", one.Good ? HudTheme.DutyGreen : HudTheme.RentRed);
            if (column.GetChildCount() > 0) column.AddChild(new Control { CustomMinimumSize = new Vector2(0, 3), MouseFilter = Control.MouseFilterEnum.Ignore });
            column.AddChild(label);
            column.AddChild(Text("MetaLabel", one.Reason, wrap: true));
        }
        var pad = new MarginContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        pad.AddThemeConstantOverride("margin_bottom", 4);
        pad.AddChild(column);
        return pad;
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
            Offer(journal);
        }
        if (!Recap.Visible) return;
        // Nobody asked for it: it steps aside for whatever is opened, and leaves in its own time.
        if (hud.AnyPopup) { Dismiss(); return; }
        if (Recap.GetGlobalRect().HasPoint(Recap.GetGlobalMousePosition())) return;
        left -= delta;
        if (left <= 0) Dismiss();
    }

    // ---- the pages

    public void Toggle(bool on, string? about = null)
    {
        if (on)
        {
            hud.ClosePopups(Root);
            if (Recap.Visible) Dismiss();
            person = about;
            Draw();
            scroll.ScrollVertical = 0;
        }
        Show(Root, on, new Vector2(Root.Size.X, Root.Size.Y));
        if (on && KeyboardNav) Callable.From(() => FirstFocus(Root)?.GrabFocus()).CallDeferred();
    }

    public void ClickedAt(Vector2 point)
    {
        if (Root.Visible && !Root.GetGlobalRect().HasPoint(point) && !hud.JournalButton.GetGlobalRect().HasPoint(point)) Toggle(false);
    }

    public void Paint(HudState s)
    {
        journal = s.Journal;
        if (journal == null) { offered = 0; return; }
        // A new evening: the card, once (not for a day already told when the game was loaded or begun).
        if (offered >= 0 && journal.Offered == offered + 1) waiting = true;
        offered = journal.Offered;
        if (Root.Visible && journal.Revision != drawn) Draw();
    }

    void Draw()
    {
        drawn = journal?.Revision ?? -1;
        Clear(people);
        Clear(list);
        if (journal == null || journal.Days.Count == 0)
        {
            list.AddChild(Text("NoteLabel", "Nothing written yet. The first page comes at the end of the day.", wrap: true));
            Place();
            return;
        }
        var named = journal.Days.SelectMany((day) => day.Lines).Concat(journal.Weeks.SelectMany((week) => week.Lines)).SelectMany((line) => line.Who).ToHashSet();
        void Pill(string? id, string name)
        {
            var pill = Button("TopicPill", name, () => { person = id; Draw(); scroll.ScrollVertical = 0; }, toggle: true);
            pill.SetPressedNoSignal(person == id);
            people.AddChild(pill);
        }
        Pill(null, "Everyone");
        foreach (var one in journal.People.Where((one) => named.Contains(one.Id))) Pill(one.Id, one.Name);

        var weeks = journal.Weeks.ToDictionary((week) => week.Week);
        var last = -1;
        var shown = 0;
        foreach (var day in journal.Days)
        {
            if (day.Week != last && weeks.Remove(day.Week, out var full)) shown += Week(full);
            last = day.Week;
            var lines = day.Lines.Where(Fits).ToList();
            if (lines.Count == 0) continue;
            shown++;
            var section = Column(0);
            section.AddChild(Text("MenuHeading", day.Title + (journal.Days.Any((other) => other.Home != day.Home) && day.Home.Length > 0 ? $" · {day.Home}" : "")));
            foreach (var line in lines) section.AddChild(Line(line));
            list.AddChild(section);
        }
        // Weeks whose days have gone.
        foreach (var week in weeks.Values.OrderByDescending((week) => week.Week)) shown += Week(week);
        if (shown == 0) list.AddChild(Text("NoteLabel", "Nothing about them yet."));
        Place();
    }

    bool Fits(HudJournalLine line) => person == null || line.Who.Contains(person);

    int Week(HudJournalWeek week)
    {
        var lines = week.Lines.Where(Fits).ToList();
        if (lines.Count == 0 && person != null) return 0;
        var box = Make<PanelContainer>("Card");
        var column = Column(0);
        box.AddChild(column);
        column.AddChild(Text("CardTitle", $"Week {week.Week}"));
        if (person == null && week.Tally.Length > 0) column.AddChild(Text("NoteLabel", week.Tally, wrap: true));
        foreach (var line in lines) column.AddChild(Line(line));
        list.AddChild(box);
        return 1;
    }

    /// <summary>A line: the hour and what happened. Pressed, the camera goes to whoever it is about.</summary>
    Control Line(HudJournalLine line)
    {
        var row = Row(8);
        var time = Text("FaintLabel", line.Time);
        time.CustomMinimumSize = new Vector2(36, 0);
        time.SizeFlagsVertical = Control.SizeFlags.ShrinkBegin;
        var text = Text("BodyLabel", line.Text, wrap: true);
        text.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        if (!line.Top) text.AddThemeColorOverride("font_color", HudTheme.InkA(0.66f));
        row.AddChild(time);
        row.AddChild(text);
        if (About(line) is not { } who) return row;
        var button = Composed("CardItem", row, () =>
        {
            Toggle(false);
            hud.Post(new HudCommand.Focus(who.Id));
        }, $"See {who.Name}");
        button.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        return button;
    }

    /// <summary>Who a line leads to: the person asked for, else the first in it who is not the one being played.</summary>
    HudJournalPerson? About(HudJournalLine line)
    {
        var here = line.Who.Select((id) => journal!.People.FirstOrDefault((one) => one.Id == id)).Where((one) => one != null).ToList();
        return here.FirstOrDefault((one) => one!.Id == person) ?? here.FirstOrDefault((one) => one!.Id != hud.State?.AgentId) ?? here.FirstOrDefault();
    }

    // ---- where they go

    Vector2 frame;
    float shelf;

    void Place() => Callable.From(() => { if (frame.X > 0) Layout(frame, shelf); }).CallDeferred();

    public void Layout(Vector2 size, float shelfHeight)
    {
        (frame, shelf) = (size, shelfHeight);
        var w = Mathf.Min(Width, size.X - 32);
        var h = size.Y - shelf - 28;
        // (A short journal is a short sheet; the days scroll once they fill it.)
        var tall = Root.GetCombinedMinimumSize().Y - scroll.GetCombinedMinimumSize().Y + list.GetCombinedMinimumSize().Y;
        Root.Size = new Vector2(w, Mathf.Min(Mathf.Min(h, 640), Mathf.Max(tall, 160)));
        Root.Position = new Vector2(size.X - 16 - w, size.Y - shelf - 12 - Root.Size.Y);
        var rw = Mathf.Min(RecapWidth, size.X - 32);
        Recap.Size = new Vector2(rw, 0);
        Recap.Size = new Vector2(rw, Recap.GetCombinedMinimumSize().Y);
        Recap.Position = new Vector2(size.X - 16 - rw, size.Y - shelf - 12 - Recap.Size.Y);
    }
}

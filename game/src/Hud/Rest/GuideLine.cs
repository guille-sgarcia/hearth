using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.Hud.Glass;
using Control = Godot.Control;

namespace Hearth.Hud.Rest;

/// <summary>
/// Top left: the first day as a short list with ticks; afterwards what is going on where the player is, or the want they keep. Its heading
/// folds it (remembered); the step that comes next says how. While someone is still to be talked to it folds by itself over a person, so
/// they can be clicked (<see cref="Look"/>).
/// </summary>
public sealed partial class GuideLine : Control
{
    const float Wide = 392, In = Wide - 28;
    readonly GameHud hud;
    readonly GlassSheet sheet = new(14) { Name = "GuidePanel" };
    readonly Heading heading = new() { Name = "GuideLine" };
    readonly VBoxContainer column = Kit.Column(6), steps = Kit.Column(2);
    string stamp = "", told = "", latest = "";
    HashSet<string> known = new();
    /// <summary>Folded because someone stands under it; the player opened it all the same; how long nobody has stood there.</summary>
    bool aside, insisted;
    double clear;
    float full;

    public GuideLine(GameHud hud)
    {
        this.hud = hud;
        Name = "Guide";
        MouseFilter = MouseFilterEnum.Ignore;
        Visible = false;
        AddChild(sheet);
        sheet.AddChild(column);
        heading.Skipped += () => hud.Post(new HudCommand.EndGuide());
        column.AddChild(heading);
        steps.Name = "GuideSteps";
        column.AddChild(steps);
        heading.Pressed += () =>
        {
            insisted = Folded;
            aside = false;
            if (Menu.Prefs.Now.GuideFolded == insisted)
            {
                Menu.Prefs.Now.GuideFolded = !insisted;
                Menu.Prefs.Save();
            }
            stamp = "";
            if (hud.State != null) Paint(hud.State);
        };
        sheet.MinimumSizeChanged += Lay;
    }

    public GuideLine() : this(null!) { }

    public Control Line => heading;
    /// <summary>The parts Tab goes through.</summary>
    public Control[] Stops => steps.Visible ? [heading, .. heading.More, .. steps.FindChildren("*", recursive: true, owned: false).OfType<BaseButton>()] : [heading, .. heading.More];
    bool Folded => aside || Menu.Prefs.Now.GuideFolded;

    /// <summary>
    /// A few times a second: with "Talk to someone" still to do, the list makes way for whoever it lies over, and comes back once nobody has
    /// stood there for a while. Not while the keyboard is in it, nor after the player opened it again themselves.
    /// </summary>
    public void Look(double since)
    {
        if (!aside && !(Visible && steps.Visible)) return;
        var under = !insisted && hud.State is { Guide: { } guide } s && guide.Steps.Exists((t) => t.Step.Id == "talk" && !t.Done) && SomeoneUnder(s);
        clear = under ? 0 : clear + since;
        if (under == aside || !under && clear < 3) return;
        if (under && GetViewport().GuiGetFocusOwner() is { } at && IsAncestorOf(at)) return;
        aside = under;
        stamp = "";
        if (hud.State != null) Paint(hud.State);
    }

    static readonly float[] Heights = [0.5f, 1.0f, 1.45f];

    bool SomeoneUnder(HudState s)
    {
        if (hud.Anchor == null || hud.Project == null || !IsVisibleInTree()) return false;
        var place = GetGlobalRect();
        if (!aside) full = place.Size.Y;
        foreach (var id in s.People.Keys)
        {
            if (id == s.AgentId || hud.Anchor(id) is not { } feet) continue;
            // (The heights at which a click takes a person: PlayInput.PersonAt.)
            if (hud.Project(feet + Vector3.Up * Heights[1]) / hud.AppliedScale is not { } middle || middle.X < place.Position.X || middle.X > place.End.X) continue;
            var spots = Heights.Select((up) => hud.Project(feet + Vector3.Up * up) / hud.AppliedScale).OfType<Vector2>().Where((p) => p.Y >= 0).Select((p) => p.Y);
            if (KitRules.InTheWay(spots, place.Position.Y + heading.Size.Y + 28, place.Position.Y + full)) return true;
        }
        return false;
    }

    public void Paint(HudState s)
    {
        var want = s.Life?.Wants.FirstOrDefault((w) => w.Pinned);
        var on = s.Town.Events.FirstOrDefault((e) => e.State == "on");
        var next = s.Guide is { } guide ? $"{Folded}|{told}|{string.Join(",", guide.Steps.Select((step) => step.Done))}"
            : on != null ? $"{Folded}|{on.Id}|{on.Came}" : want != null ? $"{Folded}|{want.Label}" : "-";
        if (next == stamp) return;
        stamp = next;
        Visible = next != "-";
        if (!Visible) return;
        using var kept = Nav.Keep(this);
        HudParts.Clear(steps);
        if (s.Guide is { } first)
        {
            var at = first.Steps.FindIndex((t) => !t.Done);
            if (at < 0) at = first.Steps.Count - 1;
            var current = first.Steps[at].Step;
            heading.Skips = true;
            heading.Say("The first day", $"{first.Steps.Count((t) => t.Done)} of {first.Steps.Count}", Folded ? $"{current.Title}: {current.How}" : "Fold it away");
            // (Three at a time: the one just done, with its tick, then those that come next.)
            var ticked = first.Steps.Where((t) => t.Done).Select((t) => t.Step.Id).ToHashSet();
            if (ticked.Except(known).FirstOrDefault() is { } fresh) latest = known.Count > 0 || ticked.Count == 1 ? fresh : first.Steps.FindLast((t) => t.Done).Step.Id;
            if (ticked.Except(known).Contains(told)) told = "";
            known = ticked;
            var rows = first.Steps.Where((t) => t.Step.Id == latest && t.Done).Concat(first.Steps.Where((t) => !t.Done)).Take(3).ToList();
            var open = told.Length > 0 ? told : current.Id;
            foreach (var (step, done) in rows)
            {
                var row = new StepRow(IconOf(step.Id), step.Title, done, step.Id == current.Id && !done, step.Id == open && !done ? step.How : "") { Name = $"Step_{step.Id}", Tip = step.Id == open ? "" : step.How };
                row.Pressed += () => { told = told == step.Id ? "" : step.Id; if (hud.State != null) Paint(hud.State); };
                row.Grown += () => Callable.From(Lay).CallDeferred();
                steps.AddChild(row);
            }
        }
        else if (on != null)
        {
            heading.Skips = false;
            heading.Say(on.Title, "", on.When);
            Told("flag", on.Place, on.When);
            var go = new Pill("Go", Kit.Green, 20, 680) { Icon = "person-simple-walk", High = 44, SizeFlagsHorizontal = SizeFlags.ShrinkBegin };
            go.Pressed += () => hud.Post(new HudCommand.Walk(hud.State!.AgentId, on.X, on.Z, 0));
            steps.AddChild(go);
        }
        else
        {
            heading.Skips = false;
            heading.Say("The want you keep", "", Folded ? want!.Label : "Met, it counts for more");
            Told("star", want!.Label, "");
        }
        heading.Folded = Folded;
        steps.Visible = !Folded;
        Lay();
    }

    static string IconOf(string step) => step switch
    {
        "look" => "eye", "use" => "armchair", "talk" => "chats", "pace" => "clock", "needs" => "heart", "goal" => "star", "homes" => "house-line", "build" => "hammer", _ => "check-circle",
    };

    void Told(string icon, string title, string how)
    {
        var row = Kit.Row(16);
        row.AddChild(Kit.Icon(icon, 26, StepRow.Blue));
        var words = Kit.Column(0);
        words.AddChild(Kit.Words(title, 21, 720, most: In - 62, wrap: true));
        if (how.Length > 0) words.AddChild(Kit.Words(how, 18, 560, Kit.Soft, most: In - 62, wrap: true));
        row.AddChild(words);
        var inset = new MarginContainer { MouseFilter = MouseFilterEnum.Ignore };
        foreach (var (side, by) in new[] { ("margin_left", 10), ("margin_top", 6), ("margin_bottom", 6) }) inset.AddThemeConstantOverride(side, by);
        inset.AddChild(row);
        steps.AddChild(inset);
    }

    void Lay()
    {
        sheet.CustomMinimumSize = new Vector2(Wide, 0);
        var size = sheet.GetCombinedMinimumSize();
        if (sheet.Size != size) sheet.Size = size;
        if (Size != size) Size = size;
    }

    /// <summary>The green heading: what it is, how far along, and folding.</summary>
    sealed partial class Heading : KitButton
    {
        readonly Label title = Kit.Words("", 23, 710, Kit.White), count = Kit.Words("", 20, 680, Kit.White);
        readonly TextureRect caret = Kit.Icon("caret-down", 20, Kit.White);

        readonly SkipWord skip = new() { Name = "Skip", Tip = "Put the first day away for good", Visible = false };
        public event System.Action? Skipped;
        /// <summary>It can be put away for good: a word before the arrow, always there.</summary>
        public bool Skips { set { skip.Visible = value; Settle(); } }
        public Control[] More => skip.Visible ? [skip] : [];

        public Heading()
        {
            skip.Pressed += () => Skipped?.Invoke();
            AddChild(skip);
            Nav.Along(this, skip);
            Face.AddChild(title);
            Face.AddChild(count);
            Face.AddChild(caret);
            Kit.Lit(title, true);
            Kit.Lit(count, true);
            Kit.Lit(caret, true);
            // (Larger letters come after the words.)
            foreach (var one in new Control[] { title, count, skip }) one.MinimumSizeChanged += () => { UpdateMinimumSize(); Settle(); };
        }

        public bool Folded { set { caret.Texture = HudIcons.Get(value ? "caret-down" : "caret-up"); Settle(); } }

        public void Say(string what, string far, string tip)
        {
            (title.Text, count.Text, Tip) = (what, far, tip);
            Kit.Trim(title, 230);
            Settle();
        }

        // (With the largest letters it needs more than the card has: the card grows.)
        public override Vector2 _GetMinimumSize() => title == null ? new(In, 46) : new(Mathf.Max(In, 20 + title.GetCombinedMinimumSize().X + 14 +
            count.GetCombinedMinimumSize().X + 6 + (skip.Visible ? skip.GetCombinedMinimumSize().X : 0) + 42), 46);
        protected override Glaze? Look() => Glaze.Heading;

        protected override void Settle()
        {
            base.Settle();
            var (a, b) = (title.GetCombinedMinimumSize(), count.GetCombinedMinimumSize());
            (title.Position, title.Size) = (new Vector2(20, (Size.Y - a.Y) / 2).Round(), a);
            (caret.Position, caret.Size) = (new Vector2(Size.X - 36, (Size.Y - 20) / 2), new Vector2(20, 20));
            var word = skip.GetCombinedMinimumSize().X;
            var end = Size.X - 42;
            (skip.Position, skip.Size) = (new Vector2(end - word, 7), new Vector2(word, 32));
            if (skip.Visible) end -= word;
            (count.Position, count.Size) = (new Vector2(end - 6 - b.X, (Size.Y - b.Y) / 2).Round(), b);
        }
    }

    sealed partial class SkipWord : KitButton
    {
        static readonly StyleBoxFlat Under = Fields.Rounded(new Color(Kit.White, 0.26f), 16), Rest = Fields.Rounded(new Color(Kit.White, 0.12f), 16);
        readonly Label word = Kit.Words("Skip", 18, 660, Kit.White);

        public SkipWord()
        {
            Kit.Lit(word, true);
            Face.AddChild(word);
            word.MinimumSizeChanged += UpdateMinimumSize;
        }

        public override Vector2 _GetMinimumSize() => new(Mathf.Ceil(word?.GetCombinedMinimumSize().X ?? 0) + 18, 32);

        protected override void Settle()
        {
            base.Settle();
            var a = word.GetCombinedMinimumSize();
            (word.Position, word.Size) = (((Size - a) / 2).Round(), a);
        }

        public override void _Draw()
        {
            DrawStyleBox(IsHovered() ? Under : Rest, new Rect2(Vector2.Zero, Size));
            base._Draw();
        }
    }

    /// <summary>One step: its picture, its words, and a tick once it is done. Pressed, it says how.</summary>
    sealed partial class StepRow : KitButton
    {
        internal static readonly Color Blue = Color.FromHtml("#2c6ea8");
        static readonly StyleBoxFlat Under = Fields.Rounded(new Color(Kit.IconInk, 0.08f), 14);
        readonly TextureRect icon, end;
        readonly Label title;
        readonly Label? how;
        /// <summary>Its words became larger or smaller, and it with them.</summary>
        public event System.Action? Grown;

        public StepRow(string picture, string words, bool done, bool now, string says)
        {
            icon = Kit.Icon(picture, 26, Blue);
            end = Kit.Icon(done ? "check-circle" : "caret-right", done ? 28 : 24, done ? Kit.Plus : Kit.IconInk);
            title = Kit.Words(words, 21, now ? 740 : 600, most: In - 100);
            Face.AddChild(icon);
            Face.AddChild(end);
            Face.AddChild(title);
            if (says.Length > 0) Face.AddChild(how = Kit.Words(says, 18, 560, Kit.Soft, most: In - 100, wrap: true));
            foreach (var one in new[] { title, how }) if (one != null) one.MinimumSizeChanged += Grow;
            Grow();
        }

        // (As high as its words, at whatever size those are.)
        float Line => Mathf.Max(40, title.GetCombinedMinimumSize().Y + 8);
        void Grow()
        {
            CustomMinimumSize = new Vector2(In, how == null ? Line : Line - 4 + how.GetCombinedMinimumSize().Y + 8);
            Settle();
            Grown?.Invoke();
        }

        public StepRow() : this("check-circle", "", false, false, "") { }
        protected override Glaze? Look() => null;

        protected override void Settle()
        {
            base.Settle();
            if (title == null) return;
            var a = title.GetCombinedMinimumSize();
            (icon.Position, icon.Size) = (new Vector2(9, Line / 2 - 13), new Vector2(26, 26));
            (title.Position, title.Size) = (new Vector2(50, (Line - a.Y) / 2).Round(), a);
            var wide = end.CustomMinimumSize.X;
            (end.Position, end.Size) = (new Vector2(Mathf.Max(In, Size.X) - 10 - 14 - wide / 2, Line / 2 - wide / 2), new Vector2(wide, wide));
            if (how != null) (how.Position, how.Size) = (new Vector2(50, Line - 4), new Vector2(In - 100, how.GetCombinedMinimumSize().Y));
        }

        public override void _Draw()
        {
            if (IsHovered()) DrawStyleBox(Under, new Rect2(Vector2.Zero, Size));
            base._Draw();
        }
    }
}

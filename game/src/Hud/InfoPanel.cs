using Godot;
using Hearth.Hud.Glass;
using Control = Godot.Control;

namespace Hearth.Hud;

/// <summary>The sheets above the lower right tray. Content can grow after a font or line wrap changes.</summary>
public abstract class InfoPanel
{
    protected readonly GameHud hud;
    public GlassPanel Root { get; }
    public bool Open { get; private set; }
    Control? opener;

    protected InfoPanel(GameHud hud, string title, string name)
    {
        this.hud = hud;
        Root = new GlassPanel(title) { Name = name, Visible = false };
        Root.Closed += () => Toggle(false);
        Root.WentBack += () => Back();
        Root.Body.MinimumSizeChanged += Fit;
        Root.Top.MinimumSizeChanged += Fit;
        Root.Foot.MinimumSizeChanged += Fit;
    }

    public virtual bool Back() => false;
    protected abstract Control ButtonOnTray { get; }
    protected virtual Control? First => Root.Body;
    protected virtual void Reset() { }
    protected abstract void Fill(HudState state);

    public void Paint(HudState state)
    {
        if (Open) Fill(state);
    }

    public void Toggle(bool open)
    {
        if (Open == open) return;
        Open = open;
        // A sheet fading away can still be drawn above the new one for 120 ms. It must not eat its clicks.
        Root.MouseBehaviorRecursive = open ? Control.MouseBehaviorRecursiveEnum.Inherited : Control.MouseBehaviorRecursiveEnum.Disabled;
        Root.FocusBehaviorRecursive = open ? Control.FocusBehaviorRecursiveEnum.Inherited : Control.FocusBehaviorRecursiveEnum.Disabled;
        if (open)
        {
            opener = hud.GetViewport().GuiGetFocusOwner();
            hud.ClosePopups(Root);
            Reset();
            Root.Rewind();
            if (hud.State is { } state) Fill(state);
            if (!Open) return;
            Kit.Show(Root, true);
            Fit();
            Nav.Into(First, Root);
        }
        else
        {
            Kit.Show(Root, false);
            var canReturn = GodotObject.IsInstanceValid(opener) && opener!.GetFocusModeWithOverride() == Control.FocusModeEnum.All;
            Nav.Into(canReturn ? opener : null, ButtonOnTray);
            opener = null;
        }
    }

    // GlassPanel's rim, heading and gaps. A list can stop at the bottom of a whole card.
    protected float Chrome => 28 + 46 + 12
        + (Root.Top.Visible ? Root.Top.GetCombinedMinimumSize().Y + 12 : 0)
        + (Root.Foot.Visible ? Root.Foot.GetCombinedMinimumSize().Y + 12 : 0);
    protected virtual float Limit(float available) => available;

    internal void Fit()
    {
        if (!Open) return;
        var corner = hud.PanelCorner;
        Root.Fit(corner, Limit(hud.PanelRoom));
    }

    protected static void Say(Label label, string text)
    {
        if (label.Text != text) label.Text = text;
        if (label.Visible != (text.Length > 0)) label.Visible = text.Length > 0;
    }

    /// <summary>Likeness already asks on visibility and when a portrait is ready. Only ask again on a new look.</summary>
    protected sealed class Picture(float size)
    {
        public readonly HeadRound Head = new HeadRound(size).Plain();
        string id = "";
        HudPerson? person;

        public void Set(HudState state, string who)
        {
            state.People.TryGetValue(who, out var current);
            if (id == who && person?.Portrait == current?.Portrait) return;
            (id, person) = (who, current);
            Head.Of(who);
        }
    }

    /// <summary>Two wrapping lines, with room for a picture at the front and a mark or action after them.</summary>
    protected sealed class Heading
    {
        public readonly HBoxContainer Row = Kit.Row(12);
        readonly Label title, note = Kit.Words("", 19, 560, wrap: true);
        (string Name, string Detail) shown;

        public Heading(Control picture, bool large = false)
        {
            Row.AddChild(picture);
            var lines = Kit.Column(1);
            lines.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            lines.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            title = large ? Kit.Words("", 27, 760, wrap: true) : Kit.Words("", 21, 740, wrap: true);
            lines.AddChild(title);
            lines.AddChild(note);
            Row.AddChild(lines);
        }

        public void Set(string name, string detail)
        {
            if (shown == (name, detail)) return;
            shown = (name, detail);
            Say(title, name);
            Say(note, detail);
        }
    }
}

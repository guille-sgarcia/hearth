using System;
using System.Collections.Generic;
using Godot;

namespace Hearth.Hud;

/// <summary>
/// The HUD's pop-ups (hud.ts <c>popups</c>): Escape unwinds the most recent visible layer.
/// </summary>
public sealed class HudPopups
{
    readonly List<(Control Root, Action<bool> Toggle)> popups = new();

    readonly List<Control> order = new();
    public void Track(Control root)
    {
        root.VisibilityChanged += () =>
        {
            // (Only one that was seen: a part made hidden, or hidden with the whole HUD behind a menu, has not just gone.)
            if (order.Remove(root) && !root.Visible) gone = Godot.Time.GetTicksMsec();
            if (root.IsVisibleInTree()) order.Add(root);
        };
        root.TreeExiting += () => order.Remove(root);
    }

    /// <summary>The topmost: the one opened last. (One on its way out is gone already: Escape goes to what is under it.)</summary>
    public Control? Latest => order.FindLast(Glass.Kit.Shown);

    /// <summary>How long after a panel has gone Escape is still taken for that panel (milliseconds).</summary>
    const ulong Late = 250;
    ulong gone;

    /// <summary>
    /// A panel is on its way out or has gone this moment: by itself (whom the ring was over walked off), or by the press before. An Escape
    /// that comes now was meant for it, and must not go on to what is behind: with nothing open that is the pause menu.
    /// </summary>
    public bool JustShut => gone != 0 && Godot.Time.GetTicksMsec() - gone < Late || popups.Exists((p) => p.Root.IsVisibleInTree() && !Glass.Kit.Shown(p.Root));

    public void Register(Control root, Action<bool> toggle)
    {
        popups.Add((root, toggle));
        Track(root);
    }

    /// <summary>Closes this one.</summary>
    public void Close(Control root) { foreach (var (r, toggle) in popups) if (r == root) toggle(false); }

    public void CloseAll(Control? except = null)
    {
        foreach (var (root, toggle) in popups)
        {
            if (root != except && root.Visible) toggle(false);
        }
    }

    /// <summary>The pop-ups on show.</summary>
    public IEnumerable<Control> Open()
    {
        foreach (var (root, _) in popups) if (root.Visible) yield return root;
    }

    /// <summary>The pop-up this belongs to, or null.</summary>
    public Control? Of(Control part)
    {
        foreach (var (root, _) in popups) if (root == part || root.IsAncestorOf(part)) return root;
        return null;
    }

    public bool AnyOpen()
    {
        foreach (var (root, _) in popups)
        {
            if (Glass.Kit.Shown(root) && root.IsVisibleInTree()) return true;
        }
        return false;
    }
}

/// <summary>Small building blocks and motion shared by the HUD's parts.</summary>
public static class HudParts
{
    public const float Quick = 0.14f;
    /// <summary>True while the player moves through the HUD with the keyboard: focus rings show only then.</summary>
    public static bool KeyboardNav { get => Glass.Nav.On; set => Glass.Nav.On = value; }
    public const float Ease = 0.22f;

    public static T Make<T>(string? variation = null, string? name = null) where T : Control, new()
    {
        var control = new T();
        if (variation != null) control.ThemeTypeVariation = variation;
        if (name != null) control.Name = name;
        return control;
    }

    public static Label Text(string variation, string text = "", bool wrap = false)
    {
        var label = Make<Label>(variation);
        label.Text = text;
        label.MouseFilter = Control.MouseFilterEnum.Ignore;
        if (wrap) label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        return label;
    }

    /// <summary>A themed button with press and hover feedback.</summary>
    public static Button Button(string variation, string text, Action? pressed = null, string? tip = null, bool toggle = false)
    {
        var button = Make<Button>(variation);
        button.Text = text;
        button.ToggleMode = toggle;
        button.FocusMode = Control.FocusModeEnum.All;
        button.MouseDefaultCursorShape = Control.CursorShape.PointingHand;
        if (tip != null) button.TooltipText = tip;
        if (pressed != null) button.Pressed += pressed;
        Juice(button);
        return button;
    }

    /// <summary>A small button that is only an icon.</summary>
    public static Button IconButton(string variation, string icon, Action? pressed, string tip)
    {
        var button = Button(variation, "", pressed, tip).With(icon);
        button.IconAlignment = HorizontalAlignment.Center;
        button.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        return button;
    }

    /// <summary>A panel's head: its picture, its name and the button that closes it.</summary>
    public static HBoxContainer Header(string icon, Label title, Action close)
    {
        var row = Row(10);
        row.AddChild(HudIcons.Tile(icon, 20, HudTheme.Green));
        title.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        title.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        row.AddChild(title);
        row.AddChild(IconButton("CloseButton", "x", close, "Close (Esc)"));
        return row;
    }

    /// <summary>A soft squeeze on press and a lift on hover, eased.</summary>
    public static void Juice(BaseButton button)
    {
        void Center() => button.PivotOffset = button.Size / 2;
        button.Resized += Center;
        Tween? tween = null;
        void To(float scale, float time)
        {
            if (Menu.Prefs.Now.ReducedMotion) scale = 1;
            if (!button.IsInsideTree()) return;
            tween?.Kill();
            tween = button.CreateTween();
            tween.TweenProperty(button, "scale", new Vector2(scale, scale), time).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        }
        button.MouseEntered += () => { if (!button.Disabled) To(1.03f, Quick); };
        button.MouseExited += () => To(1f, Quick);
        button.ButtonDown += () => To(0.95f, 0.06f);
        button.ButtonUp += () =>
        {
            To(button.IsHovered() ? 1.03f : 1f, Quick);
            if (!KeyboardNav) button.ReleaseFocus();
        };
    }

    /// <summary>Do this at the end of the frame, if what it is done to is still there by then: a menu may be closed or painted again in between.</summary>
    public static void Later(GodotObject to, Action what) => Callable.From(() => { if (GodotObject.IsInstanceValid(to) && !(to is Node node && node.IsQueuedForDeletion())) what(); }).CallDeferred();

    /// <summary>A button whose face is another control (two lines, a glyph): sized from it.</summary>
    public static Button Composed(string variation, Control face, Action? pressed = null, string? tip = null)
    {
        var button = Button(variation, "", pressed, tip);
        var margin = new MarginContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        margin.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        margin.AddChild(face);
        button.AddChild(margin);
        void Fit()
        {
            var box = button.GetThemeStylebox("normal");
            margin.AddThemeConstantOverride("margin_left", (int)box.ContentMarginLeft);
            margin.AddThemeConstantOverride("margin_right", (int)box.ContentMarginRight);
            margin.AddThemeConstantOverride("margin_top", (int)box.ContentMarginTop);
            margin.AddThemeConstantOverride("margin_bottom", (int)box.ContentMarginBottom);
            button.CustomMinimumSize = margin.GetCombinedMinimumSize();
        }
        margin.MinimumSizeChanged += Fit;
        button.ThemeChanged += Fit;
        button.TreeEntered += () => Later(margin, Fit);
        return button;
    }

    /// <summary>Fade and lift a pop-up in, or out (then hide it).</summary>
    public static void Show(Control control, bool open, Vector2? from = null)
    {
        var tween = control.HasMeta("hud_tween") ? control.GetMeta("hud_tween").As<Tween>() : null;
        tween?.Kill();
        control.SetMeta("hud_leaving", !open);
        if (!control.IsInsideTree() || Menu.Prefs.Now.ReducedMotion)
        {
            control.Visible = open;
            control.Scale = Vector2.One;
            control.Modulate = new Color(1, 1, 1, open ? 1 : 0);
            return;
        }
        if (open && !control.Visible)
        {
            control.Visible = true;
            control.Modulate = new Color(1, 1, 1, 0);
            control.Scale = new Vector2(0.97f, 0.97f);
        }
        if (!open && !control.Visible) return;
        control.PivotOffset = from ?? control.Size / 2;
        tween = control.CreateTween().SetParallel();
        tween.TweenProperty(control, "modulate:a", open ? 1f : 0f, open ? Ease : Quick).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        tween.TweenProperty(control, "scale", open ? Vector2.One : new Vector2(0.97f, 0.97f), open ? Ease : Quick).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        if (!open) tween.Chain().TweenCallback(Callable.From(() => control.Visible = false));
        control.SetMeta("hud_tween", tween);
    }

    /// <summary>Remove and free every child.</summary>
    public static void Clear(Node node)
    {
        foreach (var child in node.GetChildren())
        {
            node.RemoveChild(child);
            child.QueueFree();
        }
    }

    public static HBoxContainer Row(int gap)
    {
        var row = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", gap);
        return row;
    }

    public static VBoxContainer Column(int gap)
    {
        var column = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        column.AddThemeConstantOverride("separation", gap);
        return column;
    }

    /// <summary>The first focusable button inside, for keyboard users opening a pop-up.</summary>
    public static Control? FirstFocus(Node root)
    {
        foreach (var child in root.GetChildren())
        {
            if (child is BaseButton { Visible: true, Disabled: false } b && b.FocusMode != Control.FocusModeEnum.None) return b;
            if (child is Control { Visible: false }) continue;
            if (FirstFocus(child) is { } found) return found;
        }
        return null;
    }
}

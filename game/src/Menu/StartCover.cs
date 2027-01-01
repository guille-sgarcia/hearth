using System;
using Godot;
using Hearth.Hud.Glass;

namespace Hearth.Menu;

/// <summary>
/// A cover over the first moments of a day that opens without the title screen, until <see cref="Readiness"/> says it can be seen.
/// (From the title screen the menu stays up instead: see <c>GameMenus.Hooks.Shown</c>.)
/// </summary>
public sealed partial class StartCover : CanvasLayer
{
    /// <summary>None: it is only looked at (<see cref="Picture"/>).</summary>
    readonly Readiness? ready;
    readonly Bar bar = new() { CustomMinimumSize = new Vector2(320, 17) };
    public event Action? Lifted;
    readonly ulong since = Godot.Time.GetTicksMsec();
    Control cover = null!;
    Label? status;
    bool lifting;
    public bool Lifting => lifting;

    public StartCover() { }
    public StartCover(Readiness ready)
    {
        this.ready = ready;
        Name = "StartCover";
        Layer = 90;
        ProcessMode = ProcessModeEnum.Always;
    }

    public override void _Ready()
    {
        AddChild(cover = Picture(ready == null ? null : bar, out status));
        GetWindow().SizeChanged += Lay;
        Lay();
    }

    public override void _ExitTree() => GetWindow().SizeChanged -= Lay;

    /// <summary>The name on its sheet. The engine's own first picture (<c>ui/boot/hearth.png</c>) is a still of it: <c>KitGallery.tscn -- --boot=PATH</c>.</summary>
    internal static Control Picture(Bar? bar = null) => Picture(bar, out _);

    static Control Picture(Bar? bar, out Label status)
    {
        var all = LoadingLook.Ground(out var column);
        column.AddChild(LoadingLook.Name());
        column.AddChild(status = LoadingLook.Line("A life on Cinder Lane", 22, 600, Kit.Soft));
        if (bar != null) column.AddChild(bar);
        return all;
    }

    public override void _Notification(int what)
    {
        if (what == NotificationWMCloseRequest && !lifting && status != null)
            status.Text = "The game closes as soon as this is done…";
    }

    /// <summary>As large in the window as the HUD is.</summary>
    void Lay()
    {
        var window = GetViewport().GetVisibleRect().Size;
        var scale = Kit.ScaleFor(window);
        Kit.Sharpen(scale);
        Scale = new Vector2(scale, scale);
        cover.SetAnchorsPreset(Control.LayoutPreset.TopLeft);
        cover.Size = window / scale;
    }

    /// <summary>Nothing under it is to be pressed unseen.</summary>
    public override void _Input(InputEvent e)
    {
        if (!lifting) GetViewport().SetInputAsHandled();
    }

    public override void _Process(double delta)
    {
        if (lifting || ready == null) return;
        var open = ready.Done();
        bar.Share = ready.Share;
        if (!open) return;
        lifting = true;
        Lifted?.Invoke();
        GD.Print($"Start: the cover was up {(Godot.Time.GetTicksMsec() - since) / 1000.0:0.0} s");
        var motion = CreateTween();
        motion.TweenProperty(cover, "modulate:a", 0f, Kit.Still ? 0.1 : 0.3);
        motion.TweenCallback(Callable.From(QueueFree));
    }
}

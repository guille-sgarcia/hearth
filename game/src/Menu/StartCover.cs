using System;
using Godot;
using Hearth.Hud.Glass;

namespace Hearth.Menu;

/// <summary>
/// A cover over the first moments of a day that opens without the title screen: until the played person stands in the lane and
/// their picture is made. It lifts by itself, after <see cref="Most"/> seconds whatever happens. (From the title screen the menu
/// stays up instead: see <c>GameMenus.Hooks.Shown</c>.)
/// </summary>
public sealed partial class StartCover : CanvasLayer
{
    /// <summary>The longest anything waits for a face, in seconds.</summary>
    public const double Most = 20;

    readonly Func<bool> ready = null!;
    readonly ulong since = Godot.Time.GetTicksMsec();
    Control cover = null!;
    bool lifting;
    ulong opened;
    int frames;
    public bool Lifting => lifting;

    public StartCover() { }
    public StartCover(Func<bool> ready)
    {
        this.ready = ready;
        Name = "StartCover";
        Layer = 90;
        ProcessMode = ProcessModeEnum.Always;
    }

    public override void _Ready()
    {
        AddChild(cover = Picture());
        GetWindow().SizeChanged += Lay;
        Lay();
    }

    public override void _ExitTree() => GetWindow().SizeChanged -= Lay;

    /// <summary>The name on its sheet. The engine's own first picture (<c>ui/boot/hearth.png</c>) is a still of it: <c>KitGallery.tscn -- --boot=PATH</c>.</summary>
    internal static Control Picture()
    {
        var all = LoadingLook.Ground(out var column);
        column.AddChild(LoadingLook.Name());
        column.AddChild(LoadingLook.Line("A life on Cinder Lane", 22, 600, Kit.Soft));
        return all;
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

    public override void _Process(double delta)
    {
        if (lifting) return;
        var now = Godot.Time.GetTicksMsec();
        // (Putting the lane together is one long frame, behind this: who is to come has a few seconds after it, however long that took.)
        if (frames++ == 1) opened = now;
        if (!ready() && (now - since < Most * 1000 || frames < 3 || now - opened < 5000)) return;
        lifting = true;
        GD.Print($"Start: the cover was up {(Godot.Time.GetTicksMsec() - since) / 1000.0:0.0} s");
        var motion = CreateTween();
        motion.TweenProperty(cover, "modulate:a", 0f, Kit.Still ? 0.1 : 0.3);
        motion.TweenCallback(Callable.From(QueueFree));
    }
}

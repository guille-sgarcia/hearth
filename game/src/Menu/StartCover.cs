using System;
using Godot;
using Hearth.Hud.Cloth;

namespace Hearth.Menu;

/// <summary>
/// A cloth over the first moments of a day that opens without the title screen: until the played person stands in the lane and
/// their picture is made. It lifts by itself, after <see cref="Most"/> seconds whatever happens. (From the title screen the menu
/// stays up instead: see <c>GameMenus.Hooks.Shown</c>.)
/// </summary>
public sealed partial class StartCover : CanvasLayer
{
    /// <summary>The longest anything waits for a face, in seconds.</summary>
    public const double Most = 20;

    readonly Func<bool> ready = null!;
    readonly ulong since = Godot.Time.GetTicksMsec();
    Control cloth = null!;
    bool lifting;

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
        cloth = new ColorRect { Color = Kit.Under with { A = 1 }, MouseFilter = Control.MouseFilterEnum.Stop, Theme = Kit.Theme() };
        cloth.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(cloth);
        var middle = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        middle.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        middle.AddChild(new WovenLabel("Hearth", Kit.Undyed, 24, 750) { Note = "A life on Cinder Lane" }.Plain());
        cloth.AddChild(middle);
    }

    public override void _Process(double delta)
    {
        if (lifting || !ready() && Godot.Time.GetTicksMsec() - since < Most * 1000) return;
        lifting = true;
        GD.Print($"Start: the cover was up {(Godot.Time.GetTicksMsec() - since) / 1000.0:0.0} s");
        var motion = CreateTween();
        motion.TweenProperty(cloth, "modulate:a", 0f, Kit.Still ? 0.1 : 0.3);
        motion.TweenCallback(Callable.From(QueueFree));
    }
}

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
    Control cloth = null!;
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
        cloth = new ColorRect { Color = Color.FromHtml("#dcebf8"), MouseFilter = Control.MouseFilterEnum.Stop, Theme = Kit.Theme() };
        cloth.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(cloth);
        var middle = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        middle.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        middle.AddChild(new Pill("Hearth", Kit.Clear, 24, 750) { Note = "A life on Cinder Lane" }.Plain());
        cloth.AddChild(middle);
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
        motion.TweenProperty(cloth, "modulate:a", 0f, Kit.Still ? 0.1 : 0.3);
        motion.TweenCallback(Callable.From(QueueFree));
    }
}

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
    readonly Readiness ready = null!;
    readonly Bar bar = new() { CustomMinimumSize = new Vector2(320, 17) };
    public event Action? Lifted;
    readonly ulong since = Godot.Time.GetTicksMsec();
    Control cloth = null!;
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
        cloth = new ColorRect { Color = Color.FromHtml("#dcebf8"), MouseFilter = Control.MouseFilterEnum.Stop, Theme = Kit.Theme() };
        cloth.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(cloth);
        var middle = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        middle.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        var column = Kit.Column(18);
        column.AddChild(new Pill("Hearth", Kit.Clear, 24, 750) { Note = "A life on Cinder Lane" }.Plain());
        column.AddChild(bar);
        middle.AddChild(column);
        cloth.AddChild(middle);
    }

    /// <summary>Nothing under it is to be pressed unseen.</summary>
    public override void _Input(InputEvent e)
    {
        if (!lifting) GetViewport().SetInputAsHandled();
    }

    public override void _Process(double delta)
    {
        if (lifting) return;
        var open = ready.Done();
        bar.Share = ready.Share;
        if (!open) return;
        lifting = true;
        Lifted?.Invoke();
        GD.Print($"Start: the cover was up {(Godot.Time.GetTicksMsec() - since) / 1000.0:0.0} s");
        var motion = CreateTween();
        motion.TweenProperty(cloth, "modulate:a", 0f, Kit.Still ? 0.1 : 0.3);
        motion.TweenCallback(Callable.From(QueueFree));
    }
}

using System;
using System.Collections.Generic;
using Godot;
using Hearth.Core.Creator;
using Hearth.Core.Sim.Look;

namespace Hearth.Creator;

/// <summary>
/// mode.ts's host: a canvas layer over everything, scaled like the HUD (max(1, height / 900), and down
/// below 1 when the window is narrower than the shell's top bar, rail, stage and drawer need), that
/// holds one <see cref="CreatorShell"/> for a household's members. Done hands the session's
/// committed members to <c>commit</c> (false keeps the creator open); Cancel just closes.
/// </summary>
public partial class CreatorLayer : CanvasLayer
{
    public const int LayerIndex = 20;
    public CreatorShell Shell { get; private set; } = null!;
    public CreatorSession Session { get; private set; } = null!;
    /// <summary>The scale the shell is drawn at now.</summary>
    public float ShellScale { get; private set; } = 1;
    Func<List<Member>, bool> commit = (_) => true;
    /// <summary>Fired once, after Done succeeded (true) or Cancel (false), as the layer frees itself.</summary>
    public event Action<bool>? Closed;
    bool closed;

    public static CreatorLayer Open(Node parent, IReadOnlyList<Member> members, int focus, Func<List<Member>, bool> commit,
        ILibraryStore? store = null, Catalogue? cat = null, CreatorPresets? presets = null, bool dev = false,
        IReadOnlyList<Hearth.Core.Sim.StoryPerson>? neighbours = null)
    {
        var layer = new CreatorLayer { Name = "CreatorLayer", Layer = LayerIndex };
        layer.commit = commit;
        layer.Session = new CreatorSession(members, focus, null, cat);
        layer.Shell = new CreatorShell(layer.Session, layer.Exit, store ?? new FileLibraryStore(), cat, presets, dev);
        layer.Shell.Neighbours = neighbours;
        layer.AddChild(layer.Shell);
        parent.AddChild(layer);
        return layer;
    }

    bool Exit(bool done)
    {
        if (closed) return true;
        if (done)
        {
            bool ok;
            try
            {
                ok = commit(Session.Commit());
            }
            catch (Exception e)
            {
                GD.PushError($"creator: Done failed: {e.Message}");
                ok = false;
            }
            if (!ok) return false;
        }
        closed = true;
        Closed?.Invoke(done);
        QueueFree();
        return true;
    }

    public override void _Ready()
    {
        GetViewport().SizeChanged += Fit;
        Shell.MinimumSizeChanged += Fit;
        Fit();
    }

    public override void _ExitTree()
    {
        if (GetViewport() is { } vp) vp.SizeChanged -= Fit;
    }

    /// <summary>The logical width the shell needs for its top bar and drawer side by side.</summary>
    const float DesignWidth = 1600f;

    void Fit()
    {
        var size = GetViewport().GetVisibleRect().Size;
        float scale = Math.Max(1f, size.Y / 900f);
        // Never wider than the window: at 1280 px the top bar's Cancel and Done and the drawer ran off the
        // right edge. The shell's own minimum size does not see that (its bars are laid out by hand), so
        // it also keeps to the width it was laid out for.
        var need = Shell.GetCombinedMinimumSize();
        need.X = Math.Max(need.X, DesignWidth);
        if (need.X * scale > size.X) scale = Math.Max(0.6f, size.X / need.X);
        if (need.Y > 0 && need.Y * scale > size.Y) scale = Math.Max(0.6f, Math.Min(scale, size.Y / need.Y));
        ShellScale = scale;
        Transform = Transform2D.Identity.Scaled(new Vector2(scale, scale));
        Shell.SetAnchorsPreset(Control.LayoutPreset.TopLeft);
        Shell.Position = Vector2.Zero;
        Shell.Size = size / scale;
    }
}

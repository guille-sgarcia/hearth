using System;

namespace Hearth.People;

/// <summary>Render-only settings. --looks=original keeps the sculpt but disables
/// the play-distance treatment for direct comparisons on the same build.</summary>
public static class PlayLook
{
    static readonly string[] Args = typeof(PlayLook).Assembly.GetName().Name == "Hearth" ? Godot.OS.GetCmdlineUserArgs() : [];
    public static bool On => Sculpt.On && !Original;
    static readonly bool Original = Array.IndexOf(Args, "--looks=original") >= 0;
    static readonly float Trial = Array.IndexOf(Args, "--head=112") >= 0 ? 1.12f :
        Array.IndexOf(Args, "--head=100") >= 0 ? 1 : 1.06f;
    public static float Head => On ? Trial : 1;
}

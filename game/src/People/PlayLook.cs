using System;

namespace Hearth.People;

/// <summary>The wardrobe and groom work on either head. --looks=original
/// disables the play-distance treatment without changing the selected head.</summary>
public static class PlayLook
{
    static readonly string[] Args = typeof(PlayLook).Assembly.GetName().Name == "Hearth" ? Godot.OS.GetCmdlineUserArgs() : [];
    public static bool On { get; } = Array.IndexOf(Args, "--looks=original") < 0;
    static readonly float Trial = Array.IndexOf(Args, "--head=112") >= 0 ? 1.12f :
        Array.IndexOf(Args, "--head=100") >= 0 ? 1 : 1.06f;
    public static float Head => On && Sculpt.On ? Trial : 1;
}

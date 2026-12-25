using System;
using System.Collections.Generic;

namespace Hearth.Anim;

/// <summary>
/// How a thing in hand (<c>AgentSnapshot.Held</c>) is drawn: an existing prop GLB from
/// <c>public/models</c> (copied to <c>models/</c>), or one part of it, on a hand bone. Offsets are in the
/// hand bone's frame, which at rest is the body's (x to the figure's left, y up, z forward), metres;
/// angles in degrees. An item with no fitting prop is not drawn.
/// Godot-free, so the table is tested.
/// </summary>
public static class HeldProps
{
    public sealed record Prop(
        string Item,
        /// <summary>The GLB under models/ (and public/models/).</summary>
        string Model,
        /// <summary>The one node of the GLB to show (its name as Godot imports it), or null for all of it.</summary>
        string? Node,
        /// <summary>1 the left hand, -1 the right.</summary>
        int Hand,
        float Scale,
        float X, float Y, float Z,
        float Pitch, float Yaw, float Roll,
        /// <summary>
        /// The forearm comes up to carry it in front (a plate, an open book) when standing or walking, and
        /// it turns with the hand. Otherwise it hangs from the hand, kept upright.
        /// </summary>
        bool Carried,
        /// <summary>
        /// A carried prop that stays level in the world whatever the wrist does (a plate): it is set flat,
        /// turned with the body, after each pose. Its pitch, yaw and roll are then ignored.
        /// </summary>
        bool Level = false,
        /// <summary>How far up the prop the hand holds it (an umbrella's grip above the handle's foot), metres.</summary>
        float Grip = 0f,
        /// <summary>Held in both arms against the body (a baby).</summary>
        bool Both = false);

    static readonly Dictionary<string, Prop> Table = new()
    {
        // An open book from the study props, read held in the left hand, its pages to the face.
        ["book"] = new("book", "props/study/open-book.glb", null, 1, 0.9f, -0.04f, -0.07f, 0.0f, 0, 0, 90, true),
        // The plate alone out of the dining place setting, on the left palm and kept flat (the palm turns
        // in as the forearm comes up, which stood a hand-fixed plate on its rim like a disc).
        ["plate"] = new("plate", "props/dining/place-setting.glb", "place-setting_plate", 1, 1f, -0.025f, -0.08f, 0.0f, 0, 0, 0, true, Level: true),
        // A paper bag (art/sculta/grocery-bag.sculta) hanging upright from the right hand by its cord handles, which
        // meet 0.435 m over its foot (a hanging prop's offset is in an upright frame under the hand, metres).
        ["groceries"] = new("groceries", "props/outdoor/grocery-bag.glb", null, -1, 1f, -0.03f, -0.515f, 0.0f, 0, 90, 0, false),
        // An open umbrella (art/sculta/umbrella.sculta), its shaft upright over the left hand.
        ["umbrella"] = new("umbrella", "props/outdoor/umbrella.glb", null, 1, 1f, -0.03f, -0.075f, 0.0f, 0, 0, 0, true, Level: true, Grip: 0.14f),
        // A baby in a wrap (art/sculta/baby.sculta), lying across both forearms with the head in the left elbow.
        ["baby"] = new("baby", "props/bedroom/baby.glb", null, 1, 1f, 0f, 0f, 0f, 0, 180, -9, true, Level: true, Grip: -0.015f, Both: true),
    };

    /// <summary>The umbrella's cloth in the GLB, the one surface that takes a person's colour.</summary>
    public const string UmbrellaCloth = "umbrella_cloth";

    /// <summary>Umbrella cloths (sRGB hex): brick, bottle green, navy, mustard, plum, slate and oatmeal, all dull enough for a wet street.</summary>
    public static readonly IReadOnlyList<string> UmbrellaColours = new[] { "#a8483c", "#2f5a48", "#2c3f63", "#c2922f", "#6d3b5c", "#56646e", "#c9b89a" };

    /// <summary>This person's umbrella: always the same one for the same id.</summary>
    public static string UmbrellaColour(string? personId)
    {
        // (FNV-1a: string.GetHashCode differs from run to run. The number is one that gives the street's nine all seven colours.)
        var h = 2166136261u;
        foreach (var ch in "umbrella 21 " + personId) h = unchecked((h ^ ch) * 16777619u);
        h ^= h >> 15;
        return UmbrellaColours[(int)(h % (uint)UmbrellaColours.Count)];
    }

    /// <summary>Items the sim names that have no prop yet, so are not drawn.</summary>
    public static readonly IReadOnlyList<string> Undrawn = Array.Empty<string>();

    /// <summary>The prop for an item, or null when there is none (the item is not drawn).</summary>
    public static Prop? For(string? item) => item != null && Table.TryGetValue(item, out var prop) ? prop : null;

    public static IEnumerable<Prop> All => Table.Values;
}

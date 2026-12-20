using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using Hearth.Core.Js;
using Hearth.Core.Sim;
using Hearth.Core.Sim.Look;

namespace Hearth.Core.Creator;

/// <summary>
/// Picture tiles for the creator's hair, makeup and accessory choices: which slots get a picture of
/// the person wearing the choice (rather than a drawn glyph), how it is framed, the look to picture
/// (the current member with that tile chosen, exactly as choosing it would make them) and a key to
/// keep the picture by. The Godot side renders and caches the pictures.
/// </summary>
public static class TilePictures
{
    /// <summary>Bumped when pictures are drawn differently, so old cached ones are not used.</summary>
    public const int VERSION = 3;

    /// <summary>
    /// Slots whose choices the figure draws, by framing: "hair" (the head and shoulders, turned),
    /// "face" (the face, front on), "eyes" (closer, on the eyes) and "neck" (the chin to the collarbones). Slots the figure
    /// does not draw yet (beards, face paint, hats, piercings) keep their glyphs: a picture would show
    /// nothing. Earrings keep theirs too: the figure draws every earring as one small hoop or stud, too
    /// small to tell apart in a tile.
    /// </summary>
    static readonly Dictionary<string, string> FRAMING = new()
    {
        ["hair"] = "hair",
        ["brows"] = "eyes", ["liner"] = "eyes", ["shadow"] = "eyes",
        ["blush"] = "face", ["contour"] = "face", ["lips"] = "face", ["freckles"] = "face", ["glasses"] = "face",
        ["neck"] = "neck",
    };

    public static bool Pictured(string slot) => FRAMING.ContainsKey(slot);

    /// <summary>The framing of a slot's pictures, or null when it has none.</summary>
    public static string? Framing(string slot) => FRAMING.GetValueOrDefault(slot);

    public static IEnumerable<string> Slots => FRAMING.Keys;

    /// <summary>
    /// The member's render look with a tile chosen: the tile's action's edits applied to the member's
    /// look, projected for what they wear. Null when the action edits nothing (a tile already on).
    /// </summary>
    public static Appearance? LookWith(LookV2 look, Wearing wearing, Catalogue? cat, VmAction choose)
    {
        var edited = look;
        bool any = false;
        foreach (var op in choose.Ops ?? Array.Empty<Op>())
        {
            if (op is not Op.Edit edit) continue;
            edited = CreatorDraft.Edit(edited, edit.Value, cat);
            any = true;
        }
        return any ? CreatorDraft.Project(edited, wearing, cat) : null;
    }

    /// <summary>A file-safe key for a picture of this render look in this framing.</summary>
    public static string Key(Appearance render, string framing)
    {
        var text = $"{VERSION}|{framing}|{JsJson.Stringify(render)}";
        var hash = SHA1.HashData(Encoding.UTF8.GetBytes(text));
        return framing + "-" + Convert.ToHexString(hash, 0, 10).ToLowerInvariant();
    }
}

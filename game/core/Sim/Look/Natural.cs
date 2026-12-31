using System;
using System.Collections.Generic;
using System.Linq;

namespace Hearth.Core.Sim.Look;

/// <summary>
/// What the dice leave to nature. <see cref="LookRandom"/> draws hair, brows and freckles as a wardrobe's choices, each swatch as likely as
/// the next; most people wear what they were born with. So whoever is made up by the game, or shuffled by the player, gets hair of a
/// colour that goes with their skin (one in fifty keeps a dyed one), brows and a beard that go with the hair, and freckles only where the
/// skin has them. Read out of a name alone: no number is drawn from the world's.
/// </summary>
public static class Natural
{
    // The shares of each hair colour, for fair, middling and deep skin; dark first.
    static readonly (string Hex, double Fair, double Middling, double Deep)[] HAIR =
    {
        ("#17120f", 6, 30, 62), ("#241a14", 9, 26, 26), ("#3a2619", 18, 22, 9), ("#5a3a22", 20, 11, 2), ("#6b4428", 14, 6, 1), ("#8a5a2e", 11, 3, 0),
        ("#a8743c", 7, 1, 0), ("#c98a4a", 3, 0.5, 0), ("#b5522a", 4, 0.5, 0), ("#d9a860", 5, 0, 0), ("#e8c98a", 3, 0, 0),
    };

    static readonly string[] TELLING = { "noseSize", "noseWidth", "noseHeight", "noseProjection", "bridgeWidth", "bridgeProfile", "tipLift", "tipWidth", "nostrilFlare", "jaw", "jawAngle", "jawLine", "chin", "chinWidth", "chinLength", "eyeSpacing" };

    static double Hash(string s)
    {
        uint h = 2166136261;
        foreach (var c in s) h = unchecked((h ^ c) * 16777619);
        h ^= h >> 15; h = unchecked(h * 0x2c1b3c6d); h ^= h >> 12; h = unchecked(h * 0x297a2d39); h ^= h >> 15;
        return h / 4294967296.0;
    }

    /// <summary>How light a skin is, 0 to 1, as it looks.</summary>
    static double Light(string hex)
    {
        if (hex.Length != 7) return 0.6;
        double At(int i) => Convert.ToInt32(hex.Substring(i, 2), 16) / 255.0;
        return 0.3 * At(1) + 0.59 * At(3) + 0.11 * At(5);
    }

    /// <summary>A hair colour somebody with this skin may be born with.</summary>
    public static string Hair(string skin, string seed)
    {
        var light = Light(skin);
        double Share((string Hex, double Fair, double Middling, double Deep) c) => light > 0.74 ? c.Fair : light > 0.52 ? c.Middling : c.Deep;
        var at = Hash(seed + ":hair") * HAIR.Sum(Share);
        foreach (var c in HAIR) if ((at -= Share(c)) < 0) return c.Hex;
        return HAIR[0].Hex;
    }

    /// <summary>
    /// Set what nature does on somebody just made (<paramref name="parts"/>: only those of a shuffle; null: all). A child of the town's own
    /// people keeps the hair they were born with. Their looks are their own afterwards: nothing here is asked again.
    /// </summary>
    public static LookV2 Settle(LookV2 look, string seed, IReadOnlySet<string>? parts = null, bool born = false)
    {
        bool Has(string part) => parts == null || parts.Contains(part);
        var was = look.Person;
        var person = (PersonLook)was.ShallowCopy();
        if (Has("hair") && !born)
        {
            var dyed = !LookData.NATURAL_HAIR.Contains(was.HairColor.Base);
            if (!dyed || Hash(seed + ":dyed") > 0.15) person.HairColor = new HairColor { Base = Hair(was.Skin.Tone, seed) };
        }
        if (Has("face"))
        {
            // (What tells one face from another is spread wider than the dice do it: they keep near the middle.)
            var shape = was.Shape.Clone((v) => v);
            foreach (var key in TELLING) if (shape.Keys.Contains(key)) shape[key] = Math.Round(Math.Clamp(0.5 + (shape[key] - 0.5) * 1.7, 0.06, 0.94), 3);
            person.Shape = shape;
        }
        if (Has("brows"))
            person.Brows = new FollowPick { Id = was.Brows.Id is "" or "brow.bare" ? "brow.natural" : was.Brows.Id, V = was.Brows.V, Follow = true };
        // (Sideburns by themselves are for whoever wants them, not for the dice.)
        if (Has("facialHair") && was.FacialHair?.Id == "beard.sideburns") person.FacialHair = null;
        if (Has("details") && was.Details.Get("freckles") is { } spots)
        {
            var details = was.Details.Clone((v) => v);
            var red = person.HairColor.Base is "#b5522a" or "#c98a4a";
            if (Light(was.Skin.Tone) < 0.7 || Hash(seed + ":freckles") > (red ? 0.9 : 0.35)) details.Remove("freckles");
            else details["freckles"] = new Layer { Id = spots.Id, C = spots.C, V = spots.V, Amount = Math.Round(spots.Amount * 0.7, 3) };
            person.Details = details;
        }
        var made = (LookV2)look.ShallowCopy();
        made.Person = person;
        return made;
    }
}

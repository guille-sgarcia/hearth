using System.Collections.Generic;

namespace Hearth.Anim;

/// <summary>The faces that go with what people do, by the names the table in the core gives them: laid over the mood's own.</summary>
public static class ActFaces
{
    static readonly Dictionary<string, Expression> ALL = new()
    {
        ["focus"] = new(BrowDown: 0.38f, Pucker: 0.14f, Lids: 0.14f, Saccades: 0.6f),
        ["savour"] = new(Smile: 0.5f, BrowUp: 0.35f, Pucker: 0.12f, Lids: 0.55f, Saccades: 0.4f),
        ["effort"] = new(Frown: 0.35f, BrowDown: 0.55f, Jaw: 0.3f, Lids: 0.25f),
        ["stern"] = new(Frown: 0.6f, BrowDown: 0.85f, Pucker: 0.12f, Lids: 0.1f, Saccades: 0.6f),
        ["disgust"] = new(Frown: 0.8f, BrowDown: 0.6f, Pucker: 0.35f, Lids: 0.35f),
        ["scrunch"] = new(Frown: 0.35f, BrowDown: 0.7f, Pucker: 0.3f, Lids: 0.85f),
        ["scrub"] = new(Smile: 0.45f, BrowUp: 0.15f, Jaw: 0.35f, Lids: 0.1f),
        ["bliss"] = new(Smile: 0.6f, BrowUp: 0.28f, Lids: 0.78f, Saccades: 0.3f),
        // (Shut quite, whatever is left of the mood's own.)
        ["kiss"] = new(Smile: 0.30f, BrowUp: 0.18f, Pucker: 0.30f, Lids: 1.3f, Saccades: 0.1f),
        ["kissed"] = new(Smile: 0.42f, BrowUp: 0.34f, Pucker: 0.22f, Lids: 1.3f, Saccades: 0.1f),
        // (Held, and holding: the eyes shut, each in their own way.)
        ["held"] = new(Smile: 0.45f, BrowUp: 0.42f, Lids: 1.25f, Saccades: 0.1f),
        ["holding"] = new(Smile: 0.62f, BrowUp: 0.22f, Lids: 1.25f, Saccades: 0.1f),
        ["tender"] = new(Smile: 0.5f, BrowUp: 0.45f, Lids: 0.18f, Saccades: 0.6f),
        ["smile"] = new(Smile: 0.8f, BrowUp: 0.2f, Lids: 0.08f),
        ["surprise"] = new(BrowUp: 1, Jaw: 0.75f, Pucker: 0.25f, Saccades: 0.4f),
        ["sorrow"] = new(Frown: 0.85f, BrowUp: 0.7f, Lids: 0.25f, Saccades: 0.5f),
        ["weep"] = new(Frown: 1, BrowUp: 0.75f, BrowDown: 0.25f, Jaw: 0.35f, Lids: 0.8f, Saccades: 0.2f),
        ["puzzle"] = new(Frown: 0.25f, BrowUp: 0.3f, BrowDown: 0.4f, Pucker: 0.4f, Lids: 0.1f),
        ["yawn"] = new(BrowUp: 0.55f, Jaw: 1.2f, Lids: 0.75f, Saccades: 0.2f),
        ["delight"] = new(Smile: 1, BrowUp: 0.5f, Jaw: 0.4f, Lids: 0.12f),
        ["worry"] = new(Frown: 0.5f, BrowUp: 0.65f, BrowDown: 0.15f, Pucker: 0.2f, Saccades: 1.5f),
        ["smirk"] = new(Smile: 0.6f, BrowUp: 0.35f, Pucker: 0.12f, Lids: 0.25f),
        ["flirt"] = new(Smile: 0.65f, BrowUp: 0.5f, Lids: 0.35f, Saccades: 0.6f),
        ["laugh"] = new(Smile: 1, BrowUp: 0.4f, Jaw: 0.95f, Lids: 0.55f, Saccades: 0.3f),
        ["cringe"] = new(Smile: 0.25f, Frown: 0.45f, BrowUp: 0.6f, Jaw: 0.12f, Lids: 0.1f, Saccades: 1.7f),
        ["affront"] = new(Frown: 0.7f, BrowDown: 0.95f, Jaw: 0.45f, Saccades: 0.5f),
        ["cold"] = new(Frown: 0.4f, BrowUp: 0.35f, BrowDown: 0.3f, Pucker: 0.35f, Lids: 0.3f),
        ["hot"] = new(Frown: 0.3f, BrowUp: 0.4f, Jaw: 0.4f, Lids: 0.4f, Saccades: 0.5f),
    };

    public static IReadOnlyDictionary<string, Expression> All => ALL;

    /// <summary>The face of that name ("" or unknown: null, the mood's own).</summary>
    public static Expression? For(string name) => ALL.TryGetValue(name, out var face) ? face : null;
}

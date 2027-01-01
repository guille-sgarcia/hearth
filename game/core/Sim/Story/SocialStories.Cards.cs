using System.Linq;

namespace Hearth.Core.Sim;

// A secret told by way of a card (Situations: "confidence") is the same betrayal as one told by way of the menu: one account
// of it, with who told, whom, and whose it was, and nothing of it known to its owner until they come to hear of it.
public static partial class SocialStories
{
    /// <summary>The teller tells it. Its owner does not know yet.</summary>
    internal static void Leak(World w, Agent teller, Agent listener, Agent owner)
    {
        var leak = $"{StoryName(w, teller)} told {StoryName(w, listener)} a secret belonging to {StoryName(w, owner)}";
        var disclosure = Record(w, teller, listener, "betrayed_secret", leak, -0.65, trigger: Latest(teller, owner.Id, "trusted_with_secret"), owner: owner.Id);
        var spent = Life.Remember(w, teller, "betrayed_secret", leak, owner.Id, -0.5, 65, participants: new() { teller.Id, owner.Id });
        spent.StoryId = disclosure.Id;
    }

    /// <summary>Its owner has found out. False when nothing of it is left to find.</summary>
    internal static bool FoundOut(World w, Agent teller, Agent listener, Agent owner)
    {
        if (teller.Memory.LastOrDefault((m) => m.Kind == "betrayed_secret" && m.About == listener.Id && m.Participants is { Count: 3 } ids && ids[2] == owner.Id) is not { } source) return false;
        DiscoverLeak(w, owner, teller, source.Text, via: listener, source: source);
        return true;
    }
}

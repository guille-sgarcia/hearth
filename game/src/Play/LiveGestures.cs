using Hearth.Anim;
using Hearth.Core.Sim;
using Hearth.People;

namespace Hearth.Play;

/// <summary>
/// Live mode's conversation beats in the body (core/Sim/Live/Chatter): the speaker's gesture and face follow the topic, each
/// listener's how the line landed, and a sight of someone what the sim makes of it, all by the core's table (<see cref="Acts"/>).
/// </summary>
public static class LiveGestures
{
    /// <summary>How long someone keeps their eyes on what they reacted to (seconds).</summary>
    public const float LookFor = 2.8f;

    /// <summary>A reaction to someone in sight (core/Sim/Live/Reactions). Returns true when they look at the one they react to.</summary>
    public static bool React(Person person, string kind)
    {
        if (person.Anim is null || person.Kind is PoseKind.Sleep or PoseKind.Lie) return false;
        var act = Acts.Sees(kind);
        Play(person, act);
        return act.Clip.Length > 0 && kind != "away";
    }

    public static void Beat(Person person, bool speaker, string? topic, string reaction)
    {
        if (person.Anim is null || person.Kind is PoseKind.Sleep or PoseKind.Lie) return;
        var roll = System.Random.Shared.NextDouble();
        Play(person, speaker ? Acts.Says(topic, roll) : Acts.Hears(topic, reaction, roll));
    }

    static void Play(Person person, TalkAct act)
    {
        person.Show(act.Face, (float)act.Strength);
        if (act.Clip.Length == 0) return;
        var clip = ActClips.For(act.Clip);
        // (Hands with a fork or a pan in them stay at it: the head and the face answer.)
        if (person.Anim.Acts.Busy && clip.Hands.Count > 0) return;
        person.Anim.Gesture(clip, 0.95f);
    }
}

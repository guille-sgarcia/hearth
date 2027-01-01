using System;
using System.Collections.Generic;
using System.Linq;

namespace Hearth.Hud.Glass;

/// <summary>The kit's rules that need no engine (tests: game/tests/Hud/KitRulesTests.cs).</summary>
public static class KitRules
{
    /// <summary>The words on what is greyed out, and how much of its own colours a greyed card keeps: 4.5 to 1 on a panel at night too.</summary>
    public const string OFF_INK = "#4a5e74";
    public const float OFF_CARD = 0.9f;

    /// <summary>The contrast of two colours ("#rrggbb"), 1 to 21, as WCAG reckons it.</summary>
    public static double Contrast(string one, string other)
    {
        static double Light(string hex)
        {
            double Part(int at)
            {
                var c = Convert.ToInt32(hex.Substring(at, 2), 16) / 255.0;
                return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
            }
            return 0.2126 * Part(1) + 0.7152 * Part(3) + 0.0722 * Part(5);
        }
        var (a, b) = (Light(one), Light(other));
        return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
    }

    /// <summary>The needs in the order they always stand in.</summary>
    static readonly string[] ORDER = { "hunger", "energy", "fun", "hygiene", "social", "comfort", "purpose" };

    /// <summary>A need is low under 25, and stays low until it is back at 30, so it does not flicker.</summary>
    public static bool IsLow(double value, bool was) => value < (was ? 30 : 25);

    /// <summary>Under 40 it is no longer well, long before it is low; well again from 44.</summary>
    public static bool IsMiddling(double value, bool was) => value < (was ? 44 : 40);

    /// <summary>The hint of a need: "Hunger 55 · press to eat"; what they are at (<c>HudState.Bound</c>) comes first: "eats after work".</summary>
    public static string NeedTip(string id, string label, double value, string bound, string seen)
    {
        var (ask, does) = id switch
        {
            "hunger" => ("eat", "eats"), "energy" => ("rest", "rests"), "fun" => ("have some fun", "has some fun"), "hygiene" => ("wash", "washes"),
            "social" => ("find company", "finds company"), "comfort" => ("get comfortable", "gets comfortable"), "purpose" => ("do something useful", "does something useful"), _ => ("", ""),
        };
        var said = $"{label} {value:0}";
        if (ask.Length == 0 || value >= 92) return said;
        if (seen == "now") return $"{said} · seeing to it now";
        if (seen == "listed") return $"{said} · {(After(bound) is { Length: > 0 } then ? $"{does} {then}" : "on the list")}";
        return bound.Length > 0 ? $"{said} · {does} {After(bound)}" : $"{said} · press to {ask}";
    }

    /// <summary>What a pill over the way to mend a low need says: "Tired · go to bed". <paramref name="verb"/> is the thing's own offer, or that there is none.</summary>
    public static string Plea(string id, string verb, bool missing)
    {
        var feels = id switch { "hunger" => "Hungry", "energy" => "Tired", "fun" => "Bored", "hygiene" => "Grubby", "social" => "Lonely", "comfort" => "Uncomfortable", "purpose" => "Restless", _ => "Low" };
        var does = verb.Length > 1 ? char.ToLowerInvariant(verb[0]) + verb[1..] : verb;
        if (!missing && id == "energy" && verb == "Sleep") does = "go to bed";
        if (!missing && id == "hunger" && verb == "Eat") does = "eat something";
        return $"{feels} · {does}";
    }

    static string After(string bound) => bound switch { "work" => "after work", "school" => "after school", "event" => "when this is over", "this" => "after this", _ => "" };

    /// <summary>The second, explicit choice where a need is critical: "Leave work and eat now".</summary>
    public static string LeaveNow(string id, string bound)
    {
        var now = id switch { "hunger" => "eat", "energy" => "rest", "fun" => "have some fun", "hygiene" => "wash", "social" => "find company", "comfort" => "get comfortable", _ => "see to it" };
        return $"{(bound == "this" ? "Drop this" : bound == "event" ? "Leave here" : $"Leave {bound}")} and {now} now";
    }

    /// <summary>
    /// Which needs stand under the name: the four lowest, in their usual order. One that is there gives way only to one lower by
    /// more than five, so the row does not shuffle as they drain.
    /// </summary>
    public static List<string> Row(IReadOnlyList<(string Id, double Value)> needs, IReadOnlyCollection<string> before, int most = 4)
    {
        return needs.OrderBy((n) => n.Value - (before.Contains(n.Id) ? 5 : 0)).ThenBy((n) => Place(n.Id)).Take(most)
            .OrderBy((n) => Place(n.Id)).Select((n) => n.Id).ToList();
    }

    /// <summary>What stands after someone's name when the pointer is on them: "brother · eating". Kin before friendship; idle says nothing.</summary>
    public static string About(string kin, string stage, string doing)
    {
        static string Low(string word) => word.Length > 1 && char.IsLower(word[1]) ? char.ToLowerInvariant(word[0]) + word[1..] : word;
        var bond = kin.Length > 0 ? kin : stage.Length > 0 ? Low(stage) : "not met yet";
        return doing.Length == 0 || doing == "Free" ? bond : $"{bond} · {Low(Now(doing))}";
    }

    /// <summary>What stands under a name over their ring: "Your brother · talking with you".</summary>
    public static string Beside(string kin, string stage, string doing, bool withYou)
    {
        static string Low(string word) => word.Length > 1 ? char.ToLowerInvariant(word[0]) + word[1..] : word;
        var bond = kin.Length > 0 ? $"Your {Low(kin)}" : stage;
        var at = doing.Length == 0 || doing == "Free" ? "" : withYou && doing is ("Chat" or "Talk") ? "talking with you" : Low(Now(doing)) + (withYou ? " with you" : "");
        return at.Length == 0 ? bond : bond.Length == 0 ? at[..1].ToUpperInvariant() + at[1..] : $"{bond} · {at}";
    }

    static readonly HashSet<string> Deeds = new("Admire Chat Cook Dance Dry Eat Get Grab Listen Prepare Read Shake Use Wash Watch Water Sleep Nap Sit Rest Talk Play Walk Ride Study Exercise Look Take".Split(' '));

    /// <summary>What someone is at now, from what the list calls it: "Eat" is "Eating", "Get a snack" "Getting a snack". What is no such deed stays.</summary>
    public static string Now(string doing)
    {
        var word = doing.Split(' ')[0];
        if (!Deeds.Contains(word)) return doing;
        var stem = word.EndsWith('e') ? word[..^1] : word is "Chat" or "Get" or "Grab" or "Nap" or "Sit" ? word + word[^1] : word;
        return stem + "ing" + doing[word.Length..];
    }

    /// <summary>What someone has on, from the outfit's name: "Everyday clothes", "Sleepwear", "Swimwear".</summary>
    public static string Wearing(string outfit) => outfit switch
    {
        "Sleepwear" => outfit,
        "Swim" => "Swimwear",
        "Going out" => "Clothes for going out",
        _ => $"{outfit} clothes",
    };

    /// <summary>
    /// Where the keyboard goes when a panel was made anew: to the part that says what the one it was on said, the nearest if there are several;
    /// else to what stands in its place now, or the last there is; -1 with none.
    /// </summary>
    public static int StillThere(IReadOnlyList<string> parts, string said, int place)
    {
        var best = -1;
        for (var i = 0; i < parts.Count; i++)
            if (parts[i] == said && (best < 0 || Math.Abs(i - place) < Math.Abs(best - place))) best = i;
        return best >= 0 ? best : Math.Min(Math.Max(place, 0), parts.Count - 1);
    }

    /// <summary>
    /// Whether a list that folds to its heading must do so for someone who can be clicked at these heights on the screen: open, it lies over
    /// all of them; folded, at least one is free.
    /// </summary>
    public static bool InTheWay(IEnumerable<float> heights, float headingEnd, float end)
    {
        var folding = false;
        foreach (var y in heights)
        {
            if (y > end) return false;
            folding |= y > headingEnd;
        }
        return folding;
    }

    /// <summary>
    /// Where somebody's body lies on the screen: four boxes from the face to the feet, so that one who leans with the view, sits or lies
    /// is covered too. <paramref name="half"/> is half their head, with air.
    /// </summary>
    public static List<ChoiceRing.Box> Body(float faceX, float faceY, float feetX, float feetY, float half)
    {
        const int parts = 4;
        var made = new List<ChoiceRing.Box>(parts);
        float dx = (feetX - faceX) / parts, dy = (feetY - faceY) / parts;
        for (var i = 0; i < parts; i++)
            made.Add(new(Math.Min(faceX + dx * i, faceX + dx * (i + 1)) - half, Math.Min(faceY + dy * i, faceY + dy * (i + 1)) - half / 2, Math.Abs(dx) + half * 2, Math.Abs(dy) + half));
        return made;
    }

    /// <summary>
    /// Breaks words into as few lines as <paramref name="most"/> allows, all about as wide, so that no word is left over on the last; a number
    /// stays with the word before it. <paramref name="wide"/> measures a text.
    /// </summary>
    public static List<string> Lines(string text, float most, Func<string, float> wide)
    {
        var words = new List<string>();
        foreach (var word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            if (words.Count > 0 && char.IsDigit(word[0])) words[^1] += " " + word;
            else words.Add(word);
        if (words.Count == 0) return [];
        // (Each is measured once.)
        var widths = words.ConvertAll((w) => wide(w));
        var gap = wide("x x") - wide("xx");
        List<string> Within(float limit)
        {
            var lines = new List<string>();
            var at = 0f;
            for (var i = 0; i < words.Count; i++)
            {
                if (lines.Count > 0 && at + gap + widths[i] <= limit)
                {
                    lines[^1] += " " + words[i];
                    at += gap + widths[i];
                }
                else
                {
                    lines.Add(words[i]);
                    at = widths[i];
                }
            }
            return lines;
        }
        float low = widths.Max(), high = Math.Max(most, low);
        var best = Within(high);
        // As narrow as it goes without one line more.
        for (var i = 0; i < 7 && best.Count > 1; i++)
        {
            var limit = (low + high) / 2;
            var tried = Within(limit);
            if (tried.Count > best.Count) low = limit;
            else (best, high) = (tried, limit);
        }
        return best;
    }

    /// <summary>
    /// Whether a shelf picture is taken again, and how far off the camera then stands against now: back (over 1) when the piece touches the
    /// edge, nearer (under 1) when it is lost in the middle; 0: it is good as it is. <paramref name="reach"/>: how far it goes from the middle, 1 being the edge.
    /// </summary>
    public static float Retake(bool cut, float reach, int tries) =>
        cut && tries < 5 ? 1.32f : tries < 4 && reach is > 0.02f and < 0.7f ? reach / 0.8f : 0;

    /// <summary>
    /// How far a line over somebody moves so that it lies on no head: to the side first, still over them, then up over the heads in its
    /// way. Where it was (<paramref name="now"/>) it stays while it can. Null: there is no such place, and it is not shown.
    /// </summary>
    /// <param name="free">Whether nothing else stands there.</param>
    /// <param name="most">How far up it may go and still seem to be theirs.</param>
    public static (float X, float Y)? OffHeads(ChoiceRing.Box line, (float X, float Y) now, IReadOnlyList<ChoiceRing.Box> heads, Func<ChoiceRing.Box, bool> free, float most = 150)
    {
        bool Good(float x, float y)
        {
            var at = line.Moved(x, y);
            foreach (var head in heads) if (head.Meets(at)) return false;
            return free(at);
        }
        if (Good(now.X, now.Y)) return now;
        List<float> rises = [0];
        foreach (var head in heads)
        {
            var up = head.Y - 6 - (line.Y + line.H);
            if (up < 0 && up >= -most) rises.Add(up);
        }
        rises.Sort((a, b) => b.CompareTo(a));
        foreach (var up in rises)
            foreach (var share in Aside)
                if (Good(line.W * share, up)) return (line.W * share, up);
        return null;
    }
    /// <summary>A line that has stood this long was seen (seconds).</summary>
    public const double SEEN = 0.5;
    /// <summary>A line over somebody that finds no place and was not seen yet waits for one, but not so long that it is old news.</summary>
    public static bool Waits(bool fits, double age, double waited) => !fits && age < SEEN && waited < 6;
    static readonly float[] Aside = [0, .15f, -.15f, .3f, -.3f, .42f, -.42f];

    /// <summary>
    /// Where a card goes that nobody opened: the place nearest its own where it touches nothing of the first list; with none, nothing of the
    /// second, and so on (each asks for less). Null: it has no place at all, and waits.
    /// </summary>
    public static (float X, float Y)? Seat(ChoiceRing.Box card, ChoiceRing.Box room, params IReadOnlyList<ChoiceRing.Box>[] keeps)
    {
        foreach (var held in keeps)
        {
            (float X, float Y)? best = null;
            var least = float.MaxValue;
            // Only its own place and those flush with an edge of something in the way are worth a look.
            List<float> across = [card.X], down = [card.Y];
            foreach (var k in held)
            {
                across.Add(k.X - card.W);
                across.Add(k.X + k.W);
                down.Add(k.Y - card.H);
                down.Add(k.Y + k.H);
            }
            foreach (var x in across)
                foreach (var y in down)
                {
                    var at = card with { X = x, Y = y };
                    var far = (x - card.X) * (x - card.X) + (y - card.Y) * (y - card.Y);
                    if (far >= least || !room.Holds(at)) continue;
                    // (Side by side is not touching.)
                    var inner = at.Grown(-0.5f);
                    var free = true;
                    foreach (var k in held) if (k.Meets(inner)) { free = false; break; }
                    if (free) (best, least) = ((x, y), far);
                }
            if (best != null) return best;
        }
        return null;
    }

    /// <summary>At 1100 pixels two questions fit beside People by borrowing the outer margin.
    /// Try this before losing a face or covering the clock. Leave a unit for rounding.</summary>
    public static List<(float X, float Y)>? QuestionSeats(IReadOnlyList<ChoiceRing.Box> cards, ChoiceRing.Box room,
        params IReadOnlyList<ChoiceRing.Box>[] keeps)
    {
        foreach (var held in keeps)
        {
            var at = Seats(cards, room, held) ?? Seats(cards, room.Grown(Between + 1), held);
            if (at != null) return at;
        }
        return null;
    }

    /// <summary>
    /// Where several cards go that all wait for an answer: none on another, and as <see cref="Seat"/> has it, each as near its own place as the
    /// others let it. The first goes before the second. Null: there is no such place for all of them.
    /// </summary>
    public static List<(float X, float Y)>? Seats(IReadOnlyList<ChoiceRing.Box> cards, ChoiceRing.Box room, params IReadOnlyList<ChoiceRing.Box>[] keeps)
    {
        foreach (var held in keeps)
        {
            List<(float X, float Y)>? best = null;
            var least = float.MaxValue;
            // (Whichever is placed first takes the best place; so each way round is tried, and the one where they move least is taken.)
            for (var first = 0; first < cards.Count; first++)
                foreach (var start in Starts(cards[first]))
                {
                    List<ChoiceRing.Box> now = [.. held];
                    var made = new (float X, float Y)[cards.Count];
                    float far = 0;
                    var all = true;
                    for (var n = 0; n < cards.Count && all; n++)
                    {
                        var i = (first + n) % cards.Count;
                        if (Seat(n == 0 ? start : cards[i], room, now) is not { } at) { all = false; break; }
                        made[i] = at;
                        far += MathF.Abs(at.X - cards[i].X) + MathF.Abs(at.Y - cards[i].Y) + (i == 0 ? 0 : 1);
                        now.Add(new ChoiceRing.Box(at.X, at.Y, cards[i].W, cards[i].H).Grown(Between));
                    }
                    if (all && far < least) (best, least) = ([.. made], far);
                }
            if (best != null) return best;
        }
        return null;

        // Its own place, and from each corner of the room, so that it does not stand in the middle of what the next one needs.
        IEnumerable<ChoiceRing.Box> Starts(ChoiceRing.Box card)
        {
            yield return card;
            foreach (var x in new[] { room.X, room.X + room.W - card.W })
                foreach (var y in new[] { room.Y, room.Y + room.H - card.H })
                    yield return card with { X = x, Y = y };
        }
    }
    /// <summary>The air between two such cards.</summary>
    const float Between = 14;

    /// <summary>
    /// Over whom or what the ring opens by a key: what is in reach, else the nearest person in view (<paramref name="near"/>, the nearest first).
    /// Asked again while it is open, the next of them, and round again. Empty with none.
    /// </summary>
    public static string NextTarget(string reach, IReadOnlyList<string> near, string? open)
    {
        var all = near.Where((id) => id != reach).ToList();
        if (reach.Length > 0) all.Insert(0, reach);
        return all.Count == 0 ? "" : all[((open == null ? -1 : all.IndexOf(open)) + 1) % all.Count];
    }

    /// <summary>The cap on the label of what is in reach: the key, or on a pad the button that opens its ring.</summary>
    public static string ReachCap(bool pad, string key) => pad ? "RB" : key;

    /// <summary>
    /// The size of letters with which a word fits: its own, or as much smaller as it needs, never under <paramref name="least"/>.
    /// <paramref name="apart"/> of its width is the space between the letters, which stays.
    /// </summary>
    public static int Letters(int size, float wide, float apart, float room, int least = 18) =>
        wide <= room ? size : Math.Clamp((int)(size * (room - apart) / (wide - apart)), Math.Min(least, size), size);

    /// <summary>How full one step of a few is, 0..1, with this many done.</summary>
    public static double Pip(double done, int step) => Math.Clamp(done - step, 0, 1);

    /// <summary>The one line of a skill that matters now: what the next level brings; at the top, the last thing it brought.</summary>
    public static string SkillLine(string now, string next)
    {
        if (next.Length > 0) return next;
        var from = now.LastIndexOf(". ", StringComparison.Ordinal);
        return from < 0 ? now : now[(from + 2)..];
    }

    /// <summary>How high the part of a panel that scrolls is: as what is in it, or the room that is left round the rest; that counts for 60 at least.</summary>
    public static float ScrollHigh(float inside, float around, float most) => Math.Min(inside, Math.Max(60, most - around));

    static int Place(string id) => Array.IndexOf(ORDER, id) is >= 0 and var at ? at : ORDER.Length;

    /// <summary>"Work at 08:00, leave by 07:08" as a title and a line under it; once that minute is past, that they are late.</summary>
    public static (string Title, string Words) Work(string line, double minute)
    {
        var parts = line.Split(", leave by ", 2);
        if (parts.Length < 2) return (line, "");
        var by = parts[1].Split(':');
        return by.Length == 2 && int.TryParse(by[0], out var hour) && int.TryParse(by[1], out var past) && minute >= hour * 60 + past + 1
            ? ("Late for work: leave now", parts[0].Replace("Work at", "It starts at"))
            : (parts[0], $"Leave by {parts[1]}");
    }
}

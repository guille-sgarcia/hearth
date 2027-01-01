using System.Collections.Generic;

namespace Hearth.Anim;

/// <summary>Where a thing is while an act uses it.</summary>
public enum Kept
{
    /// <summary>In that fist, turned with it: the prop's up is the way the thumb end points, its front the way the fingers do.</summary>
    Right, Left,
    /// <summary>On the left palm, kept level.</summary>
    Palm,
    /// <summary>Between the two fists, from the one to the other: a bar.</summary>
    Between,
    /// <summary>Set down on the top in front (x to the left, z ahead, from the middle of the body).</summary>
    Down,
    /// <summary>Laid over the thighs, sat down: its underside on them, its front to the knees.</summary>
    Lap,
    /// <summary>On the floor round the two ankles.</summary>
    Feet,
}

/// <summary>
/// A thing an act is done with: a GLB under <c>public/models</c>, its place (metres), a turn about its up (degrees),
/// and what it stands in for of the sim's own things in hand.
/// </summary>
public sealed record Tool(string Name, string Model, Kept Kept, float X = 0, float Y = 0, float Z = 0, float Yaw = 0)
{
    /// <summary>Made for a grown person's height, and smaller for a smaller one (a broom reaches the floor).</summary>
    public bool ByHeight { get; init; }
    /// <summary>Tipped toward the face (degrees), its far edge up: a book on the palm.</summary>
    public float Tip { get; init; }
    /// <summary>The held item (<see cref="HeldProps"/>) this shows in another place, so that one is not drawn too.</summary>
    public string? Instead { get; init; }
    /// <summary>Only the part of the model whose name has this in it, turned upright by <see cref="Roll"/> (degrees) about its own front.</summary>
    public string? Part { get; init; }
    public float Roll { get; init; }
    /// <summary>The parts that are eaten, the first to go first.</summary>
    public string[] Food { get; init; } = [];
    /// <summary>White, to be dyed the colour of what they have on their legs.</summary>
    public bool Dyed { get; init; }
}

/// <summary>The things acts are done with, by the names the table in the core gives them.</summary>
public static class Tools
{
    static readonly Dictionary<string, Tool> ALL = new();

    static readonly string[] Meal = ["meal_greens", "meal_stew", "meal_rice"];

    static void Add(Tool tool) => ALL.Add(tool.Name, tool);

    static Tools()
    {
        const string acts = "props/acts/";
        Add(new("spoon", acts + "spoon.glb", Kept.Right));
        Add(new("knife", acts + "knife.glb", Kept.Right));
        Add(new("turner", acts + "turner.glb", Kept.Right));
        Add(new("fork", acts + "fork.glb", Kept.Right));
        Add(new("toothbrush", acts + "toothbrush.glb", Kept.Right));
        Add(new("broom", acts + "broom.glb", Kept.Right) { ByHeight = true });
        Add(new("watering can", acts + "watering-can.glb", Kept.Right));
        Add(new("trowel", acts + "trowel.glb", Kept.Right));
        Add(new("pen", acts + "pen.glb", Kept.Right));
        Add(new("phone", acts + "phone.glb", Kept.Right));
        // (The one off the telephone's stand, where it leans.)
        Add(new("receiver", "building/phone.glb", Kept.Right, Yaw: 270) { Part = "handset", Roll = -30 });
        // (Open on the desk, its keys under the fingers.)
        Add(new("laptop", "props/study/laptop.glb", Kept.Down, Z: 0.43f, Yaw: 180));
        // (Held by its side: the mug is out from the palm.)
        Add(new("cup", acts + "cup.glb", Kept.Right, X: 0.034f));

        Add(new("washing", acts + "laundry.glb", Kept.Between));
        Add(new("washing on arm", acts + "laundry.glb", Kept.Left, X: 0.06f, Y: -0.02f));
        Add(new("washing on other arm", acts + "laundry.glb", Kept.Right, X: 0.06f, Y: -0.02f));
        Add(new("towel in hand", acts + "cloth.glb", Kept.Palm));

        Add(new("chessman", acts + "chessman.glb", Kept.Right, X: 0.004f, Y: -0.03f, Z: 0.03f));
        Add(new("lap towel", acts + "lap-towel.glb", Kept.Lap));
        Add(new("lowered trousers", acts + "lowered-trousers.glb", Kept.Feet) { Dyed = true });

        Add(new("sprigs", acts + "sprigs.glb", Kept.Left));
        Add(new("paddle", acts + "paddle.glb", Kept.Right));
        Add(new("apple", acts + "apple.glb", Kept.Right, X: 0.036f, Z: 0.05f));
        Add(new("griddle", acts + "griddle.glb", Kept.Down, Z: 0.56f));
        Add(new("dough", acts + "dough.glb", Kept.Down, Z: 0.42f));
        Add(new("pot", acts + "pot.glb", Kept.Down, Z: 0.40f));

        Add(new("notepad", acts + "notepad.glb", Kept.Palm));
        Add(new("camera", acts + "camera.glb", Kept.Right));
        Add(new("swab", acts + "swab.glb", Kept.Right));
        Add(new("sample card", acts + "sample-card.glb", Kept.Down, Z: 0.50f));
        // (Round the wrists: behind the palms.)
        Add(new("handcuffs", acts + "handcuffs.glb", Kept.Between, Z: -0.075f));

        Add(new("dumbbell", acts + "dumbbell.glb", Kept.Right));
        Add(new("other dumbbell", acts + "dumbbell.glb", Kept.Left));
        Add(new("barbell", acts + "barbell.glb", Kept.Between));

        Add(new("pan", acts + "pan.glb", Kept.Down, X: -0.035f, Z: 0.38f));
        Add(new("board", acts + "board.glb", Kept.Down, X: -0.06f, Z: 0.37f));
        Add(new("plate", acts + "meal.glb", Kept.Down, Z: 0.36f) { Instead = "plate", Food = Meal });
        Add(new("paper", acts + "paper.glb", Kept.Down, X: 0.0f, Z: 0.36f, Yaw: 4));
        Add(new("cloth", acts + "cloth.glb", Kept.Down, Z: 0.34f));

        Add(new("plate in hand", acts + "meal.glb", Kept.Palm) { Instead = "plate", Food = Meal });
        Add(new("bowl in hand", acts + "bowl.glb", Kept.Palm) { Food = ["bowl_berries"] });
        Add(new("book in hand", "props/study/open-book.glb", Kept.Palm, X: -0.02f, Y: 0.045f, Z: 0.02f, Yaw: 90) { Instead = "book", Tip = 42 });
    }

    public static IReadOnlyDictionary<string, Tool> All => ALL;

    public static Tool For(string name) => ALL[name];
}

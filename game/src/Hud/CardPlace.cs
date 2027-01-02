using System.Collections.Generic;
using Godot;

namespace Hearth.Hud;

/// <summary>Finds room for a card among the panels already on the screen.</summary>
public static class CardPlace
{
    /// <summary>Intersect the ray from the middle to the target with the inset frame.</summary>
    public static Vector2 Edge(Vector2 frame, Vector2 target, Vector2 size)
    {
        var half = (frame - size) / 2;
        var delta = target - frame / 2;
        if (delta.LengthSquared() < 1) delta = Vector2.Up;
        return half + delta / Mathf.Max(Mathf.Abs(delta.X) / half.X, Mathf.Abs(delta.Y) / half.Y);
    }

    /// <summary>
    /// Where something that follows a person goes so as not to lie on <paramref name="board"/>: slid left of it or
    /// under it, whichever is nearer. Clear of it, its own place.
    /// </summary>
    public static Vector2 Beside(Rect2 rect, Rect2 board)
    {
        if (!rect.Intersects(board)) return rect.Position;
        float left = rect.End.X - board.Position.X, down = board.End.Y - rect.Position.Y;
        return left <= down ? rect.Position - new Vector2(left, 0) : rect.Position + new Vector2(0, down);
    }

    /// <summary>
    /// The place nearest <paramref name="rect"/>'s own where it covers none of <paramref name="keeps"/> and stays in
    /// <paramref name="within"/>. The only places worth trying are its own and those flush against an edge of
    /// something in the way. With none free, its own (kept inside).
    /// </summary>
    public static Vector2 Nearest(Rect2 rect, IReadOnlyList<Rect2> keeps, Rect2 within)
    {
        float right = Mathf.Max(within.Position.X, within.End.X - rect.Size.X), bottom = Mathf.Max(within.Position.Y, within.End.Y - rect.Size.Y);
        Vector2 Inside(float x, float y) => new(Mathf.Clamp(x, within.Position.X, right), Mathf.Clamp(y, within.Position.Y, bottom));
        var own = Inside(rect.Position.X, rect.Position.Y);
        bool Free(Vector2 at)
        {
            foreach (var k in keeps) if (new Rect2(at, rect.Size).Intersects(k)) return false;
            return true;
        }
        if (Free(own)) return own;
        var best = own;
        var least = float.MaxValue;
        void Try(float x, float y)
        {
            var at = Inside(x, y);
            var far = at.DistanceSquaredTo(own);
            if (far < least && Free(at)) (best, least) = (at, far);
        }
        // Column -1 is its own x, row -1 its own y; each thing in the way gives two of each.
        for (var i = -1; i < keeps.Count * 2; i++)
        {
            var x = i < 0 ? own.X : i % 2 == 0 ? keeps[i / 2].Position.X - rect.Size.X : keeps[i / 2].End.X;
            for (var j = -1; j < keeps.Count * 2; j++)
                Try(x, j < 0 ? own.Y : j % 2 == 0 ? keeps[j / 2].Position.Y - rect.Size.Y : keeps[j / 2].End.Y);
        }
        return best;
    }
}

using Godot;
using Hearth.Hud.Glass;

namespace Hearth.Menu;

/// <summary>
/// What is seen while there is no street yet: a pale sky, and on it one white sheet with the game's name and a line of words.
/// It looks like the HUD's glass but is none: flat boxes only, because behind it nothing is drawn that could be seen
/// through it, and a shader of its own would have to wait in the same line as all the others.
/// </summary>
static class LoadingLook
{
    const float Wide = 640;

    public static StyleBoxFlat Box(Color ground, float round) => new()
    {
        BgColor = ground,
        CornerRadiusTopLeft = (int)round, CornerRadiusTopRight = (int)round, CornerRadiusBottomLeft = (int)round, CornerRadiusBottomRight = (int)round,
        CornerDetail = 12,
    };

    /// <summary>The whole window: ask for the place the words go to (<paramref name="column"/>).</summary>
    public static Control Ground(out VBoxContainer column)
    {
        var sky = new Gradient { Offsets = [0, 1], Colors = [Color.FromHtml("#b9daf4"), Color.FromHtml("#eef6fc")] };
        var ground = new TextureRect
        {
            Texture = new GradientTexture2D { Gradient = sky, Width = 4, Height = 256, FillFrom = Vector2.Zero, FillTo = new Vector2(0, 1) },
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.Scale, MouseFilter = Control.MouseFilterEnum.Stop,
        };
        ground.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        var middle = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        middle.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        ground.AddChild(middle);
        var box = Box(Kit.Clear, 26);
        (box.BorderColor, box.ShadowColor, box.ShadowSize, box.ShadowOffset) = (Kit.White, new Color(Kit.Ink, 0.16f), 26, new Vector2(0, 8));
        box.SetBorderWidthAll(2);
        (box.ContentMarginLeft, box.ContentMarginRight, box.ContentMarginTop, box.ContentMarginBottom) = (44, 44, 34, 40);
        var sheet = new PanelContainer { CustomMinimumSize = new Vector2(Wide, 0), MouseFilter = Control.MouseFilterEnum.Ignore };
        sheet.AddThemeStyleboxOverride("panel", box);
        middle.AddChild(sheet);
        column = Kit.Column(16);
        sheet.AddChild(column);
        return ground;
    }

    /// <summary>A line in the middle of the sheet, as wide as it.</summary>
    public static Label Line(string text, int size, int weight, Color colour)
    {
        var line = new Label { Text = text, HorizontalAlignment = HorizontalAlignment.Center, AutowrapMode = TextServer.AutowrapMode.WordSmart, MouseFilter = Control.MouseFilterEnum.Ignore };
        line.AddThemeFontOverride("font", Kit.FontOf(size, weight, false));
        line.AddThemeFontSizeOverride("font_size", size);
        line.AddThemeColorOverride("font_color", colour);
        return line;
    }

    /// <summary>The name, large.</summary>
    public static Label Name() => Line("Hearth", 58, 780, Kit.Ink);
}

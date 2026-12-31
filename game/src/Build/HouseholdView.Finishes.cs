using System.Collections.Generic;
using Godot;
using Hearth.Core.Building;

namespace Hearth.Build;

public partial class HouseholdView
{
    // All leaves hang from the origin. The caller sizes the complete assembly to fit the opening.
    public static Node3D? JoineryMesh(BuildKit kit, string kind, string? style, bool laneCasing = false)
    {
        // One coordinate system for the leaf, muntins and glass. The legacy kit
        // doors are already ajar, so neither a closing rotation nor face trim fits.
        var design = Joinery.Find(kind, style) ?? Joinery.Card(kind);
        style = design.Style;
        var panel = style switch { "plank" => 1f, "glazed" => .48f, _ => design.Panel };
        var frame = Plain("frame:" + style, Color.FromHtml(design.Color), .63f);
        var trim = Plain("bead:" + style, Color.FromHtml(design.Color).Lightened(.17f), .67f);
        var brass = Plain("brass", Color.FromHtml("#d7af69"), .25f);
        var door = kind == "door";
        var h = door ? BuildKit.DoorHeight : BuildKit.WindowHeight;
        var shapes = new Shapes();
        var holder = new Node3D();
        void Bar(float x, float y, float w, float height, float depth, Material finish) =>
            shapes.Box(new(x, y, -depth / 2), new(x + w, y + height, depth / 2), _ => finish);
        var rail = door ? .085f : .054f;
        var depth = door ? .076f : .18f;
        Bar(0, 0, rail, h, depth, frame);
        Bar(1 - rail, 0, rail, h, depth, frame);
        Bar(rail, h - rail, 1 - 2 * rail, rail, depth, frame);
        Bar(rail, 0, 1 - 2 * rail, rail, depth, frame);
        if (!door && !laneCasing)
        {
            Bar(-.045f, -.025f, 1.09f, .044f, .32f, trim);
            // HouseholdView scales the whole assembly in Z with wall thickness.
            const float casingDepth = .032f;
            const float offset = BuildKit.WallThickness / 2 + .010f - casingDepth / 2;
            foreach (var face in new[] { -1f, 1f })
                Border(shapes, new(.5f, .5f, face * offset), 1.046f, 1.046f, .042f, casingDepth, true, trim);
        }
        var baseY = Mathf.Clamp(h * panel, rail, h - rail);
        if (door)
        {
            Bar(rail, rail, 1 - 2 * rail, baseY - rail, .046f, frame);
            var panels = panel == 1 ? design.Rows : 1;
            var width = (1 - 2 * rail) / design.Columns;
            var height = (baseY - rail) / panels;
            for (var i = 0; i < design.Columns; i++)
            for (var j = 0; j < panels; j++)
            {
                var x = rail + width * i;
                var y = rail + height * j;
                Bar(x + .013f, y + .013f, width - .026f, height - .026f, .053f, trim);
                Bar(x + .029f, y + .029f, width - .058f, height - .058f, .061f, frame);
            }
            // Flush kick plate and paired stiles belong to the rotating leaf.
            Bar(.09f, .06f, .82f, .04f, .08f, trim);
            Bar(.927f, .91f, .057f, .17f, .095f, brass);
            Bar(.826f, 1.014f, .138f, .026f, .145f, brass);
        }
        if (panel < 1)
        {
            var clear = h - rail - baseY;
            if (door) Bar(rail, baseY - .035f, 1 - 2 * rail, .035f, depth, frame);
            for (var i = 1; i < design.Columns; i++)
                Bar(rail + (1 - 2 * rail) * i / design.Columns - .014f, baseY, .028f, clear, .066f, frame);
            for (var j = 1; j < design.Rows; j++)
                Bar(rail, baseY + clear * j / design.Rows - .013f, 1 - 2 * rail, .026f, .059f, frame);
            var glass = Plain("glass", new Color(.54f, .77f, .84f, .36f), .14f);
            glass.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
            holder.AddChild(new MeshInstance3D
            {
                Name = "glass", Position = new(.5f, baseY + clear / 2, 0),
                Mesh = new BoxMesh { Material = glass, Size = new(1 - 2 * rail, clear, .016f) },
            });
        }
        holder.AddChild(new MeshInstance3D { Name = "Joinery", Mesh = shapes.Commit() });
        return holder;
    }

    // UVs are in metres, so joints run continuously through rooms and along a wall.
    static readonly Dictionary<string, (int Pattern, string A, string B)> Finishes = new()
    {
        ["ash"] = (0, "#dbc6a0", "#896b51"),
        ["walnut"] = (0, "#926045", "#5a3627"),
        ["parquet"] = (1, "#c58d58", "#9a5e36"),
        ["slate"] = (2, "#657080", "#abb2b6"),
        ["checker"] = (3, "#eee3c8", "#374454"),
        ["terracotta"] = (2, "#b66345", "#ecd0ac"),
        ["sea"] = (4, "#5e9899", "#aad2c6"),
        ["diamond"] = (5, "#ece3d3", "#437a7a"),
        ["stripe"] = (6, "#e5bcb4", "#f7e8d2"),
        ["reed"] = (7, "#8caa96", "#617c6d"),
        ["delft"] = (4, "#9cb8cc", "#e4ebed"),
        ["panel"] = (8, "#78849b", "#46536d"),
    };

    static Shader? _finishShader;

    public static Material? Pattern(string? id)
    {
        if (id == null || !Finishes.TryGetValue(id, out var spec)) return null;
        if (Made.TryGetValue("surface:" + id, out var cached)) return cached;
        _finishShader ??= Hearth.View.OneShader.Of(FinishCode);
        var finish = new ShaderMaterial { Shader = _finishShader };
        finish.SetShaderParameter("pattern", spec.Pattern);
        finish.SetShaderParameter("a", Color.FromHtml(spec.A));
        finish.SetShaderParameter("b", Color.FromHtml(spec.B));
        return Made["surface:" + id] = finish;
    }

    const string FinishCode = @"
shader_type spatial;
uniform int pattern;
uniform vec3 a : source_color;
uniform vec3 b : source_color;
float noise_at(vec2 p) { return fract(sin(dot(p, vec2(37.1,91.3))) * 42758.0); }
float joint(vec2 p, float width) {
    vec2 edge = abs(fract(p) - .5);
    return smoothstep(.5 - width, .5, max(edge.x, edge.y));
}
void fragment() {
    vec2 p = UV;
    vec3 col = a;
    if (pattern == 0) {
        vec2 board = vec2(p.x / 1.55 + floor(p.y * 5.0) * .42, p.y * 5.0);
        col = mix(a, b, .23 * noise_at(floor(board)) + .55 * joint(board, .021));
        col *= .97 + .03 * sin(p.y * 190.0 + sin(p.x * 5.0));
    } else if (pattern == 1) {
        vec2 block = p * 1.8;
        float flip = mod(dot(floor(block), vec2(1.0)), 2.0);
        vec2 slat = mix(block, block.yx, flip) * vec2(4.0, 1.0);
        col = mix(a, b, .6 * noise_at(floor(slat)) + .26 * flip);
        col *= 1.0 - .24 * joint(slat, .032);
    } else if (pattern == 2) {
        vec2 tile = p * 2.5;
        col = mix(a * (.88 + .21 * noise_at(floor(tile))), b, joint(tile, .03));
    } else if (pattern == 3 || pattern == 5) {
        vec2 tile = pattern == 3 ? p * 2.5 : vec2(p.x + p.y, p.x - p.y) * 1.9;
        col = mix(a, b, mod(dot(floor(tile), vec2(1.0)), 2.0));
        col *= 1.0 - .16 * joint(tile, .022);
    } else if (pattern == 4) {
        vec2 tile = p * 6.0;
        col = mix(mix(a, b, noise_at(floor(tile))), vec3(.86), joint(tile, .045));
    } else if (pattern == 6) {
        col = mix(a, b, step(.45, fract(p.x * 4.0)));
    } else if (pattern == 7) {
        col = mix(a, b, .38 + .37 * cos(p.x * 65.0));
    } else {
        vec2 edge = abs(fract(p * vec2(1.3, .85)) - .5);
        col = mix(a, b, step(.428, max(edge.x,edge.y)) * step(max(edge.x,edge.y), .45));
    }
    ALBEDO = col;
    ROUGHNESS = pattern == 4 ? .34 : .78;
}";
}

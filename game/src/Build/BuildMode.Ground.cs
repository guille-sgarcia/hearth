using BuildRay = Hearth.Core.Building.Ray;
using Godot;
using Hearth.Core.Building;
using Hearth.Core.Sim;
using Hearth.Hud.Glass;
using Hearth.View;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Hearth.Build;

/// <summary>The Ground tool's ghost: the lawn as it would lie, over the lawn as it is.</summary>
public partial class BuildMode
{
    MeshInstance3D? _groundGhost;
    (HouseholdModel, IReadOnlyList<FieldTerrain>, Vec2, string)? _groundGhostKey;
    static readonly Shader?[] GroundGhostShaders = new Shader?[2];

    /// <summary>The rise, dip or terrace the tool would lay there.</summary>
    TerrainPatch HeldGround(Vec2 point, string id)
    {
        var city = BuildLife.ToCity(_session.Model, point);
        return new TerrainPatch { Id = id, Kind = _ground, X = city.X, Z = city.Z, Radius = 3.2, Height = _ground == "dip" ? -0.7 : _ground == "terrace" ? 0.28 : 1.1, Paid = Cost.MARKS.terrain };
    }

    void HideGroundGhost()
    {
        if (_groundGhost != null && GodotObject.IsInstanceValid(_groundGhost)) _groundGhost.Visible = false;
        _groundGhostKey = null;
    }

    void ShowGroundGhost(Vec2 point, bool fits)
    {
        if (_groundGhost == null || !GodotObject.IsInstanceValid(_groundGhost))
        {
            _groundGhost = new MeshInstance3D { Name = "GroundGhost", TopLevel = true, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            _ghostRoot.AddChild(_groundGhost);
            _groundGhost.GlobalTransform = Transform3D.Identity;
        }
        var key = (_session.Model, (IReadOnlyList<FieldTerrain>)_patches, point, _ground);
        if (!key.Equals(_groundGhostKey))
        {
            _groundGhostKey = key;
            var held = HeldGround(point, "held");
            var (mesh, below) = GroundGhostMesh(held);
            _groundGhost.Mesh = mesh;
            // (A hollow lies under the lawn that is there, which would hide it.)
            _groundGhost.MaterialOverride = new ShaderMaterial { Shader = GroundGhostShader(below), RenderPriority = 1 };
        }
        ((ShaderMaterial)_groundGhost.MaterialOverride).SetShaderParameter("tint", fits ? Kit.Green : new Color(0.88f, 0.26f, 0.22f));
        _groundGhost.Visible = true;
    }

    /// <summary>The ground as it would be with that patch, level walks round the houses and all, as far as the patch reaches.</summary>
    (ArrayMesh Mesh, bool Below) GroundGhostMesh(TerrainPatch held)
    {
        var model = _session.Model;
        var next = Model.CloneModel(model);
        next.Terrain = (next.Terrain ?? new()).Append(held).ToList();
        var ground = FieldTerrain.All(_world.Buildings.Values.Where((house) => house.ResidencePlaceId != model.ResidencePlaceId).Append(next).ToList());
        return GroundGhostMesh(held, _patches, ground);
    }

    static (ArrayMesh Mesh, bool Below) GroundGhostMesh(TerrainPatch held, IReadOnlyList<FieldTerrain> before, IReadOnlyList<FieldTerrain> ground)
    {
        const int Rings = 16, Around = 56;
        var rim = held.Radius + 0.12;
        var at = new Vector3[1 + Rings * Around];
        var below = false;
        Vector3 At(double x, double z)
        {
            var y = Occupy.TerrainHeight(ground, x, z);
            below |= y < Occupy.TerrainHeight(before, x, z) - 0.02;
            return new Vector3((float)x, (float)y + 0.03f, (float)z);
        }
        at[0] = At(held.X, held.Z);
        for (var ring = 1; ring <= Rings; ring++)
            for (var i = 0; i < Around; i++)
            {
                var (sin, cos) = Math.SinCos(Math.Tau * i / Around);
                at[1 + (ring - 1) * Around + i] = At(held.X + cos * rim * ring / Rings, held.Z + sin * rim * ring / Rings);
            }
        var faces = new List<int>(Around * 3 + (Rings - 1) * Around * 6);
        for (var i = 0; i < Around; i++)
        {
            var j = (i + 1) % Around;
            faces.AddRange([0, 1 + i, 1 + j]);
            for (var ring = 1; ring < Rings; ring++)
            {
                int inner = 1 + (ring - 1) * Around, outer = inner + Around;
                faces.AddRange([inner + i, outer + i, outer + j, inner + i, outer + j, inner + j]);
            }
        }
        var normals = new Vector3[at.Length];
        for (var f = 0; f < faces.Count; f += 3)
        {
            var (a, b, c) = (at[faces[f]], at[faces[f + 1]], at[faces[f + 2]]);
            var n = (c - a).Cross(b - a);
            normals[faces[f]] += n; normals[faces[f + 1]] += n; normals[faces[f + 2]] += n;
        }
        var edge = new Vector2[at.Length];
        for (var i = 0; i < at.Length; i++)
        {
            normals[i] = normals[i].Y < 0 ? -normals[i].Normalized() : normals[i].Normalized();
            edge[i] = new Vector2(i == 0 ? 0 : (float)((i - 1) / Around + 1) / Rings, 0);
        }
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = at;
        arrays[(int)Mesh.ArrayType.Normal] = normals;
        arrays[(int)Mesh.ArrayType.TexUV] = edge;
        arrays[(int)Mesh.ArrayType.Index] = faces.ToArray();
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return (mesh, below);
    }

    static Shader GroundGhostShader(bool below) => GroundGhostShaders[below ? 1 : 0] ??= new()
    {
        Code = $$"""
            shader_type spatial;
            render_mode unshaded, cull_disabled, depth_draw_never, blend_mix{{(below ? ", depth_test_disabled" : "")}};
            uniform vec4 tint : source_color = vec4(0.2, 0.7, 0.3, 1.0);
            varying vec3 place;
            varying vec3 up;
            void vertex() {
                place = VERTEX;
                up = NORMAL;
            }
            void fragment() {
                // Lit from one side, whatever the hour, and ruled every half metre: that is what shows its shape.
                float light = 0.62 + 0.55 * clamp(dot(normalize(up), normalize(vec3(-0.5, 0.75, 0.35))), 0.0, 1.0);
                vec2 cell = abs(fract(place.xz * 2.0 + 0.5) - 0.5) / 2.0;
                vec2 wide = fwidth(place.xz) * 0.75 + 0.008;
                float line = 1.0 - min(smoothstep(0.0, wide.x, cell.x), smoothstep(0.0, wide.y, cell.y));
                float rim = smoothstep(0.945, 0.965, UV.x) * (1.0 - smoothstep(0.985, 1.0, UV.x));
                ALBEDO = mix(tint.rgb * light, vec3(1.0), max(line * 0.45, rim * 0.7));
                ALPHA = mix(0.42, 0.75, max(line * 0.5, rim)) * (1.0 - smoothstep(0.985, 1.0, UV.x));
            }
            """,
    };
}

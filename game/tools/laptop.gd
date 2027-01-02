@tool
extends EditorScenePostImport

# The screen's grey tint multiplies the emission texture. Put the same linear
# factor in energy so the lane's additive emission shader gives the same light.
func _post_import(scene: Node) -> Object:
    for node in scene.find_children("*", "MeshInstance3D"):
        for i in node.mesh.get_surface_count():
            var mat = node.mesh.surface_get_material(i) as StandardMaterial3D
            if not mat or mat.resource_name != "laptop_screen" or mat.normal_enabled:
                continue
            if not mat.emission_texture or mat.emission_operator != BaseMaterial3D.EMISSION_OP_MULTIPLY:
                continue
            var tint: Color = mat.emission
            if tint.r != tint.g or tint.g != tint.b:
                continue
            mat.emission_energy_multiplier *= tint.srgb_to_linear().r
            mat.emission = Color.BLACK
            mat.emission_operator = BaseMaterial3D.EMISSION_OP_ADD
            # Match the textured lane shader at load and at first draw.
            # Zero normal scale preserves the screen's original surface normal.
            mat.texture_filter = BaseMaterial3D.TEXTURE_FILTER_LINEAR_WITH_MIPMAPS_ANISOTROPIC
            mat.normal_enabled = true
            mat.normal_scale = 0.0
    return scene

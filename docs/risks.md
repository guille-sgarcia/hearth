# Risks and mitigations

**The visual bar is easy to over-claim.** This environment cannot run Unreal or a Vulkan renderer, so the slice is WebGL2. The meshes are stylized Blender models and still simple: readable clothes, hair, roofs, windows, yards, and a street, not finished sculpts. Do not describe that as the visual bar being met.

**Placeholder generation can quietly become the art path.** The authoring script builds the current stand-ins inside Blender so the sources are `.blend` files. Mitigation: rooms and props load as glTF only; a failed load does not fall back to engine-built rooms. People are the exception and no longer sculpted in Three.js: they are the MakeHuman base mesh, rig and targets (CC0), baked offline by `scripts/bake-human.ts` into the committed `public/models/human.bin` and morphed per person. Only CC0 MakeHuman data is shipped (never its AGPL code, shaders or interface images); clothes, hair and the painted face are Hearth's own code fitted to that body.

**A continuous city can turn into hidden lot loads.** Mitigation: one `World`, chunks as a visibility and later a LOD gate, and a test that two chunks are not both resident when the radius is small. The play radius is large on purpose for this slice.

**Utility scores can become a scripted story.** Mitigation: intents are recomputed from needs, traits, distance, time of day, and affinity. Tests cover hunger, night sleep, work, refusal, and a high-affinity detour. There is no dialogue tree.

**Save files will break as fields grow.** Mitigation: `schemaVersion` is required. Unknown versions throw. New fields need a version bump and a migration, not a silent reshape.

**Thin walls and narrow doors break the grid.** Cells are blocked by rectangle overlap, and door gaps are wider than one cell. The Ash-to-cafe path test guards the front doors.

**Software WebGL hides real frame cost.** A number from this machine is not an Apple Silicon number. Mitigation: report the headless sim cost, which does not depend on the GPU, and treat view frame rate here as a smoke check only.

**Copied furniture will drift from the library file.** The city blend contains placed copies. Mitigation: one Python builder feeds both files today. Before sculpts, switch the city to linked duplicates so a chair is edited once.

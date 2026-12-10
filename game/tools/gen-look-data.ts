// Writes game/core/Sim/Look/LookData.g.json from src/sim/look: the item catalogue, the v1 bridge,
// the swatch sets, the flat render defaults and the shape keys. The look functions are ported by hand
// in game/core/Sim/Look; only the data is generated (with each item's and option's `live` flag from
// support.ts precomputed), so the C# reads exactly what the TypeScript has.
// Run from the repository root: npx tsx game/tools/gen-look-data.ts
import { writeFileSync } from "node:fs";
import { ALL_ITEMS } from "../../src/sim/look/catalogue/index";
import { SWATCHES } from "../../src/sim/look/catalogue/swatches";
import { V1_ITEMS } from "../../src/sim/look/project";
import { COLOUR_MAY_BE_EMPTY, DEFAULT_RENDER } from "../../src/sim/look/render";
import { BODY_KEYS_V1, FACE_KEYS_V1, SHAPE_KEYS, shapeDefault } from "../../src/sim/look/shape-keys";
import { itemLive, optionLive } from "../../src/sim/look/support";
import type { CatalogueItem } from "../../src/sim/look/types";

const item = (it: CatalogueItem) => ({
  ...it,
  live: itemLive(it),
  wearLive: itemLive({ ...it, variants: [] }),
  variants: it.variants?.map((axis) => ({ ...axis, options: axis.options.map((o) => ({ ...o, live: optionLive(o) })) })),
});

const data = {
  items: ALL_ITEMS.map(item),
  bridge: V1_ITEMS.map(item),
  sets: SWATCHES,
  defaultRender: DEFAULT_RENDER,
  shapeKeys: SHAPE_KEYS.map((key) => [key, shapeDefault(key)]),
  bodyKeysV1: BODY_KEYS_V1,
  faceKeysV1: FACE_KEYS_V1,
  colourMayBeEmpty: [...COLOUR_MAY_BE_EMPTY],
};

writeFileSync("game/core/Sim/Look/LookData.g.json", JSON.stringify(data) + "\n");
console.log(`${data.items.length} items, ${data.bridge.length} bridge items, ${SHAPE_KEYS.length} shape keys`);

// Rebuild the home objects: every art/sculta/home/NAME.sculta (with _kit.sculta before it) to
// public/models/props/home/NAME.glb. `npm run model:home` for all of them, or name some:
// `npm run model:home -- bed-plain lamp-fine`. `--check` also reports triangles and size against the budget
// (500 to 6,000 triangles; a few flat things are allowed fewer).
import { execFileSync } from "node:child_process";
import { mkdirSync, mkdtempSync, readFileSync, readdirSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { join, dirname } from "node:path";
import { fileURLToPath } from "node:url";

const root = join(dirname(fileURLToPath(import.meta.url)), "..");
const from = join(root, "art/sculta/home");
const to = join(root, "public/models/props/home");
const args = process.argv.slice(2);
const picked = args.filter((arg) => !arg.startsWith("--"));
const png = args.find((arg) => arg.startsWith("--png="))?.slice(6);
// Set SCULTA to an installed binary to skip npx on every file.
const [command, ...lead] = process.env.SCULTA ? [process.env.SCULTA] : ["npx", "-y", "sculta-3d@0.4.7"];

const kit = readFileSync(join(from, "_kit.sculta"), "utf8");
const names = readdirSync(from).filter((file) => file.endsWith(".sculta") && !file.startsWith("_")).map((file) => file.slice(0, -7)).sort();
for (const name of picked) if (!names.includes(name)) throw new Error(`No art/sculta/home/${name}.sculta`);

function measure(file) {
  const bytes = readFileSync(file);
  const json = JSON.parse(bytes.subarray(20, 20 + bytes.readUInt32LE(12)).toString("utf8"));
  let triangles = 0;
  const min = [Infinity, Infinity, Infinity];
  const max = [-Infinity, -Infinity, -Infinity];
  for (const mesh of json.meshes) {
    for (const part of mesh.primitives) {
      triangles += json.accessors[part.indices].count / 3;
      const box = json.accessors[part.attributes.POSITION];
      for (let i = 0; i < 3; i++) {
        min[i] = Math.min(min[i], box.min[i]);
        max[i] = Math.max(max[i], box.max[i]);
      }
    }
  }
  return { triangles, min, max };
}

mkdirSync(to, { recursive: true });
const work = mkdtempSync(join(tmpdir(), "hearth-home-"));
let failed = 0;
for (const name of picked.length ? picked : names) {
  const source = join(work, `${name}.sculta`);
  writeFileSync(source, `${kit}\n${readFileSync(join(from, `${name}.sculta`), "utf8")}`);
  const out = join(to, `${name}.glb`);
  try {
    // One part, the last: a single mesh with a surface for each material.
    execFileSync(command, [...lead, "eval", "--strict", "--out", out, ...(png ? ["--render", join(png, `${name}.png`), "--view", "iso", "--size", "420"] : []), source], { stdio: ["ignore", "pipe", "pipe"] });
    const { triangles, min, max } = measure(out);
    const size = [0, 1, 2].map((i) => (max[i] - min[i]).toFixed(2)).join(" x ");
    const note = triangles < 500 || triangles > 6000 ? "  (outside 500 to 6,000)" : "";
    console.log(`${name}: ${triangles} triangles, ${size} m, foot at ${min[1].toFixed(3)}${note}`);
  } catch (error) {
    failed++;
    console.error(`${name}: ${(error.stdout ?? "").toString().trim()} ${(error.stderr ?? error.message).toString().trim()}`);
  }
}
if (failed) process.exit(1);

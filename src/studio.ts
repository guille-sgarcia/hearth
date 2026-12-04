/**
 * Figure studio: a plain backdrop for looking at people up close.
 * Open /studio.html. Query: ?shot=body|face|side|back, ?who=0..n, ?pose=rest|stand.
 * ?render={"earL":"hoop","upperArmFat":1} lays a flat render look (any RenderLook keys, JSON) over
 * each chosen look; ?set=key:value does the same one key at a time.
 */
import * as THREE from "three";
import { RoomEnvironment } from "three/addons/environments/RoomEnvironment.js";
import { makeAppearance, randomAppearance, type Appearance } from "./sim/appearance";
import { MATTRESS_ABOVE_FLOOR, REST_JAW, SLEEP_LIE, lieSupport, poseFigure, seatFigure, swingFigure, walkRate, type Pose } from "./view/character";
import { buildFigure, lastBuild, type LookInput } from "./view/figure/build";
import { deformHairPoint } from "./view/figure/hairrig";
import { previewShape } from "./view/figure/preview";
import { landmarkCentre, type WearContext } from "./view/figure/wear/pin";
import { FIGURE_REGIONS, regionOfVertex } from "./view/figure/regions";
import { FACE_ROLL } from "./view/figure/facepaint";
import { AIRBRUSH, FACE_SMOOTH, HOUSE_FACE, MOVE_UNITS, jointOf, loadHumanAsset, type HumanMove } from "./view/figure/human";
import { HOUSE_STYLE } from "./view/figure/person";

const query = new URLSearchParams(window.location.search);
const shot = query.get("shot") ?? "body";

const renderer = new THREE.WebGLRenderer({ antialias: true });
renderer.setPixelRatio(Math.min(2, window.devicePixelRatio));
renderer.setSize(window.innerWidth, window.innerHeight);
renderer.shadowMap.enabled = true;
renderer.shadowMap.type = THREE.PCFSoftShadowMap;
renderer.toneMapping = THREE.ACESFilmicToneMapping;
renderer.toneMappingExposure = 0.9;
document.body.appendChild(renderer.domElement);

const scene = new THREE.Scene();
scene.background = new THREE.Color("#bcd8ee");
scene.fog = new THREE.Fog("#cfe2f0", 14, 40);
const pmrem = new THREE.PMREMGenerator(renderer);
scene.environment = pmrem.fromScene(new RoomEnvironment(), 0.04).texture;
scene.environmentIntensity = 0.3;
scene.add(new THREE.HemisphereLight("#f4f8ff", "#b9c8a0", 0.95));
const sun = new THREE.DirectionalLight("#fff0d8", 1.35);
sun.position.set(2.5, 4, 3.5);
sun.castShadow = !query.has("noshadow");
sun.shadow.mapSize.set(2048, 2048);
sun.shadow.camera.left = -3;
sun.shadow.camera.right = 3;
sun.shadow.camera.top = 3;
sun.shadow.camera.bottom = -1;
sun.shadow.bias = -0.0004;
sun.shadow.normalBias = 0.01;
sun.shadow.radius = 5;
scene.add(sun);
const fill = new THREE.DirectionalLight("#cfe0ff", 0.45);
fill.position.set(-3, 2, 1);
scene.add(fill);
const rim = new THREE.DirectionalLight("#fff6e6", 0.9);
rim.position.set(-1.5, 2.5, -3);
scene.add(rim);
const ground = new THREE.Mesh(new THREE.CircleGeometry(30, 48), new THREE.MeshStandardMaterial({ color: "#6fae3e", roughness: 1 }));
ground.rotation.x = -Math.PI / 2;
ground.receiveShadow = true;
scene.add(ground);

let seed = 7;
const next = () => {
  seed = (seed * 1664525 + 1013904223) >>> 0;
  return seed / 4294967296;
};
const hairPick = query.get("hair");
// Each look has its own face (the face sliders), so no two faces in the studio are alike.
const looks: Appearance[] = [
  makeAppearance({ eye: "#5d7a3c", hair: "long", hairColor: "#b5522a", topStyle: "croptop", top: "#c8202c", topAccent: "#f4f1ec", bottomStyle: "jeans", bottom: "#4a5a7a", shoeStyle: "sneakers", shoes: "#e8e4dc", belt: "pink", necklace: "pendant", freckles: 0.8, eyeSize: 0.75, noseSize: 0.3, lips: 0.55, jaw: 0.3, chin: 0.4, cheeks: 0.55, eyeTilt: 0.6, browArch: 0.7, lipColor: "#d98a7e", lipTint: 0.5, eyeSpacing: 0.55, noseWidth: 0.4, mouthWidth: 0.5 }),
  makeAppearance({ eye: "#4f7fae", hair: "bob", hairColor: "#17120f", skin: "#f6d7c3", topStyle: "sweater", top: "#f2a7c0", bottomStyle: "mini", bottom: "#e86a9a", shoeStyle: "heels", shoes: "#c9416b", weight: 0.3, lips: 0.4, mouthWidth: 0.45, earrings: "hoops", print: "heart", topAccent: "#c9416b", eyeSize: 0.5, eyeSpacing: 0.35, noseSize: 0.2, noseWidth: 0.3, jaw: 0.42, cheeks: 0.7, headSize: 0.4, eyeTilt: 0.65, browArch: 0.35, lipColor: "#c9425a", lipTint: 0.75, chin: 0.4 }),
  makeAppearance({ weight: 0.8, skin: "#f6d7c3", chest: 0.8, hips: 0.8, hair: "long", hairColor: "#efe0b4", topStyle: "cardigan", top: "#f2a7c0", topAccent: "#f4f1ec", bottomStyle: "mini", bottom: "#1f1d22", shoeStyle: "heels", shoes: "#f2a7c0", necklace: "pearls", earrings: "studs", eyeSize: 0.5, lips: 0.72, noseSize: 0.5, noseWidth: 0.6, cheeks: 0.3, chin: 0.2, jaw: 0.7, browArch: 0.85, smile: 0.7, mouthWidth: 0.7, eyeTilt: 0.35, lipColor: "#c4677a", lipTint: 0.55 }),
  makeAppearance({ eye: "#4a2c17", skin: "#6f432b", weight: 0.3, hair: "curls", hairColor: "#17120f", topStyle: "sweater", top: "#e86a9a", bottomStyle: "skirt", bottom: "#b0623a", shoeStyle: "flats", shoes: "#1f1d22", necklace: "chain", earrings: "hoops", eyeSize: 0.55, noseWidth: 0.85, noseSize: 0.55, lips: 0.95, mouthWidth: 0.75, jaw: 0.55, cheeks: 0.8, eyeSpacing: 0.7, eyeTilt: 0.45, browArch: 0.25, lipColor: "#8a3d52", lipTint: 0.45, chin: 0.5 }),
  makeAppearance({ frame: "masculine", skin: "#cf9468", hair: "crop", topStyle: "tee", top: "#2f6f8f", topAccent: "#f4f1ec", print: "star", bottomStyle: "trousers", bottom: "#3a3a40", shoeStyle: "sneakers", shoes: "#c8202c", belt: "brown", lipTint: 0.05, liner: 0.05, blush: 0.05, jaw: 0.7, chin: 0.75, noseSize: 0.6, noseWidth: 0.45, browWeight: 0.75, eyeSize: 0.35, lips: 0.4, cheeks: 0.2, eyeTilt: 0.35, browArch: 0.3 }),
  makeAppearance({ frame: "masculine", skin: "#94603c", hair: "sidepart", hairColor: "#17120f", topStyle: "hoodie", top: "#3f8a5c", bottomStyle: "shorts", bottom: "#8a7a66", shoeStyle: "boots", shoes: "#5a3a22", weight: 0.7, muscle: 0.7, jaw: 0.45, noseWidth: 0.9, noseSize: 0.3, lips: 0.85, eyeSize: 0.65, chin: 0.25, cheeks: 0.75, mouthWidth: 0.8, browArch: 0.65, eyeTilt: 0.7, browWeight: 0.45, headSize: 0.45 }),
  makeAppearance({ hair: "pony", topStyle: "dress", top: "#2c3e6b", topAccent: "#f0c94a", shoeStyle: "heels", shoes: "#1f1d22", skin: "#b57a4f", eyeSize: 0.7, eyeTilt: 0.9, noseSize: 0.4, noseWidth: 0.5, lips: 0.6, jaw: 0.4, chin: 0.7, cheeks: 0.9, eyeSpacing: 0.25, browArch: 0.6, lipColor: "#b8615c", lipTint: 0.55, mouthWidth: 0.45 }),
  makeAppearance({ frame: "masculine", hair: "buzz", topStyle: "collar", top: "#f4f1ec", topAccent: "#2c3e6b", bottomStyle: "jeans", shoeStyle: "boots", shoes: "#3a2619", jaw: 0.3, chin: 0.85, noseSize: 0.9, noseWidth: 0.25, eyeSpacing: 0.3, eyeSize: 0.3, lips: 0.2, ears: 0.65, headSize: 0.6, cheeks: 0.55, eyeTilt: 0.15, browWeight: 0.9, mouthWidth: 0.3 }),
  makeAppearance({ hair: "tie", hairColor: "#8a5a2e", topStyle: "tank", top: "#f0c94a", bottomStyle: "leggings", bottom: "#1f1d22", shoeStyle: "sneakers", shoes: "#e86a9a", muscle: 0.8, eyeSize: 0.4, cheeks: 0.45, noseWidth: 0.35, noseSize: 0.75, lips: 0.3, mouthWidth: 0.55, smile: 0.7, jaw: 0.85, eyeTilt: 0.2, lipColor: "#a8323a", lipTint: 0.35, chin: 0.55 }),
  makeAppearance({ hair: "waves", hairColor: "#5a3a22", topStyle: "tee", top: "#7a5a9a", bottomStyle: "shorts", bottom: "#d9cdb8", shoeStyle: "barefoot", eyeSize: 0.9, noseSize: 0.1, lips: 0.7, jaw: 0.1, eyeSpacing: 0.55, chin: 0.25, cheeks: 0.35, browArch: 0.8, lipColor: "#c9425a", lipTint: 0.3, noseWidth: 0.2, mouthWidth: 0.4 }),
  randomAppearance(next),
  randomAppearance(next),
];
const who = query.get("who");
const from = Number(query.get("from") ?? 0);
const vary = query.get("vary");
const chosen: LookInput[] = (vary
  ? [0, 1, 2].map(() => ({ ...looks[Number(who ?? 0) % looks.length] }))
  : who === null ? looks.slice(from, from + 4) : [looks[Number(who) % looks.length]]).map((look) => ({ ...look }));
if (query.has("render")) {
  try {
    const render = JSON.parse(query.get("render")!) as Partial<LookInput>;
    for (const look of chosen) Object.assign(look, render);
  } catch (error) {
    console.error(`?render is not JSON: ${String(error)}`);
  }
}
if (hairPick) for (const look of chosen) look.hair = hairPick as Appearance["hair"];
// ?set=weight:1,frame:masculine overrides appearance keys; ?vary=weight:0:1 spreads one slider across the row.
for (const pair of (query.get("set") ?? "").split(",").filter(Boolean)) {
  const [key, value] = pair.split(":");
  for (const look of chosen) (look as Record<string, unknown>)[key] = Number.isNaN(Number(value)) ? value : Number(value);
}
if (vary) {
  const [key, lo, hi] = vary.split(":");
  chosen.forEach((look, i) => ((look as Record<string, unknown>)[key] = Number(lo) + ((Number(hi) - Number(lo)) * i) / Math.max(1, chosen.length - 1)));
}

// For tuning the house face: ?house=feminine.nose-volume-decr:0.3,masculine.chin-bones-incr:0.2 sets
// HOUSE_FACE entries (0 removes one), and ?style=head:1.2,eyes:1.3 sets HOUSE_STYLE.
for (const pair of (query.get("house") ?? "").split(",").filter(Boolean)) {
  const [key, value] = pair.split(":");
  const [frame, name] = key.split(".") as ["feminine" | "masculine", string];
  if (Number(value)) HOUSE_FACE[frame][name] = Number(value);
  else delete HOUSE_FACE[frame][name];
}
// ?airbrush=radius:strength:feminine and ?abmask=lidIn:lidOut:lipIn:lipOut:noseKeep tune the airbrushed face (human.ts).
if (query.has("airbrush")) [AIRBRUSH.radius, AIRBRUSH.strength, AIRBRUSH.feminine = AIRBRUSH.feminine] = query.get("airbrush")!.split(":").map(Number);
if (query.has("abmask")) AIRBRUSH.masks = query.get("abmask")!.split(":").map(Number);
if (query.has("abfront")) AIRBRUSH.front = query.get("abfront")!.split(":").map(Number) as [number, number];
// ?roll=width:tall:depth tunes the face's broad radial falloff (facepaint.ts).
if (query.has("roll")) [FACE_ROLL.width, FACE_ROLL.tall, FACE_ROLL.depth] = query.get("roll")!.split(":").map(Number);
if (query.has("smooth")) FACE_SMOOTH.rounds = Number(query.get("smooth"));
if (query.has("nsmooth")) FACE_SMOOTH.normals = Number(query.get("nsmooth"));
if (query.has("fsmooth")) FACE_SMOOTH.feminine = Number(query.get("fsmooth"));
if (query.has("undereye")) FACE_SMOOTH.underEye = query.get("undereye")!.split(":").map(Number) as [number, number];
if (query.has("uepatch")) FACE_SMOOTH.underEyePatch = query.get("uepatch")!.split(":").map(Number);
if (query.has("keep")) FACE_SMOOTH.keep = Number(query.get("keep"));
if (query.has("lips")) FACE_SMOOTH.lips = query.get("lips")!.split(":").map(Number) as [number, number, number];
if (query.has("eyering")) FACE_SMOOTH.eyeRing = query.get("eyering")!.split(":").map(Number) as [number, number, number];
if (query.has("lowlid"))FACE_SMOOTH.lowLid = query.get("lowlid")!.split(":").map(Number) as [number, number];
// ?units=smile:expr-smile*0.7+mouth-angles-up*0.5 sets what a face move is made of.
for (const pair of (query.get("units") ?? "").split(",").filter(Boolean)) {
  const [move, recipe] = pair.split(":") as [HumanMove, string];
  MOVE_UNITS[move] = recipe.split("+").map((part) => {
    const [name, k] = part.split("*");
    return [name, Number(k ?? 1)] as [string, number];
  });
}
for (const pair of (query.get("style") ?? "").split(",").filter(Boolean)) {
  const [key, value] = pair.split(":");
  (HOUSE_STYLE as Record<string, number>)[key] = Number(value);
}

// ?head=pitch:yaw:roll turns the head (radians, shared between neck and head bones: + pitch looks
// down, + yaw to the person's left, + roll drops the right ear), after the pose. In a ?strip,
// ?wave=yaw:roll:rate shakes and rocks the head about that (amplitudes in radians, rate in Hz).
const headTurn = (query.get("head") ?? "0:0:0").split(":").map(Number);
const headWave = (query.get("wave") ?? "0:0:1").split(":").map(Number);
function tiltHead(figure: ReturnType<typeof buildFigure>, t: number): void {
  const wave = Math.sin(t * Math.PI * 2 * (headWave[2] || 1));
  const pitch = headTurn[0] || 0, yaw = (headTurn[1] || 0) + (headWave[0] || 0) * wave, roll = (headTurn[2] || 0) + (headWave[1] || 0) * wave;
  if (!pitch && !yaw && !roll) return;
  for (const bone of [figure.bones[3], figure.bones[4]]) {
    bone.rotation.x += pitch / 2;
    bone.rotation.y += yaw / 2;
    bone.rotation.z += roll / 2;
  }
}

// The head bone sits at the jaw, a little below the middle of the face: aim the head shots up from it.
const rawAim = new THREE.Vector3(0, -0.06, 0);
loadHumanAsset().then(run, (error) => console.error(error));

function run(): void {
const t0 = performance.now();
chosen.forEach((look, i) => {
  const figure = buildFigure(look);
  console.log(`buildFigure ${i}: ${JSON.stringify(lastBuild)}`);
  figure.group.traverse((o) => {
    const p = (o as THREE.Mesh).geometry?.getAttribute("position");
    if (p && !(p.array as Float32Array).every(Number.isFinite)) console.error(`non-finite positions in ${o.name || o.type}`);
  });
  // ?pose=bed lays the person down as the game holds a sleeper on a mattress ("sleep" lays the body down
  // about the hips, the wrapper level), on a mattress drawn here; ?pose=bednap on the side.
  const posed = query.get("pose");
  if (posed === "bed" || posed === "bednap") {
    poseFigure(figure, posed === "bed" ? "sleep" : "nap", 0, 0, 0);
    figure.group.updateMatrixWorld(true);
    const support = lieSupport(figure);
    figure.group.position.y = MATTRESS_ABOVE_FLOOR - support.y;
    if (i === 0) {
      const cloth = new THREE.MeshStandardMaterial({ color: "#f1ede6", roughness: 0.95 });
      const mattress = new THREE.Mesh(new THREE.BoxGeometry(1.0, MATTRESS_ABOVE_FLOOR, 2.1), cloth);
      mattress.position.set(0, MATTRESS_ABOVE_FLOOR / 2, -0.3);
      mattress.receiveShadow = true;
      scene.add(mattress);
    }
  }
  const pose = (posed === "bed" || posed === "bednap" ? "rest" : posed ?? "idle") as Pose | "rest";
  // Sleep here is the upright lying frame pitched back below, as the creator draws it
  // ("sleep" itself already lays the body down, and the pitch would turn it over).
  if (pose !== "rest" && pose !== "idle") poseFigure(figure, pose === "sleep" ? "lie" : pose, i * 2.3 + Number(query.get("phase") ?? 0), pose === "walk" ? 0.8 : 0, 0);
  if (pose === "sit") seatFigure(figure, 0.46);
  // Sleep is drawn lying on the back, as the game lays the person down on a bed (here 0.45 m up).
  if (pose === "sleep") {
    figure.group.rotation.x = SLEEP_LIE;
    figure.group.position.y = 0.45;
  }
  if (pose === "idle") poseFigure(figure, "idle", i * 2.3, 0, Number(query.get("manner") ?? (i + from) % 4));
  // ?arm=1.2 raises both arms out to the sides by that much (radians), to look at the shoulders.
  if (query.has("arm")) {
    figure.bones[5].rotation.z += Number(query.get("arm"));
    figure.bones[8].rotation.z -= Number(query.get("arm"));
  }
  // ?turn=y,x,z turns the head (radians) on top of the pose, ?neck=y,x,z the neck: to see how the hair answers.
  const turnHead = () => {
    for (const [key, bone] of [["turn", 4], ["neck", 3]] as const) {
      if (!query.has(key)) continue;
      // (Missing angles are 0: "?turn=0.5" alone turned the head by NaN, and it vanished.)
      const [ry = 0, rx = 0, rz = 0] = query.get(key)!.split(",").map((v) => Number(v) || 0);
      figure.bones[bone].rotation.y += ry;
      figure.bones[bone].rotation.x += rx;
      figure.bones[bone].rotation.z += rz;
    }
  };
  turnHead();
  ((window as unknown as { __turns: (() => void)[] }).__turns ??= []).push(turnHead);
  tiltHead(figure, 0);
  // Turn hems with the legs under them, as the game does every frame.
  figure.settle();
  const expr = (query.get("expr") ?? "rest").split(",");
  figure.express("jaw", query.has("jaw") ? Number(query.get("jaw")) : expr.includes("talk") ? 0.6 : expr.includes("oh") ? 0.2 : REST_JAW);
  figure.express("smile", expr.includes("smile") ? 1 : expr.includes("talk") ? 0.4 : 0);
  figure.express("frown", expr.includes("frown") ? 1 : 0);
  // (An "oh" lifts the brows only a little: fully raised it read surprised and caricatured.)
  figure.express("browUp", expr.includes("up") ? 1 : expr.includes("oh") ? 0.3 : 0);
  figure.express("browDown", expr.includes("angry") ? 1 : 0);
  // (An "oh" is mostly rounded lips over a jaw only a third open: the jaw unit, opened far, everts
  // the lips into a ring and bares both rows of teeth.)
  figure.express("pucker", expr.includes("pucker") ? 0.8 : expr.includes("oh") ? 1 : 0);
  // ?blink shuts the lids, as a blink does at its middle.
  if (query.has("blink")) figure.blink(Number(query.get("blink") || 1));
  // ?hide=body,hair,... hides meshes by name (face = the head's skin); ?debug=normals|flat shows
  // normals, or plain grey shading, in place of each skin material, to find seams.
  const hide = (query.get("hide") ?? "").split(",").filter(Boolean);
  const debug = query.get("debug");
  figure.group.traverse((o) => {
    const mesh = o as THREE.Mesh;
    if (!mesh.isMesh && o.name && hide.includes(o.name)) o.visible = false;
    if (!mesh.isMesh) return;
    const name = mesh.name || (mesh.geometry.getAttribute("faceUv") ? "face" : "");
    if (hide.includes(name)) mesh.visible = false;
    if (debug && (name === "face" || name === "body")) {
      const skinned = (mesh as THREE.SkinnedMesh).isSkinnedMesh;
      mesh.material = debug === "normals" ? new THREE.MeshNormalMaterial() : new THREE.MeshStandardMaterial({ color: "#b0b0b0", roughness: 0.8 });
      void skinned;
    }
  });
  // ?regions paints the skin by sculpt region (regions.ts), one colour each.
  if (query.has("regions")) {
    const body = figure.group.getObjectByName("body") as THREE.SkinnedMesh;
    const count = body.geometry.getAttribute("position").count;
    const colors = new Float32Array(count * 3);
    const tint = new THREE.Color();
    for (let r = 0; r < count; r++) {
      const at = FIGURE_REGIONS.indexOf(regionOfVertex(figure, r) ?? "neck");
      tint.setHSL((at * 0.381) % 1, 0.65, 0.55);
      colors.set([tint.r, tint.g, tint.b], r * 3);
    }
    body.geometry.setAttribute("color", new THREE.BufferAttribute(colors, 3));
    body.material = new THREE.MeshLambertMaterial({ vertexColors: true });
  }
  // ?preview={"upperArmFat":1} shows the body-only drag preview of a shape change (preview.ts).
  if (query.has("preview")) previewShape(figure, { ...look, ...(JSON.parse(query.get("preview")!) as Partial<LookInput>) });
  figure.group.position.x = (i - (chosen.length - 1) / 2) * 0.85;
  scene.add(figure.group);
  ((window as unknown as { __figures: unknown[] }).__figures ??= []).push(figure);
});
console.log(`built ${chosen.length} in ${(performance.now() - t0).toFixed(0)} ms`);
// ?retime times rebuilds of the first person after the kinds of change the look editor makes.
if (query.has("retime")) {
  const base = chosen[0];
  const changes: [string, Partial<LookInput>][] = [
    ["same look", {}],
    ["hair", { hair: base.hair === "bob" ? "long" : "bob" }],
    ["hair colour", { hairColor: "#3a2a20" }],
    ["top style", { topStyle: base.topStyle === "tee" ? "sweater" : "tee" }],
    ["shoes", { shoeStyle: base.shoeStyle === "boots" ? "sneakers" : "boots" }],
    ["weight", { weight: Math.min(1, base.weight + 0.2) }],
    ["legs", { legs: Math.max(0, base.legs - 0.2) }],
    ["jaw", { jaw: Math.max(0, base.jaw - 0.2) }],
  ];
  for (const [name, change] of changes) {
    const figure = buildFigure({ ...base, ...change });
    console.log(`buildFigure retime ${name}: ${JSON.stringify(lastBuild)}`);
    figure.dispose();
  }
}

const camera = new THREE.PerspectiveCamera(30, window.innerWidth / window.innerHeight, Number(query.get("near") ?? 0.05), 50);
if (shot === "face") {
  camera.position.set(0.14, 1.62, 0.8);
  camera.lookAt(0, 1.6, 0);
} else if (shot === "profile") {
  camera.position.set(1.0, 1.6, 0.25);
  camera.lookAt(0, 1.58, 0.02);
} else if (shot === "side") {
  camera.position.set(4.2, 1.2, 0.4);
  camera.lookAt(0, 0.95, 0);
} else if (shot === "back") {
  camera.position.set(-0.8, 1.3, -4.6);
  camera.lookAt(0, 0.95, 0);
} else if (shot === "chest") {
  camera.position.set(0.12, 1.42, 0.75);
  camera.lookAt(0, 1.36, 0);
} else if (shot === "feet") {
  // (?zoom=2 comes twice as close.)
  const zoom = Number(query.get("zoom") ?? 1) || 1;
  camera.position.set(0.5 / zoom, 0.08 + 0.34 / zoom, 1.25 / zoom);
  camera.lookAt(0, 0.08, 0);
} else if (shot === "above") {
  // ?shot=above: from above and a little to the foot end, for the lying sleeper.
  camera.position.set(0.9, 2.6, 1.3);
  camera.lookAt(0, 0.45, -0.75);
} else if (shot === "bust") {
  camera.position.set(0.35, 1.5, 1.9);
  camera.lookAt(0, 1.4, 0);
} else {
  camera.position.set(0.6, 1.25, 4.8);
  camera.lookAt(0, 0.92, 0);
}
if (shot === "face" && chosen.length === 1) {
  // Aim at the head, whatever the person's height.
  const first = (window as unknown as { __figures: ReturnType<typeof buildFigure>[] }).__figures[0];
  first.group.updateMatrixWorld(true);
  const at = first.bones[4].getWorldPosition(new THREE.Vector3()).add(rawAim);
  camera.position.set(at.x + 0.14, at.y + 0.13, 0.8);
  camera.lookAt(at.x, at.y + 0.11, 0);
}
if (shot === "profile" && chosen.length === 1) {
  // Aim at the head, whatever the person's height.
  const first = (window as unknown as { __figures: ReturnType<typeof buildFigure>[] }).__figures[0];
  first.group.updateMatrixWorld(true);
  const at = first.bones[4].getWorldPosition(new THREE.Vector3()).add(rawAim);
  camera.position.set(at.x + 0.78, at.y + 0.08, at.z + 0.2);
  camera.lookAt(at.x, at.y + 0.06, at.z + 0.02);
}
if (shot === "top" && chosen.length === 1) {
  // From above, to look over the hair.
  const first = (window as unknown as { __figures: ReturnType<typeof buildFigure>[] }).__figures[0];
  first.group.updateMatrixWorld(true);
  const at = first.bones[4].getWorldPosition(new THREE.Vector3()).add(rawAim);
  camera.position.set(at.x + 0.05, at.y + 0.75, 0.35);
  camera.lookAt(at.x, at.y + 0.1, 0);
}
if ((shot === "close" || shot === "three" || shot === "side3" || shot === "back3") && chosen.length === 1) {
  // ?shot=close: the face filling the frame; three: a three-quarter view; side3: a true profile, close.
  const first = (window as unknown as { __figures: ReturnType<typeof buildFigure>[] }).__figures[0];
  first.group.updateMatrixWorld(true);
  const at = first.bones[4].getWorldPosition(new THREE.Vector3()).add(rawAim);
  const look = new THREE.Vector3(at.x, at.y + 0.11, at.z + 0.02);
  const dir = shot === "close" ? new THREE.Vector3(0.1, 0.06, 1) : shot === "three" ? new THREE.Vector3(0.75, 0.08, 1) : shot === "back3" ? new THREE.Vector3(-0.35, 0.15, -1) : new THREE.Vector3(1, 0.02, 0);
  // back3: the back of the head and the hair down to the waist.
  if (shot === "back3") look.y -= 0.16;
  // ?zoom=2 comes twice as close, ?dy= raises the point looked at (metres), for detail.
  const zoom = Number(query.get("zoom") ?? 1) || 1;
  look.y += Number(query.get("dy") ?? 0);
  camera.position.copy(look).addScaledVector(dir.normalize(), (shot === "back3" ? 1.1 : 0.5) / zoom);
  camera.lookAt(look);
}
if (shot === "hand" && chosen.length === 1) {
  // ?shot=hand: the left hand (?side=r the right), close, from in front and to its side (?az= turns round it).
  const first = (window as unknown as { __figures: ReturnType<typeof buildFigure>[] }).__figures[0];
  first.group.updateMatrixWorld(true);
  // (?bone=13 looks at the left foot instead, ?bone=12 the knee.)
  const at = first.bones[Number(query.get("bone") ?? (query.get("side") === "r" ? 10 : 7))].getWorldPosition(new THREE.Vector3());
  at.y -= query.has("bone") ? 0.02 : 0.06;
  const az = Number(query.get("az") ?? 0.5) * (query.get("side") === "r" ? -1 : 1);
  const zoom = Number(query.get("zoom") ?? 1) || 1;
  camera.position.set(at.x + Math.sin(az) * 0.45 / zoom, at.y + 0.08 / zoom, at.z + Math.cos(az) * 0.45 / zoom);
  camera.lookAt(at);
}
// ?shot=ear (&side=r): one ear close, from its side and a little to the front (?az= degrees round
// it toward the face, ?zoom=). ?shot=neck (&az= degrees: 0 the front, 90 the left side, 180 the
// back): the neck and the collarbones, for a necklace.
if ((shot === "ear" || shot === "neck") && chosen.length === 1) {
  const first = (window as unknown as { __figures: ReturnType<typeof buildFigure>[] }).__figures[0];
  first.group.updateMatrixWorld(true);
  const zoom = Number(query.get("zoom") ?? 1) || 1;
  const az = (Number(query.get("az") ?? (shot === "ear" ? 20 : 0)) * Math.PI) / 180;
  let at: THREE.Vector3, dir: THREE.Vector3, far: number;
  if (shot === "ear") {
    const side = query.get("side") === "r" ? -1 : 1;
    const wear = first.group.userData.wear as WearContext;
    const lobe = landmarkCentre(wear.person, side === 1 ? "earLobeL" : "earLobeR");
    const joint = jointOf(wear.person.human, "head");
    at = new THREE.Vector3(lobe[0] - joint[0], lobe[1] - joint[1] + 0.012 + Number(query.get("dy") ?? 0), lobe[2] - joint[2]).applyMatrix4(first.bones[4].matrixWorld);
    dir = new THREE.Vector3(side * Math.cos(az), 0.08, Math.sin(az));
    far = 0.17;
  } else {
    at = first.bones[3].getWorldPosition(new THREE.Vector3()).add(new THREE.Vector3(0, -0.05 + Number(query.get("dy") ?? 0), 0));
    dir = new THREE.Vector3(Math.sin(az), 0.25, Math.cos(az));
    far = 0.5;
  }
  camera.position.copy(at).addScaledVector(dir.normalize(), far / zoom);
  camera.lookAt(at);
}
// ?cam=x,y,z,tx,ty,tz puts the camera anywhere, looking at a point (metres).
if (query.has("cam")) {
  const [x, y, z, tx, ty, tz] = query.get("cam")!.split(",").map(Number);
  camera.position.set(x, y, z);
  camera.lookAt(tx, ty, tz);
}
// The hair and hems hang as the game leaves them a moment after the pose is taken: ?settle=N runs N
// frames of their swing first (default 40; ?settle=0 shows them as built).
{
  const frames = Number(query.get("settle") ?? 40);
  for (const figure of (window as unknown as { __figures: ReturnType<typeof buildFigure>[] }).__figures) {
    for (let i = 0; i < frames; i++) swingFigure(figure, figure.group, figure.group.rotation.y, 1 / 60);
  }
}
// ?rigoff=caps,floor,push turns off, for this still, a part of how the rigged hair is kept out of the body:
// each vertex pushed out of the proxies, or above the pillow, or the hair round each link moved out as one.
for (const part of (query.get("rigoff") ?? "").split(",").filter(Boolean)) {
  for (const figure of (window as unknown as { __figures: ReturnType<typeof buildFigure>[] }).__figures) {
    const u = figure.swing.hair?.uniforms;
    if (!u) continue;
    if (part === "caps") for (let i = 1; i < u.caps.length; i += 2) u.caps[i].w = 0;
    if (part === "floor") u.floor.set(0, 1, 0, -1e4);
    if (part === "push") for (const p of u.push) p.set(0, 0, 0, 0);
  }
}
// ?rigjs bends the rigged hair on the CPU (deformHairPoint) instead of in its shader, to check the two agree.
if (query.has("rigjs")) {
  for (const figure of (window as unknown as { __figures: ReturnType<typeof buildFigure>[] }).__figures) {
    const rig = figure.swing.hair;
    if (!rig) continue;
    const u = rig.uniforms;
    const v = new THREE.Vector3(), out = new THREE.Vector3();
    for (const name of ["hair", "hair-locks"]) {
      const mesh = figure.group.getObjectByName(name) as THREE.Mesh | undefined;
      const att = mesh?.geometry.getAttribute("hairRig");
      if (!mesh || !att) continue;
      const pos = mesh.geometry.getAttribute("position") as THREE.BufferAttribute;
      const bent = new Float32Array(pos.count * 3);
      for (let i = 0; i < pos.count; i++) {
        deformHairPoint(u, [att.getX(i), att.getY(i), att.getZ(i), att.getW(i)], v.fromBufferAttribute(pos, i), out);
        bent.set([out.x, out.y, out.z], i * 3);
      }
      mesh.geometry.setAttribute("position", new THREE.BufferAttribute(bent, 3));
      mesh.geometry.computeBoundingSphere();
    }
    // (And the shader then bends nothing.)
    for (let i = 0; i < u.links.length; i += 2) {
      u.links[i].set(0, 0, 0, 1);
      u.links[i + 1].set(0, 0, 0, 0);
    }
    for (let i = 1; i < u.caps.length; i += 2) u.caps[i].w = 0;
    u.floor.set(0, 1, 0, -1e4);
  }
}
renderer.render(scene, camera);

// ?play=N keeps N frames of the pose in motion (?fps=15, ?speed=m/s walks the person forward with the
// camera following), each with the swing run between, into window.__frames: to look at motion as a strip.
if (query.has("play")) {
  const figures = (window as unknown as { __figures: ReturnType<typeof buildFigure>[] }).__figures;
  const turns = (window as unknown as { __turns: (() => void)[] }).__turns;
  const pose = (query.get("pose") ?? "walk") as Pose;
  const fps = Number(query.get("fps") ?? 15);
  const speed = Number(query.get("speed") ?? (pose === "walk" ? 1.3 : 0));
  const total = Number(query.get("play") || 12);
  const frames: string[] = [];
  const phases = figures.map((_, i) => i * 2.3 + Number(query.get("phase") ?? 0));
  for (let f = 0; f < total; f++) {
    const dt = 1 / fps;
    figures.forEach((figure, i) => {
      phases[i] += dt * walkRate(figure, speed);
      poseFigure(figure, pose, phases[i], pose === "walk" ? Math.min(1.4, speed / 1.2) : 0, 0);
      if (pose === "sit") seatFigure(figure, 0.46);
      turns[i]?.();
      // (The walk carries the person on smoothly through the frame, as the game does each frame.)
      for (let sub = 0; sub < 4; sub++) {
        figure.group.position.z += (speed * dt) / 4;
        swingFigure(figure, figure.group, figure.group.rotation.y, dt / 4);
      }
    });
    camera.position.z += speed * dt;
    renderer.render(scene, camera);
    frames.push(renderer.domElement.toDataURL("image/jpeg", 0.85));
  }
  (window as unknown as { __frames: string[] }).__frames = frames;
}

// ?demo plays a short scripted scene and keeps each frame, to check motion: a
// walk, a stop, a turn of the head, and a few words.
if (query.has("demo")) {
  const figure = (window as unknown as { __figures: ReturnType<typeof buildFigure>[] }).__figures[0];
  const wrapper = new THREE.Group();
  scene.add(wrapper);
  wrapper.add(figure.group);
  figure.group.position.set(0, 0, 0);
  const frames: string[] = [];
  const fps = 15;
  const total = Number(query.get("demo") || 60);
  let x = -1.3, phase = 0, yaw = Math.PI / 2;
  for (let i = 0; i < total; i++) {
    const t = i / fps;
    const dt = 1 / fps;
    const walking = t < 1.5;
    const speed = walking ? 1.7 : 0;
    x += speed * dt;
    phase += dt * walkRate(figure, speed);
    // After stopping, turn to face the camera, then speak.
    const turned = Math.min(1, Math.max(0, (t - 1.7) / 0.5));
    yaw = Math.PI / 2 * (1 - turned * turned * (3 - 2 * turned));
    const talking = t > 2.5;
    wrapper.position.set(x, 0, 0);
    wrapper.rotation.y = yaw;
    const sitting = query.get("then") === "sit" && t > 2.2;
    poseFigure(figure, walking ? "walk" : sitting ? "sit" : talking ? "talk" : "idle", phase, walking ? 0.8 : 0, 0);
    if (sitting) figure.bones[0].position.y = 0.46 / figure.plan.marks.scale + figure.plan.marks.sitHeight;
    // Physics runs in smaller steps than the frames kept.
    for (let sub = 0; sub < 4; sub++) swingFigure(figure, wrapper, yaw, dt / 4);
    const beat = Math.max(0, Math.sin(t * 9) * 0.6 + Math.sin(t * 23 + 1.3) * 0.4);
    figure.express("jaw", talking ? REST_JAW + 0.6 * beat : REST_JAW);
    figure.express("smile", talking ? 0.5 : 0.25);
    figure.express("browUp", talking ? Math.max(0, Math.sin(t * 2.6)) * 0.7 : 0);
    figure.gaze(talking ? Math.sin(t * 3) * 0.08 : 0, 0);
    if (query.get("shot") === "face") {
      camera.position.set(x + 0.1, 1.6, 0.95);
      camera.lookAt(x, 1.58, 0);
    } else if (query.get("shot") === "seat") {
      camera.position.set(x + 1.6, 0.9, 1.5);
      camera.lookAt(x, 0.6, 0);
    } else {
      camera.position.set(x * 0.6 + 0.3, 1.25, 3.4);
      camera.lookAt(x * 0.6, 1.0, 0);
    }
    renderer.render(scene, camera);
    frames.push(renderer.domElement.toDataURL("image/jpeg", 0.85));
  }
  (window as unknown as { __frames: string[] }).__frames = frames;
}
// ?strip=12 steps the first person through its ?pose in place (?speed=1.4 m/s for a walk; ?fps=15,
// ?warm=8 frames run first and not kept, ?every=1 keeps every frame), the swinging pieces running
// as in the game, the camera held as the shot set it; with ?wave it shakes or rocks the head. The
// frames are kept in window.__frames, to look at motion as a strip.
if (query.has("strip")) {
  const figure = (window as unknown as { __figures: ReturnType<typeof buildFigure>[] }).__figures[0];
  const wrapper = new THREE.Group();
  wrapper.position.copy(figure.group.position);
  wrapper.rotation.copy(figure.group.rotation);
  const lift = figure.group.position.y;
  figure.group.position.set(0, 0, 0);
  figure.group.rotation.set(0, 0, 0);
  scene.add(wrapper);
  wrapper.add(figure.group);
  wrapper.position.y = lift;
  const pose = (query.get("pose") ?? "idle") as Pose | "rest";
  const fps = Number(query.get("fps") ?? 15);
  const speed = pose === "walk" ? Number(query.get("speed") ?? 1.4) : 0;
  const warm = Number(query.get("warm") ?? 8), every = Math.max(1, Number(query.get("every") ?? 1));
  const total = Number(query.get("strip") || 12);
  const frames: string[] = [];
  let phase = Number(query.get("phase") ?? 0);
  for (let i = -warm; i < total * every; i++) {
    const dt = 1 / fps;
    const t = (i + warm) * dt;
    phase += dt * walkRate(figure, speed);
    if (pose !== "rest") poseFigure(figure, pose, phase, pose === "walk" ? 0.8 : 0, 0);
    if (pose === "sit") seatFigure(figure, 0.46);
    tiltHead(figure, t);
    for (let sub = 0; sub < 4; sub++) swingFigure(figure, wrapper, wrapper.rotation.y, dt / 4);
    if (i < 0 || i % every) continue;
    renderer.render(scene, camera);
    frames.push(renderer.domElement.toDataURL("image/jpeg", 0.9));
  }
  (window as unknown as { __frames: string[] }).__frames = frames;
}
(window as unknown as { __studio: boolean }).__studio = true;
}

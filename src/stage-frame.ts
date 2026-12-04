import * as THREE from "three";
import type { World } from "./sim/types";
import { approachOf, clipFor, ENTER_SECONDS, EXIT_SECONDS, offersFor } from "./sim/object-actions";
import { overlayLook, setLook, setWearing } from "./sim/look/apply";

/**
 * Debug frames for looking at a person in one of the game's own activities (never used in play):
 *  - `?act=<objectId>:<offerId>[:<stage>[:<seconds>]]` holds the player in that use (stage "hold" by
 *    default, or "enter"/"exit" that many seconds in), the clock stopped;
 *  - `?act=<objectId>/<offerId>&at=<enter|hold|exit>[:<fraction of the stage>]`: the same, the moment
 *    given as a fraction of the stage's length;
 *  - `?who=<agentId>` puts that person's look and clothes on the player;
 *  - `?wear={json}` lays these look keys over the player's (`{"hair":"bob","earL":"hoop"}`);
 *  - `?view=yaw:pitch:distance[:dy]` frames the camera on the player's head (dy raises the point looked at).
 *  - `?cam=<side|front|back|other>[,distance[,pitch[,height]]]` frames the camera across the staged use (main.ts).
 */
type Staged = { objectId: string; stage: "enter" | "hold" | "exit"; time: number; x: number; z: number };

let staged: Staged | null = null;
/** The `view=` framing of the last staging. */
let framing: string | null = null;

function query(): URLSearchParams {
  return new URLSearchParams(typeof location === "undefined" ? "" : location.search);
}

/** Set up the frame the URL asks for (call once, on a fresh world). */
export function stageAct(world: World, params: URLSearchParams = query()): void {
  staged = null;
  framing = params.get("view");
  const player = world.agents.find((agent) => agent.role === "player");
  if (!player) return;
  const who = world.agents.find((agent) => agent.id === params.get("who"));
  if (who && who !== player) {
    setLook(player, who.look);
    setWearing(player, who.wearing);
  }
  if (params.has("wear")) {
    try {
      overlayLook(player, JSON.parse(params.get("wear")!) as Partial<typeof player.appearance>);
    } catch (error) {
      console.error(`?wear is not JSON: ${String(error)}`);
    }
  }
  const act = params.get("act");
  if (!act) return;
  const slashed = act.includes("/");
  const [objectId, offerId, stageText = "hold", secondsText = "0"] = slashed ? act.split("/") : act.split(":");
  const object = world.objects.find((item) => item.id === objectId);
  if (!object) return;
  const offer = offersFor(object).find((item) => item.id === offerId) ?? offersFor(object)[0];
  if (!offer) return;
  const clip = offer.clip ?? clipFor(offer.verb);
  let stage: Staged["stage"];
  let time: number;
  if (slashed) {
    const [stageName, fraction] = (params.get("at") ?? "hold").split(":");
    stage = stageName === "enter" || stageName === "exit" ? stageName : "hold";
    const amount = Number(fraction ?? 0) || 0;
    time = stage === "enter" ? ENTER_SECONDS[clip] * amount : stage === "exit" ? EXIT_SECONDS[clip] * amount : 0;
  } else {
    stage = stageText === "enter" || stageText === "exit" ? stageText : "hold";
    time = Number(secondsText) || 0;
  }
  world.clock.timeScale = 0;
  // Everyone else out of the way, and nothing left held by anyone.
  for (const item of world.objects) if (item.occupantId) item.occupantId = null;
  for (const agent of world.agents) {
    if (agent.id === player.id) continue;
    agent.action = null;
    agent.x = -40;
    agent.z = -40;
  }
  const at = approachOf(world, object, player.id, clip);
  player.x = at.x;
  player.z = at.z;
  player.story = object.story ?? 0;
  player.yaw = Math.atan2(object.x - at.x, object.z - at.z);
  object.occupantId = player.id;
  player.action = { type: "use", objectId: object.id, verb: offer.verb, clip, remaining: 1e6, stage, stageTime: time, label: offer.label, untilRested: false };
  staged = { objectId: object.id, stage, time, x: at.x, z: at.z };
}

/** The piece the staged use is at, if a use is staged. */
export function stagedPiece(): string | null {
  return staged?.objectId ?? null;
}

/** Keep the staged use where it was frozen (the stage clock runs on real seconds); call every frame. */
export function holdStage(world: World): void {
  const held = staged;
  if (!held) return;
  const player = world.agents.find((agent) => agent.role === "player");
  const action = player?.action;
  if (!player || action?.type !== "use" || action.objectId !== held.objectId) return;
  action.stage = held.stage;
  action.stageTime = held.time;
  action.remaining = 1e6;
  player.x = held.x;
  player.z = held.z;
}

type Framable = {
  camera: { yaw: number; pitch: number; distance: number; targetDistance: number };
  lookAt: THREE.Vector3 | null;
  mark: THREE.Object3D;
  characters: Map<string, { figure: { bones: THREE.Object3D[] } | null }>;
};

/** `?view=`: hold the camera on the player's head (call every frame; cheap). */
export function frameStage(view: Framable, world: World): void {
  if (!framing) return;
  const [yaw, pitch, distance, dy = "0"] = framing.split(":").map(Number);
  view.camera.yaw = yaw;
  view.camera.pitch = pitch;
  view.camera.distance = view.camera.targetDistance = distance;
  // (The marker over the player's head would hang in front of the face.)
  view.mark.scale.setScalar(1e-4);
  const player = world.agents.find((agent) => agent.role === "player");
  const head = player ? view.characters.get(player.id)?.figure?.bones[4] : undefined;
  if (!head) return;
  view.lookAt ??= new THREE.Vector3();
  head.getWorldPosition(view.lookAt);
  view.lookAt.y += Number(dy) - 0.05;
}

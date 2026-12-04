import * as THREE from "three";
import type { World } from "./sim/types";
import { approachOf, clipFor, offersFor } from "./sim/object-actions";
import { overlayLook } from "./sim/look/apply";

/**
 * Debug frames for looking at a person in one of the game's own activities (never used in play):
 *  - `?act=<objectId>:<offerId>[:<stage>[:<seconds>]]` holds the player in that use (stage "hold" by
 *    default, or "enter"/"exit" that many seconds in), the clock stopped;
 *  - `?wear={json}` lays these look keys over the player's (`{"hair":"bob","earL":"hoop"}`);
 *  - `?view=yaw:pitch:distance[:dy]` frames the camera on the player's head (dy raises the point looked at).
 */
export function stageAct(world: World): void {
  const query = new URLSearchParams(location.search);
  const player = world.agents.find((agent) => agent.role === "player");
  if (!player) return;
  if (query.has("wear")) {
    try {
      overlayLook(player, JSON.parse(query.get("wear")!) as Partial<typeof player.appearance>);
    } catch (error) {
      console.error(`?wear is not JSON: ${String(error)}`);
    }
  }
  const act = query.get("act");
  if (!act) return;
  const [objectId, offerId, stage = "hold", seconds = "0"] = act.split(":");
  const object = world.objects.find((item) => item.id === objectId);
  if (!object) return;
  const offer = offersFor(object).find((item) => item.id === offerId) ?? offersFor(object)[0];
  if (!offer) return;
  world.clock.timeScale = 0;
  for (const item of world.objects) if (item.occupantId === player.id) item.occupantId = null;
  const at = approachOf(world, object, player.id);
  player.x = at.x;
  player.z = at.z;
  player.story = object.story ?? 0;
  player.yaw = Math.atan2(object.x - at.x, object.z - at.z);
  player.action = {
    type: "use",
    objectId: object.id,
    verb: offer.verb,
    clip: offer.clip ?? clipFor(offer.verb),
    remaining: 60,
    stage: stage as "enter" | "hold" | "exit",
    stageTime: Number(seconds) || 0,
    label: offer.label,
  };
  object.occupantId = player.id;
  // Everyone else out of the way.
  for (const agent of world.agents) {
    if (agent.id === player.id) continue;
    agent.action = null;
    agent.x = -40;
    agent.z = -40;
  }
}

type Framable = {
  camera: { yaw: number; pitch: number; distance: number; targetDistance: number };
  lookAt: THREE.Vector3 | null;
  mark: THREE.Object3D;
  characters: Map<string, { figure: { bones: THREE.Object3D[] } | null }>;
};

/** `?view=`: hold the camera on the player's head (call every frame; cheap). */
export function frameStage(view: Framable, world: World): void {
  const query = new URLSearchParams(location.search);
  const framing = query.get("view");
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

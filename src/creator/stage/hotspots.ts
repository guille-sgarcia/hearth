/**
 * Hotspots (sculpt off): the coarse part of the figure under the cursor (head, ear, face, torso,
 * wrist, hand, legs, feet), so the shell can show the chips for it (regions.ts HOTSPOT_CHIPS).
 * Hovering a part for a moment, or clicking it, reports it with a screen point to anchor chips.
 */
import type * as THREE from "three";
import type { Figure } from "../../view/figure/build";
import type { HotRegion } from "../contracts";
import { HOT_PLACES } from "../regions";
import { placeDistance, type Screen } from "./sculpt";

/** Hover this long (ms) on one part before it is reported. */
export const HOT_DWELL = 320;

/** Smaller parts win over the torso and legs they overlap (ears over the head, wrists over arms). */
const PRIORITY: Record<HotRegion, number> = { ear: 0, wrist: 0, hand: 0, face: 1, feet: 1, head: 2, torso: 3, legs: 3 };

export function pickHot(figure: Figure, camera: THREE.PerspectiveCamera, screen: Screen, x: number, y: number): { hot: HotRegion; at: { x: number; y: number } } | null {
  let best: { hot: HotRegion; at: { x: number; y: number }; rank: number } | null = null;
  for (const place of HOT_PLACES) {
    for (const side of [1, -1] as const) {
      const { d, r, at } = placeDistance(figure, place.at, side, camera, screen, x, y);
      const score = d / Math.max(8, r * 1.2);
      if (score >= 1) continue;
      const rank = PRIORITY[place.hot] + score;
      if (!best || rank < best.rank) best = { hot: place.hot, at: { x: at.x, y: at.y }, rank };
    }
  }
  return best ? { hot: best.hot, at: best.at } : null;
}

/** Report a part only once the cursor has rested on it for HOT_DWELL. */
export function createDwell(report: (hot: HotRegion, at: { x: number; y: number }) => void): {
  hover(hit: { hot: HotRegion; at: { x: number; y: number } } | null, now: number): void;
  tick(now: number): void;
  reset(): void;
} {
  let current: { hot: HotRegion; at: { x: number; y: number }; since: number; sent: boolean } | null = null;
  return {
    hover(hit, now) {
      if (!hit) {
        current = null;
        return;
      }
      if (!current || current.hot !== hit.hot) current = { ...hit, since: now, sent: false };
      else current.at = hit.at;
    },
    tick(now) {
      if (current && !current.sent && now - current.since >= HOT_DWELL) {
        current.sent = true;
        report(current.hot, current.at);
      }
    },
    reset() {
      current = null;
    },
  };
}

/** Socks and tights: the none tiles are live; the pieces are planned. */
import type { CatalogueItem } from "../types";
import { channel, none, planned } from "./types-helpers";

const SOCK_ROWS = [
  ["trainer", "Low socks", 0.1], ["crew", "Crew socks", 0.3], ["knee", "Knee socks", 0.6], ["over", "Over-knee socks", 0.8],
] as const;

export const LEGWEAR: readonly CatalogueItem[] = [
  none("sock.none", "socks", "No socks", { kind: "garment", shape: "bare" }),
  ...SOCK_ROWS.map(([id, label, length]) => planned({
    id: `sock.${id}`, slot: "socks", label, occasions: ["everyday", "active", "sleep", "party"],
    moods: id === "over" ? ["bold", "romantic"] : ["casual", "sporty", "cosy"], lean: id === "over" ? "fem" : "any", formality: 1,
    words: ["socks"], wear: { socks: id }, channels: [channel("primary", "socksColor", "Main", "knit", "#f4f1ec")],
    icon: { kind: "garment", shape: "sock", length },
  })),
  none("tights.none", "tights", "No tights", { kind: "garment", shape: "bare" }),
  planned({ id: "tights.sheer", slot: "tights", label: "Sheer tights", occasions: ["everyday", "formal", "party"],
    moods: ["smart", "romantic"], lean: "fem", formality: 2, words: ["stockings", "hosiery"], wear: { tights: "sheer" },
    channels: [channel("primary", "tightsColor", "Main", "cloth", "#1f1d22")], icon: { kind: "garment", shape: "tights", length: 0.3 } }),
  planned({ id: "tights.opaque", slot: "tights", label: "Thick tights", occasions: ["everyday", "formal", "party"],
    moods: ["classic", "cosy", "bold"], lean: "fem", formality: 1, words: ["hosiery"], wear: { tights: "opaque" },
    channels: [channel("primary", "tightsColor", "Main", "cloth", "#1f1d22")], icon: { kind: "garment", shape: "tights", length: 1 } }),
];

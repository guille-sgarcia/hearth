/** Shoes: a required slot, so barefoot is an item. Sandals and slippers are planned. */
import type { CatalogueItem } from "../types";
import { channel, item, planned } from "./types-helpers";

export const SHOES: readonly CatalogueItem[] = [
  item({ id: "shoe.sneakers", slot: "shoes", label: "Trainers", v1: true, occasions: ["everyday", "active", "party"],
    moods: ["sporty", "casual", "minimal"], lean: "any", formality: 1, words: ["sneakers", "runners"],
    wear: { shoeStyle: "sneakers" }, channels: [channel("primary", "shoes", "Main", "cloth", "#f4f1ec")],
    icon: { kind: "garment", shape: "shoe" } }),
  item({ id: "shoe.flats", slot: "shoes", label: "Flat shoes", v1: true, occasions: ["everyday", "formal", "party"],
    moods: ["classic", "romantic", "minimal", "smart"], lean: "fem", formality: 2, words: ["flats", "pumps"],
    wear: { shoeStyle: "flats" }, channels: [channel("primary", "shoes", "Main", "leather", "#1f1d22")],
    icon: { kind: "garment", shape: "flat" } }),
  item({ id: "shoe.heels", slot: "shoes", label: "Raised heels", v1: true, occasions: ["formal", "party"],
    moods: ["smart", "bold", "romantic"], lean: "fem", formality: 3, words: ["heels", "stilettos"],
    wear: { shoeStyle: "heels" }, channels: [channel("primary", "shoes", "Main", "leather", "#1f1d22")],
    icon: { kind: "garment", shape: "heel" } }),
  item({ id: "shoe.boots", slot: "shoes", label: "Ankle boots", v1: true, occasions: ["everyday", "party"],
    moods: ["utility", "classic", "boho", "smart"], lean: "any", formality: 2, words: ["boots"],
    wear: { shoeStyle: "boots" }, channels: [channel("primary", "shoes", "Main", "leather", "#5a3a22")],
    icon: { kind: "garment", shape: "boot" } }),
  // (Drawn with the closed low cut the figure has: in black leather it reads as a dress shoe.)
  item({ id: "shoe.laceups", slot: "shoes", label: "Lace-up shoes", occasions: ["formal", "party"],
    moods: ["smart", "classic", "minimal"], lean: "masc", formality: 3, words: ["oxfords", "brogues", "dress shoes"],
    wear: { shoeStyle: "flats" }, channels: [channel("primary", "shoes", "Main", "leather", "#1f1d22")],
    icon: { kind: "garment", shape: "flat" } }),
  item({ id: "shoe.bare", slot: "shoes", label: "Barefoot", v1: true, occasions: ["sleep", "swim"],
    moods: ["cosy", "minimal", "sporty"], lean: "any", formality: 0, words: ["no shoes", "feet"],
    // The channel only carries the v1 shoe colour through a barefoot round trip; it draws nothing.
    wear: { shoeStyle: "barefoot" }, channels: [channel("primary", "shoes", "Main", "cloth", "#f4f1ec")],
    icon: { kind: "garment", shape: "bare" } }),
  planned({ id: "shoe.sandals", slot: "shoes", label: "Strap sandals", occasions: ["everyday", "party", "swim"],
    moods: ["boho", "casual"], lean: "any", formality: 1, words: ["sandals"],
    wear: { shoeStyle: "flats" }, channels: [channel("primary", "shoes", "Main", "leather", "#8a5a3a")],
    icon: { kind: "garment", shape: "flat" } }),
  planned({ id: "shoe.slippers", slot: "shoes", label: "House slippers", occasions: ["sleep"],
    moods: ["cosy"], lean: "any", formality: 0, words: ["slippers"],
    wear: { shoeStyle: "flats" }, channels: [channel("primary", "shoes", "Main", "knit", "#c9d6e0")],
    icon: { kind: "garment", shape: "flat" } }),
];

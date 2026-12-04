/**
 * Our own tile icons and body silhouettes, drawn as small inline SVG strings. Pure (no DOM), so
 * they are testable in node and cheap to cache. Every icon has a 64×64 viewBox, uses only the
 * colours passed in (checked hex) plus a neutral outline, and never references anything external.
 */
import type { Frame } from "../sim/appearance";
import type { Hex, IconSpec, ShapePatch } from "../sim/look/types";
import { isColor } from "../sim/look/types";

const INK = "#3a3a42";
const SKIN = "#e2ab85";
const HAIR = "#5a3a22";

const n = (v: number): string => (Number.isFinite(v) ? (Math.round(v * 10) / 10).toString() : "0");
const clamp01 = (v: number | undefined, fallback: number): number => (typeof v === "number" && Number.isFinite(v) ? Math.min(1, Math.max(0, v)) : fallback);

function colour(list: readonly Hex[], i: number, fallback: Hex): Hex {
  const c = list[i];
  return isColor(c) ? c.toLowerCase() : fallback;
}

function svg(body: string, label?: string): string {
  const title = label ? `<title>${label.replace(/[<>&"]/g, "")}</title>` : "";
  return `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 64 64" width="64" height="64" fill="none" stroke-linejoin="round" stroke-linecap="round">${title}${body}</svg>`;
}

function path(d: string, fill: string, stroke = INK, width = 1.6): string {
  return `<path d="${d}" fill="${fill}" stroke="${stroke}" stroke-width="${width}"/>`;
}

function poly(points: readonly (readonly [number, number])[], fill: string, stroke = INK, width = 1.6): string {
  return path(`M${points.map(([x, y]) => `${n(x)} ${n(y)}`).join(" L")} Z`, fill, stroke, width);
}

// ── garments ────────────────────────────────────────────────────────────────

/** A top: torso from the neckline to a hem at `length`, sleeves out to `sleeve` (0 none … 1 wrist). */
function top(main: Hex, trim: Hex, shape: string, sleeve: number, length: number): string {
  const hem = 30 + length * 24;
  const parts: string[] = [];
  // sleeves first (behind the body)
  if (sleeve > 0.02) {
    const reach = 6 + sleeve * 20;
    const l: [number, number][] = [[20, 14], [20 - reach * 0.45, 14 + reach], [20 - reach * 0.45 + 7, 16 + reach], [21, 24]];
    const r = l.map(([x, y]) => [64 - x, y] as [number, number]);
    parts.push(poly(l, main), poly(r, main));
  }
  const body: [number, number][] = shape === "tank"
    ? [[24, 12], [27, 12], [29, 18], [35, 18], [37, 12], [40, 12], [43, 26], [44, hem], [20, hem], [21, 26]]
    : [[20, 14], [26, 11], [29, 14], [35, 14], [38, 11], [44, 14], [44, hem], [20, hem]];
  parts.push(poly(body, main));
  switch (shape) {
    case "knit":
      parts.push(path(`M20 ${n(hem - 3)} H44 M23 ${n(hem - 3)} V${n(hem)} M27 ${n(hem - 3)} V${n(hem)} M31 ${n(hem - 3)} V${n(hem)} M35 ${n(hem - 3)} V${n(hem)} M39 ${n(hem - 3)} V${n(hem)}`, "none", trim, 1.4));
      break;
    case "open":
      parts.push(path(`M32 15 V${n(hem)}`, "none", trim, 2.4), path(`M29 14 L32 24 L35 14`, trim, INK, 1));
      break;
    case "shirt":
      parts.push(poly([[26, 11], [32, 18], [29, 20]], trim, INK, 1.2), poly([[38, 11], [32, 18], [35, 20]], trim, INK, 1.2));
      for (let y = 22; y < hem - 2; y += 6) parts.push(`<circle cx="32" cy="${y}" r="1" fill="${trim}" stroke="${INK}" stroke-width="0.6"/>`);
      break;
    case "hood":
      parts.push(path("M24 13 C24 2 40 2 40 13 C37 9 27 9 24 13 Z", main), path(`M29 14 V22 M35 14 V22`, "none", trim, 1.2));
      parts.push(path(`M26 ${n(hem - 9)} H38 V${n(hem - 3)} H26 Z`, "none", INK, 1));
      break;
    case "crop":
      parts.push(path(`M20 ${n(hem)} H44`, "none", trim, 2));
      break;
    default:
      parts.push(path("M29 14 Q32 17 35 14", "none", trim, 1.6));
  }
  return parts.join("");
}

function dress(main: Hex, trim: Hex, length: number): string {
  const hem = 38 + length * 22;
  return [
    poly([[24, 12], [27, 12], [29, 17], [35, 17], [37, 12], [40, 12], [42, 28], [37, 30], [27, 30], [22, 28]], main),
    poly([[27, 30], [37, 30], [47, hem], [17, hem]], main),
    path("M27 30 H37", "none", trim, 2),
  ].join("");
}

function legs(main: Hex, trim: Hex, shape: string, length: number): string {
  const knee = 40;
  const end = 30 + length * 30;
  const narrow = shape === "leggings" ? 2.5 : 0;
  const left: [number, number][] = [[20, 12], [32, 12], [32, 22], [29 - narrow * 0.3, Math.max(end, 24)], [20 + narrow, Math.max(end, 24)], [19, knee > end ? end : knee]];
  const right = left.map(([x, y]) => [64 - x, y] as [number, number]);
  const parts = [poly(left, main), poly(right, main), path("M20 12 H44 V16 H20 Z", main)];
  if (shape === "jeans") parts.push(path(`M23 16 Q25 22 31 21 M41 16 Q39 22 33 21`, "none", trim, 1.1));
  if (shape === "trousers") parts.push(path(`M26 18 V${n(end - 1)} M38 18 V${n(end - 1)}`, "none", trim, 0.9));
  if (shape === "shorts") parts.push(path(`M20 ${n(end - 2)} H31 M33 ${n(end - 2)} H44`, "none", trim, 1));
  return parts.join("");
}

function skirt(main: Hex, trim: Hex, length: number): string {
  const hem = 24 + length * 34;
  const flare = 6 + length * 8;
  return [poly([[22, 12], [42, 12], [42 + flare, hem], [22 - flare, hem]], main), path("M22 15 H42", "none", trim, 1.6)].join("");
}

function shoe(main: Hex, trim: Hex, shape: string): string {
  switch (shape) {
    case "boot":
      return [path("M22 14 H34 V38 C42 40 50 42 50 48 V52 H18 V40 C18 30 22 24 22 14 Z", main), path("M18 48 H50", "none", trim, 2)].join("");
    case "heel":
      return [path("M14 38 C24 36 34 42 50 44 C52 46 52 50 48 50 H30 C24 46 20 44 18 46 V54 H15 Z", main), path("M15 46 V54", "none", INK, 2.4)].join("");
    case "flat":
      return [path("M12 44 C14 38 24 38 34 40 C44 41 52 42 52 47 C52 51 46 51 38 51 H18 C12 51 11 48 12 44 Z", main), path("M22 42 C26 46 32 46 36 43", "none", trim, 1.2)].join("");
    case "bare":
      return [
        path("M24 54 C18 54 18 40 22 32 C25 25 32 26 32 34 C32 42 30 54 24 54 Z", SKIN),
        ...[[22, 22, 2.6], [27, 19, 2.2], [31, 19, 1.9], [34.5, 21, 1.6], [37, 24, 1.4]].map(([x, y, r]) => `<circle cx="${x}" cy="${y}" r="${r}" fill="${SKIN}" stroke="${INK}" stroke-width="1.2"/>`),
      ].join("");
    case "sock":
      return path("M24 10 H36 V36 C44 38 50 40 50 46 C50 52 42 52 34 52 H26 C22 52 22 48 24 44 Z", main);
    case "tights":
      return legs(main, trim, "leggings", 1);
    default: // trainers
      return [
        path("M12 46 C12 38 20 34 28 36 L36 34 C44 36 52 40 52 46 V50 H12 Z", main),
        path("M12 48 H52", "none", trim, 2.4),
        path("M26 38 L30 42 M30 37 L34 41", "none", trim, 1.2),
      ].join("");
  }
}

// ── hair ────────────────────────────────────────────────────────────────────

function head(): string {
  return `<ellipse cx="32" cy="32" rx="12" ry="14" fill="${SKIN}" stroke="${INK}" stroke-width="1.4"/><path d="M26 54 V44 M38 54 V44" stroke="${INK}" stroke-width="1.4"/>`;
}

function hair(style: string, c: Hex): string {
  const cap = path("M19 32 C18 14 46 14 45 32 C42 24 22 24 19 32 Z", c);
  switch (style) {
    case "long":
      return path("M19 30 C17 12 47 12 45 30 L47 56 H40 L42 30 C40 22 24 22 22 30 L24 56 H17 Z", c) + head() + cap;
    case "waves":
      return path("M19 30 C15 12 49 12 45 30 C50 36 44 42 48 50 C44 56 42 52 40 56 L42 30 C40 22 24 22 22 30 L24 56 C22 52 20 56 16 50 C20 42 14 36 19 30 Z", c) + head() + cap;
    case "bob":
      return path("M18 30 C16 12 48 12 46 30 L46 44 H40 L42 30 C40 22 24 22 22 30 L24 44 H18 Z", c) + head() + cap;
    case "pony":
      return head() + cap + path("M44 22 C54 22 56 34 52 46 C50 38 48 30 44 28 Z", c);
    case "tie":
      return head() + cap + `<circle cx="32" cy="14" r="6" fill="${c}" stroke="${INK}" stroke-width="1.4"/>`;
    case "curls":
      return [
        ...[[20, 24], [26, 18], [32, 16], [38, 18], [44, 24], [18, 32], [46, 32], [19, 40], [45, 40]]
          .map(([x, y]) => `<circle cx="${x}" cy="${y}" r="6" fill="${c}" stroke="${INK}" stroke-width="1.2"/>`),
        head(),
        path("M21 30 C24 22 40 22 43 30", "none", c, 3),
      ].join("");
    case "crop":
      return head() + path("M20 30 C19 16 45 16 44 30 C40 24 24 24 20 30 Z", c);
    case "sidepart":
      return head() + path("M20 30 C18 14 46 14 44 30 C44 24 36 20 28 24 C24 26 22 28 20 30 Z", c) + path("M28 18 L27 24", "none", INK, 1);
    case "buzz":
      return head() + path("M20.5 29 C21 18 43 18 43.5 29 C40 25 24 25 20.5 29 Z", c, INK, 1);
    case "bald":
      return head() + path("M25 22 C28 20 32 20 34 21", "none", "#ffffff", 1.2);
    default:
      return head() + cap;
  }
}

// ── glyphs: jewellery, makeup, details, tattoos, headwear ───────────────────

function face(): string {
  return `<ellipse cx="32" cy="32" rx="16" ry="19" fill="${SKIN}" stroke="${INK}" stroke-width="1.4"/>`;
}

function glyph(name: string, c: readonly Hex[]): string {
  const a = colour(c, 0, "#d4b26a");
  const b = colour(c, 1, "#f4f1ec");
  const ring = (cx: number, cy: number, r: number, col = a, w = 2.4): string => `<circle cx="${cx}" cy="${cy}" r="${r}" fill="none" stroke="${col}" stroke-width="${w}"/>`;
  const dot = (cx: number, cy: number, r: number, col = a): string => `<circle cx="${cx}" cy="${cy}" r="${r}" fill="${col}" stroke="${INK}" stroke-width="0.8"/>`;
  const ear = path("M30 12 C44 10 48 30 40 40 C36 46 38 52 32 52 C26 52 26 44 28 38 C22 30 20 14 30 12 Z", SKIN);
  const [kind, ...rest] = name.split("-");
  const variant = rest.join("-");
  switch (kind) {
    case "none":
      return ring(32, 32, 16, INK, 2) + path("M21 43 L43 21", "none", INK, 2);
    case "ear":
      if (variant === "stud") return ear + dot(32, 46, 3);
      if (variant === "hoop") return ear + ring(32, 52, 6);
      if (variant === "drop") return ear + path("M32 46 V54", "none", a, 1.6) + dot(32, 57, 3);
      if (variant === "huggie") return ear + ring(32, 48, 3.4);
      return ear + path("M32 46 C40 50 42 56 38 60", "none", a, 1.6);
    case "earup":
      return ear + (variant === "helix" ? ring(41, 20, 3.4) : variant === "cuff" ? path("M40 30 C44 30 44 36 40 36", "none", a, 3) : dot(29, 30, 2.4));
    case "neck":
      if (variant === "pearls") return path("M14 16 C16 44 48 44 50 16", "none", INK, 1) + [0, 1, 2, 3, 4, 5, 6, 7, 8].map((i) => {
        const t = i / 8;
        const x = 14 + 36 * t;
        const y = 16 + 25 * Math.sin(Math.PI * t);
        return dot(x, y, 2.6, b === "#f4f1ec" ? "#f2ede2" : a);
      }).join("");
      return path("M14 16 C16 44 48 44 50 16", "none", a, 1.8) + (variant === "pendant" ? path("M32 41 L28 47 L32 54 L36 47 Z", a) : "");
    case "wrist":
      if (variant.startsWith("watch")) {
        const face = variant === "watch-square" ? `<rect x="24" y="24" width="16" height="16" rx="2" fill="${b}" stroke="${a}" stroke-width="2.4"/>` : `<circle cx="32" cy="32" r="8.5" fill="${b}" stroke="${a}" stroke-width="2.4"/>`;
        return path("M27 8 H37 V24 H27 Z M27 40 H37 V56 H27 Z", INK) + face + path("M32 32 V27 M32 32 L35 34", "none", INK, 1.2);
      }
      if (variant === "beads") return [0, 1, 2, 3, 4, 5, 6, 7, 8, 9].map((i) => dot(32 + 14 * Math.cos(i * 0.628), 32 + 9 * Math.sin(i * 0.628), 3)).join("");
      return `<ellipse cx="32" cy="32" rx="16" ry="10" fill="none" stroke="${a}" stroke-width="${variant === "cuff" ? 6 : 3}"/>`;
    case "ring":
      return ring(32, 38, 10, a, 3.4) + (variant === "gem" ? path("M27 26 L32 20 L37 26 L32 30 Z", b) : "");
    case "belt":
      return `<rect x="6" y="26" width="52" height="12" rx="2" fill="${a}" stroke="${INK}" stroke-width="1.4"/><rect x="27" y="24" width="10" height="16" rx="1.5" fill="none" stroke="#c9ccd2" stroke-width="2.4"/>`;
    case "pierce":
      if (variant === "stud") return face() + dot(38, 36, 2.6);
      if (variant === "bar") return face() + dot(40, 22, 2) + dot(43, 28, 2);
      return face() + ring(33, 40, 3.2);
    case "hat":
      if (variant === "knit") return path("M16 40 C16 16 48 16 48 40 Z", a) + `<rect x="14" y="38" width="36" height="8" rx="2" fill="${b}" stroke="${INK}" stroke-width="1.4"/>` + `<circle cx="32" cy="14" r="4" fill="${b}" stroke="${INK}" stroke-width="1.2"/>`;
      if (variant === "cap") return path("M16 40 C16 18 46 18 46 40 Z", a) + path("M44 38 C52 38 58 40 58 42 H44 Z", b);
      return `<ellipse cx="32" cy="42" rx="28" ry="7" fill="${a}" stroke="${INK}" stroke-width="1.4"/>` + path("M20 42 C20 22 44 22 44 42 Z", a) + path("M20 38 H44", "none", b, 2.4);
    case "glasses": {
      const lens = colour(c, 1, "#a8b8c8");
      const shapes: Record<string, string> = {
        round: `<circle cx="20" cy="32" r="9" fill="${lens}" fill-opacity="0.5" stroke="${a}" stroke-width="2.4"/><circle cx="44" cy="32" r="9" fill="${lens}" fill-opacity="0.5" stroke="${a}" stroke-width="2.4"/>`,
        rect: `<rect x="10" y="25" width="19" height="14" rx="2" fill="${lens}" fill-opacity="0.5" stroke="${a}" stroke-width="2.4"/><rect x="35" y="25" width="19" height="14" rx="2" fill="${lens}" fill-opacity="0.5" stroke="${a}" stroke-width="2.4"/>`,
        cat: path("M8 26 L30 28 C30 38 24 40 18 40 C12 40 10 34 8 26 Z M56 26 L34 28 C34 38 40 40 46 40 C52 40 54 34 56 26 Z", lens, a, 2.4),
        aviator: path("M10 26 H29 C30 36 26 44 19 44 C12 44 9 36 10 26 Z M54 26 H35 C34 36 38 44 45 44 C52 44 55 36 54 26 Z", lens, a, 2),
      };
      return (shapes[variant] ?? shapes.round) + path("M29 31 C31 29 33 29 35 31", "none", a, 2);
    }
    case "brow": {
      const browPaths: Record<string, string> = {
        natural: "M14 34 C20 26 30 26 34 30", straight: "M14 30 H34", arched: "M14 34 C18 20 28 22 34 30",
        angled: "M14 34 L28 24 L34 30", thin: "M14 32 C20 27 30 27 34 30", full: "M14 34 C20 24 30 24 34 30", none: "",
      };
      const d = browPaths[variant] ?? browPaths.natural;
      const w = variant === "full" ? 6 : variant === "thin" ? 1.6 : 3.4;
      const col = colour(c, 0, HAIR);
      return face() + (d ? path(d, "none", col, w) : path("M14 32 H34", "none", INK, 0.6));
    }
    case "beard": {
      const col = colour(c, 0, HAIR);
      const lip = path("M26 44 C30 46 34 46 38 44", "none", INK, 1.2);
      const shapes: Record<string, string> = {
        none: "", stubble: [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11].map((i) => `<circle cx="${n(20 + (i % 6) * 4.8)}" cy="${n(44 + Math.floor(i / 6) * 5)}" r="0.9" fill="${col}"/>`).join(""),
        moustache: path("M24 42 C28 38 32 41 32 41 C32 41 36 38 40 42 C36 42 34 43 32 43 C30 43 28 42 24 42 Z", col),
        goatee: path("M28 48 C28 56 36 56 36 48 C34 50 30 50 28 48 Z", col) + path("M26 42 C30 40 34 40 38 42", "none", col, 2),
        strap: path("M16 36 C18 50 26 54 32 54 C38 54 46 50 48 36", "none", col, 3),
        sideburns: path("M16 26 V40 M48 26 V40", "none", col, 4),
        short: path("M16 36 C16 56 48 56 48 36 C44 46 40 46 32 46 C24 46 20 46 16 36 Z", col),
        full: path("M15 32 C14 62 50 62 49 32 C46 46 40 47 32 47 C24 47 18 46 15 32 Z", col) + path("M24 42 C30 38 34 38 40 42", "none", col, 3),
      };
      return face() + lip + (shapes[variant] ?? "");
    }
    case "liner": {
      const col = colour(c, 0, INK);
      const shapes: Record<string, string> = {
        classic: "M12 34 C20 26 34 26 40 32", tight: "M14 33 C22 28 32 28 38 32", wing: "M12 34 C20 26 34 26 40 32 L50 24",
        graphic: "M12 34 C20 26 34 26 40 32 L52 22 M40 36 L50 34", lower: "M14 34 C22 40 32 40 38 34",
      };
      return eye() + path(shapes[variant] ?? shapes.classic, "none", col, 2.6);
    }
    case "shadow": {
      const col = colour(c, 0, "#8a6a5a");
      const shapes: Record<string, string> = {
        wash: "M12 32 C18 20 36 20 42 32 C36 28 18 28 12 32 Z", crease: "M12 30 C20 18 36 18 44 30 C36 24 20 24 12 30 Z",
        halo: "M12 32 C18 18 38 18 42 32 C34 26 20 26 12 32 Z", smoky: "M10 34 C14 14 42 14 46 34 C40 40 14 40 10 34 Z",
        cut: "M12 32 C20 20 36 20 42 32 L28 28 Z",
      };
      return path(shapes[variant] ?? shapes.wash, col, "none", 0) + eye();
    }
    case "blush":
      return face() + `<ellipse cx="22" cy="38" rx="6" ry="4" fill="${a === "#d4b26a" ? "#e8907a" : a}" opacity="0.8"/><ellipse cx="42" cy="38" rx="6" ry="4" fill="${a === "#d4b26a" ? "#e8907a" : a}" opacity="0.8"/>`;
    case "contour":
      return face() + path("M18 34 C20 42 24 46 28 48 M46 34 C44 42 40 46 36 48", "none", "#8a5a3a", 3);
    case "lips":
      return path("M12 32 C20 22 28 26 32 28 C36 26 44 22 52 32 C44 44 20 44 12 32 Z", colour(c, 0, "#c2525a")) + path("M12 32 C24 34 40 34 52 32", "none", INK, 1.2);
    case "nails":
      return [14, 24, 34, 44].map((x, i) => `<rect x="${x}" y="${18 + Math.abs(1.5 - i) * 4}" width="8" height="${24 - Math.abs(1.5 - i) * 4}" rx="4" fill="${SKIN}" stroke="${INK}" stroke-width="1.2"/><rect x="${x + 1.5}" y="${19.5 + Math.abs(1.5 - i) * 4}" width="5" height="7" rx="2.5" fill="${colour(c, 0, "#c8202c")}"/>`).join("");
    case "paint": {
      const col = colour(c, 0, "#f4f1ec");
      const marks: Record<string, string> = {
        stripes: path("M16 36 H26 M16 40 H26 M38 36 H48 M38 40 H48", "none", col, 2),
        dots: [0, 1, 2, 3, 4].map((i) => `<circle cx="${18 + i * 2.5}" cy="${30 + i * 3}" r="1.4" fill="${col}"/>`).join(""),
        stars: star(22, 38, 4, col) + star(42, 36, 3, col),
        band: path("M16 28 H48 V34 H16 Z", col, "none", 0),
        "freckle-paint": [0, 1, 2, 3, 4, 5].map((i) => `<circle cx="${22 + (i % 3) * 3}" cy="${36 + Math.floor(i / 3) * 3}" r="1" fill="${col}"/>`).join(""),
      };
      return face() + (marks[variant] ?? "");
    }
    case "freckles":
    case "moles": {
      const r = kind === "moles" ? 1.4 : 0.9;
      const col = kind === "moles" ? "#5a3a22" : "#a8743c";
      return face() + [[22, 36], [25, 39], [20, 40], [42, 36], [39, 39], [44, 40], [32, 38], [27, 34]].map(([x, y]) => `<circle cx="${x}" cy="${y}" r="${r}" fill="${col}"/>`).join("");
    }
    case "beauty":
      return face() + `<circle cx="40" cy="44" r="1.6" fill="#3a2619"/>`;
    case "birthmark":
      return face() + path("M36 36 C40 32 46 36 44 40 C42 44 36 42 36 36 Z", "#b07a5a", "none", 0);
    case "lines":
      return face() + path("M22 42 C24 46 26 48 28 48 M42 42 C40 46 38 48 36 48 M24 22 H40", "none", INK, 1);
    case "under":
      return face() + path("M18 34 C22 38 26 38 28 35 M36 35 C38 38 42 38 46 34", "none", "#8a6a7a", 2);
    case "scar":
      return face() + (variant === "brow" ? path("M40 22 L44 30", "none", "#b07a6a", 1.6) : path("M38 34 L46 44 M40 37 L42 36 M43 41 L45 40", "none", "#b07a6a", 1.4));
    case "tattoo":
      return tattoo(variant, colour(c, 0, "#1f1d22"));
    default:
      return ring(32, 32, 14, a, 2) + dot(32, 32, 4, b);
  }
}

function eye(): string {
  return path("M14 34 C22 26 34 26 40 32 C34 38 22 40 14 34 Z", "#ffffff", INK, 1.2) + `<circle cx="27" cy="32.5" r="4" fill="#6b4a26"/>`;
}

function star(cx: number, cy: number, r: number, col: string): string {
  const pts: [number, number][] = [];
  for (let i = 0; i < 10; i++) {
    const a = (Math.PI / 5) * i - Math.PI / 2;
    const rr = i % 2 ? r * 0.45 : r;
    pts.push([cx + rr * Math.cos(a), cy + rr * Math.sin(a)]);
  }
  return poly(pts, col, "none", 0);
}

function tattoo(design: string, ink: Hex): string {
  const s = (d: string, w = 2): string => path(d, "none", ink, w);
  switch (design) {
    case "wave": return s("M8 40 C16 24 24 24 28 36 C30 42 36 42 38 34 C42 22 54 26 56 40");
    case "fern": return s("M32 56 C32 40 34 24 40 10") + [0, 1, 2, 3, 4].map((i) => s(`M${33 + i * 1.2} ${50 - i * 9} l-8 -4 M${33 + i * 1.2} ${50 - i * 9} l7 -6`, 1.6)).join("");
    case "star-points": return poly([[32, 8], [36, 28], [56, 32], [36, 36], [32, 56], [28, 36], [8, 32], [28, 28]], "none", ink, 2);
    case "moon": return [12, 24, 36, 48].map((x, i) => `<circle cx="${x + 2}" cy="32" r="5" fill="${i === 1 || i === 2 ? ink : "none"}" stroke="${ink}" stroke-width="1.6"/>`).join("");
    case "crane": return poly([[8, 36], [30, 30], [40, 12], [42, 30], [56, 26], [44, 38], [30, 52], [28, 38]], "none", ink, 2);
    case "dot-band": return [0, 1, 2, 3, 4, 5, 6].map((i) => `<circle cx="${8 + i * 8}" cy="32" r="${i % 2 ? 2 : 3}" fill="${ink}"/>`).join("") + s("M6 24 H58 M6 40 H58", 1.2);
    case "heart": return s("M32 50 C14 38 12 24 22 18 C28 15 32 20 32 24 C32 20 36 15 42 18 C52 24 50 38 32 50 Z");
    case "peaks": return s("M6 48 L22 22 L30 34 L40 16 L58 48 Z M18 30 L22 34 L26 30 M36 22 L40 26 L44 22");
    case "bloom": return [0, 1, 2, 3, 4].map((i) => {
      const a = (Math.PI * 2 * i) / 5;
      return `<ellipse cx="${n(32 + 10 * Math.cos(a))}" cy="${n(30 + 10 * Math.sin(a))}" rx="7" ry="4" transform="rotate(${n((a * 180) / Math.PI)} ${n(32 + 10 * Math.cos(a))} ${n(30 + 10 * Math.sin(a))})" fill="none" stroke="${ink}" stroke-width="1.6"/>`;
    }).join("") + `<circle cx="32" cy="30" r="3" fill="${ink}"/>` + s("M32 40 V58");
    case "knot": return s("M20 20 H44 V44 H20 Z M14 32 C14 14 50 14 50 32 C50 50 14 50 14 32 Z", 1.8);
    default: return s("M16 16 L48 48 M48 16 L16 48");
  }
}

/** One tile icon. `colours` are the item's current channel colours in channel order. */
export function iconSvg(spec: IconSpec, colours: readonly Hex[]): string {
  const main = colour(colours, 0, "#d9cdb8");
  const trim = colour(colours, 1, INK);
  switch (spec.kind) {
    case "garment": {
      const sleeve = clamp01(spec.sleeve, 0.3);
      switch (spec.shape) {
        case "tee": case "tank": case "knit": case "crop": case "open": case "shirt": case "hood":
          return svg(top(main, trim, spec.shape, spec.shape === "tank" ? 0 : sleeve, clamp01(spec.length, spec.shape === "crop" ? 0.15 : 0.6)), spec.shape);
        case "dress":
          return svg(dress(main, trim, clamp01(spec.length, 0.7)), spec.shape);
        case "trousers": case "jeans": case "leggings": case "shorts":
          return svg(legs(main, trim, spec.shape, clamp01(spec.length, spec.shape === "shorts" ? 0.3 : 1)), spec.shape);
        case "skirt": case "mini":
          return svg(skirt(main, trim, clamp01(spec.length, spec.shape === "mini" ? 0.3 : 0.8)), spec.shape);
        default:
          return svg(shoe(main, trim, spec.shape), spec.shape);
      }
    }
    case "hair":
      return svg(hair(spec.style, colour(colours, 0, HAIR)), "hair");
    case "glyph":
      return svg(glyph(spec.glyph, colours), spec.glyph);
    case "thumb":
      // Pre-rendered thumbnails are later work; until then a neutral placeholder (no external file is referenced).
      return svg(`<rect x="8" y="8" width="48" height="48" rx="6" fill="${main}" stroke="${INK}" stroke-width="1.4"/>`, "thumbnail");
  }
}

// ── silhouettes ─────────────────────────────────────────────────────────────

/** A front body outline for a body preset tile, from the patch's live body keys (missing = 0.5). */
export function silhouetteSvg(patch: ShapePatch, frame: Frame): string {
  const v = (k: keyof ShapePatch): number => clamp01(patch[k], 0.5);
  const fem = frame === "feminine";
  const height = v("height");
  const weight = v("weight");
  const muscle = v("muscle");
  const top = 6 + (1 - height) * 6;
  const bottom = 62;
  const span = bottom - top;
  const headR = span * 0.075;
  const headY = top + headR;
  const neckY = headY + headR + span * 0.02;
  const legShare = 0.42 + (v("legs") - 0.5) * 0.1;
  const crotchY = bottom - span * legShare;
  const shoulderY = neckY + span * 0.035;
  const chestY = shoulderY + (crotchY - shoulderY) * 0.25;
  const waistY = shoulderY + (crotchY - shoulderY) * 0.6;
  const hipY = shoulderY + (crotchY - shoulderY) * 0.88;
  const kneeY = crotchY + (bottom - crotchY) * 0.5;
  const bulk = 1 + (weight - 0.5) * 0.7 + (muscle - 0.5) * 0.3;
  const shoulder = (fem ? 9 : 10.5) * (1 + (v("shoulders") - 0.5) * 0.5) * (1 + (muscle - 0.5) * 0.3) * (1 + (weight - 0.5) * 0.2);
  const chest = (fem ? 7.6 : 8.4) * (1 + (v("chest") - 0.5) * 0.4) * bulk;
  const waist = (fem ? 5.8 : 7) * (1 + (v("waist") - 0.5) * 0.5) * (1 + (weight - 0.5) * 0.9);
  const hip = (fem ? 8.4 : 7.4) * (1 + (v("hips") - 0.5) * 0.5) * (1 + (weight - 0.5) * 0.5);
  const knee = 2.6 * (1 + (weight - 0.5) * 0.4);
  const ankle = 1.8;
  const neck = 2.4 * (1 + (muscle - 0.5) * 0.3);
  const cx = 32;
  const armOut = shoulder + 1.6 * bulk;
  const right: [number, number][] = [
    [neck, neckY], [shoulder, shoulderY], [armOut, chestY], [armOut + 0.6, waistY], [armOut - 0.6, hipY + 1],
    [armOut - 2.4, hipY + 1], [chest, chestY + 2], [waist, waistY], [hip, hipY], [hip * 0.98, crotchY], [knee + 1.2, kneeY],
    [ankle + 0.6, bottom - 2], [ankle + 2.4, bottom], [0.8, bottom], [0.9, crotchY + 2],
  ];
  const pts = [...right.map(([x, y]) => [cx + x, y] as [number, number]), ...right.slice().reverse().map(([x, y]) => [cx - x, y] as [number, number])];
  const body = poly(pts, "#d9cdb8", INK, 1.2);
  const headEl = `<circle cx="${cx}" cy="${n(headY)}" r="${n(headR)}" fill="#d9cdb8" stroke="${INK}" stroke-width="1.2"/>`;
  return svg(body + headEl, fem ? "body, feminine frame" : "body, masculine frame");
}

import { hourClock } from "./calendar";
import { insideClosedHouse, insidePavilion } from "./layout";
import { darkness, sunDirection } from "./time";
import { insideWorkplace } from "./workplaces";

export type WeatherKind = "clear" | "cloudy" | "rain" | "storm" | "fog";

export type Weather = {
  kind: WeatherKind;
  /** Multiplier on the sun the clock already chose. */
  sun: number;
  /** Extra darkness mixed into fill light. */
  gloom: number;
  wet: boolean;
  /** Taken off an outdoor plan. Indoor spots are unchanged. */
  indoor: number;
  label: string;
};

const TABLE: Record<WeatherKind, Omit<Weather, "kind">> = {
  clear: { sun: 1, gloom: 0, wet: false, indoor: 0, label: "Clear" },
  cloudy: { sun: 0.74, gloom: 0.12, wet: false, indoor: 0, label: "Cloudy" },
  rain: { sun: 0.46, gloom: 0.28, wet: true, indoor: 6, label: "Rain" },
  storm: { sun: 0.3, gloom: 0.45, wet: true, indoor: 8, label: "Storm" },
  fog: { sun: 0.58, gloom: 0.16, wet: false, indoor: 2, label: "Fog" },
};

function mix(n: number): number {
  let x = n >>> 0;
  x = Math.imul(x ^ (x >>> 16), 0x7feb352d);
  x = Math.imul(x ^ (x >>> 15), 0x846ca68b);
  return (x ^ (x >>> 16)) >>> 0;
}

/** A roof: a house, the green's pavilion, or a workplace. The open lawn is not one. */
export function isSheltered(x: number, z: number): boolean {
  return Boolean(insideClosedHouse(x, z) || insidePavilion(x, z) || insideWorkplace(x, z));
}

/**
 * Weather for this seed, day, and three-hour block. The same inputs always
 * return the same sky. It changes through the day, and Monday is not Saturday.
 */
export function weatherAt(seed: number, day: number, minute: number): Weather {
  const band = Math.floor(hourClock(minute) / 3);
  const roll = mix((Math.floor(seed) * 1315423911) ^ (Math.floor(day) * 2654435761) ^ (band * 97531)) % 100;
  let kind: WeatherKind = "clear";
  if (roll >= 92) kind = "storm";
  else if (roll >= 82) kind = "fog";
  else if (roll >= 64) kind = "rain";
  else if (roll >= 40) kind = "cloudy";
  return { kind, ...TABLE[kind] };
}

export type SkyLook = {
  sun: number;
  sunColor: string;
  zenith: string;
  horizon: string;
  horizonTo: string | null;
  horizonT: number;
  fogNear: number;
  fogFar: number;
  fill: number;
  exposure: number;
  wet: boolean;
  storm: boolean;
};

/**
 * Light for this minute and sky. A clear noon matches the clock's old sun.
 * Rain, fog, and night each pull it down from there.
 */
export function skyLook(minute: number, weather: Weather): SkyLook {
  const dir = sunDirection(minute);
  const dark = darkness(minute);
  const clockSun = dir.y > 0 ? 0.45 + dir.y * 0.85 : 0.04;
  const sunColor = weather.wet ? (dir.y > 0.45 ? "#d5dde6" : "#c48a68") : dir.y > 0.45 ? "#fff6ea" : "#ffb07a";
  let zenith = "#79b7e6";
  let horizon = "#f2d7be";
  let horizonTo: string | null = "#d5e6f4";
  let horizonT = Math.min(1, Math.max(0, dir.y));
  if (dark > 0.75) {
    zenith = weather.wet ? "#070b16" : weather.kind === "fog" ? "#1c2636" : "#10182c";
    horizon = weather.wet ? "#141822" : weather.kind === "fog" ? "#3a4454" : "#243044";
    horizonTo = null;
    horizonT = 0;
  } else if (dir.y < 0.15) {
    zenith = weather.wet ? "#3a4258" : weather.kind === "fog" ? "#6d7c90" : "#5d7198";
    horizon = weather.wet ? "#8a5a48" : weather.kind === "cloudy" ? "#c4a090" : "#e48962";
    horizonTo = null;
    horizonT = 0;
  } else if (weather.kind === "storm") {
    zenith = "#3e5168";
    horizon = "#8d847c";
    horizonTo = null;
    horizonT = 0;
  } else if (weather.wet) {
    zenith = "#5d7288";
    horizon = "#b0a090";
    horizonTo = null;
    horizonT = 0;
  } else if (weather.kind === "cloudy") {
    zenith = "#7f96ab";
    horizon = "#d5dbe2";
    horizonTo = null;
    horizonT = 0;
  } else if (weather.kind === "fog") {
    zenith = "#c5d0d8";
    horizon = "#e7e4dc";
    horizonTo = null;
    horizonT = 0;
  }
  const fogNear = weather.kind === "fog" ? 8 : weather.wet ? 26 : 48;
  const fogFar = weather.kind === "fog" ? 42 : weather.wet ? 76 : 120;
  const exposure = weather.kind === "storm" ? 0.7 : weather.wet ? 0.8 : weather.kind === "fog" ? 0.88 : weather.kind === "cloudy" ? 0.92 : 1;
  const fill = 0.08 + (1 - Math.min(1, dark + weather.gloom * 0.5)) * 0.1;
  return {
    sun: clockSun * weather.sun,
    sunColor,
    zenith,
    horizon,
    horizonTo,
    horizonT,
    fogNear,
    fogFar,
    fill,
    exposure,
    wet: weather.wet,
    storm: weather.kind === "storm",
  };
}

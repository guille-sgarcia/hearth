import { describe, expect, it } from "vitest";
import { darkness, formatClock, lampIntensity, phaseOf, sunAltitude } from "../src/sim/time";

describe("clock", () => {
  it("formats the minute and names the part of day", () => {
    expect(formatClock(9 * 60 + 24)).toBe("09:24");
    expect(phaseOf(9 * 60)).toBe("morning");
    expect(phaseOf(15 * 60)).toBe("afternoon");
    expect(phaseOf(18 * 60)).toBe("dusk");
    expect(phaseOf(23 * 60)).toBe("night");
    expect(phaseOf(6 * 60)).toBe("dawn");
  });

  it("puts the sun up at noon and down at midnight", () => {
    expect(sunAltitude(12 * 60)).toBeGreaterThan(0.9);
    expect(sunAltitude(0)).toBeLessThan(-0.9);
    expect(darkness(12 * 60)).toBeLessThan(0.2);
    expect(darkness(0)).toBeGreaterThan(0.8);
    expect(lampIntensity(0)).toBeGreaterThan(lampIntensity(12 * 60));
  });
});

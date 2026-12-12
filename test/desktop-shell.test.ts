import { readFileSync } from "node:fs";
import { describe, expect, it } from "vitest";

const root = new URL("..", import.meta.url);
const config = JSON.parse(readFileSync(new URL("src-tauri/tauri.conf.json", root), "utf8"));
const pkg = JSON.parse(readFileSync(new URL("package.json", root), "utf8"));

describe("desktop shell", () => {
  it("the earlier Tauri shell still opens the Vite page in a window that can use the whole display", () => {
    expect(config.productName).toBe("Hearth");
    expect(config.build.beforeDevCommand).toBe("npm run dev:renderer");
    expect(config.build.devUrl).toBe("http://127.0.0.1:5173");
    expect(config.build.beforeBuildCommand).toBe("npm run build");
    expect(config.build.frontendDist).toBe("../dist");

    const window = config.app.windows[0];
    expect(window.label).toBe("main");
    expect(window.transparent).toBe(false);
    expect(window.resizable).toBe(true);
    expect(window.maximizable).toBe(true);
    expect(window.maxWidth).toBeUndefined();
    expect(window.maxHeight).toBeUndefined();
    expect(window.zoomHotkeysEnabled).toBe(false);
    expect(config.bundle.macOS.signingIdentity).toBeUndefined();
    expect(config.bundle.targets).toEqual(expect.arrayContaining(["app", "dmg", "nsis"]));
  });

  it("exposes run and package commands that do not sign the app", () => {
    expect(pkg.scripts.dev).toBe("tauri dev");
    expect(pkg.scripts["dev:desktop"]).toBe("tauri dev");
    expect(pkg.scripts.preview).toBeUndefined();
    expect(pkg.scripts["build:desktop:mac"]).toContain("--bundles app,dmg");
    expect(pkg.scripts["build:desktop:mac"]).toContain("--no-sign");
    expect(pkg.scripts["build:desktop:win"]).toContain("--bundles nsis");
    expect(pkg.scripts["build:desktop:win"]).toContain("--no-sign");
  });
});

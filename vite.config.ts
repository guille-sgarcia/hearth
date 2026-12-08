import { cpSync, mkdirSync } from "node:fs";
import { resolve } from "node:path";
import { defineConfig, type Plugin } from "vitest/config";

// The world fetches kit meshes by URL (`/src/building/assets/...`). Vite's dev server
// reads those from the source tree. The packaged shell only has `dist/`, and a missing
// file comes back as index.html, so the copy keeps the same URLs in the desktop build.
function copyFetchedKit(): Plugin {
  return {
    name: "hearth-copy-fetched-kit",
    apply: "build",
    closeBundle() {
      const to = resolve("dist/src/building/assets");
      mkdirSync(to, { recursive: true });
      cpSync(resolve("src/building/assets"), to, { recursive: true });
    },
  };
}

// Set by `tauri dev` when the shell is opened from another machine. Local play leaves it unset.
const host = process.env.TAURI_DEV_HOST;

export default defineConfig({
  plugins: [copyFetchedKit()],
  // Keep Rust compile errors visible when the desktop shell starts Vite.
  clearScreen: false,
  server: {
    host: host || "127.0.0.1",
    port: 5173,
    strictPort: true,
    hmr: host
      ? {
          protocol: "ws",
          host,
          port: 5174,
        }
      : undefined,
    watch: {
      ignored: ["**/src-tauri/**"],
    },
  },
  test: {
    environment: "node",
    include: ["test/*.test.ts"],
  },
});

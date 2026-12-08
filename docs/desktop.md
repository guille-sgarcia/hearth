# Desktop

Hearth plays in a [Tauri 2](https://v2.tauri.app/) window. That window is the product. The simulation stays TypeScript and steps on a worker. The view stays Three.js r170 on WebGL2. Tauri does not bundle a browser, and there is no browser build to play.

On Windows the page runs in WebView2, and WebGL2 goes through ANGLE on Direct3D. On macOS it runs in WKWebView, and WebGL2 goes through ANGLE on Metal. Both are the GPU-backed system webviews. The window is a normal native window: no address bar and no tabs.

The window has no maximum size. Maximize it, or choose **View → Full Screen** (F11), and the canvas takes the display. Picture settings are unchanged: resolution, anti-aliasing, and quality. **Full resolution** uses the display's pixel ratio, including a 2× or 3× screen, instead of the 1.5 cap.

## Requirements

- Node.js 22.18 or newer
- Rust stable (`rustup` default toolchain)
- The system webview:
  - **Windows 10 or 11:** the WebView2 runtime. Windows 11 already has it. The installer downloads it if it is missing.
  - **macOS 11 or newer**
  - **Linux, for development only:** WebKitGTK 4.1. On Ubuntu: `sudo apt install libwebkit2gtk-4.1-dev libgtk-3-dev libayatana-appindicator3-dev librsvg2-dev patchelf`

## Run

From the repository root:

```bash
npm install
npm run dev
```

`npm run dev:desktop` is the same command. Save and Load write `hearth-save.json` in the OS app data directory for `com.hearth.desktop` (Application Support on macOS, `%APPDATA%` on Windows).

## Build

These commands do not sign or notarize the app. No Apple Developer certificate and no Windows code-signing certificate are required. `--no-sign` is part of the script so a machine that happens to have a certificate still produces an unsigned build.

The package is the production Vite build. Kit meshes the game fetches from `/src/building/assets/` are copied into that build, so the window opens the same world as the dev server.

Build on the operating system you are packaging. A Linux machine can compile the shell, and it can build a `.deb`, but it cannot produce the macOS or Windows binaries.

### macOS

On the Mac you want the app for (Apple Silicon or Intel):

```bash
npm install
npm run build:desktop:mac
```

Outputs:

- `src-tauri/target/release/bundle/macos/Hearth.app`
- `src-tauri/target/release/bundle/dmg/Hearth_0.1.0_<arch>.dmg`

The first launch of an unsigned app needs a right-click and **Open**.

### Windows

On 64-bit Windows:

```bash
npm install
npm run build:desktop:win
```

Output:

- `src-tauri/target/release/bundle/nsis/Hearth_0.1.0_x64-setup.exe`

The installer is per user. It does not embed a browser. WebView2 stays the small shared runtime.

`npm run build:desktop` builds whichever of those bundles the current operating system can produce (`app` and `dmg` on macOS, `nsis` on Windows, `deb` on Linux).

## Checks

GitHub Actions workflow `desktop` typechecks the game, checks the Rust shell on Linux, and builds the unsigned macOS app and Windows installer. It does not use signing secrets.

```bash
npm test
npm run build
cargo check --manifest-path src-tauri/Cargo.toml
```

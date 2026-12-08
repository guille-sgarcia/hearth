fn main() {
    // `allow-toggle-fullscreen` is generated from this command name.
    let attributes =
        tauri_build::Attributes::new().app_manifest(tauri_build::AppManifest::new().commands(&[
            "toggle_fullscreen",
            "write_save",
            "read_save",
        ]));
    tauri_build::try_build(attributes).expect("failed to run tauri-build");
}

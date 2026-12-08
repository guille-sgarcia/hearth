#[cfg(any(target_os = "macos", target_os = "windows"))]
use tauri::menu::PredefinedMenuItem;
use tauri::menu::{Menu, MenuItem, Submenu};
use tauri::webview::PageLoadEvent;
use tauri::{Manager, WebviewWindow};

/// Fills the display, or returns to the window, from the View menu and from F11.
#[tauri::command]
fn toggle_fullscreen(window: WebviewWindow) -> Result<(), String> {
    let next = !window.is_fullscreen().map_err(|err| err.to_string())?;
    window.set_fullscreen(next).map_err(|err| err.to_string())
}

const FULLSCREEN_HOOK: &str = r#"
(() => {
  if (window.__hearthDesktopFullscreen) return;
  window.__hearthDesktopFullscreen = true;
  window.addEventListener("keydown", (event) => {
    if (event.key !== "F11" || event.repeat) return;
    event.preventDefault();
    const invoke = window.__TAURI__ && window.__TAURI__.core && window.__TAURI__.core.invoke;
    if (invoke) invoke("toggle_fullscreen");
  }, true);
})();
"#;

#[cfg_attr(mobile, tauri::mobile_entry_point)]
pub fn run() {
    tauri::Builder::default()
        .invoke_handler(tauri::generate_handler![toggle_fullscreen])
        .on_page_load(|webview, payload| {
            if payload.event() == PageLoadEvent::Finished {
                let _ = webview.eval(FULLSCREEN_HOOK);
            }
        })
        .setup(|app| {
            let fullscreen =
                MenuItem::with_id(app, "fullscreen", "Full Screen", true, Some("F11"))?;
            let view = Submenu::with_items(app, "View", true, &[&fullscreen])?;
            let menu = Menu::new(app)?;
            #[cfg(target_os = "macos")]
            {
                let about = PredefinedMenuItem::about(app, Some("Hearth"), None)?;
                let sep = PredefinedMenuItem::separator(app)?;
                let hide = PredefinedMenuItem::hide(app, None)?;
                let hide_others = PredefinedMenuItem::hide_others(app, None)?;
                let show_all = PredefinedMenuItem::show_all(app, None)?;
                let sep_quit = PredefinedMenuItem::separator(app)?;
                let quit = PredefinedMenuItem::quit(app, None)?;
                let app_menu = Submenu::with_items(
                    app,
                    "Hearth",
                    true,
                    &[
                        &about,
                        &sep,
                        &hide,
                        &hide_others,
                        &show_all,
                        &sep_quit,
                        &quit,
                    ],
                )?;
                menu.append(&app_menu)?;
            }
            #[cfg(target_os = "windows")]
            {
                let quit = PredefinedMenuItem::quit(app, None)?;
                let file = Submenu::with_items(app, "File", true, &[&quit])?;
                menu.append(&file)?;
            }
            menu.append(&view)?;
            app.set_menu(menu)?;
            Ok(())
        })
        .on_menu_event(|app, event| {
            if event.id() == "fullscreen" {
                if let Some(window) = app.get_webview_window("main") {
                    let next = !window.is_fullscreen().unwrap_or(false);
                    let _ = window.set_fullscreen(next);
                }
            }
        })
        .run(tauri::generate_context!())
        .expect("error while running Hearth");
}

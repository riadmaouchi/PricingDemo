use crate::DESK_WINDOW;
use shell_rules::shortcut::ShowDeskShortcut;
use tauri::menu::{CheckMenuItem, Menu, MenuItem, PredefinedMenuItem};
use tauri::tray::TrayIconBuilder;
use tauri::{AppHandle, Manager, Runtime, WebviewWindow};
use tauri_plugin_autostart::ManagerExt;
use tauri_plugin_global_shortcut::{GlobalShortcutExt, ShortcutState};

const SHOW_THE_DESK: &str = "show-the-desk";
const OPEN_AT_LOGIN: &str = "open-at-login";
const QUIT: &str = "quit";

pub fn bring_forward<R: Runtime>(window: &WebviewWindow<R>) -> tauri::Result<()> {
    window.unminimize()?;
    window.show()?;
    window.set_focus()
}

pub fn show_the_desk_with<R: Runtime>(app: &AppHandle<R>, shortcut: &ShowDeskShortcut) {
    let registered = app
        .plugin(tauri_plugin_global_shortcut::Builder::new().build())
        .map_err(|error| error.to_string())
        .and_then(|()| {
            app.global_shortcut()
                .on_shortcut(shortcut.keys(), |app, _, event| {
                    if event.state == ShortcutState::Pressed {
                        show_the_desk(app);
                    }
                })
                .map_err(|error| error.to_string())
        });
    if let Err(error) = registered {
        eprintln!("The shortcut {} does not show the desk: {error}", shortcut.keys());
    }
}

pub fn offer_the_tray<R: Runtime>(app: &AppHandle<R>) -> tauri::Result<()> {
    if cfg!(target_os = "linux") {
        return Ok(());
    }

    app.plugin(tauri_plugin_autostart::Builder::new().build())?;
    let opens_at_login = app.autolaunch().is_enabled().unwrap_or(false);
    let at_login = CheckMenuItem::with_id(app, OPEN_AT_LOGIN, "Open at login", true, opens_at_login, None::<&str>)?;
    let menu = Menu::with_items(
        app,
        &[
            &MenuItem::with_id(app, SHOW_THE_DESK, "Show the desk", true, None::<&str>)?,
            &at_login,
            &PredefinedMenuItem::separator(app)?,
            &MenuItem::with_id(app, QUIT, "Quit", true, None::<&str>)?,
        ],
    )?;
    let mut tray = TrayIconBuilder::new()
        .menu(&menu)
        .tooltip("Pricing Desk")
        .on_menu_event(move |app, chosen| match chosen.id().as_ref() {
            SHOW_THE_DESK => show_the_desk(app),
            OPEN_AT_LOGIN => change_opening_at_login(app, &at_login),
            QUIT => app.exit(0),
            _ => {}
        });
    if let Some(icon) = app.default_window_icon() {
        tray = tray.icon(icon.clone());
    }
    tray.build(app).map(|_| ())
}

fn show_the_desk<R: Runtime>(app: &AppHandle<R>) {
    let windows = app.webview_windows();
    let (desk, panels): (Vec<_>, Vec<_>) = windows.values().partition(|window| window.label() == DESK_WINDOW);
    for window in panels.into_iter().chain(desk) {
        if let Err(error) = bring_forward(window) {
            eprintln!("The window {} could not be shown: {error}", window.label());
        }
    }
}

fn change_opening_at_login<R: Runtime>(app: &AppHandle<R>, at_login: &CheckMenuItem<R>) {
    let autolaunch = app.autolaunch();
    let changed = if autolaunch.is_enabled().unwrap_or(false) {
        autolaunch.disable()
    } else {
        autolaunch.enable()
    };
    if let Err(error) = changed {
        eprintln!("Opening at login could not be changed: {error}");
    }
    if let Err(error) = at_login.set_checked(autolaunch.is_enabled().unwrap_or(false)) {
        eprintln!("The menu does not tell whether the desk opens at login: {error}");
    }
}

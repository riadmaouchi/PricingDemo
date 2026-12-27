mod access;
mod panels;
mod updates;

use shell_rules::commands::ShellCommand;
use shell_rules::desk_host::{DeskHost, Environment};
use shell_rules::navigation::{Navigation, NavigationRules};
use shell_rules::settings::{SETTINGS_FILE, SettingsRefusal, ShellSettings};
use std::io::ErrorKind;
use std::path::Path;
use tauri::ipc::CapabilityBuilder;
use tauri::{AppHandle, Manager, RunEvent, Runtime, WebviewUrl, WebviewWindow, WebviewWindowBuilder, WindowEvent};
use url::Url;

const DESK_WINDOW: &str = "desk";
const SETTINGS_HELP_WINDOW: &str = "settings-help";
const PANEL_WINDOWS: &str = "panel:*";

const ENVIRONMENT: Environment = if cfg!(debug_assertions) {
    Environment::Development
} else {
    Environment::Production
};

#[tauri::command]
#[allow(clippy::needless_pass_by_value)]
fn keep_on_top<R: Runtime>(window: WebviewWindow<R>, on_top: bool) -> Result<(), String> {
    window.set_always_on_top(on_top).map_err(|error| error.to_string())
}

#[tauri::command]
#[allow(clippy::needless_pass_by_value)]
fn open_panel_window<R: Runtime>(app: AppHandle<R>, path: String, title: String) -> Result<(), String> {
    panels::open(&app, &path, &title)
}

fn desk_window<R: Runtime>(
    app: &AppHandle<R>,
    label: &str,
    title: &str,
    url: Url,
    settings: &ShellSettings,
) -> Result<WebviewWindow<R>, String> {
    let rules = NavigationRules::new(settings.desk_host.clone(), &settings.sign_in_hosts);
    WebviewWindowBuilder::new(app, label, WebviewUrl::External(url))
        .title(title)
        .inner_size(1440.0, 900.0)
        .on_navigation(move |target| match rules.of(target) {
            Navigation::StaysInTheShell => true,
            Navigation::OpensInTheSystemBrowser => {
                let _ = open::that_detached(target.as_str());
                false
            }
            Navigation::Refused => false,
        })
        .build()
        .map_err(|error| error.to_string())
}

fn desk_capability(desk_host: &DeskHost) -> CapabilityBuilder {
    ShellCommand::ALL.iter().fold(
        CapabilityBuilder::new("desk-host")
            .remote(format!("{desk_host}/*"))
            .window(DESK_WINDOW)
            .window(PANEL_WINDOWS),
        |capability, command| capability.permission(command.permission()),
    )
}

fn settings_in(directory: &Path) -> Result<ShellSettings, SettingsRefusal> {
    let written = match std::fs::read_to_string(directory.join(SETTINGS_FILE)) {
        Ok(content) => Some(content),
        Err(error) if error.kind() == ErrorKind::NotFound => None,
        Err(_) => return Err(SettingsRefusal::UnreadableFile),
    };
    ShellSettings::read(|name| std::env::var(name).ok(), written.as_deref(), ENVIRONMENT)
}

fn settings_help_window<R: Runtime>(app: &AppHandle<R>, refusal: SettingsRefusal) -> tauri::Result<()> {
    eprintln!("The desk shell cannot open the desk: {refusal}");
    WebviewWindowBuilder::new(app, SETTINGS_HELP_WINDOW, WebviewUrl::App("index.html".into()))
        .title(format!("Pricing desk: {refusal}"))
        .inner_size(720.0, 480.0)
        .build()
        .map(|_| ())
}

pub fn run() {
    let result = tauri::Builder::default()
        .plugin(
            tauri_plugin_window_state::Builder::new()
                .with_denylist(&[SETTINGS_HELP_WINDOW])
                .build(),
        )
        .invoke_handler(tauri::generate_handler![keep_on_top, open_panel_window])
        .setup(|app| {
            let handle = app.handle().clone();
            updates::look_for_an_update(&handle)?;
            let settings = match settings_in(&app.path().app_config_dir()?) {
                Ok(settings) => settings,
                Err(refusal) => {
                    settings_help_window(&handle, refusal)?;
                    return Ok(());
                }
            };
            app.add_capability(desk_capability(&settings.desk_host))?;
            let desk = desk_window(&handle, DESK_WINDOW, "Pricing desk", settings.desk_host.origin().clone(), &settings)?;
            if let Some(shortcut) = &settings.show_desk_shortcut {
                access::show_the_desk_with(&handle, shortcut);
            }
            access::offer_the_tray(&handle)?;
            app.manage(settings);
            panels::restore(&handle)?;
            desk.on_window_event(move |event| {
                if matches!(event, WindowEvent::Destroyed) {
                    handle.exit(0);
                }
            });
            desk.set_focus()?;
            Ok(())
        })
        .build(tauri::generate_context!());
    match result {
        Ok(shell) => shell.run(|app, event| {
            if matches!(event, RunEvent::Exit) {
                updates::install_the_downloaded_update(app);
            }
        }),
        Err(error) => {
            eprintln!("The desk shell stopped: {error}");
            std::process::exit(1);
        }
    }
}

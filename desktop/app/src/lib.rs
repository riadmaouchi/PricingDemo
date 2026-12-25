mod updates;

use shell_rules::commands::ShellCommand;
use shell_rules::desk_host::{DeskHost, Environment};
use shell_rules::navigation::{Navigation, NavigationRules};
use shell_rules::settings::{SETTINGS_FILE, SettingsRefusal, ShellSettings};
use std::io::ErrorKind;
use std::path::Path;
use tauri::ipc::CapabilityBuilder;
use tauri::{AppHandle, Manager, RunEvent, Runtime, WebviewUrl, WebviewWindow, WebviewWindowBuilder};
use url::Url;

const DESK_WINDOW: &str = "desk";
const SETTINGS_HELP_WINDOW: &str = "settings-help";
const PANEL_WINDOW_PREFIX: &str = "panel-";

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
    let settings = app.state::<ShellSettings>();
    let target = settings.desk_host.origin().join(&path).map_err(|error| error.to_string())?;
    if !settings.desk_host.serves(&target) {
        return Err("A panel opens on the desk host only.".to_owned());
    }

    let label = format!("{PANEL_WINDOW_PREFIX}{}", app.webview_windows().len());
    desk_window(&app, &label, &title, target, &settings).map(|_| ())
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
            .window(format!("{PANEL_WINDOW_PREFIX}*")),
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
            desk_window(&handle, DESK_WINDOW, "Pricing desk", settings.desk_host.origin().clone(), &settings)?;
            app.manage(settings);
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

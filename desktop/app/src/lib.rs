use shell_rules::commands::{Notification, ShellCommand};
use shell_rules::desk_host::{DeskHost, Environment};
use shell_rules::navigation::{Navigation, NavigationRules};
use shell_rules::settings::ShellSettings;
use tauri::ipc::CapabilityBuilder;
use tauri::{AppHandle, Manager, Runtime, WebviewUrl, WebviewWindow, WebviewWindowBuilder};
use tauri_plugin_notification::NotificationExt;
use tauri_plugin_opener::OpenerExt;
use url::Url;

const DESK_WINDOW: &str = "desk";
const PANEL_WINDOW_PREFIX: &str = "panel-";

const ENVIRONMENT: Environment = if cfg!(debug_assertions) {
    Environment::Development
} else {
    Environment::Production
};

#[tauri::command]
#[allow(clippy::needless_pass_by_value)]
fn notify<R: Runtime>(app: AppHandle<R>, title: String, body: String) -> Result<(), String> {
    let notification = Notification::new(&title, &body).map_err(|refusal| format!("{refusal:?}"))?;
    app.notification()
        .builder()
        .title(notification.title())
        .body(notification.body())
        .show()
        .map_err(|error| error.to_string())
}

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
    let opener = app.clone();
    WebviewWindowBuilder::new(app, label, WebviewUrl::External(url))
        .title(title)
        .inner_size(1440.0, 900.0)
        .on_navigation(move |target| match rules.of(target) {
            Navigation::StaysInTheShell => true,
            Navigation::OpensInTheSystemBrowser => {
                let _ = opener.opener().open_url(target.as_str(), None::<&str>);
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

pub fn run() {
    let settings = match ShellSettings::read(|name| std::env::var(name).ok(), ENVIRONMENT) {
        Ok(settings) => settings,
        Err(refusal) => {
            eprintln!("The desk shell cannot start: {refusal:?}");
            std::process::exit(2);
        }
    };

    let result = tauri::Builder::default()
        .plugin(tauri_plugin_single_instance::init(|app, _arguments, _directory| {
            if let Some(window) = app.get_webview_window(DESK_WINDOW) {
                let _ = window.unminimize();
                let _ = window.set_focus();
            }
        }))
        .plugin(tauri_plugin_notification::init())
        .plugin(tauri_plugin_opener::init())
        .invoke_handler(tauri::generate_handler![notify, keep_on_top, open_panel_window])
        .setup(move |app| {
            app.add_capability(desk_capability(&settings.desk_host))?;
            let handle = app.handle().clone();
            desk_window(&handle, DESK_WINDOW, "Pricing desk", settings.desk_host.origin().clone(), &settings)?;
            app.manage(settings);
            Ok(())
        })
        .run(tauri::generate_context!());
    if let Err(error) = result {
        eprintln!("The desk shell stopped: {error}");
        std::process::exit(1);
    }
}

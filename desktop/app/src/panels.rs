use crate::desk_window;
use shell_rules::open_panels::{OPEN_PANELS_FILE, OpenPanels, Panel, PanelRefusal};
use shell_rules::settings::ShellSettings;
use std::path::PathBuf;
use std::sync::{Mutex, MutexGuard, PoisonError};
use tauri::{AppHandle, Manager, Runtime, WindowEvent};

struct RememberedPanels {
    file: PathBuf,
    open: Mutex<OpenPanels>,
}

impl RememberedPanels {
    fn open(&self) -> MutexGuard<'_, OpenPanels> {
        self.open.lock().unwrap_or_else(PoisonError::into_inner)
    }

    fn keep(&self, panels: &OpenPanels) {
        let written = self
            .file
            .parent()
            .map_or(Ok(()), std::fs::create_dir_all)
            .and_then(|()| std::fs::write(&self.file, panels.written()));
        if let Err(error) = written {
            eprintln!("The open windows could not be remembered: {error}");
        }
    }
}

pub fn open<R: Runtime>(app: &AppHandle<R>, path: &str, title: &str) -> Result<(), String> {
    let panel = Panel::new(path, title).map_err(|refusal| refusal.to_string())?;
    if let Some(window) = app.get_webview_window(&panel.window_label()) {
        return window
            .unminimize()
            .and_then(|()| window.set_focus())
            .map_err(|error| error.to_string());
    }
    let remembered = app.state::<RememberedPanels>();
    {
        let mut panels = remembered.open();
        panels.open(panel.clone()).map_err(|refusal: PanelRefusal| refusal.to_string())?;
        remembered.keep(&panels);
    }
    show(app, &panel).inspect_err(|_| forget(app, &panel.window_label()))
}

pub fn restore<R: Runtime>(app: &AppHandle<R>) -> tauri::Result<()> {
    let file = app.path().app_config_dir()?.join(OPEN_PANELS_FILE);
    let panels = OpenPanels::remembered(std::fs::read_to_string(&file).ok().as_deref());
    let reopened: Vec<Panel> = panels.iter().cloned().collect();
    app.manage(RememberedPanels {
        file,
        open: Mutex::new(panels),
    });
    for panel in reopened {
        if let Err(error) = show(app, &panel) {
            eprintln!("The window {} could not be opened again: {error}", panel.path());
        }
    }
    Ok(())
}

fn show<R: Runtime>(app: &AppHandle<R>, panel: &Panel) -> Result<(), String> {
    let settings = app.state::<ShellSettings>();
    let address = settings.desk_host.origin().join(panel.path()).map_err(|error| error.to_string())?;
    let label = panel.window_label();
    let window = desk_window(app, &label, panel.title(), address, &settings)?;
    let app = app.clone();
    window.on_window_event(move |event| {
        if matches!(event, WindowEvent::CloseRequested { .. }) {
            forget(&app, &label);
        }
    });
    Ok(())
}

fn forget<R: Runtime>(app: &AppHandle<R>, window_label: &str) {
    let remembered = app.state::<RememberedPanels>();
    let mut panels = remembered.open();
    panels.close(window_label);
    remembered.keep(&panels);
}

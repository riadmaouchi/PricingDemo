use std::sync::{Mutex, PoisonError};
use tauri::{AppHandle, Manager, Runtime};
use tauri_plugin_updater::{Update, UpdaterExt};

#[derive(Default)]
struct DownloadedUpdate(Mutex<Option<(Update, Vec<u8>)>>);

pub fn look_for_an_update<R: Runtime>(app: &AppHandle<R>) -> tauri::Result<()> {
    if cfg!(target_os = "linux") || !carries_an_update_key(app) {
        return Ok(());
    }

    app.plugin(tauri_plugin_updater::Builder::new().build())?;
    app.manage(DownloadedUpdate::default());
    let app = app.clone();
    tauri::async_runtime::spawn(async move {
        match download(&app).await {
            Ok(Some(version)) => eprintln!("Version {version} is ready and will be installed when the desk is closed"),
            Ok(None) => {}
            Err(error) => eprintln!("No update could be read: {error}"),
        }
    });
    Ok(())
}

fn carries_an_update_key<R: Runtime>(app: &AppHandle<R>) -> bool {
    app.config()
        .plugins
        .0
        .get("updater")
        .and_then(|updater| updater.get("pubkey"))
        .and_then(|key| key.as_str())
        .is_some_and(|key| !key.is_empty())
}

async fn download<R: Runtime>(app: &AppHandle<R>) -> tauri_plugin_updater::Result<Option<String>> {
    let Some(update) = app.updater()?.check().await? else {
        return Ok(None);
    };
    let installer = update.download(|_, _| {}, || {}).await?;
    let version = update.version.clone();
    let downloaded = app.state::<DownloadedUpdate>();
    *downloaded.0.lock().unwrap_or_else(PoisonError::into_inner) = Some((update.restart_after_install(false), installer));
    Ok(Some(version))
}

pub fn install_the_downloaded_update<R: Runtime>(app: &AppHandle<R>) {
    let Some(downloaded) = app.try_state::<DownloadedUpdate>() else {
        return;
    };
    let ready = downloaded.0.lock().unwrap_or_else(PoisonError::into_inner).take();
    if let Some((update, installer)) = ready
        && let Err(error) = update.install(installer)
    {
        eprintln!("Version {} could not be installed: {error}", update.version);
    }
}

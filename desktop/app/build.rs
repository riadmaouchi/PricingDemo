use shell_rules::commands::ShellCommand;

fn main() {
    tauri_build::try_build(tauri_build::Attributes::new().app_manifest(tauri_build::AppManifest::new().commands(&ShellCommand::NAMES)))
        .unwrap_or_else(|error| panic!("the desktop shell cannot be built: {error}"));
}

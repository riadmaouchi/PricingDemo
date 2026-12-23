# 0056 — The desktop cockpit is a Tauri shell around the web cockpit

**Status.** Accepted by the maintainer on 23 December 2026, who asked to start the desktop cockpit (execution plan, items D1 to D3) before the end of item A3.

**Context.** Traders work on several screens all day: panels torn off onto other monitors, an inbox always on top, alerts that reach them while the browser is hidden, keys that work from anywhere, and other desk applications talking to the cockpit (FDC3). A browser tab gives none of that reliably. The cockpit is already its own workspace (`web/apps/cockpit`, decision 0050), served by the desk host with its session (the gateway cookie, tokens never in the browser), its content security policy and Trusted Types. The client site stays a web site.

**Decision.**
- **Tauri 2**, a small Rust shell with the system web view (WebView2 on Windows, WKWebView on macOS, WebKitGTK on Linux), in `desktop/`. It loads the cockpit from the configured desk host; it never bundles a copy of the desk, so every delivery reaches the desktop at once and the session, CSP and Trusted Types stay the gateway's.
- **The shell does only what a page cannot**, behind a narrow list of commands: windows per panel, always on top, global shortcuts, system tray, native notifications and single instance (see below), launch at login, signed auto-update of the shell, and later the FDC3 bridge. The cockpit page reaches no other command; the capability file of the shell lists them, and a test refuses any other.
- **The desk host is an `https` origin the shell is configured with**; the shell refuses anything else (`http`, credentials or a path in the address, an IP literal outside development), and navigation away from that origin opens the system browser instead of the shell window.
- **Sign-in goes through the gateway as on the web**: the OpenID Connect flow runs in the shell window against the desk host, so the session cookie lives in the web view and no token reaches the Rust side.
- **Rules are pure Rust in their own crate** (`desktop/shell-rules`: desk host validation, navigation, the command list), tested without a web view; the Tauri application crate only wires them. Rust is pinned in `mise.toml` like every workstation tool, and Dagger checks the whole shell (format, clippy with warnings as errors on the rules and the Tauri application, compiled against WebKitGTK, tests) in the `static` group.
- **No D-Bus dependency on Linux for now** (amended on 23 December 2026 with the maintainer): the Tauri notification, opener and single-instance plugins pull `zbus` 5, whose `zvariant`, `zvariant_derive` and `zbus_names` RustSec declares unmaintained (merged into `zbus` 6), and the dependency audit refuses them. The shell opens other pages with the `open` crate, the cockpit keeps its own browser notifications, and single instance and native notifications come back once the plugins move to `zbus` 6.
- **Installers are built in Dagger and signed** (Windows, macOS, Linux) once the application crate lands, and the end-to-end suite of the cockpit runs inside WebView2 and WKWebView before a release ships: WebKit is already one of our two end-to-end browsers, and its shared worker failed on 22 December (#474), so the WebKit web view is proven, never assumed.

Weighed against: **Electron** (Chromium everywhere, exactly the browser our end-to-end tests prove, but a 150 MB download, a Chromium and Node runtime per window and Node in the main process; kept as the fallback should WebKit not run the cockpit), and **.NET (Avalonia, MAUI) or Flutter** (native widgets, but the cockpit written a second time).

**Consequences.**
- A second language in the repository, limited to `desktop/`; its dependencies are locked (`Cargo.lock`) and audited with the others (OSV-Scanner reads Cargo lock files).
- The planner gives `desktop/` its own rule; a change there runs the rules crate checks, not the .NET or desk suites.
- D2 (panels on several screens) and D3 (FDC3) live in this shell; the hub connections stay one per hub whatever the number of windows.

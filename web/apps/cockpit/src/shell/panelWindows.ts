import type { ChainSelection } from "@pricing/desk-kit/chains/useOptionChainStream";
import { invoke, isTauri } from "@tauri-apps/api/core";
import { deskPathOf } from "./deskPaths";
import { panelWindowBase } from "./panelWindowAddress";
import type { DeskView } from "./TopBar";

const panelWindowSize = "popup,width=1440,height=900";

export type PanelWindow = { path: string; name: string; title: string };

export function panelWindowOf(view: DeskView, selection: ChainSelection, title: string): PanelWindow {
  return panelWindowAt(deskPathOf(view, selection), title);
}

export function panelWindowAt(viewPath: string, title: string): PanelWindow {
  return { path: `${panelWindowBase}${viewPath}`, name: `desk-panel${viewPath.replaceAll("/", "-")}`, title };
}

export async function openPanelWindow(panel: PanelWindow, runsInTheDesktopCockpit = isTauri()): Promise<void> {
  if (runsInTheDesktopCockpit) {
    await invoke("open_panel_window", { path: panel.path, title: panel.title });
    return;
  }
  const opened = window.open(panel.path, panel.name, panelWindowSize);
  if (opened === null) {
    throw new Error("The browser refused the window");
  }
  opened.focus();
}

const keptOnTopKey = "pricing-window-kept-on-top";

export function isWindowKeptOnTop(): boolean {
  return window.sessionStorage.getItem(keptOnTopKey) !== null;
}

export async function keepWindowOnTop(isOnTop: boolean): Promise<void> {
  await invoke("keep_on_top", { onTop: isOnTop });
  if (isOnTop) {
    window.sessionStorage.setItem(keptOnTopKey, "yes");
  } else {
    window.sessionStorage.removeItem(keptOnTopKey);
  }
}

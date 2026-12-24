import { readFromGateway, replaceOnGateway } from "@pricing/desk-kit/gateway/gatewayRequests";

export const sidePanels = ["none", "sheets", "quoteRequests", "positions", "assistant"] as const;

export type SidePanel = (typeof sidePanels)[number];

export type DeskLayout = { sidePanel: SidePanel; sidePanelPercent: number };

export const narrowestSidePanelPercent = 20;
export const widestSidePanelPercent = 70;
export const defaultDeskLayout: DeskLayout = { sidePanel: "none", sidePanelPercent: 35 };
export const deskLayoutPath = "/bff/desk-layout";

export function sidePanelPercentOf(percent: number): number {
  if (!Number.isFinite(percent)) {
    return defaultDeskLayout.sidePanelPercent;
  }
  return Math.round(Math.min(widestSidePanelPercent, Math.max(narrowestSidePanelPercent, percent)));
}

export function deskLayoutOf(stored: unknown): DeskLayout {
  const candidate = (stored ?? {}) as { sidePanel?: unknown; sidePanelPercent?: unknown };
  const sidePanel = sidePanels.find((panel) => panel === candidate.sidePanel) ?? defaultDeskLayout.sidePanel;
  const percent = typeof candidate.sidePanelPercent === "number" ? candidate.sidePanelPercent : Number.NaN;
  return { sidePanel, sidePanelPercent: sidePanelPercentOf(percent) };
}

export type DeskLayoutStore = {
  read: () => Promise<DeskLayout>;
  save: (layout: DeskLayout) => Promise<void>;
};

export const gatewayDeskLayoutStore: DeskLayoutStore = {
  read: async () => deskLayoutOf(await readFromGateway<unknown>(deskLayoutPath)),
  save: (layout) => replaceOnGateway(deskLayoutPath, layout),
};

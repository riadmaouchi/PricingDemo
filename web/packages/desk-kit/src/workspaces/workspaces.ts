export const widgetKinds = [
  "chain",
  "smile",
  "sheets",
  "quoteRequests",
  "positions",
  "markets",
  "ownTrades",
  "portfolio",
  "openRequests",
  "ticket",
  "underlyingPositions",
  "greeks",
  "result",
  "hedges",
  "risk",
  "alerts",
] as const;

export type WidgetKind = (typeof widgetKinds)[number];

export type WorkspaceWidget = {
  id: string;
  kind: WidgetKind;
  x: number;
  y: number;
  width: number;
  height: number;
  group?: string;
};

export type GroupChain = { group: string; underlyingSymbol: string; expiryDate: string };

export type Workspace = { id: string; name: string; widgets: WorkspaceWidget[]; chains?: GroupChain[] };

export type UserWorkspaces = { activeWorkspaceId: string; workspaces: Workspace[] };

export const mostWorkspaces = 10;
export const mostWidgetsPerWorkspace = 12;
export const mostCharactersPerName = 40;
export const gridColumns = 12;
export const tallestWidget = 40;
export const lowestRow = 200;

const kindsShownOnce: ReadonlySet<WidgetKind> = new Set<WidgetKind>([
  "sheets",
  "quoteRequests",
  "openRequests",
  "ticket",
  "hedges",
  "risk",
  "alerts",
]);

const identifier = /^[A-Za-z0-9_-]{1,40}$/;

const clamp = (value: number, lowest: number, highest: number) =>
  Math.min(highest, Math.max(lowest, Math.round(value)));

function widgetOf(value: unknown): WorkspaceWidget | null {
  const candidate = (value ?? {}) as Partial<Record<keyof WorkspaceWidget, unknown>>;
  const kind = widgetKinds.find((known) => known === candidate.kind);
  if (typeof candidate.id !== "string" || !identifier.test(candidate.id) || kind === undefined) {
    return null;
  }
  const numbers = [candidate.x, candidate.y, candidate.width, candidate.height];
  if (!numbers.every((number) => typeof number === "number" && Number.isFinite(number))) {
    return null;
  }
  const [x, y, width, height] = numbers as number[];
  const shownWidth = clamp(width ?? 1, 1, gridColumns);
  return {
    id: candidate.id,
    kind,
    width: shownWidth,
    x: clamp(x ?? 0, 0, gridColumns - shownWidth),
    y: clamp(y ?? 0, 0, lowestRow),
    height: clamp(height ?? 1, 1, tallestWidget),
    ...(typeof candidate.group === "string" && { group: candidate.group }),
  };
}

function workspaceOf(value: unknown): Workspace | null {
  const candidate = (value ?? {}) as Partial<Record<keyof Workspace, unknown>>;
  if (typeof candidate.id !== "string" || !identifier.test(candidate.id) || typeof candidate.name !== "string") {
    return null;
  }
  const name = candidate.name.trim().slice(0, mostCharactersPerName);
  if (!name || !Array.isArray(candidate.widgets)) {
    return null;
  }
  const widgets = candidate.widgets.map(widgetOf).filter((widget): widget is WorkspaceWidget => widget !== null);
  const distinct = widgets.filter((widget, index) => widgets.findIndex((other) => other.id === widget.id) === index);
  return {
    id: candidate.id,
    name,
    widgets: distinct.slice(0, mostWidgetsPerWorkspace),
    ...(Array.isArray(candidate.chains) && { chains: candidate.chains }),
  };
}

export function userWorkspacesOf(value: unknown): UserWorkspaces | null {
  const candidate = (value ?? {}) as Partial<Record<keyof UserWorkspaces, unknown>>;
  if (!Array.isArray(candidate.workspaces)) {
    return null;
  }
  const parsed = candidate.workspaces
    .map(workspaceOf)
    .filter((workspace): workspace is Workspace => workspace !== null);
  const workspaces = parsed
    .filter((workspace, index) => parsed.findIndex((other) => other.id === workspace.id) === index)
    .slice(0, mostWorkspaces);
  const first = workspaces[0];
  if (first === undefined) {
    return null;
  }
  const activeWorkspaceId = workspaces.some((workspace) => workspace.id === candidate.activeWorkspaceId)
    ? (candidate.activeWorkspaceId as string)
    : first.id;
  return { activeWorkspaceId, workspaces };
}

export function firstWorkspaces(name: string, idOf: () => string): UserWorkspaces {
  const workspace: Workspace = {
    id: idOf(),
    name,
    widgets: [
      { id: idOf(), kind: "quoteRequests", x: 0, y: 0, width: 5, height: 16 },
      { id: idOf(), kind: "chain", x: 5, y: 0, width: 7, height: 11 },
      { id: idOf(), kind: "smile", x: 5, y: 11, width: 7, height: 5 },
    ],
  };
  return { activeWorkspaceId: workspace.id, workspaces: [workspace] };
}

const designedClientPages = { trade: "chain", portfolio: "portfolio" } as const satisfies Record<string, WidgetKind>;

export function clientFirstWorkspaces(names: { trade: string; portfolio: string }, idOf: () => string): UserWorkspaces {
  const pageOf = (name: string, kind: WidgetKind): Workspace => ({
    id: idOf(),
    name,
    widgets: [{ id: idOf(), kind, x: 0, y: 0, width: gridColumns, height: 16 }],
  });
  const trade = pageOf(names.trade, designedClientPages.trade);
  const portfolio = pageOf(names.portfolio, designedClientPages.portfolio);
  return { activeWorkspaceId: trade.id, workspaces: [trade, portfolio] };
}

export function activeWorkspaceOf(all: UserWorkspaces): Workspace {
  return all.workspaces.find((workspace) => workspace.id === all.activeWorkspaceId) ?? (all.workspaces[0] as Workspace);
}

export const replaceWorkspace = (
  all: UserWorkspaces,
  id: string,
  change: (workspace: Workspace) => Workspace,
): UserWorkspaces => ({
  ...all,
  workspaces: all.workspaces.map((workspace) => (workspace.id === id ? change(workspace) : workspace)),
});

export function createWorkspace(
  all: UserWorkspaces,
  name: string,
  id: string,
  widgets: WorkspaceWidget[] = [],
): UserWorkspaces {
  const trimmed = name.trim().slice(0, mostCharactersPerName);
  if (!trimmed || all.workspaces.length >= mostWorkspaces) {
    return all;
  }
  return { activeWorkspaceId: id, workspaces: [...all.workspaces, { id, name: trimmed, widgets }] };
}

export function renameWorkspace(all: UserWorkspaces, id: string, name: string): UserWorkspaces {
  const trimmed = name.trim().slice(0, mostCharactersPerName);
  return trimmed ? replaceWorkspace(all, id, (workspace) => ({ ...workspace, name: trimmed })) : all;
}

export function resetWorkspace(all: UserWorkspaces, id: string, defaults: UserWorkspaces): UserWorkspaces {
  const index = all.workspaces.findIndex((workspace) => workspace.id === id);
  const shaped =
    defaults.workspaces.find((workspace) => workspace.name === all.workspaces[index]?.name) ??
    defaults.workspaces[index] ??
    defaults.workspaces[0];
  if (index < 0 || shaped === undefined) {
    return all;
  }
  return replaceWorkspace(all, id, (workspace) => ({ ...workspace, widgets: shaped.widgets }));
}

export function deleteWorkspace(all: UserWorkspaces, id: string): UserWorkspaces {
  const remaining = all.workspaces.filter((workspace) => workspace.id !== id);
  const first = remaining[0];
  if (first === undefined) {
    return all;
  }
  return { activeWorkspaceId: all.activeWorkspaceId === id ? first.id : all.activeWorkspaceId, workspaces: remaining };
}

export function activateWorkspace(all: UserWorkspaces, id: string): UserWorkspaces {
  return all.workspaces.some((workspace) => workspace.id === id) ? { ...all, activeWorkspaceId: id } : all;
}

export function canAddWidget(workspace: Workspace, kind: WidgetKind): boolean {
  return (
    workspace.widgets.length < mostWidgetsPerWorkspace &&
    !(kindsShownOnce.has(kind) && workspace.widgets.some((widget) => widget.kind === kind))
  );
}

export function addWidget(all: UserWorkspaces, kind: WidgetKind, id: string): UserWorkspaces {
  return replaceWorkspace(all, all.activeWorkspaceId, (workspace) => {
    if (!canAddWidget(workspace, kind)) {
      return workspace;
    }
    const bottom = workspace.widgets.reduce((lowest, widget) => Math.max(lowest, widget.y + widget.height), 0);
    return {
      ...workspace,
      widgets: [...workspace.widgets, { id, kind, x: 0, y: Math.min(bottom, lowestRow), width: 6, height: 10 }],
    };
  });
}

export function removeWidget(all: UserWorkspaces, widgetId: string): UserWorkspaces {
  return replaceWorkspace(all, all.activeWorkspaceId, (workspace) => ({
    ...workspace,
    widgets: workspace.widgets.filter((widget) => widget.id !== widgetId),
  }));
}

export function placeWidgets(
  all: UserWorkspaces,
  placed: readonly { i: string; x: number; y: number; w: number; h: number }[],
): UserWorkspaces {
  return replaceWorkspace(all, all.activeWorkspaceId, (workspace) => ({
    ...workspace,
    widgets: workspace.widgets.map((widget) => {
      const place = placed.find((item) => item.i === widget.id);
      return place
        ? (widgetOf({ ...widget, x: place.x, y: place.y, width: place.w, height: place.h }) ?? widget)
        : widget;
    }),
  }));
}

export function nudgeWidget(
  all: UserWorkspaces,
  widgetId: string,
  change: Partial<Record<"x" | "y" | "width" | "height", number>>,
): UserWorkspaces {
  return replaceWorkspace(all, all.activeWorkspaceId, (workspace) => ({
    ...workspace,
    widgets: workspace.widgets.map((widget) =>
      widget.id === widgetId
        ? (widgetOf({
            ...widget,
            x: widget.x + (change.x ?? 0),
            y: widget.y + (change.y ?? 0),
            width: widget.width + (change.width ?? 0),
            height: widget.height + (change.height ?? 0),
          }) ?? widget)
        : widget,
    ),
  }));
}

export function widgetsInReadingOrder<Placed extends { x: number; y: number }>(widgets: readonly Placed[]): Placed[] {
  return [...widgets].sort((first, second) => first.y - second.y || first.x - second.x);
}

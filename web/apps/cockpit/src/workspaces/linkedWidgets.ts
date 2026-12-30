import type { ChainSelection } from "@pricing/desk-kit/chains/useOptionChainStream";
import {
  activeWorkspaceOf,
  type GroupChain,
  replaceWorkspace,
  type UserWorkspaces,
  type WidgetKind,
  type Workspace,
  type WorkspaceWidget,
} from "@pricing/desk-kit/workspaces/workspaces";

export const widgetGroups = ["blue", "orange", "violet"] as const;
export type WidgetGroup = (typeof widgetGroups)[number];

const linkableKinds: ReadonlySet<WidgetKind> = new Set<WidgetKind>([
  "chain",
  "smile",
  "underlyingPositions",
  "greeks",
  "result",
  "hedges",
]);

export const canBeLinked = (kind: WidgetKind) => linkableKinds.has(kind);

export function groupOf(widget: WorkspaceWidget): WidgetGroup | null {
  return canBeLinked(widget.kind) ? (widgetGroups.find((group) => group === widget.group) ?? null) : null;
}

function isGroupChain(value: unknown): value is GroupChain {
  const { group, underlyingSymbol, expiryDate } = (value ?? {}) as Partial<GroupChain>;
  return (
    widgetGroups.some((known) => known === group) &&
    typeof underlyingSymbol === "string" &&
    underlyingSymbol !== "" &&
    typeof expiryDate === "string"
  );
}

const chainsOf = (workspace: Workspace) => (workspace.chains ?? []).filter(isGroupChain);

export function chainOfGroup(workspace: Workspace, group: WidgetGroup): ChainSelection | null {
  return chainsOf(workspace).find((chain) => chain.group === group) ?? null;
}

function withChain(workspace: Workspace, group: WidgetGroup, { underlyingSymbol, expiryDate }: ChainSelection) {
  return {
    ...workspace,
    chains: [...chainsOf(workspace).filter((chain) => chain.group !== group), { group, underlyingSymbol, expiryDate }],
  };
}

export function showInGroup(all: UserWorkspaces, group: WidgetGroup, chain: ChainSelection): UserWorkspaces {
  const shown = chainOfGroup(activeWorkspaceOf(all), group);
  if (shown?.underlyingSymbol === chain.underlyingSymbol && shown.expiryDate === chain.expiryDate) {
    return all;
  }
  return replaceWorkspace(all, all.activeWorkspaceId, (workspace) => withChain(workspace, group, chain));
}

export function linkWidget(
  all: UserWorkspaces,
  widgetId: string,
  group: WidgetGroup | null,
  startingChain: ChainSelection,
): UserWorkspaces {
  return replaceWorkspace(all, all.activeWorkspaceId, (workspace) => {
    const linked = {
      ...workspace,
      widgets: workspace.widgets.map((widget) => {
        if (widget.id !== widgetId) {
          return widget;
        }
        const { group: _, ...unlinked } = widget;
        return group === null ? unlinked : { ...unlinked, group };
      }),
    };
    return group === null || chainOfGroup(linked, group) !== null ? linked : withChain(linked, group, startingChain);
  });
}

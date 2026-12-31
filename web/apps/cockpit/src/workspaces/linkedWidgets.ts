import type { ChainSelection } from "@pricing/desk-kit/chains/useOptionChainStream";
import type { WidgetKind } from "@pricing/desk-kit/workspaces/widgetKinds";
import {
  type GroupChain,
  replaceWorkspace,
  type UserWorkspaces,
  type Workspace,
  type WorkspaceWidget,
} from "@pricing/desk-kit/workspaces/workspaces";
import { type WidgetGroup, widgetGroups } from "./widgetGroups";

const linkableKinds: ReadonlySet<WidgetKind> = new Set<WidgetKind>([
  "chain",
  "smile",
  "underlyingPositions",
  "greeks",
  "nearExpiries",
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
    (widgetGroups as readonly unknown[]).includes(group) &&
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

export function showInGroup(
  all: UserWorkspaces,
  workspaceId: string,
  group: WidgetGroup,
  chain: ChainSelection,
): UserWorkspaces {
  const named = all.workspaces.find((workspace) => workspace.id === workspaceId);
  const shown = named && chainOfGroup(named, group);
  if (shown?.underlyingSymbol === chain.underlyingSymbol && shown.expiryDate === chain.expiryDate) {
    return all;
  }
  return replaceWorkspace(all, workspaceId, (workspace) => withChain(workspace, group, chain));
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

import type { ReactNode } from "react";
import { useTranslation } from "react-i18next";
import { Group, Panel, Separator } from "react-resizable-panels";
import { sidePanelPercentOf } from "./deskLayout";
import "./ChainWorkspace.css";

const boardPanel = "board";
const sidePanel = "side";

export function ChainWorkspace({
  board,
  side,
  sidePanelPercent,
  onSidePanelPercent,
}: Readonly<{
  board: ReactNode;
  side: ReactNode;
  sidePanelPercent: number;
  onSidePanelPercent: (percent: number) => void;
}>) {
  const { t } = useTranslation();
  return (
    <Group
      className="chain-workspace"
      orientation="horizontal"
      defaultLayout={{ [boardPanel]: 100 - sidePanelPercent, [sidePanel]: sidePanelPercent }}
      onLayoutChanged={(layout) => onSidePanelPercent(sidePanelPercentOf(layout[sidePanel] ?? sidePanelPercent))}
    >
      <Panel id={boardPanel} className="chain-workspace-board">
        {board}
      </Panel>
      <Separator className="chain-workspace-separator" aria-label={t("panels.resize")} />
      <Panel id={sidePanel} className="chain-workspace-side">
        {side}
      </Panel>
    </Group>
  );
}

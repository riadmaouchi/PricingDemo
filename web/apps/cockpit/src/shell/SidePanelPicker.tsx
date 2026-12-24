import { PanelRightOpenIcon } from "lucide-react";
import { useTranslation } from "react-i18next";
import { type SidePanel, sidePanels } from "./deskLayout";
import { deskViewOptions } from "./TopBar";
import "./SidePanelPicker.css";

function labelOf(panel: SidePanel) {
  return panel === "none" || panel === "assistant"
    ? (`panels.${panel}` as const)
    : (deskViewOptions.find((option) => option.view === panel)?.label ?? "panels.none");
}

export function SidePanelPicker({
  sidePanel,
  offersAssistant,
  onSidePanel,
}: Readonly<{ sidePanel: SidePanel; offersAssistant: boolean; onSidePanel: (panel: SidePanel) => void }>) {
  const { t } = useTranslation();
  const offeredPanels = sidePanels.filter((panel) => panel !== "assistant" || offersAssistant);
  return (
    <label className="side-panel-picker" title={t("panels.sidePanel")}>
      <PanelRightOpenIcon className="size-3.5" aria-hidden="true" />
      <select
        aria-label={t("panels.sidePanel")}
        value={sidePanel}
        onChange={(event) => {
          const panel = offeredPanels.find((candidate) => candidate === event.target.value);
          if (panel) {
            onSidePanel(panel);
          }
        }}
      >
        {offeredPanels.map((panel) => (
          <option key={panel} value={panel}>
            {t(labelOf(panel))}
          </option>
        ))}
      </select>
    </label>
  );
}

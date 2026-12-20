import { useTranslation } from "react-i18next";
import { ToggleGroup, ToggleGroupItem } from "@/components/ui/toggle-group";
import { type SidePanel, sidePanels } from "./deskLayout";
import { deskViewOptions } from "./TopBar";
import "./SidePanelPicker.css";

function labelOf(panel: SidePanel) {
  return panel === "none"
    ? "panels.none"
    : (deskViewOptions.find((option) => option.view === panel)?.label ?? "panels.none");
}

export function SidePanelPicker({
  sidePanel,
  onSidePanel,
}: Readonly<{ sidePanel: SidePanel; onSidePanel: (panel: SidePanel) => void }>) {
  const { t } = useTranslation();
  return (
    <section className="side-panel-picker" aria-label={t("panels.sidePanel")}>
      <span className="side-panel-picker-label">{t("panels.sidePanel")}</span>
      <ToggleGroup
        type="single"
        size="sm"
        value={sidePanel}
        aria-label={t("panels.sidePanel")}
        onValueChange={(value) => {
          const panel = sidePanels.find((candidate) => candidate === value);
          if (panel) {
            onSidePanel(panel);
          }
        }}
      >
        {sidePanels.map((panel) => (
          <ToggleGroupItem key={panel} value={panel} aria-label={t("panels.beside", { view: t(labelOf(panel)) })}>
            {t(labelOf(panel))}
          </ToggleGroupItem>
        ))}
      </ToggleGroup>
    </section>
  );
}

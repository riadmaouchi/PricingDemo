import type { ChainSelection } from "@pricing/desk-kit/chains/useOptionChainStream";
import { AppWindowIcon } from "lucide-react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/ui/button";
import { addCockpitViewMessages } from "../i18n/cockpitViewMessages";
import { panelTitleOf } from "./panelTitle";
import { openPanelWindow, type PanelWindow, panelWindowOf } from "./panelWindows";
import type { DeskView } from "./TopBar";
import { toastOnDemand } from "./toastOnDemand";

addCockpitViewMessages();

type PanelWindowOpenerProps = {
  view: DeskView;
  selection: ChainSelection;
  open?: (panel: PanelWindow) => Promise<void>;
};

export function PanelWindowOpener({ view, selection, open = openPanelWindow }: Readonly<PanelWindowOpenerProps>) {
  const { t } = useTranslation();
  const label = t("panelWindow.open", { view: t(`deskViews.${view}`) });
  return (
    <Button
      type="button"
      variant="ghost"
      size="icon"
      aria-label={label}
      title={label}
      onClick={() => {
        open(panelWindowOf(view, selection, panelTitleOf(t, view, selection))).catch(() =>
          toastOnDemand.error(t("panelWindow.refused")),
        );
      }}
    >
      <AppWindowIcon aria-hidden="true" />
    </Button>
  );
}

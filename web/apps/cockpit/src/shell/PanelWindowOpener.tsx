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

type OpenPanelWindow = (panel: PanelWindow) => Promise<void>;

type WindowButtonProps = {
  label: string;
  size?: "icon" | "icon-xs";
  panelOf: () => PanelWindow;
  open?: OpenPanelWindow | undefined;
};

export function WindowButton({ label, size = "icon", panelOf, open = openPanelWindow }: Readonly<WindowButtonProps>) {
  const { t } = useTranslation();
  return (
    <Button
      type="button"
      variant="ghost"
      size={size}
      aria-label={label}
      title={label}
      onClick={() => {
        open(panelOf()).catch(() => toastOnDemand.error(t("panelWindow.refused")));
      }}
    >
      <AppWindowIcon aria-hidden="true" />
    </Button>
  );
}

type PanelWindowOpenerProps = { view: DeskView; selection: ChainSelection; open?: OpenPanelWindow };

export function PanelWindowOpener({ view, selection, open }: Readonly<PanelWindowOpenerProps>) {
  const { t } = useTranslation();
  return (
    <WindowButton
      label={t("panelWindow.open", { view: t(`deskViews.${view}`) })}
      panelOf={() => panelWindowOf(view, selection, panelTitleOf(t, view, selection))}
      open={open}
    />
  );
}

import { isTauri } from "@tauri-apps/api/core";
import { PinIcon, PinOffIcon } from "lucide-react";
import { useState } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/ui/button";
import { addCockpitViewMessages } from "../i18n/cockpitViewMessages";
import { isWindowKeptOnTop, keepWindowOnTop } from "./panelWindows";
import { toastOnDemand } from "./toastOnDemand";

addCockpitViewMessages();

type KeepOnTopButtonProps = { runsInTheDesktopCockpit?: boolean };

export function KeepOnTopButton({ runsInTheDesktopCockpit = isTauri() }: Readonly<KeepOnTopButtonProps>) {
  const { t } = useTranslation();
  const [isOnTop, setIsOnTop] = useState(isWindowKeptOnTop);
  if (!runsInTheDesktopCockpit) {
    return null;
  }
  const label = t("panelWindow.keepOnTop");
  const change = async () => {
    try {
      await keepWindowOnTop(!isOnTop);
      setIsOnTop(!isOnTop);
    } catch {
      toastOnDemand.error(t("panelWindow.notOnTop"));
    }
  };
  return (
    <Button
      type="button"
      variant="ghost"
      size="icon"
      aria-label={label}
      aria-pressed={isOnTop}
      title={label}
      onClick={() => void change()}
    >
      {isOnTop ? <PinOffIcon aria-hidden="true" /> : <PinIcon aria-hidden="true" />}
    </Button>
  );
}

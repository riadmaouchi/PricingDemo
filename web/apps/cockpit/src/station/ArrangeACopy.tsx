import { LayoutDashboardIcon } from "lucide-react";
import { useState } from "react";
import { useTranslation } from "react-i18next";
import { toast } from "sonner";
import { useLocation } from "wouter";
import { Button } from "@/components/ui/button";
import { addCockpitViewMessages } from "../i18n/cockpitViewMessages";
import { deskPathOf } from "../shell/deskPaths";
import { copyTheStation } from "../workspaces/stationWorkspace";

addCockpitViewMessages();

const workspacesPath = deskPathOf("workspaces", { underlyingSymbol: "", expiryDate: "" });

export function ArrangeACopy({ copy = copyTheStation }: Readonly<{ copy?: typeof copyTheStation }>) {
  const { t } = useTranslation();
  const [, navigate] = useLocation();
  const [isCopying, setIsCopying] = useState(false);
  const arrange = async () => {
    setIsCopying(true);
    try {
      if ((await copy(t("station.copyName"))) === "copied") {
        navigate(workspacesPath);
        return;
      }
      toast.error(t("station.tooManyWorkspaces"));
    } catch {
      toast.error(t("station.notCopied"));
    }
    setIsCopying(false);
  };
  return (
    <Button variant="ghost" size="sm" disabled={isCopying} onClick={() => void arrange()}>
      <LayoutDashboardIcon /> {t("station.arrangeACopy")}
    </Button>
  );
}

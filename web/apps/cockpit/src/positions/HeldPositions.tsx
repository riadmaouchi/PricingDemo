import { CloudOffIcon } from "lucide-react";
import type { ReactNode } from "react";
import { useTranslation } from "react-i18next";
import { EmptyState } from "@/components/kit/EmptyState";
import { LoadingState } from "@/components/kit/LoadingState";
import { addCockpitViewMessages } from "../i18n/cockpitViewMessages";
import type { DeskPosition } from "./positionMarks";
import { positionsRefreshInMilliseconds, useDeskPositions } from "./useDeskPositions";

addCockpitViewMessages();

export function HeldPositions({ children }: Readonly<{ children: (positions: readonly DeskPosition[]) => ReactNode }>) {
  const { t } = useTranslation();
  const { data, isError, isLoading } = useDeskPositions();
  if (isError) {
    return (
      <EmptyState
        tone="error"
        icon={<CloudOffIcon size={18} />}
        title={t("positions.unavailable")}
        hint={t("positions.unavailableHint", { seconds: positionsRefreshInMilliseconds / 1_000 })}
      />
    );
  }
  return isLoading ? <LoadingState label={t("positions.loading")} /> : children(data ?? []);
}

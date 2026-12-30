import type { TraderBoard } from "@pricing/desk-kit/chains/traderBoard";
import { useDeskClock } from "@pricing/desk-kit/shell/deskClock";
import { CloudOffIcon } from "lucide-react";
import { useEffect, useRef } from "react";
import { useTranslation } from "react-i18next";
import { EmptyState } from "@/components/kit/EmptyState";
import { LoadingState } from "@/components/kit/LoadingState";
import { addCockpitViewMessages } from "../i18n/cockpitViewMessages";
import { PositionsTable } from "../positions/PositionsTable";
import { positionSectionsOf } from "../positions/positionMarks";
import { positionsRefreshInMilliseconds, useDeskPositions } from "../positions/useDeskPositions";
import "./UnderlyingPositions.css";

addCockpitViewMessages();

export function UnderlyingPositions({
  underlyingSymbol,
  board,
  chosenOptionIds,
}: Readonly<{ underlyingSymbol: string; board: TraderBoard | null; chosenOptionIds: readonly string[] }>) {
  const { t } = useTranslation();
  const table = useRef<HTMLDivElement>(null);
  const chosenKey = chosenOptionIds.join(",");
  useEffect(() => {
    if (chosenKey !== "") {
      table.current?.querySelector('[aria-current="true"]')?.scrollIntoView({ block: "nearest" });
    }
  }, [chosenKey]);
  const now = useDeskClock().now();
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
  if (isLoading) {
    return <LoadingState label={t("positions.loading")} />;
  }
  const { open } = positionSectionsOf(
    (data ?? []).filter((position) => position.underlyingSymbol === underlyingSymbol),
    now,
  );
  return open.length === 0 ? (
    <p className="panel-hint">{t("station.noPosition", { underlying: underlyingSymbol })}</p>
  ) : (
    <div ref={table} className="underlying-positions">
      <PositionsTable
        title={t("positions.openSection")}
        positions={open}
        board={board}
        now={now}
        chosenOptionIds={chosenOptionIds}
      />
    </div>
  );
}

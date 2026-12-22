import { smileOf } from "@pricing/desk-kit/chains/marketPosition";
import { buildStrikeRows } from "@pricing/desk-kit/chains/strikeRows";
import type { TraderBoard } from "@pricing/desk-kit/chains/traderBoard";
import { lazy, Suspense } from "react";
import { useTranslation } from "react-i18next";

const SmileChart = lazy(() => import("../chains/SmileChart"));

export function SmileWidget({ board, theme }: Readonly<{ board: TraderBoard | null; theme: string }>) {
  const { t } = useTranslation();
  if (!board) {
    return <p className="panel-hint">{t("workspaces.smileWaiting")}</p>;
  }
  return (
    <Suspense fallback={<div className="smile-skeleton" />}>
      <SmileChart
        points={smileOf(buildStrikeRows(board), board.SpotPrice)}
        modelVolatility={board.ModelVolatility}
        spotPrice={board.SpotPrice}
        theme={theme}
      />
    </Suspense>
  );
}

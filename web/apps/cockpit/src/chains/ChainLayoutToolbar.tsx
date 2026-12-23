import { type ChainLayout, type OptionalColumnSet, optionalColumnSets } from "@pricing/desk-kit/chains/chainLayout";
import { ChartSplineIcon, Columns3Icon, PanelRightIcon } from "lucide-react";
import { lazy, type ReactNode, Suspense } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/ui/button";
import "./ChainLayoutToolbar.css";

const ChainColumnsMenu = lazy(() =>
  import("./ChainColumnsMenu").then((module) => ({ default: module.ChainColumnsMenu })),
);

import { signalThresholdsInTicks } from "@pricing/desk-kit/chains/marketPosition";

type ChainLayoutToolbarProps = {
  layout: ChainLayout;
  offeredColumnSets?: readonly OptionalColumnSet[];
  onToggleColumnSet: (set: OptionalColumnSet) => void;
  onToggleSmile: () => void;
  onToggleInspector: () => void;
  onResetColumnWidths: () => void;
  onChooseSignalThreshold: (thresholdInTicks: number) => void;
  besideTheChain?: ReactNode;
};

export function ChainLayoutToolbar({
  layout,
  offeredColumnSets = optionalColumnSets,
  onToggleColumnSet,
  onToggleSmile,
  onToggleInspector,
  onResetColumnWidths,
  onChooseSignalThreshold,
  besideTheChain,
}: Readonly<ChainLayoutToolbarProps>) {
  const { t } = useTranslation();
  return (
    <div className="chain-toolbar" role="toolbar" aria-label={t("layout.toolbar")}>
      <Suspense
        fallback={
          <Button variant="ghost" size="icon-xs" aria-label={t("layout.columns")} disabled>
            <Columns3Icon />
          </Button>
        }
      >
        <ChainColumnsMenu
          layout={layout}
          offeredColumnSets={offeredColumnSets}
          onToggleColumnSet={onToggleColumnSet}
          onResetColumnWidths={onResetColumnWidths}
        />
      </Suspense>
      <Button
        variant="ghost"
        size="icon-xs"
        aria-label={t("layout.smile")}
        title={t("layout.smile")}
        aria-pressed={layout.isSmileShown}
        onClick={onToggleSmile}
      >
        <ChartSplineIcon />
      </Button>
      <Button
        variant="ghost"
        size="icon-xs"
        aria-label={t("layout.inspector")}
        title={t("layout.inspector")}
        aria-pressed={layout.isInspectorShown}
        onClick={onToggleInspector}
      >
        <PanelRightIcon />
      </Button>
      <label className="chain-toolbar-threshold" title={t("signal.thresholdHelp")}>
        {t("signal.thresholdShort")}
        <select
          aria-label={t("signal.threshold")}
          value={layout.signalThresholdInTicks}
          onChange={(event) => onChooseSignalThreshold(Number(event.target.value))}
        >
          {signalThresholdsInTicks.map((threshold) => (
            <option key={threshold} value={threshold}>
              {threshold === 0 ? t("signal.ticks_zero") : t("signal.ticks", { count: threshold })}
            </option>
          ))}
        </select>
      </label>
      {besideTheChain}
      <span className="chain-toolbar-hint" title={t("signal.disclaimer")}>
        {t("signal.disclaimer")}
      </span>
    </div>
  );
}

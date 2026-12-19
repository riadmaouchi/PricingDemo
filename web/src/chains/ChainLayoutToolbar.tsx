import { ChartSplineIcon, Columns3Icon, PanelRightIcon } from "lucide-react";
import { lazy, Suspense } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/ui/button";
import { type ChainLayout, type OptionalColumnSet, optionalColumnSets } from "./chainLayout";

const ChainColumnsMenu = lazy(() =>
  import("./ChainColumnsMenu").then((module) => ({ default: module.ChainColumnsMenu })),
);

import { signalThresholdsInTicks } from "./marketPosition";

type ChainLayoutToolbarProps = {
  layout: ChainLayout;
  offeredColumnSets?: readonly OptionalColumnSet[];
  onToggleColumnSet: (set: OptionalColumnSet) => void;
  onToggleSmile: () => void;
  onToggleInspector: () => void;
  onResetColumnWidths: () => void;
  onChooseSignalThreshold: (thresholdInTicks: number) => void;
};

export function ChainLayoutToolbar({
  layout,
  offeredColumnSets = optionalColumnSets,
  onToggleColumnSet,
  onToggleSmile,
  onToggleInspector,
  onResetColumnWidths,
  onChooseSignalThreshold,
}: Readonly<ChainLayoutToolbarProps>) {
  const { t } = useTranslation();
  return (
    <div className="chain-toolbar" role="toolbar" aria-label={t("layout.toolbar")}>
      <Suspense
        fallback={
          <Button variant="ghost" size="sm" disabled>
            <Columns3Icon />
            {t("layout.columns")}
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
      <Button variant="ghost" size="sm" aria-pressed={layout.isSmileShown} onClick={onToggleSmile}>
        <ChartSplineIcon />
        {t("layout.smile")}
      </Button>
      <Button variant="ghost" size="sm" aria-pressed={layout.isInspectorShown} onClick={onToggleInspector}>
        <PanelRightIcon />
        {t("layout.inspector")}
      </Button>
      <label className="chain-toolbar-threshold" title={t("signal.thresholdHelp")}>
        {t("signal.threshold")}
        <select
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
      <span className="chain-toolbar-hint">{t("signal.disclaimer")}</span>
    </div>
  );
}

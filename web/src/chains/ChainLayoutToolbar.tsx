import { ChartSplineIcon, Columns3Icon, PanelRightIcon, RotateCcwIcon } from "lucide-react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/ui/button";
import { Popover, PopoverContent, PopoverTrigger } from "@/components/ui/popover";
import { type ChainLayout, type OptionalColumnSet, optionalColumnSets } from "./chainLayout";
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
      <Popover>
        <PopoverTrigger asChild>
          <Button variant="ghost" size="sm">
            <Columns3Icon />
            {t("layout.columns")}
          </Button>
        </PopoverTrigger>
        <PopoverContent className="w-60 p-2" align="start">
          <fieldset className="chain-columns">
            <legend className="provider-section-title">{t("layout.columns")}</legend>
            {offeredColumnSets.map((set) => (
              <label key={set} className="chain-columns-choice">
                <input
                  type="checkbox"
                  checked={layout.shownColumnSets.includes(set)}
                  onChange={() => onToggleColumnSet(set)}
                />
                {t(`layout.sets.${set}`)}
              </label>
            ))}
          </fieldset>
          <Button
            variant="ghost"
            size="sm"
            className="w-full justify-start"
            disabled={Object.keys(layout.columnWidths).length === 0}
            onClick={onResetColumnWidths}
          >
            <RotateCcwIcon />
            {t("layout.resetWidths")}
          </Button>
        </PopoverContent>
      </Popover>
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

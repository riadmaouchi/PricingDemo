import type { ChainLayout, OptionalColumnSet } from "@pricing/desk-kit/chains/chainLayout";
import { Columns3Icon, RotateCcwIcon } from "lucide-react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/ui/button";
import { Popover, PopoverContent, PopoverTrigger } from "@/components/ui/popover";

type ChainColumnsMenuProps = {
  layout: ChainLayout;
  offeredColumnSets: readonly OptionalColumnSet[];
  onToggleColumnSet: (set: OptionalColumnSet) => void;
  onResetColumnWidths: () => void;
};

export function ChainColumnsMenu({
  layout,
  offeredColumnSets,
  onToggleColumnSet,
  onResetColumnWidths,
}: Readonly<ChainColumnsMenuProps>) {
  const { t } = useTranslation();
  return (
    <Popover>
      <PopoverTrigger asChild>
        <Button variant="ghost" size="icon-xs" aria-label={t("layout.columns")} title={t("layout.columns")}>
          <Columns3Icon />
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
  );
}

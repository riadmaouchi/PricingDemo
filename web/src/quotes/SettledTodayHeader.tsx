import { useTranslation } from "react-i18next";
import { Input } from "@/components/ui/input";
import { TableCell, TableRow } from "@/components/ui/table";
import "./SettledTodayHeader.css";

type SettledTodayHeaderProps = {
  settledToday: number;
  shown: number;
  isExpanded: boolean;
  onToggle: () => void;
  search: string;
  onSearch: (search: string) => void;
};

export function SettledTodayHeader({
  settledToday,
  shown,
  isExpanded,
  onToggle,
  search,
  onSearch,
}: Readonly<SettledTodayHeaderProps>) {
  const { t } = useTranslation();
  return (
    <TableRow className="blotter-group">
      <TableCell colSpan={10}>
        <div className="settled-today">
          <button type="button" className="settled-today-toggle" aria-expanded={isExpanded} onClick={onToggle}>
            <span className="settled-today-chevron" aria-hidden="true" />
            {t("blotter.settledToday", { count: settledToday })}
          </button>
          {isExpanded && (
            <Input
              type="search"
              className="settled-today-search"
              aria-label={t("blotter.searchSettled")}
              placeholder={t("blotter.searchSettledHint")}
              value={search}
              onChange={(event) => onSearch(event.target.value)}
            />
          )}
          {isExpanded && search.trim() !== "" && (
            <output className="panel-hint">{t("blotter.settledMatches", { count: shown })}</output>
          )}
        </div>
      </TableCell>
    </TableRow>
  );
}

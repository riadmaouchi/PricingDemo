import {
  ActivityIcon,
  BriefcaseIcon,
  ClipboardListIcon,
  CoinsIcon,
  CrosshairIcon,
  FileSpreadsheetIcon,
  InboxIcon,
  LayoutDashboardIcon,
  LibraryIcon,
  ListOrderedIcon,
  type LucideIcon,
  NewspaperIcon,
  SlidersHorizontalIcon,
  TableIcon,
  WrenchIcon,
} from "lucide-react";
import { useTranslation } from "react-i18next";
import { ToggleGroup, ToggleGroupItem } from "@/components/ui/toggle-group";
import { viewShortcutOf } from "./deskShortcuts";
import { allDeskViews, type DeskView, deskViewOptions } from "./TopBar";
import "./DeskRail.css";

const viewIcons: Record<DeskView, LucideIcon> = {
  station: CrosshairIcon,
  chain: TableIcon,
  workspaces: LayoutDashboardIcon,
  trades: ListOrderedIcon,
  quoteRequests: InboxIcon,
  positions: BriefcaseIcon,
  review: ClipboardListIcon,
  sheets: FileSpreadsheetIcon,
  parameters: SlidersHorizontalIcon,
  tokens: CoinsIcon,
  news: NewspaperIcon,
  markets: ActivityIcon,
  instruments: LibraryIcon,
  operations: WrenchIcon,
};

type DeskRailProps = {
  view: DeskView;
  availableViews?: readonly DeskView[];
  onViewChange: (view: DeskView) => void;
};

export function DeskRail({ view, availableViews = allDeskViews, onViewChange }: Readonly<DeskRailProps>) {
  const { t } = useTranslation();
  return (
    <nav className="desk-rail" aria-label={t("topBar.navigation")}>
      <ToggleGroup
        type="single"
        orientation="vertical"
        value={view}
        onValueChange={(value) => {
          if (value) {
            onViewChange(value as DeskView);
          }
        }}
        aria-label={t("topBar.views")}
        className="desk-rail-views"
      >
        {deskViewOptions
          .filter((option) => availableViews.includes(option.view))
          .map((option) => {
            const Icon = viewIcons[option.view];
            return (
              <ToggleGroupItem
                key={option.view}
                value={option.view}
                className="desk-rail-view"
                data-view={option.view}
                title={`${t(option.label)} (${viewShortcutOf(option.view)})`}
              >
                <Icon aria-hidden="true" />
                <span className="desk-rail-label">{t(option.label)}</span>
              </ToggleGroupItem>
            );
          })}
      </ToggleGroup>
    </nav>
  );
}

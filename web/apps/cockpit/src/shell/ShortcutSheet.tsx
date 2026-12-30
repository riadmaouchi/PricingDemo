import { useTranslation } from "react-i18next";
import { Dialog, DialogContent, DialogDescription, DialogHeader, DialogTitle } from "@/components/ui/dialog";
import { viewShortcutOf } from "./deskShortcuts";
import { type DeskView, deskViewOptions } from "./TopBar";
import "./ShortcutSheet.css";

export function ShortcutSheet({
  isOpen,
  onOpenChange,
  availableViews,
}: Readonly<{ isOpen: boolean; onOpenChange: (isOpen: boolean) => void; availableViews: readonly DeskView[] }>) {
  const { t } = useTranslation();
  const lines = [
    [t("palette.shortcuts.palette"), t("palette.shortcuts.paletteKeys")],
    [t("palette.shortcuts.sheet"), "?"],
    ...deskViewOptions
      .filter((option) => availableViews.includes(option.view))
      .map((option) => [t(option.label), viewShortcutOf(option.view)]),
    ...(availableViews.includes("quoteRequests") || availableViews.includes("station")
      ? [
          [t("palette.shortcuts.nextRequest"), "J ↓"],
          [t("palette.shortcuts.previousRequest"), "K ↑"],
          [t("palette.shortcuts.pullOrResume"), "X"],
          [t("palette.shortcuts.price"), "P"],
          [t("palette.shortcuts.reject"), "R"],
          [t("palette.shortcuts.skew"), "← →"],
          [t("palette.shortcuts.volatility"), "− +"],
          [t("palette.shortcuts.applyVolatility"), "⏎"],
          [t("palette.shortcuts.hedge"), "H"],
        ]
      : []),
  ];
  return (
    <Dialog open={isOpen} onOpenChange={onOpenChange}>
      <DialogContent>
        <DialogHeader>
          <DialogTitle>{t("palette.shortcuts.title")}</DialogTitle>
          <DialogDescription>{t("palette.shortcuts.hint")}</DialogDescription>
        </DialogHeader>
        <dl className="shortcut-sheet">
          {lines.map(([action, keys]) => (
            <div key={action} className="shortcut-sheet-line">
              <dt>{action}</dt>
              <dd>
                <kbd>{keys}</kbd>
              </dd>
            </div>
          ))}
        </dl>
      </DialogContent>
    </Dialog>
  );
}

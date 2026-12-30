import type { ChainSelection } from "@pricing/desk-kit/chains/useOptionChainStream";
import { BotIcon, NewspaperIcon, XIcon } from "lucide-react";
import { lazy, Suspense } from "react";
import { useTranslation } from "react-i18next";
import { LoadingState } from "@/components/kit/LoadingState";
import { Button } from "@/components/ui/button";
import { addCockpitViewMessages } from "../i18n/cockpitViewMessages";
import type { Companion } from "./companions";
import "./DeskCompanion.css";

addCockpitViewMessages();

const MarketNewsView = lazy(() =>
  import("../news/MarketNewsView").then((module) => ({ default: module.MarketNewsView })),
);
const DeskAssistant = lazy(() =>
  import("../assistant/DeskAssistant").then((module) => ({ default: module.DeskAssistant })),
);

const companionPanelId = "desk-companion";
const icons = { news: NewspaperIcon, assistant: BotIcon };
const titles = { news: "deskViews.news", assistant: "panels.assistant" } as const;

export function CompanionButtons({
  shown,
  offersAssistant,
  onShow,
}: Readonly<{ shown: Companion | null; offersAssistant: boolean; onShow: (companion: Companion | null) => void }>) {
  const { t } = useTranslation();
  const offered: Companion[] = offersAssistant ? ["news", "assistant"] : ["news"];
  return offered.map((companion) => {
    const Icon = icons[companion];
    const label = t("companion.beside", { panel: t(titles[companion]) });
    return (
      <Button
        key={companion}
        type="button"
        variant={shown === companion ? "secondary" : "ghost"}
        size="icon"
        aria-label={label}
        title={label}
        aria-expanded={shown === companion}
        aria-controls={shown === companion ? companionPanelId : undefined}
        onClick={() => onShow(shown === companion ? null : companion)}
      >
        <Icon aria-hidden="true" />
      </Button>
    );
  });
}

export function CompanionPanel({
  shown,
  underlyingSymbol,
  chains,
  onClose,
}: Readonly<{
  shown: Companion;
  underlyingSymbol: string;
  chains: readonly ChainSelection[];
  onClose: () => void;
}>) {
  const { t } = useTranslation();
  const title = t(titles[shown]);
  return (
    <aside id={companionPanelId} className="desk-companion" aria-label={title}>
      <Button
        type="button"
        variant="ghost"
        className="desk-companion-close"
        size="icon-xs"
        aria-label={t("companion.close", { panel: title })}
        onClick={onClose}
      >
        <XIcon aria-hidden="true" />
      </Button>
      <div className="desk-companion-content">
        <Suspense fallback={<LoadingState label={t("companion.loading")} />}>
          {shown === "assistant" ? (
            <DeskAssistant chains={chains} />
          ) : (
            <MarketNewsView underlyingSymbol={underlyingSymbol} />
          )}
        </Suspense>
      </div>
    </aside>
  );
}

import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import {
  latestDecisionsFirst,
  type QuoteStreamMessage,
  rejectionReasonShown,
} from "@pricing/desk-kit/quotes/quoteStreams";
import { useState } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/ui/button";

export const recentDecisionCount = 6;

export function DecisionHistory({ stream }: Readonly<{ stream: QuoteStreamMessage }>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const [isShowingEveryDecision, setShowingEveryDecision] = useState(false);
  const decisions = latestDecisionsFirst(stream);
  const shownDecisions = isShowingEveryDecision ? decisions : decisions.slice(0, recentDecisionCount);
  return (
    <section className="blotter-history">
      <h4 className="panel-title">{t("blotter.historyTitle")}</h4>
      <ol
        aria-label={t("blotter.historyOf", {
          option: `${stream.UnderlyingSymbol} ${stream.ExpiryDate} ${stream.Strike}`,
        })}
      >
        {shownDecisions.map((decision) => (
          <li key={`${decision.AtUnixMilliseconds}-${decision.Kind}-${decision.Detail}`}>
            <time dateTime={new Date(decision.AtUnixMilliseconds).toISOString()}>
              {formatters.time.format(decision.AtUnixMilliseconds)}
            </time>{" "}
            <strong>{t(`blotter.decisions.${decision.Kind}`)}</strong>{" "}
            {decision.Kind === "Rejected" ? rejectionReasonShown(decision.Detail, t) : decision.Detail}{" "}
            <span className="blotter-history-author">{t("blotter.decidedBy", { who: decision.DecidedBy })}</span>
          </li>
        ))}
      </ol>
      {decisions.length > recentDecisionCount && (
        <Button
          variant="ghost"
          size="sm"
          className="blotter-history-toggle"
          aria-expanded={isShowingEveryDecision}
          onClick={() => setShowingEveryDecision((showing) => !showing)}
        >
          {isShowingEveryDecision
            ? t("blotter.showRecentDecisions", { count: recentDecisionCount })
            : t("blotter.showEveryDecision", { count: decisions.length })}
        </Button>
      )}
    </section>
  );
}

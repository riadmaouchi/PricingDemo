import type { TraderBoard } from "@pricing/desk-kit/chains/traderBoard";
import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import { useDeskClock } from "@pricing/desk-kit/shell/deskClock";
import { BriefcaseIcon, CloudOffIcon } from "lucide-react";
import { useEffect, useState } from "react";
import { useTranslation } from "react-i18next";
import { EmptyState } from "@/components/kit/EmptyState";
import { LoadingState } from "@/components/kit/LoadingState";
import { addCockpitViewMessages } from "../i18n/cockpitViewMessages";
import { BookRiskLadder } from "./BookRiskLadder";
import { bookExpiriesOf, waterfallOf } from "./bookRisk";
import { DeskStressPanel } from "./DeskStressPanel";
import "./ProfitAndLossParts.css";
import { PositionsTable } from "./PositionsTable";
import {
  type DeskPosition,
  deskGreeksOf,
  type ProfitAndLossExplain,
  positionSectionsOf,
  profitAndLossExplainOf,
  type ValuationPoint,
  valuationPointOf,
} from "./positionMarks";
import { positionsRefreshInMilliseconds, useDeskPositions } from "./useDeskPositions";
import { ValueAtRiskPanel } from "./ValueAtRiskPanel";
import { WhatIfPanel } from "./WhatIfPanel";

addCockpitViewMessages();

function ProfitAndLossExplainPanel({
  explain,
  since,
  onNewReference,
}: Readonly<{ explain: ProfitAndLossExplain; since: number; onNewReference: () => void }>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const steps = waterfallOf(explain);
  return (
    <section className="desk-explain" aria-label={t("positions.explain.title")}>
      <header className="desk-explain-header">
        <h3 className="provider-section-title">
          {t("positions.explain.title")} · {t("positions.explain.since", { time: formatters.time.format(since) })}
        </h3>
        <button type="button" className="desk-explain-reset" onClick={onNewReference}>
          {t("positions.explain.newReference")}
        </button>
      </header>
      <dl className="desk-explain-parts">
        {steps.map((step) => (
          <div
            key={step.part}
            className={`desk-explain-part desk-explain-part--${step.part} desk-explain-part--${
              step.to >= step.from ? "gain" : "loss"
            }`}
          >
            <dt>{t(`positions.explain.${step.part}`)}</dt>
            <span className="desk-explain-track" aria-hidden="true">
              <span
                className="desk-explain-bar"
                style={{ left: `${step.leftPercent}%`, width: `${step.widthPercent}%` }}
              />
            </span>
            <dd>{formatters.price.format(explain[step.part])}</dd>
          </div>
        ))}
      </dl>
    </section>
  );
}

function BookExpiryCalendar({ positions, now }: Readonly<{ positions: readonly DeskPosition[]; now: number }>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const expiries = bookExpiriesOf(positions, now);
  return (
    <section className="book-expiries" aria-label={t("positions.expiries.title")}>
      <h3 className="provider-section-title">{t("positions.expiries.title")}</h3>
      <ol className="book-expiries-list">
        {expiries.map((expiry) => {
          const isSoon =
            expiry.countdown.kind === "today" || (expiry.countdown.kind === "days" && expiry.countdown.days <= 1);
          return (
            <li key={expiry.expiryDate} className={`book-expiry${isSoon ? " book-expiry--soon" : ""}`}>
              <span className="book-expiry-date">
                {formatters.expiry.format(new Date(`${expiry.expiryDate}T00:00:00Z`))}
              </span>
              <span className="book-expiry-countdown">
                {expiry.countdown.kind === "days"
                  ? t("positions.expiries.inDays", { count: expiry.countdown.days })
                  : t("positions.expiries.today")}
              </span>
              <span>{expiry.underlyings.join(" ")}</span>
              <span>
                {t("positions.expiries.holding", {
                  count: expiry.openPositions,
                  contracts: formatters.amount.format(expiry.contracts),
                })}
              </span>
            </li>
          );
        })}
      </ol>
    </section>
  );
}

function useReferenceValuation(board: TraderBoard | null) {
  const [references, setReferences] = useState<Record<string, ValuationPoint>>({});
  const chainKey = board ? `${board.UnderlyingSymbol}|${board.ExpiryDate}` : null;
  useEffect(() => {
    if (board && chainKey && !(chainKey in references)) {
      setReferences((held) => ({ ...held, [chainKey]: valuationPointOf(board) }));
    }
  }, [board, chainKey, references]);
  const renew = () => {
    if (board && chainKey) {
      setReferences((held) => ({ ...held, [chainKey]: valuationPointOf(board) }));
    }
  };
  return { reference: chainKey ? (references[chainKey] ?? null) : null, renew };
}

export function DeskPositions({ board }: Readonly<{ board: TraderBoard | null }>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const [isShowingFlat, setIsShowingFlat] = useState(false);
  const positions = useDeskPositions();
  const amount = (value: number) => (Number.isFinite(value) ? formatters.price.format(value) : "—");
  const now = useDeskClock().now();
  const greeks = deskGreeksOf(positions.data ?? [], board);
  const hasNoPosition = (positions.data ?? []).length === 0;
  const sections = positionSectionsOf(positions.data ?? [], now);
  const { reference, renew } = useReferenceValuation(board);
  const explain =
    board && reference ? profitAndLossExplainOf(positions.data ?? [], reference, valuationPointOf(board)) : null;
  const realized = (positions.data ?? []).reduce((total, position) => total + position.realizedProfitAndLoss, 0);
  return (
    <section className="desk-positions" aria-label={t("positions.title")}>
      <header className="desk-positions-header">
        <h2 className="panel-title">{t("positions.title")}</h2>
        {(positions.data ?? []).length > 0 && (
          <p className="desk-positions-summary">
            {t("positions.summary", {
              open: sections.open.length,
              expired: sections.expired.length,
              flat: sections.flat.length,
              realized: amount(realized),
            })}
          </p>
        )}
      </header>
      <ValueAtRiskPanel />
      <DeskStressPanel />
      {positions.isError && (
        <EmptyState
          tone="error"
          icon={<CloudOffIcon size={18} />}
          title={t("positions.unavailable")}
          hint={t("positions.unavailableHint", { seconds: positionsRefreshInMilliseconds / 1_000 })}
        />
      )}
      {!positions.isError && hasNoPosition && positions.isLoading && <LoadingState label={t("positions.loading")} />}
      {!positions.isError && hasNoPosition && !positions.isLoading && (
        <EmptyState icon={<BriefcaseIcon size={18} />} title={t("positions.emptyTitle")} hint={t("positions.empty")} />
      )}
      {!positions.isError && !hasNoPosition && (
        <>
          {greeks.positionsOnTheChain > 0 && (
            <div className="desk-greeks" data-testid="desk-greeks">
              <p className="desk-greeks-caption">
                {t("positions.greeksOnTheChain", { count: greeks.positionsOnTheChain })}
              </p>
              {(
                [
                  ["delta", formatters.greek.format(greeks.delta)],
                  ["gamma", formatters.gamma.format(greeks.gamma)],
                  ["vegaPerPoint", amount(greeks.vega)],
                  ["thetaPerDay", amount(greeks.theta)],
                ] as const
              ).map(([greek, value]) => (
                <dl key={greek} className="desk-greek">
                  <dt>{t(`positions.${greek}`)}</dt>
                  <dd>{value}</dd>
                </dl>
              ))}
            </div>
          )}
          {board && greeks.positionsOnTheChain > 0 && <WhatIfPanel greeks={greeks} spot={board.SpotPrice} />}
          {board && sections.open.length > 0 && (
            <BookRiskLadder underlyingSymbol={board.UnderlyingSymbol} positions={positions.data ?? []} now={now} />
          )}
          {sections.open.length > 0 && <BookExpiryCalendar positions={positions.data ?? []} now={now} />}
          {explain && reference && explain.positionsExplained > 0 && (
            <ProfitAndLossExplainPanel explain={explain} since={reference.valuedAt} onNewReference={renew} />
          )}
          {sections.open.length > 0 && (
            <PositionsTable title={t("positions.openSection")} positions={sections.open} board={board} now={now} />
          )}
          {sections.expired.length > 0 && (
            <>
              <h3 className="provider-section-title">{t("positions.expiredSection")}</h3>
              <PositionsTable
                title={t("positions.expiredSection")}
                positions={sections.expired}
                board={board}
                now={now}
              />
            </>
          )}
          {sections.flat.length > 0 && (
            <>
              <button
                type="button"
                className="positions-flat-toggle"
                aria-expanded={isShowingFlat}
                onClick={() => setIsShowingFlat((shown) => !shown)}
              >
                {t("positions.flatSection", { count: sections.flat.length })}
              </button>
              {isShowingFlat && (
                <PositionsTable
                  title={t("positions.flatSectionTitle")}
                  positions={sections.flat}
                  board={board}
                  now={now}
                />
              )}
            </>
          )}
        </>
      )}
    </section>
  );
}

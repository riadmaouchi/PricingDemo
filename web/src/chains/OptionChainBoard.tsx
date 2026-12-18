import { ChevronDownIcon, SlidersHorizontalIcon, StarIcon } from "lucide-react";
import { lazy, type ReactNode, Suspense, useEffect, useMemo, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/ui/button";
import { Popover, PopoverContent, PopoverTrigger } from "@/components/ui/popover";
import { SpotIndexTable } from "../desk/MarketTables";
import { useVenueHealth } from "../desk/venueHealth";
import type { QuotedOptionRequest } from "../quotes/quoteStreams";
import { useQuoteTickets } from "../quotes/quoteTickets";
import { canMakePrices, useSignedInTrader } from "../session/useSignedInTrader";
import type { ChainSide } from "./ChainGrid";
import { ChainLayoutToolbar } from "./ChainLayoutToolbar";
import { clientColumnSets, optionalColumnSets, useChainLayout } from "./chainLayout";
import { countdownLabel } from "./ExpiryStrip";
import { describeExpiry, expiryCountdownOf } from "./expiryCalendar";
import { smileOf } from "./marketPosition";
import {
  boardAgeInSeconds,
  buildStrikeRows,
  isBoardFrozenAt,
  nearestStrikeToSpot,
  type StrikeRow,
  spotAgeInSeconds,
} from "./strikeRows";
import type { TraderBoard } from "./traderBoard";
import type { StreamStatus } from "./useOptionChainStream";

const ChainGrid = lazy(() => import("./ChainGrid"));
const QuoteTicket = lazy(() => import("../quotes/QuoteTicket").then((module) => ({ default: module.QuoteTicket })));
const OptionInspector = lazy(() => import("./OptionInspector").then((module) => ({ default: module.OptionInspector })));
const ChainOpportunities = lazy(() =>
  import("./ChainOpportunities").then((module) => ({ default: module.ChainOpportunities })),
);
const CrossVenueArbitrages = lazy(() =>
  import("./ChainOpportunities").then((module) => ({ default: module.CrossVenueArbitrages })),
);
const SmileChart = lazy(() => import("./SmileChart"));

import { useDeskFormatters } from "../i18n/deskLanguage";
import { useDeskClock } from "../shell/deskClock";

export type SpotDirection = "up" | "down" | "flat";

export function spotDirectionBetween(previous: number | undefined, current: number | undefined): SpotDirection | null {
  if (previous === undefined || current === undefined || previous === current) {
    return null;
  }
  return current > previous ? "up" : "down";
}

function useSpotDirection(spotPrice: number | undefined): SpotDirection {
  const previous = useRef<number | undefined>(spotPrice);
  const [direction, setDirection] = useState<SpotDirection>("flat");
  useEffect(() => {
    const next = spotDirectionBetween(previous.current, spotPrice);
    if (next) {
      setDirection(next);
    }
    previous.current = spotPrice;
  }, [spotPrice]);
  return direction;
}

type OptionChainBoardProps = {
  board: TraderBoard | null;
  status: StreamStatus;
  now: number;
  isFavourite: boolean;
  onToggleFavourite: () => void;
  theme?: string;
  canRequestPrices?: boolean;
  pricingParametersOf?: (underlyingSymbol: string, expiryDate: string) => ReactNode;
};

const spotArrows: Readonly<Record<SpotDirection, string>> = { up: "▲ ", down: "▼ ", flat: "" };

function WaitingBoard({ status }: Readonly<{ status: StreamStatus }>) {
  const { t } = useTranslation();
  return (
    <section className="board board--waiting">
      <div className="board-placeholder">
        <div className="pulse-dot" />
        <p>{status === "connecting" ? t("board.connecting") : t("board.pickExpiry")}</p>
      </div>
    </section>
  );
}

function quoteRequestOf(
  board: TraderBoard,
  rows: readonly StrikeRow[],
  strike: number,
  side: ChainSide,
): QuotedOptionRequest | null {
  const row = rows.find((candidate) => candidate.strike === strike);
  const optionId = side === "call" ? row?.callOptionId : row?.putOptionId;
  if (!optionId) {
    return null;
  }
  return {
    optionId,
    underlyingSymbol: board.UnderlyingSymbol,
    expiryDate: board.ExpiryDate,
    strike,
    right: side === "call" ? "Call" : "Put",
    chainStrikes: rows.map((candidate) => ({
      strike: candidate.strike,
      callOptionId: candidate.callOptionId ?? null,
      putOptionId: candidate.putOptionId ?? null,
    })),
  };
}

export function OptionChainBoard({
  board,
  status,
  now,
  isFavourite,
  onToggleFavourite,
  theme = "terminal",
  canRequestPrices = false,
  pricingParametersOf,
}: Readonly<OptionChainBoardProps>) {
  const rows = useMemo(() => (board ? buildStrikeRows(board) : []), [board]);
  const canRequestPricesOnThisChain = canRequestPrices && board !== null && !board.IsExpired;
  const { open: openQuoteTicket } = useQuoteTickets();
  const smile = useMemo(() => (board ? smileOf(rows, board.SpotPrice) : []), [rows, board]);
  const {
    layout,
    toggleColumnSet,
    toggleSmile,
    toggleInspector,
    recordColumnWidths,
    resetColumnWidths,
    chooseSignalThreshold,
  } = useChainLayout();
  const offeredColumnSets = canMakePrices(useSignedInTrader().data) ? optionalColumnSets : clientColumnSets;
  const shownColumnSets = layout.shownColumnSets.filter((set) => offeredColumnSets.includes(set));
  const [inspection, setInspection] = useState<{ chainKey: string; strike: number } | null>(null);
  const spotDirection = useSpotDirection(board?.SpotPrice);
  const chainKey = board ? `${board.UnderlyingSymbol}|${board.ExpiryDate}` : "";
  const selectedStrike = inspection?.chainKey === chainKey ? inspection.strike : null;
  const { t } = useTranslation();
  const formatters = useDeskFormatters();

  if (!board) {
    return <WaitingBoard status={status} />;
  }

  const shownStrike = selectedStrike ?? nearestStrikeToSpot(rows, board.SpotPrice);
  const inspectedRow = rows.find((row) => row.strike === shownStrike) ?? null;
  const requestQuote = (strike: number, side: ChainSide) => {
    const quoteRequest = quoteRequestOf(board, rows, strike, side);
    if (quoteRequest === null) {
      return;
    }
    if (!layout.isInspectorShown) {
      toggleInspector();
    }
    openQuoteTicket(quoteRequest);
  };
  const spotAge = spotAgeInSeconds(board, now);
  const isFrozen = isBoardFrozenAt(board, now);
  const isMarketReliable = !board.IsSpotStale && !board.IsExpired && !isFrozen;
  const expiryLabel = describeExpiry(board.ExpiryDate, formatters.expiry);
  return (
    <section className="board">
      <header className="ticker">
        <Button
          variant="ghost"
          size="icon-sm"
          aria-pressed={isFavourite}
          aria-label={isFavourite ? t("favourites.remove") : t("favourites.add")}
          onClick={onToggleFavourite}
        >
          <StarIcon className={isFavourite ? "fill-[var(--brand)] text-[var(--brand)]" : "text-muted-foreground"} />
        </Button>
        <div className="ticker-instrument">
          <span className="ticker-symbol">{board.UnderlyingSymbol}</span>
          <span className="ticker-expiry">
            {expiryLabel} · {countdownLabel(t, expiryCountdownOf(board.ExpiryDate, now))}
          </span>
        </div>
        <Popover>
          <PopoverTrigger asChild>
            <button
              type="button"
              className={`ticker-item ticker-spot ticker-spot--${spotDirection}`}
              title={t("markets.openSpotIndex")}
            >
              <span className="ticker-label">{t("board.spot")}</span>
              <span className="ticker-value" data-testid="spot-price">
                {spotArrows[spotDirection]}
                {formatters.price.format(board.SpotPrice)}
              </span>
            </button>
          </PopoverTrigger>
          <PopoverContent align="start" className="spot-index-popover">
            <SpotIndexPopover underlyingSymbol={board.UnderlyingSymbol} />
          </PopoverContent>
        </Popover>
        <div
          className={`ticker-item ${board.IsSpotStale || isFrozen ? "ticker-item--alert" : "ticker-item--ok"}`}
          {...(isFrozen ? { role: "alert" } : {})}
        >
          <span className="ticker-label">{t("board.freshness")}</span>
          <span className="ticker-value">
            {isFrozen
              ? t("board.frozen", { seconds: boardAgeInSeconds(board, now) })
              : board.IsSpotStale
                ? t("board.stale", { seconds: spotAge })
                : t("board.fresh", { seconds: spotAge })}
          </span>
        </div>
        <div className="ticker-item">
          <span className="ticker-label">{t("board.options")}</span>
          <span className="ticker-value">{board.Composition.OptionIds.length}</span>
        </div>
        <div className="ticker-item" title={t("board.forwardHelp")}>
          <span className="ticker-label">{t("board.forward")}</span>
          <span className="ticker-value" data-testid="forward">
            {Number.isFinite(board.Forward) ? formatters.price.format(board.Forward) : "—"}
          </span>
        </div>
        <div className="ticker-item">
          <span className="ticker-label">{t("board.modelVolatility")}</span>
          <span className="ticker-value" data-testid="model-volatility">
            {Number.isNaN(board.ModelVolatility) ? "—" : formatters.volatility.format(board.ModelVolatility)}
          </span>
        </div>
        {pricingParametersOf && (
          <Popover>
            <PopoverTrigger asChild>
              <button
                type="button"
                className="ticker-item ticker-item--action"
                title={t("parameters.open")}
                data-testid="pricing-parameters-trigger"
              >
                <span className="ticker-label">{t("board.parameters")}</span>{" "}
                <span className="ticker-value ticker-value--action">
                  <SlidersHorizontalIcon aria-hidden="true" />v{board.PricingParametersVersion}
                  <ChevronDownIcon aria-hidden="true" />
                </span>
              </button>
            </PopoverTrigger>
            <PopoverContent align="end" className="pricing-parameters-popover">
              {pricingParametersOf(board.UnderlyingSymbol, board.ExpiryDate)}
            </PopoverContent>
          </Popover>
        )}
        {board.IsExpired && <span className="badge badge--alert">{t("board.expired")}</span>}
      </header>
      <div className="board-body">
        <div className="board-main">
          <ChainLayoutToolbar
            layout={layout}
            offeredColumnSets={offeredColumnSets}
            onToggleColumnSet={toggleColumnSet}
            onToggleSmile={toggleSmile}
            onToggleInspector={toggleInspector}
            onResetColumnWidths={resetColumnWidths}
            onChooseSignalThreshold={chooseSignalThreshold}
          />
          {layout.isSmileShown && (
            <Suspense fallback={<div className="smile-skeleton" />}>
              <SmileChart
                points={smile}
                modelVolatility={board.ModelVolatility}
                spotPrice={board.SpotPrice}
                theme={theme}
              />
            </Suspense>
          )}
          <div className="board-grid">
            <Suspense fallback={<div className="grid-skeleton" />}>
              <ChainGrid
                rows={rows}
                selectedStrike={shownStrike}
                onSelectStrike={(strike) => setInspection({ chainKey, strike })}
                shownColumnSets={shownColumnSets}
                columnWidths={layout.columnWidths}
                onColumnWidthsChosen={recordColumnWidths}
                signalThresholdInTicks={layout.signalThresholdInTicks}
                isMarketReliable={isMarketReliable}
                forward={board.Forward}
                {...(canRequestPricesOnThisChain ? { onRequestQuote: requestQuote } : {})}
              />
            </Suspense>
          </div>
        </div>
        {layout.isInspectorShown && (
          <aside className="board-side">
            <Suspense fallback={null}>
              {canRequestPrices && <QuoteTicket />}
              <OptionInspector
                row={inspectedRow}
                underlyingSymbol={board.UnderlyingSymbol}
                expiryLabel={expiryLabel}
                modelVolatility={board.ModelVolatility}
                spotPrice={board.SpotPrice}
                venueNames={board.VenueNames}
                signalThresholdInTicks={layout.signalThresholdInTicks}
                isMarketReliable={isMarketReliable}
                {...(canRequestPricesOnThisChain
                  ? {
                      onRequestQuote: (side: "call" | "put") => {
                        if (inspectedRow) {
                          requestQuote(inspectedRow.strike, side);
                        }
                      },
                    }
                  : {})}
              />
              <ChainOpportunities
                rows={rows}
                forward={board.Forward}
                thresholdInTicks={layout.signalThresholdInTicks}
                isMarketReliable={isMarketReliable}
                onSelectStrike={(strike) => setInspection({ chainKey, strike })}
              />
              <CrossVenueArbitrages
                rows={rows}
                spotPrice={board.SpotPrice}
                venueNames={board.VenueNames}
                isMarketReliable={isMarketReliable}
                onSelectStrike={(strike) => setInspection({ chainKey, strike })}
              />
            </Suspense>
          </aside>
        )}
      </div>
    </section>
  );
}

function SpotIndexPopover({ underlyingSymbol }: Readonly<{ underlyingSymbol: string }>) {
  const { t } = useTranslation();
  const clock = useDeskClock();
  const venueHealth = useVenueHealth(underlyingSymbol);
  return (
    <section aria-label={t("markets.spotIndex")}>
      <h3 className="panel-title">
        {t("markets.spotIndex")} · {underlyingSymbol}
      </h3>
      <SpotIndexTable health={venueHealth.data ?? []} now={clock.now()} />
    </section>
  );
}

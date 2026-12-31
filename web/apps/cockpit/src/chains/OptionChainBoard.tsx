import type { ChainSide } from "@pricing/desk-kit/chains/ChainGrid";
import { type ChainFocus, type ChosenOption, optionsInFocusOn } from "@pricing/desk-kit/chains/chainFocus";
import {
  clientColumnSets,
  type OptionalColumnSet,
  optionalColumnSets,
  useChainLayout,
} from "@pricing/desk-kit/chains/chainLayout";
import { describeExpiry } from "@pricing/desk-kit/chains/expiryCalendar";
import { smileOf } from "@pricing/desk-kit/chains/marketPosition";
import { buildStrikeRows, isBoardFrozenAt, nearestStrikeToSpot } from "@pricing/desk-kit/chains/strikeRows";
import type { TraderBoard } from "@pricing/desk-kit/chains/traderBoard";
import type { StreamStatus } from "@pricing/desk-kit/chains/useOptionChainStream";
import { useQuoteTickets } from "@pricing/desk-kit/quotes/quoteTickets";
import { canMakePrices, useSignedInTrader } from "@pricing/desk-kit/session/useSignedInTrader";
import { lazy, type ReactNode, Suspense, useContext, useEffect, useMemo, useRef, useState } from "react";
import { createPortal } from "react-dom";
import { useTranslation } from "react-i18next";
import { ChainLayoutToolbar } from "./ChainLayoutToolbar";
import { ChainTicker, type SpotDirection } from "./ChainTicker";
import { ChainTopLineContext } from "./chainTopLine";

const ChainGrid = lazy(() => import("@pricing/desk-kit/chains/ChainGrid"));
const QuoteTicket = lazy(() =>
  import("@pricing/desk-kit/quotes/QuoteTicket").then((module) => ({ default: module.QuoteTicket })),
);
const OptionInspector = lazy(() => import("./OptionInspector").then((module) => ({ default: module.OptionInspector })));
const OptionRoutePanel = lazy(() =>
  import("./OptionRoutePanel").then((module) => ({ default: module.OptionRoutePanel })),
);
const ChainOpportunities = lazy(() =>
  import("./ChainOpportunities").then((module) => ({ default: module.ChainOpportunities })),
);
const CrossVenueArbitrages = lazy(() =>
  import("./ChainOpportunities").then((module) => ({ default: module.CrossVenueArbitrages })),
);
const SmileChart = lazy(() => import("./SmileChart"));

import { quoteRequestOf } from "@pricing/desk-kit/chains/quoteRequests";
import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";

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

const stationSmileHeight = 130;
const stationColumnSets: readonly OptionalColumnSet[] = ["delta"];

type OptionChainBoardProps = {
  board: TraderBoard | null;
  status: StreamStatus;
  now: number;
  isFavourite: boolean;
  onToggleFavourite: () => void;
  theme?: string;
  canRequestPrices?: boolean;
  pricingParametersOf?: (underlyingSymbol: string, expiryDate: string) => ReactNode;
  besideTheChain?: ReactNode;
  focus?: ChainFocus | null;
};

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

const isMarketReliableAt = (board: TraderBoard, now: number) =>
  !board.IsSpotStale && !board.IsExpired && !isBoardFrozenAt(board, now);

export function OptionChainBoard({
  board,
  status,
  now,
  isFavourite,
  onToggleFavourite,
  theme = "terminal",
  canRequestPrices = false,
  pricingParametersOf,
  besideTheChain,
  focus = null,
}: Readonly<OptionChainBoardProps>) {
  const isInTheStation = focus !== null;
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
  const shownColumnSets = useMemo(
    () =>
      isInTheStation ? stationColumnSets : layout.shownColumnSets.filter((set) => offeredColumnSets.includes(set)),
    [isInTheStation, layout.shownColumnSets, offeredColumnSets],
  );
  const [inspection, setInspection] = useState<{ chainKey: string; strike: number } | null>(null);
  const spotDirection = useSpotDirection(board?.SpotPrice);
  const chainKey = board ? `${board.UnderlyingSymbol}|${board.ExpiryDate}` : "";
  const selectedStrike = inspection?.chainKey === chainKey ? inspection.strike : null;
  const formatters = useDeskFormatters();
  const topLine = useContext(ChainTopLineContext);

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
  const chosenOptions = focus === null ? [] : optionsInFocusOn(focus.options, board);
  const isMarketReliable = isMarketReliableAt(board, now);
  const expiryLabel = describeExpiry(board.ExpiryDate, formatters.expiry);
  const ticker = (
    <ChainTicker
      board={board}
      now={now}
      expiryLabel={expiryLabel}
      spotDirection={spotDirection}
      isFavourite={isFavourite}
      onToggleFavourite={onToggleFavourite}
      pricingParametersOf={pricingParametersOf}
    />
  );
  return (
    <section className="board">
      {topLine === null ? ticker : topLine.slot && createPortal(ticker, topLine.slot)}
      <div className="board-body">
        <div className="board-main">
          {(isInTheStation || layout.isSmileShown) && (
            <Suspense fallback={<div className="smile-skeleton" />}>
              <SmileChart
                points={smile}
                modelVolatility={board.ModelVolatility}
                spotPrice={board.SpotPrice}
                theme={theme}
                {...(isInTheStation
                  ? { height: stationSmileHeight, chosenStrikes: chosenOptions.map((option) => option.strike) }
                  : {})}
              />
            </Suspense>
          )}
          <div className="board-grid">
            <Suspense fallback={<div className="grid-skeleton" />}>
              <ChainGrid
                rows={rows}
                selectedStrike={isInTheStation ? null : shownStrike}
                onSelectStrike={(strike) => setInspection({ chainKey, strike })}
                shownColumnSets={shownColumnSets}
                {...(focus
                  ? {
                      chosenOptions,
                      onChooseOption: ({ strike, side }: ChosenOption) => {
                        if (quoteRequestOf(board, rows, strike, side) !== null) {
                          focus.onChooseOption({
                            underlyingSymbol: board.UnderlyingSymbol,
                            expiryDate: board.ExpiryDate,
                            strike,
                            side,
                          });
                        }
                      },
                    }
                  : { columnWidths: layout.columnWidths, onColumnWidthsChosen: recordColumnWidths })}
                signalThresholdInTicks={layout.signalThresholdInTicks}
                isMarketReliable={isMarketReliable}
                forward={board.Forward}
                isNarrow={isInTheStation}
                tools={
                  isInTheStation ? null : (
                    <ChainLayoutToolbar
                      layout={layout}
                      offeredColumnSets={offeredColumnSets}
                      onToggleColumnSet={toggleColumnSet}
                      onToggleSmile={toggleSmile}
                      onToggleInspector={toggleInspector}
                      onResetColumnWidths={resetColumnWidths}
                      onChooseSignalThreshold={chooseSignalThreshold}
                      besideTheChain={besideTheChain}
                    />
                  )
                }
                {...(canRequestPricesOnThisChain ? { onRequestQuote: requestQuote } : {})}
              />
            </Suspense>
          </div>
        </div>
        {!isInTheStation && layout.isInspectorShown && (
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
              {canRequestPrices && (
                <OptionRoutePanel
                  row={inspectedRow}
                  underlyingSymbol={board.UnderlyingSymbol}
                  expiryDate={board.ExpiryDate}
                />
              )}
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

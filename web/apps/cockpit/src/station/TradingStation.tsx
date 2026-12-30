import { type ChainFocus, type OptionInFocus, optionsInFocusOn } from "@pricing/desk-kit/chains/chainFocus";
import { quoteRequestOf } from "@pricing/desk-kit/chains/quoteRequests";
import { buildStrikeRows, nearestStrikeToSpot } from "@pricing/desk-kit/chains/strikeRows";
import type { TraderBoard } from "@pricing/desk-kit/chains/traderBoard";
import { addQuoteMessages } from "@pricing/desk-kit/i18n/quoteMessages";
import { type BrowserAlerts, notificationAlerts } from "@pricing/desk-kit/quotes/browserAlerts";
import { CalculatorIcon } from "lucide-react";
import { useCallback, useEffect, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import { useHistoryState } from "wouter/use-browser-location";
import { EmptyState } from "@/components/kit/EmptyState";
import { ToggleGroup, ToggleGroupItem } from "@/components/ui/toggle-group";
import { addCockpitViewMessages } from "../i18n/cockpitViewMessages";
import { browserChime, type Chime } from "../quotes/arrivalChime";
import { readClientMarkOuts } from "../quotes/clientMarkOuts";
import { RequestDetail } from "../quotes/RequestDetail";
import { useRequestInbox } from "../quotes/useRequestInbox";
import { packageRowsIn } from "../sheets/packageForTheTicket";
import { emptySheetRow, positiveNumberOf, type SheetRow } from "../sheets/pricingSheet";
import type { StationMarket } from "../shell/DeskShell";
import { PackageCalculator } from "./PackageCalculator";
import { PriceCalculator } from "./PriceCalculator";
import { chainOfTheRequest, optionsOfTheRequest } from "./requestInFocus";
import { StationRequests } from "./StationRequests";
import { UnderlyingBook } from "./UnderlyingBook";
import "./TradingStation.css";

addQuoteMessages();

addCockpitViewMessages();

type TradingStationProps = StationMarket & {
  alerts?: BrowserAlerts;
  chime?: Chime;
  readMarkOuts?: typeof readClientMarkOuts;
};

const ticketParts = ["request", "calculator"] as const;

function optionAtTheMoneyOf(board: TraderBoard): OptionInFocus | null {
  const strike = nearestStrikeToSpot(buildStrikeRows(board), board.SpotPrice);
  return strike === null
    ? null
    : { underlyingSymbol: board.UnderlyingSymbol, expiryDate: board.ExpiryDate, strike, side: "call" };
}

function calculatedOptionOf(board: TraderBoard | null, chosen: OptionInFocus | null): OptionInFocus | null {
  if (board === null) {
    return null;
  }
  return chosen !== null && optionsInFocusOn([chosen], board).length > 0 ? chosen : optionAtTheMoneyOf(board);
}

function listedOptionIdOf(board: TraderBoard | null, option: OptionInFocus | null): string[] {
  if (board === null || option === null) {
    return [];
  }
  const optionId = quoteRequestOf(board, buildStrikeRows(board), option.strike, option.side)?.optionId;
  return optionId ? [optionId] : [];
}

function optionOfTheRow(row: SheetRow): OptionInFocus {
  return {
    underlyingSymbol: row.underlyingSymbol,
    expiryDate: row.expiryDate,
    strike: positiveNumberOf(row.strike) ?? 0,
    side: row.right === "Put" ? "put" : "call",
  };
}

export function TradingStation({
  chainOf,
  board,
  underlyingSymbol,
  followChain,
  alerts = notificationAlerts,
  chime = browserChime,
  readMarkOuts = readClientMarkOuts,
}: Readonly<TradingStationProps>) {
  const { t } = useTranslation();
  const inbox = useRequestInbox({ alerts, chime });
  const {
    selected,
    isChosen,
    choices,
    now,
    streams,
    act,
    setFailure,
    failure,
    desk,
    refreshDesk,
    keyCommand,
    hedgeCalls,
  } = inbox;
  const carriedState = useHistoryState();
  const [packageRows, setPackageRows] = useState(() => packageRowsIn(carriedState));
  const [calculatingSinceChoice, setCalculatingSinceChoice] = useState(packageRows === null ? null : choices);
  const [chosenOption, setChosenOption] = useState<OptionInFocus | null>(null);
  const [rowsToAdd, setRowsToAdd] = useState<SheetRow[]>([]);
  const request = isChosen ? selected : null;
  const shownRequest = calculatingSinceChoice === choices ? null : request;
  const calculatedOption =
    shownRequest === null && packageRows === null ? calculatedOptionOf(board, chosenOption) : null;
  const placement = `${choices}|${shownRequest?.RequestId ?? ""}`;
  const lastPlacement = useRef<string | null>(null);
  useEffect(() => {
    if (lastPlacement.current === placement) {
      return;
    }
    lastPlacement.current = placement;
    if (shownRequest !== null) {
      followChain(chainOfTheRequest(shownRequest));
    }
  });
  const rowsAreAdded = useCallback(() => setRowsToAdd([]), []);
  const calculatePackage = (rows: SheetRow[]) => {
    setPackageRows(rows);
    setCalculatingSinceChoice(choices);
  };
  const addToTheSheet = (option: OptionInFocus, quantity: string) =>
    setRowsToAdd([
      {
        ...emptySheetRow(crypto.randomUUID()),
        underlyingSymbol: option.underlyingSymbol,
        expiryDate: option.expiryDate,
        strike: String(option.strike),
        right: option.side === "put" ? "Put" : "Call",
        quantity,
      },
    ]);
  const calculateOn = (option: OptionInFocus) => {
    setPackageRows(null);
    setChosenOption(option);
    setCalculatingSinceChoice(choices);
  };
  const shownPackage = shownRequest === null ? packageRows : null;
  const optionInTheCalculator = calculatedOption === null ? [] : [calculatedOption];
  const focus: ChainFocus = {
    options:
      shownPackage?.map(optionOfTheRow) ??
      (shownRequest === null ? optionInTheCalculator : optionsOfTheRequest(shownRequest)),
    onChooseOption: calculateOn,
  };
  const chosenOptionIds =
    shownRequest === null ? listedOptionIdOf(board, calculatedOption) : shownRequest.Legs.map((leg) => leg.OptionId);
  return (
    <div className="trading-station">
      <div className="trading-station-requests">
        <StationRequests inbox={inbox} shownRequestId={shownRequest?.RequestId ?? null} />
      </div>
      <div className="trading-station-chain">{chainOf(focus)}</div>
      <div className="trading-station-book">
        <UnderlyingBook
          underlyingSymbol={underlyingSymbol}
          board={board}
          desk={desk}
          onHedged={() => void refreshDesk()}
          chosenOptionIds={chosenOptionIds}
          hedgeCalls={hedgeCalls}
          rowsToAdd={rowsToAdd}
          onAdded={rowsAreAdded}
          onCalculate={calculatePackage}
        />
      </div>
      <div className="trading-station-ticket">
        {request && (
          <ToggleGroup
            type="single"
            value={shownRequest === null ? "calculator" : "request"}
            onValueChange={(part) => {
              if (part) {
                setCalculatingSinceChoice(part === "calculator" ? choices : null);
              }
            }}
            aria-label={t("station.ticket")}
            className="inspector-tabs trading-station-ticket-parts"
          >
            {ticketParts.map((part) => (
              <ToggleGroupItem key={part} value={part} className="inspector-tab">
                {t(`station.ticketParts.${part}`)}
              </ToggleGroupItem>
            ))}
          </ToggleGroup>
        )}
        {failure && (
          <p className="quote-notice" role="alert">
            {t("blotter.failed", { reason: failure })}
          </p>
        )}
        {shownRequest && (
          <RequestDetail
            key={shownRequest.RequestId}
            stream={shownRequest}
            streams={streams}
            act={act}
            onFailure={setFailure}
            desk={desk}
            readMarkOuts={readMarkOuts}
            keyCommand={keyCommand}
            pricedInUnitsAt={now}
          />
        )}
        {shownPackage && <PackageCalculator rows={shownPackage} onClose={() => setPackageRows(null)} />}
        {board && calculatedOption && (
          <PriceCalculator
            board={board}
            option={calculatedOption}
            now={now}
            onChooseOption={calculateOn}
            onAddToTheSheet={addToTheSheet}
          />
        )}
        {shownRequest === null && shownPackage === null && calculatedOption === null && (
          <EmptyState
            icon={<CalculatorIcon size={18} />}
            title={t("station.noTicket")}
            hint={t("station.noTicketHint")}
          />
        )}
      </div>
    </div>
  );
}

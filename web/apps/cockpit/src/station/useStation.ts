import { type ChainFocus, type OptionInFocus, optionsInFocusOn } from "@pricing/desk-kit/chains/chainFocus";
import { quoteRequestOf } from "@pricing/desk-kit/chains/quoteRequests";
import { buildStrikeRows, nearestStrikeToSpot } from "@pricing/desk-kit/chains/strikeRows";
import type { TraderBoard } from "@pricing/desk-kit/chains/traderBoard";
import { type BrowserAlerts, notificationAlerts } from "@pricing/desk-kit/quotes/browserAlerts";
import { useCallback, useEffect, useRef, useState } from "react";
import { useHistoryState } from "wouter/use-browser-location";
import { browserChime, type Chime } from "../quotes/arrivalChime";
import { useRequestInbox } from "../quotes/useRequestInbox";
import { packageRowsIn } from "../sheets/packageForTheTicket";
import { emptySheetRow, positiveNumberOf, type SheetRow } from "../sheets/pricingSheet";
import type { StationMarket } from "../shell/DeskShell";
import { chainOfTheRequest, optionsOfTheRequest } from "./requestInFocus";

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

export type Station = ReturnType<typeof useStation>;

type StationOptions = Pick<StationMarket, "board" | "followChain"> & {
  alerts?: BrowserAlerts;
  chime?: Chime;
  chainFollowsTheRequest?: boolean;
  listensToKeys?: boolean;
};

export function useStation({
  board,
  followChain,
  alerts = notificationAlerts,
  chime = browserChime,
  chainFollowsTheRequest = true,
  listensToKeys = true,
}: Readonly<StationOptions>) {
  const inbox = useRequestInbox({ alerts, chime, listensToKeys });
  const { selected, isChosen, choices } = inbox;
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
    if (!chainFollowsTheRequest || lastPlacement.current === placement) {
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
  const closePackage = () => setPackageRows(null);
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
  const showTheCalculator = (isShown: boolean) => setCalculatingSinceChoice(isShown ? choices : null);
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
  return {
    inbox,
    request,
    shownRequest,
    shownPackage,
    calculatedOption,
    focus,
    chosenOptionIds,
    rowsToAdd,
    rowsAreAdded,
    calculatePackage,
    closePackage,
    addToTheSheet,
    calculateOn,
    showTheCalculator,
  };
}

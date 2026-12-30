import type { BrowserAlerts } from "@pricing/desk-kit/quotes/browserAlerts";
import type { Chime } from "../quotes/arrivalChime";
import type { readClientMarkOuts } from "../quotes/clientMarkOuts";
import type { StationMarket } from "../shell/DeskShell";
import { ArrangeACopy } from "./ArrangeACopy";
import { StationRequests } from "./StationRequests";
import { StationTicket } from "./StationTicket";
import { UnderlyingBook } from "./UnderlyingBook";
import { useStation } from "./useStation";
import "./TradingStation.css";

type TradingStationProps = StationMarket & {
  alerts?: BrowserAlerts;
  chime?: Chime;
  readMarkOuts?: typeof readClientMarkOuts;
};

export function TradingStation({
  chainOf,
  board,
  underlyingSymbol,
  followChain,
  readMarkOuts,
  ...arrivals
}: Readonly<TradingStationProps>) {
  const station = useStation({ board, followChain, ...arrivals });
  const { inbox, shownRequest } = station;
  return (
    <div className="trading-station">
      <div className="trading-station-requests">
        <StationRequests inbox={inbox} shownRequestId={shownRequest?.RequestId ?? null} />
        <ArrangeACopy />
      </div>
      <div className="trading-station-chain">{chainOf(station.focus)}</div>
      <div className="trading-station-book">
        <UnderlyingBook
          underlyingSymbol={underlyingSymbol}
          board={board}
          desk={inbox.desk}
          onHedged={() => void inbox.refreshDesk()}
          chosenOptionIds={station.chosenOptionIds}
          hedgeCalls={inbox.hedgeCalls}
          rowsToAdd={station.rowsToAdd}
          onAdded={station.rowsAreAdded}
          onCalculate={station.calculatePackage}
        />
      </div>
      <div className="trading-station-ticket">
        <StationTicket station={station} board={board} {...(readMarkOuts ? { readMarkOuts } : {})} />
      </div>
    </div>
  );
}

import type { TraderBoard } from "@pricing/desk-kit/chains/traderBoard";
import { addQuoteMessages } from "@pricing/desk-kit/i18n/quoteMessages";
import { type BrowserAlerts, notificationAlerts } from "@pricing/desk-kit/quotes/browserAlerts";
import { MousePointerClickIcon } from "lucide-react";
import type { ReactNode } from "react";
import { useTranslation } from "react-i18next";
import { EmptyState } from "@/components/kit/EmptyState";
import { addCockpitViewMessages } from "../i18n/cockpitViewMessages";
import { browserChime, type Chime } from "../quotes/arrivalChime";
import { readClientMarkOuts } from "../quotes/clientMarkOuts";
import { RequestDetail } from "../quotes/RequestDetail";
import { useRequestInbox } from "../quotes/useRequestInbox";
import { StationRequests } from "./StationRequests";
import { UnderlyingBook } from "./UnderlyingBook";
import "./TradingStation.css";

addQuoteMessages();

addCockpitViewMessages();

type TradingStationProps = {
  chain: ReactNode;
  board: TraderBoard | null;
  underlyingSymbol: string;
  alerts?: BrowserAlerts;
  chime?: Chime;
  readMarkOuts?: typeof readClientMarkOuts;
};

export function TradingStation({
  chain,
  board,
  underlyingSymbol,
  alerts = notificationAlerts,
  chime = browserChime,
  readMarkOuts = readClientMarkOuts,
}: Readonly<TradingStationProps>) {
  const { t } = useTranslation();
  const inbox = useRequestInbox({ alerts, chime });
  const { selected, isChosen, streams, act, setFailure, failure, desk, refreshDesk, keyCommand } = inbox;
  return (
    <div className="trading-station">
      <div className="trading-station-requests">
        <StationRequests inbox={inbox} />
      </div>
      <div className="trading-station-chain">{chain}</div>
      <div className="trading-station-book">
        <UnderlyingBook
          underlyingSymbol={underlyingSymbol}
          board={board}
          desk={desk}
          onHedged={() => void refreshDesk()}
        />
      </div>
      <div className="trading-station-ticket">
        {failure && (
          <p className="quote-notice" role="alert">
            {t("blotter.failed", { reason: failure })}
          </p>
        )}
        {selected && isChosen ? (
          <RequestDetail
            key={selected.RequestId}
            stream={selected}
            streams={streams}
            act={act}
            onFailure={setFailure}
            desk={desk}
            readMarkOuts={readMarkOuts}
            keyCommand={keyCommand}
          />
        ) : (
          <EmptyState
            icon={<MousePointerClickIcon size={18} />}
            title={t("station.noTicket")}
            hint={t("station.noTicketHint")}
          />
        )}
      </div>
    </div>
  );
}

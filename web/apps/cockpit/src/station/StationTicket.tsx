import type { TraderBoard } from "@pricing/desk-kit/chains/traderBoard";
import { addQuoteMessages } from "@pricing/desk-kit/i18n/quoteMessages";
import { CalculatorIcon } from "lucide-react";
import { useTranslation } from "react-i18next";
import { EmptyState } from "@/components/kit/EmptyState";
import { ToggleGroup, ToggleGroupItem } from "@/components/ui/toggle-group";
import { addCockpitViewMessages } from "../i18n/cockpitViewMessages";
import { readClientMarkOuts } from "../quotes/clientMarkOuts";
import { RequestDetail } from "../quotes/RequestDetail";
import { PackageCalculator } from "./PackageCalculator";
import { PriceCalculator } from "./PriceCalculator";
import type { Station } from "./useStation";
import "./StationTicket.css";

addQuoteMessages();

addCockpitViewMessages();

const ticketParts = ["request", "calculator"] as const;

type StationTicketProps = {
  station: Station;
  board: TraderBoard | null;
  hasASheet?: boolean;
  readMarkOuts?: typeof readClientMarkOuts;
};

export function StationTicket({
  station,
  board,
  hasASheet = true,
  readMarkOuts = readClientMarkOuts,
}: Readonly<StationTicketProps>) {
  const { t } = useTranslation();
  const { request, shownRequest, shownPackage, calculatedOption } = station;
  const { streams, act, failure, setFailure, desk, keyCommand, now } = station.inbox;
  return (
    <div className="station-ticket">
      {request && (
        <ToggleGroup
          type="single"
          value={shownRequest === null ? "calculator" : "request"}
          onValueChange={(part) => {
            if (part) {
              station.showTheCalculator(part === "calculator");
            }
          }}
          aria-label={t("station.ticket")}
          className="inspector-tabs station-ticket-parts"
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
          onHedged={() => void station.inbox.refreshDesk()}
        />
      )}
      {shownPackage && <PackageCalculator rows={shownPackage} onClose={station.closePackage} />}
      {board && calculatedOption && (
        <PriceCalculator
          board={board}
          option={calculatedOption}
          now={now}
          onChooseOption={station.calculateOn}
          {...(hasASheet ? { onAddToTheSheet: station.addToTheSheet } : {})}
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
  );
}

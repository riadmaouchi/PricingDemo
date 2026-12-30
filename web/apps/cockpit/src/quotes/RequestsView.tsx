import { RequestAnalysis } from "../analysis/RequestAnalysis";
import { DeskParentOrders } from "./DeskParentOrders";
import { InboxTable, QuoteBlotter } from "./QuoteBlotter";
import type { RequestInbox } from "./useRequestInbox";
import "./RequestsView.css";

type RequestsViewProps = {
  isBelowTheRiskStrip: boolean;
  inbox?: RequestInbox;
  showsTheRequest?: boolean;
};

export function RequestsView({ isBelowTheRiskStrip, inbox, showsTheRequest = true }: Readonly<RequestsViewProps>) {
  const table = { steersTheDesk: !isBelowTheRiskStrip, showsTheRequest };
  return (
    <div className="requests-view">
      <DeskParentOrders />
      {inbox ? <InboxTable inbox={inbox} {...table} /> : <QuoteBlotter {...table} />}
      <RequestAnalysis />
    </div>
  );
}

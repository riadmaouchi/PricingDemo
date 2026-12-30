import { RequestAnalysis } from "../analysis/RequestAnalysis";
import { DeskParentOrders } from "./DeskParentOrders";
import { QuoteBlotter } from "./QuoteBlotter";
import "./RequestsView.css";

export function RequestsView({ isBelowTheRiskStrip }: Readonly<{ isBelowTheRiskStrip: boolean }>) {
  return (
    <div className="requests-view">
      <DeskParentOrders />
      <QuoteBlotter steersTheDesk={!isBelowTheRiskStrip} />
      <RequestAnalysis />
    </div>
  );
}

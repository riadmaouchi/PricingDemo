import type { DeskQuotingMessage } from "@pricing/desk-kit/quotes/quoteStreams";
import { DeskExposure } from "../quotes/DeskExposure";
import { LimitUsages } from "../quotes/LimitUsages";
import "./DeskRiskWidget.css";

export function DeskRiskWidget({ desk }: Readonly<{ desk: DeskQuotingMessage }>) {
  return (
    <div className="desk-risk-widget">
      <LimitUsages desk={desk} />
      <DeskExposure desk={desk} />
    </div>
  );
}

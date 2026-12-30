import type { DeskQuotingMessage } from "@pricing/desk-kit/quotes/quoteStreams";
import { useTranslation } from "react-i18next";
import { addCockpitViewMessages } from "../i18n/cockpitViewMessages";
import { HedgeFees } from "../quotes/HedgeFees";
import { HedgeOrders } from "../quotes/HedgeOrders";
import { HedgeProposal } from "../quotes/HedgeProposal";
import { HedgeRouting } from "../quotes/HedgeRouting";
import "./UnderlyingHedges.css";

addCockpitViewMessages();

export function UnderlyingHedges({
  underlyingSymbol,
  desk,
  onHedged,
  hedgeCalls,
}: Readonly<{ underlyingSymbol: string; desk: DeskQuotingMessage; onHedged: () => void; hedgeCalls: number }>) {
  const { t } = useTranslation();
  const isOfTheUnderlying = (line: { UnderlyingSymbol: string }) => line.UnderlyingSymbol === underlyingSymbol;
  const exposure = desk.Exposure.find(isOfTheUnderlying);
  const hedges = (desk.Hedges ?? []).filter(isOfTheUnderlying);
  return (
    <div className="underlying-hedges">
      {exposure ? (
        <HedgeProposal
          key={underlyingSymbol}
          underlyingSymbol={underlyingSymbol}
          dollarDelta={Number(exposure.DollarDelta)}
          onHedged={onHedged}
          focusCalls={hedgeCalls}
        />
      ) : (
        <p className="panel-hint">{t("station.nothingToHedge", { underlying: underlyingSymbol })}</p>
      )}
      <HedgeOrders underlyingSymbol={underlyingSymbol} />
      <HedgeRouting hedges={hedges} awaited={(desk.AwaitedHedges ?? []).filter(isOfTheUnderlying)} />
      <HedgeFees hedges={hedges} />
    </div>
  );
}

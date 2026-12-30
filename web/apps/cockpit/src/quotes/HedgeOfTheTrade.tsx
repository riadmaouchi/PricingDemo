import { compositeSpotOf } from "@pricing/desk-kit/desk/spotIndex";
import { describeVenues, useVenueHealth } from "@pricing/desk-kit/desk/venueHealth";
import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import { useDeskQuoteRequests } from "@pricing/desk-kit/quotes/deskQuoteRequests";
import type { DeskQuotingMessage, QuoteStreamMessage } from "@pricing/desk-kit/quotes/quoteStreams";
import { useQuery } from "@tanstack/react-query";
import { useState } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/ui/button";
import { addCockpitViewMessages } from "../i18n/cockpitViewMessages";
import { type DeltaHedge, deltaHedgeOf, hedgeUnitsOf, smallestHedgeInDollars } from "./deltaHedge";
import { HedgeOrderLauncher } from "./HedgeOrderLauncher";
import { useHedgeOrders } from "./HedgeOrders";
import { usualHedgeDurationInMinutes } from "./hedgeOrderProgress";
import { tradeDeltaOf, unitsStillWorkedOn } from "./tradeDelta";
import { useSendHedge } from "./useSendHedge";
import "./HedgeOfTheTrade.css";

addCockpitViewMessages();

const costRefreshInMilliseconds = 5_000;

type HedgeOfTheTradeProps = {
  stream: QuoteStreamMessage;
  desk: DeskQuotingMessage | null;
  onHedged: () => void;
  readVenueHealth?: typeof describeVenues;
};

function useHedgeCost(underlyingSymbol: string, hedge: DeltaHedge) {
  const client = useDeskQuoteRequests();
  const cost = useQuery({
    queryKey: ["hedge-cost", underlyingSymbol, hedge.side, Math.round(hedge.dollars)],
    queryFn: () =>
      client.estimateHedgeCost(underlyingSymbol, hedge.side, hedgeUnitsOf(hedge.units), usualHedgeDurationInMinutes),
    refetchInterval: costRefreshInMilliseconds,
  });
  return cost.isError ? { AtOnce: null, OverTime: null } : cost.data;
}

function HedgeChoices({
  underlyingSymbol,
  hedge,
  onHedged,
}: Readonly<{ underlyingSymbol: string; hedge: DeltaHedge; onHedged: () => void }>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const { isSending, send } = useSendHedge(underlyingSymbol, onHedged);
  const cost = useHedgeCost(underlyingSymbol, hedge);
  const costOf = (dollars: number | null | undefined, known: "costAtOnce" | "costOverTime") => {
    if (dollars === undefined) {
      return "…";
    }
    return dollars === null
      ? t("tradeHedge.unknownCost")
      : t(`tradeHedge.${known}`, {
          dollars: formatters.amount.format(Math.round(dollars)),
          minutes: usualHedgeDurationInMinutes,
        });
  };
  return (
    <>
      <p className="trade-hedge-terms">
        {t(hedge.side === "Sell" ? "tradeHedge.sell" : "tradeHedge.buy", {
          units: formatters.greek.format(hedge.units),
          underlying: underlyingSymbol,
          dollars: formatters.amount.format(Math.round(hedge.dollars)),
        })}
      </p>
      <div className="trade-hedge-choices">
        <Button type="button" size="sm" disabled={isSending} onClick={() => void send(hedge)}>
          {t("riskStrip.sendHedge")}
        </Button>
        <span>{costOf(cost?.AtOnce, "costAtOnce")}</span>
        <HedgeOrderLauncher underlyingSymbol={underlyingSymbol} side={hedge.side} units={hedgeUnitsOf(hedge.units)} />
        <span>{costOf(cost?.OverTime, "costOverTime")}</span>
      </div>
      <p className="panel-hint">{t("tradeHedge.howTheCostIsRead")}</p>
    </>
  );
}

function HedgeOfTheTradedDelta({
  stream,
  desk,
  onHedged,
  readVenueHealth = describeVenues,
}: Readonly<HedgeOfTheTradeProps & { desk: DeskQuotingMessage }>) {
  const { t } = useTranslation();
  const [isHedged, setIsHedged] = useState(false);
  const { data: hedgeOrders = [] } = useHedgeOrders();
  const health = useVenueHealth(stream.UnderlyingSymbol, readVenueHealth);
  const spot = compositeSpotOf(health.data ?? [])?.price ?? null;
  const dollarsStillWorkedOn = unitsStillWorkedOn(stream.UnderlyingSymbol, hedgeOrders) * (spot ?? 0);
  const leftToHedge = tradeDeltaOf(stream, desk, dollarsStillWorkedOn)?.leftToHedge ?? 0;
  const isCovered = isHedged || Math.abs(leftToHedge) < smallestHedgeInDollars;
  const hedge = deltaHedgeOf(leftToHedge, spot);
  const markHedged = () => {
    setIsHedged(true);
    onHedged();
  };
  return (
    <section className="trade-hedge" aria-label={t("tradeHedge.title")}>
      <h4 className="panel-title">{t("tradeHedge.title")}</h4>
      {isCovered && <p className="trade-hedge-terms">{t("tradeHedge.covered")}</p>}
      {!isCovered && hedge === null && <p className="panel-hint">{t("tradeHedge.withoutSpot")}</p>}
      {!isCovered && hedge !== null && (
        <HedgeChoices underlyingSymbol={stream.UnderlyingSymbol} hedge={hedge} onHedged={markHedged} />
      )}
    </section>
  );
}

export function HedgeOfTheTrade({ desk, ...trade }: Readonly<HedgeOfTheTradeProps>) {
  const delta = desk === null ? null : tradeDeltaOf(trade.stream, desk);
  return desk === null || delta === null || Math.abs(delta.traded) < smallestHedgeInDollars ? null : (
    <HedgeOfTheTradedDelta desk={desk} {...trade} />
  );
}

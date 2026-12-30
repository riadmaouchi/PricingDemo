import { readFromGateway } from "@pricing/desk-kit/gateway/gatewayRequests";
import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import { chainNameOf, optionNameOf } from "@pricing/desk-kit/i18n/optionNames";
import { useDeskQuoteRequests } from "@pricing/desk-kit/quotes/deskQuoteRequests";
import { amountOf, isOpen, isStrategy, type QuoteStreamMessage } from "@pricing/desk-kit/quotes/quoteStreams";
import { clientLabelOf } from "@pricing/desk-kit/quotes/requestInbox";
import { useDeskClock } from "@pricing/desk-kit/shell/deskClock";
import type { HedgeOrderMessage, ParentOrderMessage } from "@pricing/desk-kit/wire/deskWire.generated";
import { useQuery } from "@tanstack/react-query";
import { useEffect, useState } from "react";
import { useTranslation } from "react-i18next";
import { type DeskPosition, deskPositionsPath } from "../positions/positionMarks";
import { isWorkedForAClient } from "../quotes/deskParentOrderProgress";
import { isWorked } from "../quotes/hedgeOrderProgress";
import { type ProposedLine, sensitivePositionsOf } from "./handover";

const refreshInMilliseconds = 10_000;

export function useProposedLines() {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const clock = useDeskClock();
  const desk = useDeskQuoteRequests();
  const [streams, setStreams] = useState<readonly QuoteStreamMessage[]>([]);
  useEffect(() => desk.watchBlotter(setStreams), [desk]);
  const { data, isError } = useQuery({
    queryKey: ["handover-proposal"],
    refetchInterval: refreshInMilliseconds,
    queryFn: async () => {
      const [quoting, positions, clientOrders, hedgeOrders] = await Promise.all([
        desk.describeDesk(),
        readFromGateway<DeskPosition[]>(deskPositionsPath()),
        desk.describeDeskParentOrders(),
        desk.describeHedgeOrders(),
      ]);
      return { sensitive: sensitivePositionsOf(positions, quoting, clock.now()), clientOrders, hedgeOrders };
    },
  });
  const sideOf = (side: string) => t(side === "Buy" ? "handover.buy" : "handover.sell");
  const until = (instant: number) => formatters.appointment.format(instant);
  const requestLineOf = (stream: QuoteStreamMessage): ProposedLine => ({
    key: `Request|${stream.RequestId}`,
    kind: "Request",
    subject: isStrategy(stream)
      ? `${chainNameOf(stream.UnderlyingSymbol, stream.ExpiryDate, formatters)} ${stream.StrategyName}`
      : optionNameOf(
          {
            underlyingSymbol: stream.UnderlyingSymbol,
            expiryDate: stream.ExpiryDate,
            strike: amountOf(stream.Strike),
            right: stream.Right,
          },
          formatters,
        ),
    detail: t("handover.request", {
      client: clientLabelOf(stream),
      quantity: formatters.amount.format(amountOf(stream.Quantity)),
    }),
  });
  const clientOrderLineOf = (order: ParentOrderMessage): ProposedLine => ({
    key: `ClientOrder|${order.OrderId}`,
    kind: "ClientOrder",
    subject: optionNameOf(
      {
        underlyingSymbol: order.UnderlyingSymbol,
        expiryDate: order.ExpiryDate,
        strike: amountOf(order.Strike),
        right: order.Right,
      },
      formatters,
    ),
    detail: t("handover.clientOrder", {
      client: clientLabelOf(order),
      side: sideOf(order.Side),
      done: formatters.amount.format(amountOf(order.QuantityDone)),
      quantity: formatters.amount.format(amountOf(order.Quantity)),
      until: until(order.EndsAtUnixMilliseconds),
    }),
  });
  const hedgeOrderLineOf = (order: HedgeOrderMessage): ProposedLine => ({
    key: `HedgeOrder|${order.OrderId}`,
    kind: "HedgeOrder",
    subject: `${order.UnderlyingSymbol} ${order.Strategy === "Resting" ? t("riskStrip.restHedge") : order.Strategy.toUpperCase()}`,
    detail: t("handover.hedgeOrder", {
      side: sideOf(order.Side),
      done: formatters.greek.format(amountOf(order.Filled)),
      quantity: formatters.greek.format(amountOf(order.Units)),
      until: until(order.EndsAtUnixMilliseconds),
    }),
  });
  const proposed: ProposedLine[] = [
    ...(data?.sensitive ?? []).map(
      ({ position, reason }): ProposedLine => ({
        key: `Position|${position.optionId}`,
        kind: "Position",
        subject: optionNameOf(position, formatters),
        detail: t(`handover.${reason}`, { quantity: formatters.amount.format(position.netQuantity) }),
      }),
    ),
    ...streams.filter(isOpen).map(requestLineOf),
    ...(data?.clientOrders ?? []).filter(isWorkedForAClient).map(clientOrderLineOf),
    ...(data?.hedgeOrders ?? []).filter(isWorked).map(hedgeOrderLineOf),
  ];
  return { proposed, isIncomplete: isError };
}

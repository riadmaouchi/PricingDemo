import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import { useDeskQuoteRequests } from "@pricing/desk-kit/quotes/deskQuoteRequests";
import type { HedgeOrderMessage } from "@pricing/desk-kit/wire/deskWire.generated";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { toast } from "sonner";
import { Button } from "@/components/ui/button";
import { addCockpitViewMessages } from "../i18n/cockpitViewMessages";
import { feesInBasisPointsOf } from "./executionFees";
import {
  allowsHedgeOrder,
  filledShareOf,
  type HedgeOrderAction,
  hedgeOrderActions,
  hedgeOrdersShownOf,
  slippageInBasisPointsOf,
} from "./hedgeOrderProgress";
import "./HedgeOrders.css";

addCockpitViewMessages();

export const hedgeOrdersQueryKey = ["desk-hedge-orders"] as const;

const hedgeOrdersRefreshInMilliseconds = 3_000;

export function useHedgeOrders() {
  const client = useDeskQuoteRequests();
  return useQuery({
    queryKey: hedgeOrdersQueryKey,
    queryFn: () => client.describeHedgeOrders(),
    refetchInterval: hedgeOrdersRefreshInMilliseconds,
  });
}

function HedgeOrderLine({
  order,
  onAction,
}: Readonly<{ order: HedgeOrderMessage; onAction: (action: HedgeOrderAction) => void }>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const units = (amount: string) => formatters.greek.format(Number(amount));
  const filled = t("hedgeOrders.filled", { filled: units(order.Filled), units: units(order.Units) });
  const slippage = slippageInBasisPointsOf(order);
  const fees = feesInBasisPointsOf(Number(order.Fees), Number(order.Filled), Number(order.AveragePrice));
  return (
    <li className="hedge-order" data-state={order.State} data-order-id={order.OrderId}>
      <span className="hedge-order-terms">
        {t("hedgeOrders.order", {
          side: t(order.Side === "Buy" ? "hedgeOrders.buy" : "hedgeOrders.sell"),
          units: units(order.Units),
          underlying: order.UnderlyingSymbol,
          strategy: order.Strategy === "Resting" ? t("riskStrip.restHedge") : order.Strategy.toUpperCase(),
        })}
        {order.ShownSize === null ? null : ` ${t("hedgeOrders.shown", { shown: units(order.ShownSize) })}`}
        {order.ParticipationRate === null
          ? null
          : ` ${t("hedgeOrders.participation", { rate: formatters.percent.format(Number(order.ParticipationRate)) })}`}
        {order.Strategy === "Vwap" && !order.FollowsVolumeProfile && ` ${t("hedgeOrders.withoutProfile")}`}
      </span>
      <meter className="hedge-order-progress" min={0} max={1} value={filledShareOf(order)} aria-label={filled} />
      <span className="hedge-order-value">{filled}</span>
      {order.AveragePrice === null ? null : (
        <span className="hedge-order-value">
          {t("hedgeOrders.average", { price: formatters.price.format(Number(order.AveragePrice)) })}
        </span>
      )}
      {slippage === null ? null : (
        <span className="hedge-order-slippage" data-costly={slippage > 0}>
          {t("hedgeOrders.slippage", { basisPoints: formatters.greek.format(slippage) })}
        </span>
      )}
      {fees === null || fees === 0 ? null : (
        <span className="hedge-order-value">
          {t("hedgeOrders.fees", {
            fees: formatters.price.format(Number(order.Fees)),
            basisPoints: formatters.greek.format(fees),
          })}
        </span>
      )}
      <span className="hedge-order-state">{t(`hedgeOrders.state.${order.State}`, { defaultValue: order.State })}</span>
      {hedgeOrderActions
        .filter((action) => allowsHedgeOrder(order, action))
        .map((action) => (
          <Button key={action} type="button" size="sm" variant="outline" onClick={() => onAction(action)}>
            {t(`hedgeOrders.action.${action}`)}
          </Button>
        ))}
    </li>
  );
}

export function HedgeOrders({ underlyingSymbol }: Readonly<{ underlyingSymbol?: string }> = {}) {
  const { t } = useTranslation();
  const client = useDeskQuoteRequests();
  const queryClient = useQueryClient();
  const orders = useHedgeOrders();
  const shown = hedgeOrdersShownOf(orders.data ?? []).filter(
    (order) => underlyingSymbol === undefined || order.UnderlyingSymbol === underlyingSymbol,
  );
  if (shown.length === 0) {
    return null;
  }
  const act = async (order: HedgeOrderMessage, action: HedgeOrderAction) => {
    const change = {
      Pause: client.pauseHedgeOrder,
      Resume: client.resumeHedgeOrder,
      Cancel: client.cancelHedgeOrder,
    }[action];
    try {
      await change(order.OrderId);
    } catch {
      toast.error(t("hedgeOrders.actionFailed"));
    }
    await queryClient.invalidateQueries({ queryKey: hedgeOrdersQueryKey });
  };
  return (
    <ul className="hedge-orders" aria-label={t("hedgeOrders.title")}>
      {shown.map((order) => (
        <HedgeOrderLine key={order.OrderId} order={order} onAction={(action) => void act(order, action)} />
      ))}
    </ul>
  );
}

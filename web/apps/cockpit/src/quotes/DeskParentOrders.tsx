import { describeExpiry } from "@pricing/desk-kit/chains/expiryCalendar";
import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import { useDeskQuoteRequests } from "@pricing/desk-kit/quotes/deskQuoteRequests";
import type { ParentOrderMessage } from "@pricing/desk-kit/wire/deskWire.generated";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { toast } from "sonner";
import { Button } from "@/components/ui/button";
import { addCockpitViewMessages } from "../i18n/cockpitViewMessages";
import {
  allowsParentOrder,
  deskParentOrdersShownOf,
  doneShareOf,
  type ParentOrderAction,
  parentOrderActions,
} from "./deskParentOrderProgress";
import "./DeskParentOrders.css";

addCockpitViewMessages();

const deskParentOrdersQueryKey = ["desk-parent-orders"] as const;

const deskParentOrdersRefreshInMilliseconds = 3_000;

function DeskParentOrderLine({
  order,
  onAction,
}: Readonly<{ order: ParentOrderMessage; onAction: (action: ParentOrderAction) => void }>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const amount = (text: string) => formatters.amount.format(Number(text));
  const done = t("parentOrders.done", { done: amount(order.QuantityDone), quantity: amount(order.Quantity) });
  return (
    <li className="desk-parent-order" data-state={order.State} data-order-id={order.OrderId}>
      <span className="desk-parent-order-terms">
        {t("parentOrders.order", {
          client: order.ClientName ?? order.ClientId,
          side: t(order.Side === "Buy" ? "parentOrders.buy" : "parentOrders.sell"),
          quantity: amount(order.Quantity),
          underlying: order.UnderlyingSymbol,
          expiry: describeExpiry(order.ExpiryDate, formatters.expiry),
          strike: formatters.strike.format(Number(order.Strike)),
          right: order.Right,
        })}
      </span>
      <meter className="desk-parent-order-progress" min={0} max={1} value={doneShareOf(order)} aria-label={done} />
      <span className="desk-parent-order-value">{done}</span>
      {order.AveragePrice === null ? null : (
        <span className="desk-parent-order-value">
          {t("parentOrders.average", { price: formatters.price.format(Number(order.AveragePrice)) })}
        </span>
      )}
      {order.LimitPrice === null ? null : (
        <span className="desk-parent-order-value">
          {t("parentOrders.limit", { price: formatters.price.format(Number(order.LimitPrice)) })}
        </span>
      )}
      <span className="desk-parent-order-state">
        {t(`parentOrders.state.${order.State}`, { defaultValue: order.State })}
      </span>
      {parentOrderActions
        .filter((action) => allowsParentOrder(order, action))
        .map((action) => (
          <Button key={action} type="button" size="sm" variant="outline" onClick={() => onAction(action)}>
            {t(`parentOrders.action.${action}`)}
          </Button>
        ))}
    </li>
  );
}

export function DeskParentOrders() {
  const { t } = useTranslation();
  const client = useDeskQuoteRequests();
  const queryClient = useQueryClient();
  const orders = useQuery({
    queryKey: deskParentOrdersQueryKey,
    queryFn: () => client.describeDeskParentOrders(),
    refetchInterval: deskParentOrdersRefreshInMilliseconds,
  });
  const shown = deskParentOrdersShownOf(orders.data ?? []);
  if (shown.length === 0) {
    return null;
  }
  const act = async (order: ParentOrderMessage, action: ParentOrderAction) => {
    const change = {
      Pause: client.pauseParentOrder,
      Resume: client.resumeParentOrder,
      Stop: client.stopParentOrder,
    }[action];
    try {
      await change(order.OrderId);
    } catch {
      toast.error(t("parentOrders.actionFailed"));
    }
    await queryClient.invalidateQueries({ queryKey: deskParentOrdersQueryKey });
  };
  return (
    <section className="desk-parent-orders" aria-label={t("parentOrders.title")}>
      <h2>{t("parentOrders.title")}</h2>
      <ul>
        {shown.map((order) => (
          <DeskParentOrderLine key={order.OrderId} order={order} onAction={(action) => void act(order, action)} />
        ))}
      </ul>
    </section>
  );
}

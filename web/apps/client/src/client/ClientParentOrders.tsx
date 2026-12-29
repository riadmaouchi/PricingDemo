import { describeExpiry } from "@pricing/desk-kit/chains/expiryCalendar";
import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import { useClientQuoteRequests } from "@pricing/desk-kit/quotes/clientQuoteRequests";
import type { ParentOrderMessage } from "@pricing/desk-kit/wire/deskWire.generated";
import { useQuery } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { addClientMessages } from "../i18n/clientMessages";
import { doneShareOf, parentOrdersShownOf } from "./parentOrderTerms";
import { StopParentOrder } from "./StopParentOrder";
import "./ClientParentOrders.css";

addClientMessages();

export const clientParentOrdersQueryKey = ["client-parent-orders"] as const;

const parentOrdersRefreshInMilliseconds = 3_000;

type ParentOrderLineProps = { order: ParentOrderMessage; onStopped: () => void };

function ParentOrderLine({ order, onStopped }: Readonly<ParentOrderLineProps>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const amount = (text: string) => formatters.amount.format(Number(text));
  const done = t("client.parentOrders.done", { done: amount(order.QuantityDone), quantity: amount(order.Quantity) });
  return (
    <li className="client-parent-order" data-state={order.State} data-order-id={order.OrderId}>
      <span className="client-parent-order-terms">
        {t("client.parentOrders.order", {
          side: t(order.Side === "Buy" ? "client.parentOrders.buy" : "client.parentOrders.sell"),
          quantity: amount(order.Quantity),
          underlying: order.UnderlyingSymbol,
          expiry: describeExpiry(order.ExpiryDate, formatters.expiry),
          strike: formatters.strike.format(Number(order.Strike)),
          right: order.Right,
        })}
      </span>
      <meter className="client-parent-order-progress" min={0} max={1} value={doneShareOf(order)} aria-label={done} />
      <span className="client-parent-order-value">{done}</span>
      {order.AveragePrice === null ? null : (
        <span className="client-parent-order-value">
          {t("client.parentOrders.average", { price: formatters.price.format(Number(order.AveragePrice)) })}
        </span>
      )}
      <span className="client-parent-order-state">
        {t(`client.parentOrders.state.${order.State}`, { defaultValue: order.State })}
      </span>
      {order.Actions.includes("Stop") && <StopParentOrder orderId={order.OrderId} onStopped={onStopped} />}
    </li>
  );
}

export function ClientParentOrders() {
  const { t } = useTranslation();
  const client = useClientQuoteRequests();
  const orders = useQuery({
    queryKey: clientParentOrdersQueryKey,
    queryFn: () => client.describeParentOrders(),
    refetchInterval: parentOrdersRefreshInMilliseconds,
  });
  const shown = parentOrdersShownOf(orders.data ?? []);
  if (shown.length === 0) {
    return null;
  }
  return (
    <section className="client-parent-orders" aria-label={t("client.parentOrders.listTitle")}>
      <h2>{t("client.parentOrders.listTitle")}</h2>
      <ul>
        {shown.map((order) => (
          <ParentOrderLine key={order.OrderId} order={order} onStopped={() => orders.refetch()} />
        ))}
      </ul>
    </section>
  );
}

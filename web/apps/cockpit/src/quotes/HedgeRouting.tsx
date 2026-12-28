import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import type { AwaitedHedgeMessage, DeskHedgeMessage } from "@pricing/desk-kit/wire/deskWire.generated";
import { useTranslation } from "react-i18next";
import { addCockpitViewMessages } from "../i18n/cockpitViewMessages";
import { HedgeTable } from "./HedgeTable";
import { childOrderStateOf, isResent, routedHedgesOf, routingFiguresOf } from "./routedHedges";
import "./HedgeRouting.css";

addCockpitViewMessages();

const columns = ["hedge", "venue", "sentAt", "units", "limit", "filled", "price", "state"] as const;

type HedgeRoutingProps = {
  hedges: readonly DeskHedgeMessage[] | null;
  awaited: readonly AwaitedHedgeMessage[] | null;
};

export function HedgeRouting({ hedges, awaited }: Readonly<HedgeRoutingProps>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const routed = routedHedgesOf(hedges);
  const { sent, resent, refused, saved } = routingFiguresOf(routed);
  const number = (amount: string) => formatters.greek.format(Number(amount));
  const price = (amount: string) => formatters.price.format(Number(amount));
  const sideOf = (side: string) => t(side === "Buy" ? "hedgeOrders.buy" : "hedgeOrders.sell");
  const total = [
    t("hedgeRouting.total", { sent, resent, refused }),
    ...(saved === null ? [] : [t("hedgeRouting.saved", { saved: formatters.price.format(saved) })]),
  ].join(" · ");
  return (
    <>
      {awaited && awaited.length > 0 && (
        <ul className="hedge-awaited">
          {awaited.map((hedge) => (
            <li key={hedge.HedgeId}>
              {t("hedgeRouting.awaited", {
                side: sideOf(hedge.Side),
                units: number(hedge.Units),
                underlying: hedge.UnderlyingSymbol,
              })}
            </li>
          ))}
        </ul>
      )}
      {routed.length > 0 && (
        <HedgeTable summary={total} columns={columns.map((column) => t(`hedgeRouting.${column}`))}>
          {routed.map(({ Routing: routing, ...hedge }) => (
            <tbody key={hedge.HedgeId}>
              <tr className="hedge-table-hedge">
                <th scope="row">
                  {sideOf(hedge.Side)} {hedge.UnderlyingSymbol}
                </th>
                <td colSpan={2}>
                  {routing.BestVenue
                    ? t("hedgeRouting.best", { venue: routing.BestVenue.Venue, price: price(routing.BestVenue.Price) })
                    : t("hedgeRouting.noBest")}
                </td>
                <td>{number(routing.UnitsAsked)}</td>
                <td />
                <td>{number(hedge.Units)}</td>
                <td>{price(hedge.Price)}</td>
                <td>
                  {routing.SavedAgainstBestVenue !== null &&
                    t("hedgeRouting.saved", { saved: price(routing.SavedAgainstBestVenue) })}
                </td>
              </tr>
              {routing.Orders.map((order) => (
                <tr key={`${order.Venue} ${order.SentAtUnixMilliseconds}`}>
                  <td>{isResent(order, routing) && t("hedgeRouting.resent")}</td>
                  <td>{order.Venue}</td>
                  <td>{formatters.time.format(order.SentAtUnixMilliseconds)}</td>
                  <td>{number(order.Units)}</td>
                  <td>{price(order.LimitPrice)}</td>
                  <td>{number(order.Filled)}</td>
                  <td>{Number(order.Filled) > 0 && price(order.Price)}</td>
                  <td>
                    {t(`hedgeRouting.states.${childOrderStateOf(order.State)}`)}
                    {order.Rejection && ` (${order.Rejection})`}
                  </td>
                </tr>
              ))}
            </tbody>
          ))}
        </HedgeTable>
      )}
    </>
  );
}

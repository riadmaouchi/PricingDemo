import type { StrikeRow } from "@pricing/desk-kit/chains/strikeRows";
import { useDeskFormatters, useDeskLanguage } from "@pricing/desk-kit/i18n/deskLanguage";
import { amountToWire } from "@pricing/desk-kit/quotes/quoteStreams";
import type { OptionRoutingMessage } from "@pricing/desk-kit/wire/deskWire.generated";
import { useQuery } from "@tanstack/react-query";
import { useState } from "react";
import { useTranslation } from "react-i18next";
import { Input } from "@/components/ui/input";
import { addCockpitViewMessages } from "../i18n/cockpitViewMessages";
import { describeOptionRoute } from "./optionRouting";
import "./OptionRoutePanel.css";

addCockpitViewMessages();

const routeRefreshInMilliseconds = 2_000;

type OptionRoutePanelProps = {
  row: StrikeRow | null;
  underlyingSymbol: string;
  expiryDate: string;
  readRoute?: typeof describeOptionRoute;
};

function RouteLines({ routing }: Readonly<{ routing: OptionRoutingMessage }>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const { Route: route, BestSingleVenue: best, SavedInDollars: saved } = routing;
  const quantityOf = (quantity: string) => formatters.amount.format(Number(quantity));
  return (
    <>
      <ul className="option-route-shares">
        {route.Shares.map((share) => (
          <li key={share.Venue}>
            {t("optionRoute.share", {
              venue: share.Venue,
              quantity: quantityOf(share.Quantity),
              price: formatters.price.format(share.Price),
              fees: formatters.price.format(share.FeesInDollars),
              currencies: share.PremiumCurrencies.join(", "),
            })}
          </li>
        ))}
      </ul>
      {route.AveragePrice !== null && (
        <p>
          {t("optionRoute.average", {
            price: formatters.price.format(route.AveragePrice),
            fees: formatters.price.format(route.FeesInDollars),
          })}
        </p>
      )}
      {Number(route.QuantityWithoutVenue) > 0 && (
        <p>{t("optionRoute.missing", { quantity: quantityOf(route.QuantityWithoutVenue) })}</p>
      )}
      {best && saved !== null && (
        <p>
          {t("optionRoute.saved", {
            venue: best.Shares.map((share) => share.Venue).join(", "),
            saved: formatters.price.format(saved),
          })}
        </p>
      )}
    </>
  );
}

export function OptionRoutePanel({
  row,
  underlyingSymbol,
  expiryDate,
  readRoute = describeOptionRoute,
}: Readonly<OptionRoutePanelProps>) {
  const { t } = useTranslation();
  const { language } = useDeskLanguage();
  const [isOpen, setIsOpen] = useState(false);
  const [right, setRight] = useState("call");
  const [side, setSide] = useState("buy");
  const [typed, setTyped] = useState("1");
  const quantity = amountToWire(typed, language);
  const optionId = (right === "call" ? row?.callOptionId : row?.putOptionId) ?? null;
  const { data, isError } = useQuery({
    queryKey: ["option-route", underlyingSymbol, expiryDate, optionId, side, quantity],
    queryFn: () =>
      readRoute({
        underlyingSymbol,
        expiryDate,
        optionId: optionId ?? "",
        isToBuy: side === "buy",
        quantity: quantity ?? "",
      }),
    enabled: isOpen && optionId !== null && quantity !== null,
    refetchInterval: routeRefreshInMilliseconds,
  });
  if (!row) {
    return null;
  }
  return (
    <details className="option-route" onToggle={(event) => setIsOpen(event.currentTarget.open)}>
      <summary>{t("optionRoute.title")}</summary>
      <div className="option-route-terms">
        <select aria-label={t("optionRoute.right")} value={right} onChange={(event) => setRight(event.target.value)}>
          <option value="call">{t("inspector.call")}</option>
          <option value="put">{t("inspector.put")}</option>
        </select>
        <select aria-label={t("optionRoute.side")} value={side} onChange={(event) => setSide(event.target.value)}>
          <option value="buy">{t("optionRoute.buy")}</option>
          <option value="sell">{t("optionRoute.sell")}</option>
        </select>
        <Input
          aria-label={t("optionRoute.quantity")}
          inputMode="decimal"
          value={typed}
          onChange={(event) => setTyped(event.target.value)}
        />
      </div>
      {data && !isError ? <RouteLines routing={data} /> : <p>{t("optionRoute.none")}</p>}
    </details>
  );
}

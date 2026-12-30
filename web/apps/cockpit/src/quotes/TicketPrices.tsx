import { useDeskFormatters, useDeskLanguage } from "@pricing/desk-kit/i18n/deskLanguage";
import { useDeskQuoteRequests } from "@pricing/desk-kit/quotes/deskQuoteRequests";
import { allows, amountOf, isStrategy, type QuoteStreamMessage } from "@pricing/desk-kit/quotes/quoteStreams";
import { priceAgainstTheMarketOf } from "@pricing/desk-kit/quotes/requestInbox";
import { reasonOf } from "@pricing/desk-kit/quotes/useTicker";
import { useState } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { ToggleGroup, ToggleGroupItem } from "@/components/ui/toggle-group";
import { KeyHint } from "./KeyHint";
import { priceToWire } from "./priceHandles";
import { priceShortcuts, shortcutPricesOf } from "./priceShortcuts";
import {
  asTyped,
  decimalsOf,
  inUnit,
  type QuoteSide,
  type QuoteUnit,
  quoteUnits,
  storedQuoteUnit,
  storeQuoteUnit,
  typedPriceOf,
  unitConversionOf,
  unitsOfferedBy,
} from "./quoteUnits";
import "./TicketPrices.css";

const sides = ["bid", "ask"] as const;

type TypedSide = { text: string; keptPrice: number | null };
type TypedPrices = Record<QuoteSide, TypedSide> & { unit: QuoteUnit };

const priceOrNone = (wire: string | null) => (wire === null ? null : amountOf(wire));
const otherSideOf = (side: QuoteSide): QuoteSide => (side === "bid" ? "ask" : "bid");

type TicketPricesProps = {
  stream: QuoteStreamMessage;
  now: number;
  onFailure: (reason: string) => void;
};

export function TicketPrices({ stream, now, onFailure }: Readonly<TicketPricesProps>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const { language } = useDeskLanguage();
  const client = useDeskQuoteRequests();
  const [preferredUnit, setPreferredUnit] = useState(storedQuoteUnit);
  const [typed, setTyped] = useState<TypedPrices | null>(null);
  const conversion = unitConversionOf(stream, now);
  const offered = unitsOfferedBy(conversion);
  const unit = typed?.unit ?? (offered.includes(preferredUnit) ? preferredUnit : "dollars");
  const shownUnits = quoteUnits.filter((candidate) => candidate === unit || offered.includes(candidate));
  const secondUnit = unit === "dollars" ? (offered.find((candidate) => candidate !== "dollars") ?? null) : "dollars";
  const fair =
    Number.isFinite(stream.TheoreticalValue) && stream.TheoreticalValue !== 0 ? stream.TheoreticalValue : null;
  const quoted = { bid: priceOrNone(stream.Bid), ask: priceOrNone(stream.Ask) };
  const screen = { bid: priceOrNone(stream.ScreenBid), ask: priceOrNone(stream.ScreenAsk) };

  const amountText = (amount: number | null, shownUnit: QuoteUnit, isChange = false) => {
    if (amount === null) {
      return "—";
    }
    const decimals = decimalsOf(shownUnit, conversion.tick);
    return new Intl.NumberFormat(formatters.price.resolvedOptions().locale, {
      minimumFractionDigits: decimals,
      maximumFractionDigits: decimals,
      signDisplay: isChange ? "exceptZero" : "auto",
    }).format(amount);
  };
  const priceText = (price: number | null, shownUnit: QuoteUnit) =>
    amountText(inUnit(conversion, price, shownUnit), shownUnit);
  const gapText = (higher: number | null, lower: number | null, shownUnit: QuoteUnit) => {
    const [above, below] = [inUnit(conversion, higher, shownUnit), inUnit(conversion, lower, shownUnit)];
    return amountText(above === null || below === null ? null : above - below, shownUnit, true);
  };
  const rowsOfAUnit = (row: (shownUnit: QuoteUnit) => string) => (
    <>
      <span>{row(unit)}</span>
      {secondUnit !== null && <span className="ticket-prices-second">{row(secondUnit)}</span>}
    </>
  );

  const priceTypedOn = (side: QuoteSide, { text, keptPrice }: TypedSide) =>
    keptPrice ?? (text.trim() === "" ? null : typedPriceOf(conversion, side, text, unit, language));
  const keep = (price: number | null, inTheUnit: QuoteUnit): TypedSide => ({
    text: asTyped(conversion, price, inTheUnit, language),
    keptPrice: price,
  });
  const typeOn = (side: QuoteSide, text: string) => {
    const other = otherSideOf(side);
    const untouched = typed?.[other] ?? keep(quoted[other], unit);
    setTyped({ unit, bid: untouched, ask: untouched, [side]: { text, keptPrice: null } });
  };
  const chooseUnit = (chosen: QuoteUnit) => {
    setPreferredUnit(chosen);
    storeQuoteUnit(chosen);
    if (typed !== null) {
      setTyped({
        unit: chosen,
        bid: keep(priceTypedOn("bid", typed.bid), chosen),
        ask: keep(priceTypedOn("ask", typed.ask), chosen),
      });
    }
  };
  const toSend = {
    bid: typed === null ? null : priceTypedOn("bid", typed.bid),
    ask: typed === null ? null : priceTypedOn("ask", typed.ask),
  };
  const isUnreadable = (side: QuoteSide) => typed !== null && typed[side].text.trim() !== "" && toSend[side] === null;
  const isCrossingTheFair =
    fair !== null && ((toSend.bid !== null && toSend.bid > fair) || (toSend.ask !== null && toSend.ask < fair));
  const canSend =
    (toSend.bid !== null || toSend.ask !== null) &&
    !sides.some(isUnreadable) &&
    !isCrossingTheFair &&
    allows(stream, "PriceManually");
  const send = () => {
    client
      .priceManually(
        stream.RequestId,
        priceToWire(toSend.bid, conversion.tick),
        priceToWire(toSend.ask, conversion.tick),
      )
      .then(() => setTyped(null))
      .catch((error: unknown) => onFailure(reasonOf(error)));
  };
  const labels = { bid: t("blotter.manualBid"), ask: t("blotter.manualAsk") };

  return (
    <section className="ticket-prices" aria-label={t("station.prices.title")}>
      <ToggleGroup
        type="single"
        value={unit}
        onValueChange={(chosen) => {
          if (chosen) {
            chooseUnit(chosen as QuoteUnit);
          }
        }}
        aria-label={t("station.prices.unit")}
        className="inspector-tabs ticket-prices-units"
      >
        {shownUnits.map((candidate) => (
          <ToggleGroupItem key={candidate} value={candidate} className="inspector-tab">
            {t(`station.prices.units.${candidate}`, { underlying: stream.UnderlyingSymbol })}
          </ToggleGroupItem>
        ))}
      </ToggleGroup>
      <table className="ticket-prices-table">
        <thead>
          <tr>
            <th scope="col">
              <span className="sr-only">
                {t(`station.prices.units.${unit}`, { underlying: stream.UnderlyingSymbol })}
              </span>
            </th>
            <th scope="col" className="ticket-prices-bid">
              {t("blotter.bid")}
            </th>
            <th scope="col">{t("station.deskFair")}</th>
            <th scope="col" className="ticket-prices-ask">
              {t("blotter.ask")}
            </th>
          </tr>
        </thead>
        <tbody>
          <tr className="ticket-prices-quoted">
            <th scope="row">{t("station.prices.price")}</th>
            <td className="ticket-prices-bid">{rowsOfAUnit((shown) => priceText(quoted.bid, shown))}</td>
            <td>{rowsOfAUnit((shown) => priceText(fair, shown))}</td>
            <td className="ticket-prices-ask">{rowsOfAUnit((shown) => priceText(quoted.ask, shown))}</td>
          </tr>
          <tr>
            <th scope="row">{t("station.prices.margin")}</th>
            <td>{rowsOfAUnit((shown) => gapText(fair, quoted.bid, shown))}</td>
            <td />
            <td>{rowsOfAUnit((shown) => gapText(quoted.ask, fair, shown))}</td>
          </tr>
          <tr>
            <th scope="row">{t("station.prices.market")}</th>
            <td>{priceText(screen.bid, unit)}</td>
            <td />
            <td>{priceText(screen.ask, unit)}</td>
          </tr>
          <tr>
            <th scope="row" title={t("station.prices.gapToTheMarketMeaning")}>
              {t("station.prices.gapToTheMarket")}
            </th>
            <td>{rowsOfAUnit((shown) => gapText(quoted.bid, screen.bid, shown))}</td>
            <td />
            <td>{rowsOfAUnit((shown) => gapText(quoted.ask, screen.ask, shown))}</td>
          </tr>
        </tbody>
      </table>
      {priceAgainstTheMarketOf(stream).isThroughTheMarket && (
        <p className="quote-notice" role="alert">
          {t("blotter.throughTheMarket")}
        </p>
      )}
      {allows(stream, "PriceManually") && (
        <form
          className="ticket-prices-entry"
          onSubmit={(event) => {
            event.preventDefault();
            if (canSend) {
              if (document.activeElement instanceof HTMLInputElement) {
                document.activeElement.blur();
              }
              send();
            }
          }}
        >
          {sides.map((side) => (
            <Input
              key={side}
              aria-label={labels[side]}
              placeholder={asTyped(conversion, quoted[side], unit, language) || t(`blotter.${side}`)}
              inputMode={isStrategy(stream) ? "text" : "decimal"}
              aria-invalid={isUnreadable(side)}
              value={typed?.[side].text ?? ""}
              onChange={(event) => typeOn(side, event.target.value)}
              className="font-mono"
              {...(side === "bid" ? { "data-blotter-key": "price", "aria-keyshortcuts": "P" } : {})}
            />
          ))}
          <Button type="submit" size="sm" disabled={!canSend}>
            {t("station.prices.send")} <KeyHint keys="P" />
          </Button>
          <fieldset className="price-shortcuts" aria-label={t("blotter.shortcuts.label")}>
            {priceShortcuts.map((shortcut) => {
              const prices = shortcutPricesOf(stream, shortcut, "en");
              return (
                <Button
                  key={shortcut}
                  type="button"
                  size="sm"
                  variant="ghost"
                  disabled={prices === null}
                  onClick={() => {
                    if (prices) {
                      setTyped({
                        unit,
                        bid: keep(prices.bid === "" ? null : Number(prices.bid), unit),
                        ask: keep(Number(prices.ask), unit),
                      });
                    }
                  }}
                >
                  {t(`blotter.shortcuts.${shortcut}`, { ticks: Math.max(1, stream.HalfSpreadInTicks) })}
                </Button>
              );
            })}
          </fieldset>
          {typed !== null && (
            <output className="ticket-prices-to-send">
              {t("station.prices.toSend", {
                bid: amountText(toSend.bid, "dollars"),
                ask: amountText(toSend.ask, "dollars"),
              })}{" "}
              {isCrossingTheFair ? t("station.prices.crossesTheFair") : t("station.prices.staysFixed")}
            </output>
          )}
        </form>
      )}
    </section>
  );
}

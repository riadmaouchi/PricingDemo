import { describeExpiry } from "@pricing/desk-kit/chains/expiryCalendar";
import { useDeskFormatters, useDeskLanguage } from "@pricing/desk-kit/i18n/deskLanguage";
import { useDeskQuoteRequests } from "@pricing/desk-kit/quotes/deskQuoteRequests";
import { allows, amountOf, type QuoteStreamMessage } from "@pricing/desk-kit/quotes/quoteStreams";
import { describeLegs } from "@pricing/desk-kit/quotes/strategies";
import { reasonOf } from "@pricing/desk-kit/quotes/useTicker";
import { useState } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { ToggleGroup, ToggleGroupItem } from "@/components/ui/toggle-group";
import { areQuotable, packagePriceOf, requestOfTheLegAlone, type TwoWayPrice } from "./legPricing";
import { priceToWire } from "./priceHandles";
import { type PriceShortcut, shortcutPricesOf } from "./priceShortcuts";
import {
  asTyped,
  decimalsOf,
  inUnit,
  type QuoteSide,
  type QuoteUnit,
  quoteUnits,
  typedPriceOf,
  type UnitConversion,
  unitConversionOf,
  unitsOfferedBy,
} from "./quoteUnits";
import "./TicketPrices.css";
import "./TicketLegs.css";

const legShortcuts: readonly PriceShortcut[] = ["joinTheMarket", "aroundTheFair"];

type TypedSide = { text: string; keptPrice: number | null };
type TypedLeg = Record<QuoteSide, TypedSide>;

const nothingTyped: TypedSide = { text: "", keptPrice: null };
const kept = (price: number | null): TypedSide => ({ text: "", keptPrice: price });
const priceOrNone = (wire: string | null) => (wire === null || wire === "" ? null : amountOf(wire));

function pricesAlreadyApplied(stream: QuoteStreamMessage): Record<string, TypedLeg> {
  return Object.fromEntries(
    (stream.ManualLegQuotes ?? []).map((quote) => [
      quote.OptionId,
      { bid: kept(amountOf(quote.Bid)), ask: kept(amountOf(quote.Ask)) },
    ]),
  );
}

type TicketLegsProps = {
  stream: QuoteStreamMessage;
  now: number;
  onFailure: (reason: string) => void;
};

export function TicketLegs({ stream, now, onFailure }: Readonly<TicketLegsProps>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const { language } = useDeskLanguage();
  const client = useDeskQuoteRequests();
  const [chosenUnit, setChosenUnit] = useState<QuoteUnit>("volatility");
  const [typed, setTyped] = useState(() => pricesAlreadyApplied(stream));
  const canPrice = allows(stream, "PriceByLeg");
  const spansSeveralExpiries = new Set(stream.Legs.map((leg) => leg.ExpiryDate)).size > 1;
  const expiryShownOf = (expiryDate: string | null) =>
    spansSeveralExpiries && expiryDate !== null ? ` ${describeExpiry(expiryDate, formatters.expiry)}` : "";
  const legs = stream.Legs.map((leg) => {
    const alone = requestOfTheLegAlone(stream, leg);
    return {
      ...leg,
      alone,
      conversion: unitConversionOf(alone, now),
      fair: Number.isFinite(alone.TheoreticalValue) ? alone.TheoreticalValue : null,
      market: { bid: priceOrNone(alone.ScreenBid), ask: priceOrNone(alone.ScreenAsk) },
      name: `${describeLegs(
        [
          {
            direction: leg.Direction,
            ratio: leg.Ratio,
            strike: leg.Strike,
            right: leg.Right,
            expiryDate: leg.ExpiryDate,
          },
        ],
        (strike) => formatters.strike.format(strike),
      )}${expiryShownOf(leg.ExpiryDate)}`,
    };
  });
  const offered = quoteUnits.filter((unit) =>
    legs.every(({ conversion }) => unitsOfferedBy(conversion).includes(unit)),
  );
  const unit = offered.includes(chosenUnit) ? chosenUnit : "dollars";
  const secondUnit = unit === "dollars" ? offered.find((candidate) => candidate !== "dollars") : "dollars";

  const priceText = (conversion: UnitConversion, price: number | null, shownUnit: QuoteUnit) => {
    const amount = inUnit(conversion, price, shownUnit);
    const decimals = decimalsOf(shownUnit, conversion.tick);
    return amount === null
      ? "—"
      : new Intl.NumberFormat(formatters.price.resolvedOptions().locale, {
          minimumFractionDigits: decimals,
          maximumFractionDigits: decimals,
        }).format(amount);
  };
  const priceTypedOn = ({ OptionId, conversion }: (typeof legs)[number], side: QuoteSide) => {
    const { text, keptPrice } = typed[OptionId]?.[side] ?? nothingTyped;
    return keptPrice ?? (text.trim() === "" ? null : typedPriceOf(conversion, side, text, unit, language));
  };
  const prices: TwoWayPrice[] = legs.map((leg) => ({ bid: priceTypedOn(leg, "bid"), ask: priceTypedOn(leg, "ask") }));
  const total = packagePriceOf(stream.Legs, prices);
  const fair = stream.TheoreticalValue;
  const isCrossingTheFair =
    total.bid !== null && total.ask !== null && Number.isFinite(fair) && (total.bid > fair || total.ask < fair);
  const canSend = canPrice && areQuotable(prices) && !isCrossingTheFair;

  const textOf = ({ OptionId, conversion }: (typeof legs)[number], side: QuoteSide) => {
    const { text, keptPrice } = typed[OptionId]?.[side] ?? nothingTyped;
    return keptPrice === null ? text : asTyped(conversion, keptPrice, unit, language);
  };
  const typeOn = (optionId: string, side: QuoteSide, text: string) =>
    setTyped((current) => ({
      ...current,
      [optionId]: {
        ...(current[optionId] ?? { bid: nothingTyped, ask: nothingTyped }),
        [side]: { text, keptPrice: null },
      },
    }));
  const chooseUnit = (chosen: QuoteUnit) => {
    setTyped(
      Object.fromEntries(
        legs.map((leg, index) => [
          leg.OptionId,
          { bid: kept(prices[index]?.bid ?? null), ask: kept(prices[index]?.ask ?? null) },
        ]),
      ),
    );
    setChosenUnit(chosen);
  };
  const send = () => {
    const quotes = legs.map((leg, index) => ({
      OptionId: leg.OptionId,
      Bid: priceToWire(prices[index]?.bid ?? null, leg.conversion.tick) ?? "",
      Ask: priceToWire(prices[index]?.ask ?? null, leg.conversion.tick) ?? "",
    }));
    client.priceByLeg(stream.RequestId, quotes).catch((error: unknown) => onFailure(reasonOf(error)));
  };
  const signed = (amount: number) =>
    new Intl.NumberFormat(formatters.amount.resolvedOptions().locale, {
      maximumFractionDigits: 0,
      signDisplay: "exceptZero",
    }).format(amount);

  return (
    <form
      className="ticket-legs"
      aria-label={t("blotter.byLeg.title")}
      onSubmit={(event) => {
        event.preventDefault();
        if (canSend) {
          send();
        }
      }}
    >
      <h4 className="panel-title">{t("blotter.byLeg.title")}</h4>
      <ToggleGroup
        type="single"
        size="sm"
        value={unit}
        onValueChange={(chosen) => {
          if (chosen) {
            chooseUnit(chosen as QuoteUnit);
          }
        }}
        aria-label={t("station.legs.unit")}
        className="inspector-tabs ticket-prices-units"
      >
        {offered.map((candidate) => (
          <ToggleGroupItem key={candidate} value={candidate} className="inspector-tab">
            {t(`station.prices.units.${candidate}`, { underlying: stream.UnderlyingSymbol })}
          </ToggleGroupItem>
        ))}
      </ToggleGroup>
      <table className="ticket-prices-table ticket-legs-table">
        <thead>
          <tr>
            <th scope="col">{t("station.legs.option")}</th>
            <th scope="col" className="ticket-prices-bid">
              {t("blotter.bid")}
            </th>
            <th scope="col">{t("station.deskFair")}</th>
            <th scope="col" className="ticket-prices-ask">
              {t("blotter.ask")}
            </th>
          </tr>
        </thead>
        {legs.map((leg) => {
          const cellOf = (side: QuoteSide) =>
            canPrice ? (
              <Input
                aria-label={t(`blotter.byLeg.${side}`, { leg: leg.name })}
                inputMode="decimal"
                value={textOf(leg, side)}
                aria-invalid={textOf(leg, side).trim() !== "" && priceTypedOn(leg, side) === null}
                onChange={(event) => typeOn(leg.OptionId, side, event.target.value)}
                className="font-mono"
              />
            ) : (
              priceText(leg.conversion, priceTypedOn(leg, side), unit)
            );
          return (
            <tbody key={leg.OptionId}>
              <tr>
                <th scope="row">{leg.name}</th>
                <td>{cellOf("bid")}</td>
                <td>
                  <span>{priceText(leg.conversion, leg.fair, unit)}</span>
                  {secondUnit !== undefined && (
                    <span className="ticket-prices-second">{priceText(leg.conversion, leg.fair, secondUnit)}</span>
                  )}
                </td>
                <td>{cellOf("ask")}</td>
              </tr>
              <tr className="ticket-legs-market">
                <th scope="row">{t("station.prices.market")}</th>
                <td>{priceText(leg.conversion, leg.market.bid, unit)}</td>
                <td />
                <td>{priceText(leg.conversion, leg.market.ask, unit)}</td>
              </tr>
            </tbody>
          );
        })}
      </table>
      {canPrice && (
        <>
          <fieldset className="price-shortcuts" aria-label={t("blotter.shortcuts.label")}>
            {legShortcuts.map((shortcut) => {
              const started = legs.map((leg) =>
                shortcut === "joinTheMarket" && (leg.market.bid === null || leg.market.ask === null)
                  ? null
                  : shortcutPricesOf(leg.alone, shortcut, "en"),
              );
              return (
                <Button
                  key={shortcut}
                  type="button"
                  size="sm"
                  variant="ghost"
                  disabled={started.includes(null)}
                  onClick={() =>
                    setTyped(
                      Object.fromEntries(
                        legs.map((leg, index) => [
                          leg.OptionId,
                          {
                            bid: kept(priceOrNone(started[index]?.bid ?? null)),
                            ask: kept(priceOrNone(started[index]?.ask ?? null)),
                          },
                        ]),
                      ),
                    )
                  }
                >
                  {t(`blotter.shortcuts.${shortcut}`, { ticks: Math.max(1, stream.HalfSpreadInTicks) })}
                </Button>
              );
            })}
          </fieldset>
          <output className="ticket-legs-package">
            {t("station.legs.package", {
              bid: total.bid === null ? "—" : formatters.price.format(total.bid),
              ask: total.ask === null ? "—" : formatters.price.format(total.ask),
            })}
          </output>
          {isCrossingTheFair && <p className="panel-hint">{t("station.prices.crossesTheFair")}</p>}
          <Button type="submit" size="sm" disabled={!canSend}>
            {t("blotter.byLeg.apply")}
          </Button>
        </>
      )}
      {stream.DeskPricing !== null && (
        <p className="panel-hint">
          {t("station.legs.netRisk", {
            delta: signed(amountOf(stream.DeskPricing.DeskDollarDeltaIfClientBuys)),
            vega: signed(amountOf(stream.DeskPricing.DeskVegaIfClientBuys)),
          })}
        </p>
      )}
    </form>
  );
}

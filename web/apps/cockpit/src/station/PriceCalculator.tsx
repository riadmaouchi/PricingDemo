import type { OptionInFocus } from "@pricing/desk-kit/chains/chainFocus";
import { shownPriceDecimalsOf } from "@pricing/desk-kit/chains/chainPrecision";
import { unitsOf } from "@pricing/desk-kit/chains/contractUnits";
import { buildStrikeRows, isBoardFrozenAt } from "@pricing/desk-kit/chains/strikeRows";
import type { TraderBoard } from "@pricing/desk-kit/chains/traderBoard";
import { useDeskFormatters, useDeskLanguage } from "@pricing/desk-kit/i18n/deskLanguage";
import { optionNameOf } from "@pricing/desk-kit/i18n/optionNames";
import { amountToWire } from "@pricing/desk-kit/quotes/quoteStreams";
import { MinusIcon, PlusIcon, TableIcon } from "lucide-react";
import { useId, useState } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { ToggleGroup, ToggleGroupItem } from "@/components/ui/toggle-group";
import { addCockpitViewMessages } from "../i18n/cockpitViewMessages";
import { Stepper } from "../quotes/RequestPricingControls";
import { isPriceableAtAVolatility, volatilityAtPrice, yearsToExpiryOf } from "../quotes/volatilityPricing";
import { calculatedPriceOf } from "./calculatedPrice";
import "./PriceCalculator.css";

addCockpitViewMessages();

const sides = ["call", "put"] as const;

type PriceCalculatorProps = {
  board: TraderBoard;
  option: OptionInFocus;
  now: number;
  onChooseOption: (option: OptionInFocus) => void;
  onAddToTheSheet?: (option: OptionInFocus, quantity: string) => void;
};

export function PriceCalculator({
  board,
  option,
  now,
  onChooseOption,
  onAddToTheSheet,
}: Readonly<PriceCalculatorProps>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const { language } = useDeskLanguage();
  const strikeField = useId();
  const quantityField = useId();
  const [typedQuantity, setTypedQuantity] = useState("1");
  const [halfSpreadInTicks, setHalfSpreadInTicks] = useState(1);
  const rows = buildStrikeRows(board);
  const values = rows.find((row) => row.strike === option.strike)?.[option.side] ?? null;
  const isReliable = !board.IsSpotStale && !board.IsExpired && !isBoardFrozenAt(board, now);
  const price = values !== null && isReliable ? calculatedPriceOf(values, halfSpreadInTicks) : null;
  const priceText = (amount: number | null | undefined) => {
    if (amount === null || amount === undefined || !Number.isFinite(amount)) {
      return "—";
    }
    const decimals = shownPriceDecimalsOf(amount, values?.TickSize);
    return new Intl.NumberFormat(formatters.price.resolvedOptions().locale, {
      minimumFractionDigits: decimals,
      maximumFractionDigits: decimals,
    }).format(amount);
  };
  const quantity = Number(amountToWire(typedQuantity, language) ?? Number.NaN);
  const units = unitsOf(option.underlyingSymbol, quantity);
  const totalText = (perUnit: number | null | undefined) =>
    perUnit === null || perUnit === undefined || !Number.isFinite(units * perUnit)
      ? "—"
      : formatters.price.format(units * perUnit);
  const known =
    price === null || values === null
      ? null
      : {
          value: price.fair,
          volatility: price.volatility,
          vega: values.Vega * 100,
          vegaVolatility: values.ModelVolatility,
          forward: board.Forward,
          strike: option.strike,
          yearsToExpiry: yearsToExpiryOf(option.underlyingSymbol, option.expiryDate, now),
        };
  const volatilityOf = (amount: number | null | undefined) =>
    known !== null && isPriceableAtAVolatility(known) ? volatilityAtPrice(known, amount ?? null) : null;
  const volatilityText = (volatility: number | null | undefined) =>
    volatility !== undefined && volatility !== null && Number.isFinite(volatility)
      ? formatters.volatility.format(volatility)
      : "—";
  return (
    <section className="price-calculator" aria-label={t("station.calculator")}>
      <h2 className="price-calculator-option">
        {optionNameOf({ ...option, right: option.side === "put" ? "Put" : "Call" }, formatters)}
      </h2>
      <div className="price-calculator-terms">
        <ToggleGroup
          type="single"
          value={option.side}
          onValueChange={(side) => {
            if (side) {
              onChooseOption({ ...option, side: side as OptionInFocus["side"] });
            }
          }}
          aria-label={t("station.right")}
          className="inspector-tabs price-calculator-right"
        >
          {sides.map((side) => (
            <ToggleGroupItem key={side} value={side} className="inspector-tab">
              {t(`inspector.${side}`)}
            </ToggleGroupItem>
          ))}
        </ToggleGroup>
        <label htmlFor={strikeField}>{t("grid.strike")}</label>
        <select
          id={strikeField}
          value={option.strike}
          onChange={(event) => onChooseOption({ ...option, strike: Number(event.target.value) })}
        >
          {rows.map((row) => (
            <option key={row.strike} value={row.strike}>
              {formatters.strike.format(row.strike)}
            </option>
          ))}
        </select>
        <label htmlFor={quantityField}>{t("station.quantity")}</label>
        <Input
          id={quantityField}
          inputMode="decimal"
          value={typedQuantity}
          aria-invalid={Number.isNaN(quantity)}
          onChange={(event) => setTypedQuantity(event.target.value)}
        />
      </div>
      {price === null && (
        <p className="quote-notice" role="status">
          {t(isReliable ? "station.noValue" : "station.marketNotFresh")}
        </p>
      )}
      <dl className="request-detail-prices">
        <div className="request-detail-price request-detail-price--bid">
          <dt>{t("blotter.bid")}</dt>
          <dd>{priceText(price?.bid)}</dd>
        </div>
        <div className="request-detail-price">
          <dt>{t("station.deskFair")}</dt>
          <dd>{priceText(price?.fair)}</dd>
        </div>
        <div className="request-detail-price request-detail-price--ask">
          <dt>{t("blotter.ask")}</dt>
          <dd>{priceText(price?.ask)}</dd>
        </div>
      </dl>
      <Stepper
        label={t("blotter.spread")}
        value={t("blotter.halfSpreadTicks", { count: halfSpreadInTicks })}
        decrease={{
          label: t("blotter.tighten"),
          icon: <MinusIcon />,
          onClick: () => setHalfSpreadInTicks((ticks) => Math.max(1, ticks - 1)),
        }}
        increase={{
          label: t("blotter.widen"),
          icon: <PlusIcon />,
          onClick: () => setHalfSpreadInTicks((ticks) => ticks + 1),
        }}
      />
      <dl className="price-calculator-figures">
        <dt>{t("station.marketPrice")}</dt>
        <dd>
          {priceText(values && values.BidPrice > 0 ? values.BidPrice : null)} /{" "}
          {priceText(values && values.AskPrice > 0 ? values.AskPrice : null)}
        </dd>
        <dt>{t("station.marketVolatility")}</dt>
        <dd>
          {volatilityText(values?.BidImpliedVolatility)} / {volatilityText(values?.AskImpliedVolatility)}
        </dd>
        <dt>{t("station.deskVolatility")}</dt>
        <dd>{volatilityText(price?.volatility)}</dd>
        <dt>{t("station.volatilityOfThePrice")}</dt>
        <dd>
          {volatilityText(volatilityOf(price?.bid))} / {volatilityText(volatilityOf(price?.ask))}
        </dd>
        <dt>{t("station.clientReceives")}</dt>
        <dd>{totalText(price?.bid)}</dd>
        <dt>{t("station.clientPays")}</dt>
        <dd>{totalText(price?.ask)}</dd>
        <dt>{t("station.deltaOfTheQuantity", { underlying: option.underlyingSymbol })}</dt>
        <dd>{values && Number.isFinite(units * values.Delta) ? formatters.greek.format(units * values.Delta) : "—"}</dd>
        <dt>{t("station.vegaOfTheQuantity")}</dt>
        <dd>{totalText(values?.Vega)}</dd>
      </dl>
      {onAddToTheSheet && (
        <Button
          variant="outline"
          size="sm"
          disabled={Number.isNaN(quantity)}
          onClick={() => onAddToTheSheet(option, String(quantity))}
        >
          <TableIcon /> {t("station.addToTheSheet")}
        </Button>
      )}
      <p className="panel-hint">{t("station.nothingIsSent")}</p>
    </section>
  );
}

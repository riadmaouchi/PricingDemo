import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import { optionNameOf } from "@pricing/desk-kit/i18n/optionNames";
import { shiftedVolatility, volatilityTenth } from "@pricing/desk-kit/quotes/quoteStreams";
import { MinusIcon, PlusIcon, XIcon } from "lucide-react";
import { useState } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/ui/button";
import { addCockpitViewMessages } from "../i18n/cockpitViewMessages";
import { Stepper } from "../quotes/RequestPricingControls";
import { packagePriceWithin, positiveNumberOf, type SheetRow, sheetTotalsOf } from "../sheets/pricingSheet";
import { useSheetValues, type ValueRows, valueSheetRows } from "../sheets/useSheetValues";
import "./PriceCalculator.css";
import "./PackageCalculator.css";

addCockpitViewMessages();

const largestMarginInPoints = 10;

type PackageCalculatorProps = { rows: readonly SheetRow[]; onClose: () => void; valueRows?: ValueRows };

export function PackageCalculator({ rows, onClose, valueRows = valueSheetRows }: Readonly<PackageCalculatorProps>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const [margin, setMargin] = useState(0.5);
  const { values, isRefused } = useSheetValues(rows, valueRows);
  const totals = sheetTotalsOf(rows, isRefused ? [] : values);
  const price = totals.rowsValued === rows.length ? packagePriceWithin(totals, margin) : null;
  const amount = (value: number | undefined) =>
    value !== undefined && Number.isFinite(value) ? formatters.price.format(value) : "—";
  const greek = (format: Intl.NumberFormat, value: number) => (price === null ? "—" : format.format(value));
  const widen = (change: number) =>
    setMargin((points) =>
      Math.min(largestMarginInPoints, Math.max(0, shiftedVolatility(points, change, volatilityTenth))),
    );
  return (
    <section className="price-calculator" aria-label={t("station.package.title")}>
      <header className="package-calculator-header">
        <h2 className="price-calculator-option">{t("station.package.title")}</h2>
        <Button size="icon-sm" variant="ghost" aria-label={t("station.package.close")} onClick={onClose}>
          <XIcon />
        </Button>
      </header>
      <table className="package-calculator-legs">
        <thead>
          <tr>
            <th scope="col">{t("station.package.option")}</th>
            <th scope="col">{t("station.quantity")}</th>
            <th scope="col">{t("sheets.columns.volatility")}</th>
            <th scope="col">{t("sheets.columns.deskFair")}</th>
          </tr>
        </thead>
        <tbody>
          {rows.map((row, index) => {
            const value = values[index];
            return (
              <tr key={row.id}>
                <th scope="row">{optionNameOf({ ...row, strike: positiveNumberOf(row.strike) ?? 0 }, formatters)}</th>
                <td className={row.side === "Buy" ? "package-calculator-buy" : "package-calculator-sell"}>
                  {row.side === "Buy" ? "+" : "−"}
                  {formatters.units.format(positiveNumberOf(row.quantity) ?? 0)}
                </td>
                <td>
                  {value && Number.isFinite(value.DeskVolatility)
                    ? formatters.volatility.format(value.DeskVolatility)
                    : "—"}
                </td>
                <td>{amount(value?.DeskFairValue)}</td>
              </tr>
            );
          })}
        </tbody>
      </table>
      {price === null && (
        <p className="quote-notice" role="status">
          {t("station.package.notValued", { count: rows.length - totals.rowsValued })}
        </p>
      )}
      <dl className="request-detail-prices">
        <div className="request-detail-price request-detail-price--bid">
          <dt>{t("station.clientReceives")}</dt>
          <dd>{amount(price?.bid)}</dd>
        </div>
        <div className="request-detail-price">
          <dt>{t("station.deskFair")}</dt>
          <dd>{amount(price?.fair)}</dd>
        </div>
        <div className="request-detail-price request-detail-price--ask">
          <dt>{t("station.clientPays")}</dt>
          <dd>{amount(price?.ask)}</dd>
        </div>
      </dl>
      <Stepper
        label={t("station.package.margin")}
        value={t("station.package.points", { points: formatters.volatilityPoints.format(margin).replace("+", "") })}
        decrease={{ label: t("blotter.tighten"), icon: <MinusIcon />, onClick: () => widen(-volatilityTenth) }}
        increase={{ label: t("blotter.widen"), icon: <PlusIcon />, onClick: () => widen(volatilityTenth) }}
      />
      <dl className="price-calculator-figures">
        <dt>{t("sheets.columns.delta")}</dt>
        <dd>{greek(formatters.greek, totals.delta)}</dd>
        <dt>{t("sheets.columns.gamma")}</dt>
        <dd>{greek(formatters.gamma, totals.gamma)}</dd>
        <dt>{t("sheets.columns.vega")}</dt>
        <dd>{amount(price === null ? undefined : totals.vega)}</dd>
        <dt>{t("sheets.columns.theta")}</dt>
        <dd>{amount(price === null ? undefined : totals.theta)}</dd>
      </dl>
      <p className="panel-hint">{t("station.nothingIsSent")}</p>
    </section>
  );
}

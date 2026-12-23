import { type CrossedMarket, crossedMarketOf } from "@pricing/desk-kit/chains/crossedMarkets";
import {
  bestEdgeOf,
  isSignal,
  type MarketPosition,
  marketPositionOf,
  type TradeSignal,
} from "@pricing/desk-kit/chains/marketPosition";
import { marketMidOf, type OptionSideValues, type StrikeRow } from "@pricing/desk-kit/chains/strikeRows";
import { type DeskFormatters, useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import { addQuoteMessages } from "@pricing/desk-kit/i18n/quoteMessages";
import { useState } from "react";
import { useTranslation } from "react-i18next";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Card, CardContent, CardHeader, CardTitle } from "@/components/ui/card";
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from "@/components/ui/table";
import { ToggleGroup, ToggleGroupItem } from "@/components/ui/toggle-group";

addQuoteMessages();

export function formatMeasure(value: number | undefined, formatter: Intl.NumberFormat): string {
  return value === undefined || Number.isNaN(value) ? "—" : formatter.format(value);
}

type InspectedMeasure = keyof OptionSideValues | "FairVersusMid";

const greekMeasures: ReadonlySet<InspectedMeasure> = new Set(["Delta", "Gamma", "Vega", "Theta", "Rho"]);

type InspectorTab = "market" | "greeks";

const measures: {
  key: InspectedMeasure;
  formatter: keyof Pick<DeskFormatters, "price" | "greek" | "gamma" | "volatility" | "amount">;
}[] = [
  { key: "TheoreticalValue", formatter: "price" },
  { key: "BidPrice", formatter: "price" },
  { key: "AskPrice", formatter: "price" },
  { key: "BidAmount", formatter: "amount" },
  { key: "AskAmount", formatter: "amount" },
  { key: "FairVersusMid", formatter: "price" },
  { key: "BidImpliedVolatility", formatter: "volatility" },
  { key: "MidImpliedVolatility", formatter: "volatility" },
  { key: "AskImpliedVolatility", formatter: "volatility" },
  { key: "ModelVolatility", formatter: "volatility" },
  { key: "MarkImpliedVolatility", formatter: "volatility" },
  { key: "Delta", formatter: "greek" },
  { key: "Gamma", formatter: "gamma" },
  { key: "Vega", formatter: "price" },
  { key: "Theta", formatter: "price" },
  { key: "Rho", formatter: "price" },
];

function inspectedValue(values: OptionSideValues | null, measure: InspectedMeasure): number | undefined {
  if (!values) {
    return undefined;
  }
  return measure === "FairVersusMid" ? values.TheoreticalValue - marketMidOf(values) : values[measure];
}

type OptionInspectorProps = {
  row: StrikeRow | null;
  underlyingSymbol: string;
  expiryLabel: string;
  modelVolatility?: number;
  signalThresholdInTicks?: number;
  isMarketReliable?: boolean;
  onRequestQuote?: (side: "call" | "put") => void;
  spotPrice?: number;
  venueNames?: readonly string[];
};

function CrossedMarketLine({ crossed, side }: Readonly<{ crossed: CrossedMarket | null; side: string }>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  if (!crossed) {
    return null;
  }
  return (
    <p
      className={`crossed-market crossed-market--${crossed.netInDollars > 0 ? "arbitrage" : "within-fees"}`}
      data-testid={`crossed-${side}`}
    >
      {t(crossed.netInDollars > 0 ? "crossed.arbitrage" : "crossed.withinFees", {
        side,
        buyVenue: crossed.buyVenue,
        buyPrice: formatters.price.format(crossed.buyPrice),
        sellVenue: crossed.sellVenue,
        sellPrice: formatters.price.format(crossed.sellPrice),
        fees: formatters.price.format(crossed.feesInDollars),
        net: formatters.price.format(crossed.netInDollars),
      })}
    </p>
  );
}

function optionIdOf(row: StrikeRow, side: "call" | "put") {
  return side === "call" ? row.callOptionId : row.putOptionId;
}

function placeLabelOf(position: MarketPosition | null): "aboveAsk" | "belowBid" | "inside" | "unknown" {
  if (!position || Number.isNaN(position.placeInSpread)) {
    return "unknown";
  }
  if (position.placeInSpread > 1) {
    return "aboveAsk";
  }
  return position.placeInSpread < 0 ? "belowBid" : "inside";
}

function SignalLine({ edge, thresholdInTicks }: Readonly<{ edge: TradeSignal | null; thresholdInTicks: number }>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  if (!edge) {
    return <p className="position-signal position-signal--none">{t("signal.noMarket")}</p>;
  }
  const details = {
    amount: Number.isFinite(edge.amount) ? formatters.amount.format(edge.amount) : "—",
    price: formatters.price.format(edge.price),
    edge: formatters.amount.format(Math.abs(edge.edgeInTicks)),
    missing: formatters.amount.format(Math.max(thresholdInTicks - edge.edgeInTicks, 0)),
  };
  if (isSignal(edge, thresholdInTicks)) {
    return (
      <p className={`position-signal position-signal--${edge.action}`}>{t(`signal.${edge.action}Detail`, details)}</p>
    );
  }
  return (
    <p className={`position-signal position-signal--near-${edge.action}`}>
      {t(`signal.${edge.action}Distance`, details)}
    </p>
  );
}

function PositionGauge({
  label,
  position,
  signal,
  thresholdInTicks,
}: Readonly<{
  label: string;
  position: MarketPosition | null;
  signal: TradeSignal | null;
  thresholdInTicks: number;
}>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const place = placeLabelOf(position);
  const clamped =
    position && !Number.isNaN(position.placeInSpread) ? Math.min(Math.max(position.placeInSpread, -0.5), 1.5) : null;
  return (
    <div className="position-gauge" data-testid={`position-${label}`}>
      <div className="position-gauge-header">
        <span className="position-gauge-side">{label}</span>
        <span className={`position-gauge-place position-gauge-place--${place}`}>{t(`position.${place}`)}</span>
      </div>
      <div className="position-gauge-track" aria-hidden="true">
        <span className="position-gauge-spread" />
        {clamped !== null && (
          <span className="position-gauge-fair" style={{ left: `${((clamped + 0.5) / 2) * 100}%` }} />
        )}
      </div>
      <div className="position-gauge-figures">
        <span>
          {position && Number.isFinite(position.versusMidInTicks)
            ? t("position.ticks", { ticks: formatters.price.format(position.versusMidInTicks) })
            : "—"}
        </span>
        <span>
          {position && Number.isFinite(position.volatilityPointsAboveMarket)
            ? t("position.volatilityPoints", { points: formatters.price.format(position.volatilityPointsAboveMarket) })
            : "—"}
        </span>
      </div>
      <SignalLine edge={signal} thresholdInTicks={thresholdInTicks} />
    </div>
  );
}

export function OptionInspector({
  row,
  underlyingSymbol,
  expiryLabel,
  modelVolatility = Number.NaN,
  signalThresholdInTicks = 2,
  isMarketReliable = true,
  onRequestQuote,
  spotPrice = Number.NaN,
  venueNames = [],
}: Readonly<OptionInspectorProps>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const [tab, setTab] = useState<InspectorTab>("market");
  if (!row) {
    return (
      <Card size="sm" aria-label={t("inspector.region")} role="region">
        <CardHeader>
          <CardTitle className="panel-title">{t("inspector.title")}</CardTitle>
        </CardHeader>
        <CardContent className="panel-hint">{t("inspector.hint")}</CardContent>
      </Card>
    );
  }
  return (
    <Card size="sm" aria-label={t("inspector.region")} role="region">
      <CardHeader className="inspector-header">
        <div className="inspector-heading">
          <CardTitle className="inspector-title">
            {underlyingSymbol} · {expiryLabel} · {formatters.price.format(row.strike)}
          </CardTitle>
          <Badge variant={row.moneyness === "at-the-money" ? "default" : "secondary"} className="w-fit">
            {t(`inspector.moneyness.${row.moneyness}`)}
          </Badge>
        </div>
        {onRequestQuote && (
          <div className="inspector-quote-requests">
            <span className="inspector-quote-requests-label">{t("quotes.requestLabel")}</span>
            {(["call", "put"] as const).map((side) =>
              optionIdOf(row, side) ? (
                <Button
                  key={side}
                  type="button"
                  size="sm"
                  variant="outline"
                  className={`inspector-request inspector-request--${side}`}
                  aria-label={t("quotes.requestFor", {
                    right: side === "call" ? t("inspector.call") : t("inspector.put"),
                    strike: formatters.strike.format(row.strike),
                  })}
                  onClick={() => onRequestQuote(side)}
                >
                  {side === "call" ? t("inspector.call") : t("inspector.put")}
                </Button>
              ) : null,
            )}
          </div>
        )}
        <ToggleGroup
          type="single"
          value={tab}
          onValueChange={(value) => {
            if (value) {
              setTab(value as InspectorTab);
            }
          }}
          aria-label={t("inspector.tabs")}
          className="inspector-tabs"
        >
          <ToggleGroupItem value="market" className="inspector-tab">
            {t("inspector.marketTab")}
          </ToggleGroupItem>
          <ToggleGroupItem value="greeks" className="inspector-tab">
            {t("inspector.greeksTab")}
          </ToggleGroupItem>
        </ToggleGroup>
      </CardHeader>
      <CardContent>
        {tab === "market" && (
          <section className="position" aria-label={t("position.title")}>
            <PositionGauge
              label={t("inspector.call")}
              position={marketPositionOf(row.call, modelVolatility)}
              signal={bestEdgeOf(row.call, isMarketReliable)}
              thresholdInTicks={signalThresholdInTicks}
            />
            <PositionGauge
              label={t("inspector.put")}
              position={marketPositionOf(row.put, modelVolatility)}
              signal={bestEdgeOf(row.put, isMarketReliable)}
              thresholdInTicks={signalThresholdInTicks}
            />
            <CrossedMarketLine crossed={crossedMarketOf(row.call, spotPrice, venueNames)} side={t("inspector.call")} />
            <CrossedMarketLine crossed={crossedMarketOf(row.put, spotPrice, venueNames)} side={t("inspector.put")} />
          </section>
        )}
        <Table className="desk-table text-xs">
          <TableHeader>
            <TableRow>
              <TableHead>{t("inspector.measure")}</TableHead>
              <TableHead className="text-right text-[var(--calls)]">{t("inspector.call")}</TableHead>
              <TableHead className="text-right text-[var(--puts)]">{t("inspector.put")}</TableHead>
            </TableRow>
          </TableHeader>
          <TableBody>
            {measures
              .filter((measure) => greekMeasures.has(measure.key) === (tab === "greeks"))
              .map((measure) => (
                <TableRow key={measure.key}>
                  <TableHead scope="row" className="font-sans text-muted-foreground">
                    {t(`measures.${measure.key}`)}
                  </TableHead>
                  <TableCell className="text-right">
                    {formatMeasure(inspectedValue(row.call, measure.key), formatters[measure.formatter])}
                  </TableCell>
                  <TableCell className="text-right">
                    {formatMeasure(inspectedValue(row.put, measure.key), formatters[measure.formatter])}
                  </TableCell>
                </TableRow>
              ))}
          </TableBody>
        </Table>
      </CardContent>
    </Card>
  );
}

import type { ChainSelection } from "@pricing/desk-kit/chains/useOptionChainStream";
import { readFromGateway } from "@pricing/desk-kit/gateway/gatewayRequests";
import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import { useQuery } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { describeDeskMarks, useDeskMarks } from "../chains/pricingParameters";
import {
  daysOf,
  describeTermStructure,
  deskAtTheMoneyOf,
  expiryOfTermPoint,
  type VolatilityTermStructure as Structure,
  termCurveOf,
} from "./termStructure";
import "./VolatilityTermStructure.css";

const curveWidth = 320;
const curveHeight = 80;

type TermPoint = Structure["Points"][number];

const readUnderlyingExpiries = (underlyingSymbol: string) =>
  readFromGateway<string[]>(`/api/instruments/underlyings/${encodeURIComponent(underlyingSymbol)}/expiries`);

type VolatilityTermStructureProps = {
  underlyingSymbol: string;
  readTermStructure?: typeof describeTermStructure;
  readExpiries?: (underlyingSymbol: string) => Promise<string[]>;
  readMarks?: typeof describeDeskMarks;
  onOpenChain?: ((chain: ChainSelection) => void) | undefined;
};

function TermRow({
  underlyingSymbol,
  point,
  expiryDate,
  readMarks,
  onOpenChain,
}: Readonly<{
  underlyingSymbol: string;
  point: TermPoint;
  expiryDate: string | null;
  readMarks: typeof describeDeskMarks;
  onOpenChain: ((chain: ChainSelection) => void) | undefined;
}>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const marks = useDeskMarks(underlyingSymbol, expiryDate ?? "", expiryDate !== null, readMarks);
  const inPoints = (value: number | null) => (value === null ? "—" : formatters.volatilityPoints.format(value * 100));
  const days = t("parametersView.termStructure.days", { count: daysOf(point.YearsToExpiry) });
  const shift = marks.data?.AtTheMoneyShift ?? null;
  const isMarked = shift !== null && shift !== 0;
  const expiryLabel =
    expiryDate === null ? days : `${formatters.expiry.format(new Date(`${expiryDate}T00:00:00Z`))} · ${days}`;
  return (
    <tr className={isMarked ? "term-structure-row term-structure-row--marked" : "term-structure-row"}>
      <th scope="row">
        {expiryDate !== null && onOpenChain ? (
          <button
            type="button"
            className="term-structure-open"
            aria-label={t("parametersView.termStructure.openChain", { expiry: expiryLabel })}
            onClick={() => onOpenChain({ underlyingSymbol, expiryDate })}
          >
            {expiryLabel}
          </button>
        ) : (
          expiryLabel
        )}
      </th>
      <td>{formatters.volatility.format(point.AtTheMoneyVolatility)}</td>
      <td>{shift === null ? "—" : formatters.volatilityPoints.format(shift)}</td>
      <td>{isMarked ? formatters.volatility.format(deskAtTheMoneyOf(point.AtTheMoneyVolatility, shift)) : "—"}</td>
      <td>{inPoints(point.RiskReversal25Delta)}</td>
      <td>{inPoints(point.Butterfly25Delta)}</td>
    </tr>
  );
}

export function VolatilityTermStructure({
  underlyingSymbol,
  readTermStructure = describeTermStructure,
  readExpiries = readUnderlyingExpiries,
  readMarks = describeDeskMarks,
  onOpenChain,
}: Readonly<VolatilityTermStructureProps>) {
  const { t } = useTranslation();
  const structure = useQuery({
    queryKey: ["volatility-term-structure", underlyingSymbol],
    queryFn: () => readTermStructure(underlyingSymbol),
    refetchInterval: 30_000,
  });
  const expiries = useQuery({
    queryKey: ["expiries", underlyingSymbol],
    queryFn: () => readExpiries(underlyingSymbol),
  });
  const points = structure.data?.Points ?? [];
  const comparedAt = structure.data?.ComparedAtUnixMilliseconds ?? 0;
  const curve = termCurveOf(points, curveWidth, curveHeight);
  return (
    <section
      className="term-structure"
      aria-label={t("parametersView.termStructure.title", { underlying: underlyingSymbol })}
    >
      <h3 className="provider-section-title">
        {t("parametersView.termStructure.title", { underlying: underlyingSymbol })}
      </h3>
      {points.length === 0 ? (
        <p className="panel-hint">
          {structure.isLoading ? t("parametersView.termStructure.loading") : t("parametersView.termStructure.empty")}
        </p>
      ) : (
        <>
          {curve !== "" && (
            <svg
              className="term-structure-curve"
              viewBox={`0 0 ${curveWidth} ${curveHeight}`}
              role="img"
              aria-label={t("parametersView.termStructure.curve")}
            >
              <path d={curve} />
            </svg>
          )}
          <table className="term-structure-table">
            <thead>
              <tr>
                {(["expiry", "atTheMoney", "deskMarks", "deskAtTheMoney", "riskReversal", "butterfly"] as const).map(
                  (column) => (
                    <th key={column} scope="col">
                      {t(`parametersView.termStructure.columns.${column}`)}
                    </th>
                  ),
                )}
              </tr>
            </thead>
            <tbody>
              {points.map((point) => (
                <TermRow
                  key={point.YearsToExpiry}
                  underlyingSymbol={underlyingSymbol}
                  point={point}
                  expiryDate={expiryOfTermPoint(underlyingSymbol, point.YearsToExpiry, comparedAt, expiries.data ?? [])}
                  readMarks={readMarks}
                  onOpenChain={onOpenChain}
                />
              ))}
            </tbody>
          </table>
        </>
      )}
    </section>
  );
}

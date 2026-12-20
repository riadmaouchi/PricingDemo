import { useQuery } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { useDeskFormatters } from "../i18n/deskLanguage";
import { daysOf, describeTermStructure, termCurveOf } from "./termStructure";
import "./VolatilityTermStructure.css";

const curveWidth = 320;
const curveHeight = 80;

type VolatilityTermStructureProps = {
  underlyingSymbol: string;
  readTermStructure?: typeof describeTermStructure;
};

export function VolatilityTermStructure({
  underlyingSymbol,
  readTermStructure = describeTermStructure,
}: Readonly<VolatilityTermStructureProps>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const structure = useQuery({
    queryKey: ["volatility-term-structure", underlyingSymbol],
    queryFn: () => readTermStructure(underlyingSymbol),
    refetchInterval: 30_000,
  });
  const points = structure.data?.Points ?? [];
  const points25 = (value: number | null) => (value === null ? "—" : formatters.volatilityPoints.format(value * 100));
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
                {(["expiry", "atTheMoney", "riskReversal", "butterfly"] as const).map((column) => (
                  <th key={column} scope="col">
                    {t(`parametersView.termStructure.columns.${column}`)}
                  </th>
                ))}
              </tr>
            </thead>
            <tbody>
              {points.map((point) => (
                <tr key={point.YearsToExpiry}>
                  <th scope="row">{t("parametersView.termStructure.days", { count: daysOf(point.YearsToExpiry) })}</th>
                  <td>{formatters.volatility.format(point.AtTheMoneyVolatility)}</td>
                  <td>{points25(point.RiskReversal25Delta)}</td>
                  <td>{points25(point.Butterfly25Delta)}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </>
      )}
    </section>
  );
}

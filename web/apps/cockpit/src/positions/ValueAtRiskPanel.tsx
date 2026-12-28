import { describeExpiry } from "@pricing/desk-kit/chains/expiryCalendar";
import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import { useDeskQuoteRequests } from "@pricing/desk-kit/quotes/deskQuoteRequests";
import type {
  HistoricalLossesMessage,
  ReplayedCrisesMessage,
  ValueAtRiskMessage,
} from "@pricing/desk-kit/wire/deskWire.generated";
import { useQuery } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import "./ValueAtRiskPanel.css";

const valueAtRiskRefreshInMilliseconds = 60_000;

function HistoricalLosses({ losses, covered }: Readonly<{ losses: HistoricalLossesMessage; covered: string[] }>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const amount = (value: number) => formatters.amount.format(Math.round(value));
  const dayOf = (day: string) => describeExpiry(day, formatters.expiry);
  const figures = [
    { name: "ninetyFive" as const, loss: losses.At95Percent },
    { name: "ninetyNine" as const, loss: losses.At99Percent },
    { name: "shortfall" as const, loss: losses.ExpectedShortfall },
  ];
  return (
    <>
      <dl className="value-at-risk-figures">
        {figures.map(({ name, loss }) => (
          <div key={name}>
            <dt>{t(`positions.valueAtRisk.${name}`)}</dt>
            <dd>{amount(loss)} USD</dd>
          </div>
        ))}
      </dl>
      <p className="panel-hint">
        {t("positions.valueAtRisk.period", {
          underlyings: covered.join(", "),
          days: formatters.amount.format(losses.Days),
          first: dayOf(losses.FirstDay),
          last: dayOf(losses.LastDay),
        })}
      </p>
      {losses.WorstDays.length > 0 && (
        <table className="value-at-risk-days">
          <caption>{t("positions.valueAtRisk.worstDays")}</caption>
          <thead>
            <tr>
              <th scope="col">{t("positions.valueAtRisk.day")}</th>
              <th scope="col">{t("positions.valueAtRisk.profitAndLoss")}</th>
            </tr>
          </thead>
          <tbody>
            {losses.WorstDays.map((day) => (
              <tr key={day.Day}>
                <th scope="row">{dayOf(day.Day)}</th>
                <td>{amount(day.ProfitAndLoss)}</td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
    </>
  );
}

const crisisNames = ["CrashOfMay2021", "LendersOfJune2022", "ExchangeFailureOfNovember2022"] as const;

function PastCrises({ crises }: Readonly<{ crises: ReplayedCrisesMessage }>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const dayOf = (day: string) => describeExpiry(day, formatters.expiry);
  const nameOf = (name: string) => {
    const known = crisisNames.find((crisis) => crisis === name);
    return known === undefined ? name : t(`positions.valueAtRisk.crises.names.${known}`);
  };
  return (
    <table className="value-at-risk-days">
      <caption>{t("positions.valueAtRisk.crises.title", { underlyings: crises.Underlyings.join(", ") })}</caption>
      <thead>
        <tr>
          <th scope="col">{t("positions.valueAtRisk.crises.crisis")}</th>
          <th scope="col">{t("positions.valueAtRisk.crises.period")}</th>
          <th scope="col">{t("positions.valueAtRisk.profitAndLoss")}</th>
        </tr>
      </thead>
      <tbody>
        {crises.Lines.map((line) => (
          <tr key={line.Name}>
            <th scope="row">{nameOf(line.Name)}</th>
            <td className="value-at-risk-period">
              {dayOf(line.FirstDay)} – {dayOf(line.LastDay)}
            </td>
            <td className={line.ProfitAndLoss < 0 ? undefined : "value-at-risk-gain"}>
              {formatters.amount.format(Math.round(line.ProfitAndLoss))}
            </td>
          </tr>
        ))}
      </tbody>
    </table>
  );
}

function MeasuredRisk({ measured }: Readonly<{ measured: ValueAtRiskMessage }>) {
  const { t } = useTranslation();
  const withoutHistory = measured.UnderlyingsWithoutHistory;
  const estimated = measured.EstimatedUnderlyings;
  if (measured.CoveredUnderlyings.length + withoutHistory.length === 0) {
    return <p className="panel-hint">{t("positions.valueAtRisk.nothingHeld")}</p>;
  }

  return (
    <>
      {measured.Losses === null ? (
        <p className="panel-hint">{t("positions.valueAtRisk.notMeasured")}</p>
      ) : (
        <HistoricalLosses losses={measured.Losses} covered={measured.CoveredUnderlyings} />
      )}
      {measured.Crises !== null && <PastCrises crises={measured.Crises} />}
      {withoutHistory.length > 0 && (
        <p className="value-at-risk-left-out">
          {t("positions.valueAtRisk.withoutHistory", { underlyings: withoutHistory.join(", ") })}
        </p>
      )}
      {estimated.length > 0 && (
        <p className="panel-hint">{t("positions.valueAtRisk.estimated", { underlyings: estimated.join(", ") })}</p>
      )}
    </>
  );
}

export function ValueAtRiskPanel() {
  const { t } = useTranslation();
  const client = useDeskQuoteRequests();
  const valueAtRisk = useQuery({
    queryKey: ["desk-value-at-risk"],
    queryFn: () => client.describeValueAtRisk(),
    refetchInterval: valueAtRiskRefreshInMilliseconds,
  });
  const waiting = valueAtRisk.isError ? t("positions.valueAtRisk.unavailable") : t("positions.valueAtRisk.waiting");
  return (
    <section className="value-at-risk" aria-label={t("positions.valueAtRisk.title")}>
      <h3 className="panel-title">{t("positions.valueAtRisk.title")}</h3>
      <p className="panel-hint">{t("positions.valueAtRisk.hint")}</p>
      {valueAtRisk.data === undefined ? (
        <p className="panel-hint">{waiting}</p>
      ) : (
        <MeasuredRisk measured={valueAtRisk.data} />
      )}
    </section>
  );
}

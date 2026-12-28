import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import { useDeskQuoteRequests } from "@pricing/desk-kit/quotes/deskQuoteRequests";
import { useDeskClock } from "@pricing/desk-kit/shell/deskClock";
import { useQuery } from "@tanstack/react-query";
import { useId, useState } from "react";
import { useTranslation } from "react-i18next";
import { EmptyState } from "@/components/kit/EmptyState";
import { LoadingState } from "@/components/kit/LoadingState";
import { addCockpitViewMessages } from "../i18n/cockpitViewMessages";
import {
  defaultHedgeCostInBasisPoints,
  fewestTradesForASpread,
  highestHedgeCostInBasisPoints,
  type ProfitRow,
  profitByTierOf,
  profitPeriodsInDays,
  readClientProfits,
} from "./clientProfits";
import "./ClientProfitability.css";

addCockpitViewMessages();

const columns = ["trades", "margin", "marketMove", "hedgeCost", "profit", "spread"] as const;

function ProfitCells({ row }: Readonly<{ row: ProfitRow }>) {
  const formatters = useDeskFormatters();
  const amount = (value: number) => formatters.amount.format(Math.round(value) || 0);
  return (
    <>
      <td>
        {row.measuredTrades} / {row.trades}
      </td>
      <td>{amount(row.margin)}</td>
      <td>{amount(row.marketMove)}</td>
      <td>{amount(-row.hedgeCost)}</td>
      <td data-sign={Math.sign(Math.round(row.profit))}>{amount(row.profit)}</td>
      <td>{row.breakEvenSpreadFactor === null ? "—" : `× ${formatters.price.format(row.breakEvenSpreadFactor)}`}</td>
    </>
  );
}

export function ClientProfitability({ read = readClientProfits }: Readonly<{ read?: typeof readClientProfits }>) {
  const { t } = useTranslation();
  const clock = useDeskClock();
  const desk = useDeskQuoteRequests();
  const costId = useId();
  const [days, setDays] = useState<number>(7);
  const [hedgeCost, setHedgeCost] = useState(defaultHedgeCostInBasisPoints);
  const profits = useQuery({
    queryKey: ["client-profits", days],
    queryFn: async () => {
      const [lines, rules] = await Promise.all([read(clock.now(), days), desk.describeAutoPricingRules()]);
      return { lines, tiers: new Map(rules.ClientTiers.map((line) => [line.ClientId, line.Tier])) };
    },
  });
  const tiers = profits.data ? profitByTierOf(profits.data.lines, profits.data.tiers, hedgeCost) : [];
  return (
    <div className="client-profitability">
      <div className="client-profitability-choices">
        <fieldset>
          <legend>{t("clientProfits.period")}</legend>
          {profitPeriodsInDays.map((period) => (
            <label key={period}>
              <input type="radio" checked={days === period} onChange={() => setDays(period)} />
              {t("clientProfits.days", { count: period })}
            </label>
          ))}
        </fieldset>
        <label htmlFor={costId}>{t("clientProfits.hedgeCostAssumed")}</label>
        <input
          id={costId}
          type="number"
          min={0}
          max={highestHedgeCostInBasisPoints}
          step={0.5}
          value={hedgeCost}
          onChange={(event) =>
            setHedgeCost(Math.min(highestHedgeCostInBasisPoints, Math.max(0, event.target.valueAsNumber || 0)))
          }
        />
      </div>
      {profits.isPending && <LoadingState label={t("clientProfits.loading")} />}
      {profits.isError && <p role="alert">{t("clientProfits.unavailable")}</p>}
      {profits.isSuccess && tiers.length === 0 && (
        <EmptyState title={t("clientProfits.none")} hint={t("clientProfits.noneHint")} />
      )}
      {tiers.length > 0 && (
        <div className="client-profitability-scroll">
          <table>
            <thead>
              <tr>
                <th scope="col">{t("clientProfits.client")}</th>
                {columns.map((column) => (
                  <th key={column} scope="col">
                    {t(`clientProfits.${column}`)}
                  </th>
                ))}
              </tr>
            </thead>
            {tiers.map(({ tier, total, clients }) => (
              <tbody key={tier ?? ""}>
                <tr className="client-profitability-tier">
                  <th scope="rowgroup">{tier ?? t("clientProfits.withoutTier")}</th>
                  <ProfitCells row={total} />
                </tr>
                {clients.map((client) => (
                  <tr key={client.name}>
                    <th scope="row">{client.name}</th>
                    <ProfitCells row={client} />
                  </tr>
                ))}
              </tbody>
            ))}
          </table>
        </div>
      )}
      <p className="panel-hint">{t("clientProfits.hint", { trades: fewestTradesForASpread })}</p>
    </div>
  );
}

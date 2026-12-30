import type { TraderBoard } from "@pricing/desk-kit/chains/traderBoard";
import type { ChainSelection } from "@pricing/desk-kit/chains/useOptionChainStream";
import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import { chainNameOf } from "@pricing/desk-kit/i18n/optionNames";
import type { QuotedOptionRequest } from "@pricing/desk-kit/quotes/quoteStreams";
import { useId } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { addSimulatorMessages } from "../i18n/simulatorMessages";
import { costOf, type PortfolioRisk, portfolioRiskOf, spotMovesInPercent } from "./portfolioSimulation";
import type { SimulatedOption } from "./simulatedOptions";
import "./PortfolioSimulator.css";

addSimulatorMessages();

type PortfolioSimulatorProps = {
  held: readonly SimulatedOption[];
  simulated: readonly SimulatedOption[];
  boards: ReadonlyMap<string, TraderBoard>;
  now: number;
  onChange: (change: (current: SimulatedOption[]) => SimulatedOption[]) => void;
  onAsk?: ((option: QuotedOptionRequest, chain: ChainSelection) => void) | undefined;
};

export function PortfolioSimulator({
  held,
  simulated,
  boards,
  now,
  onChange,
  onAsk,
}: Readonly<PortfolioSimulatorProps>) {
  const { t } = useTranslation();
  const titleId = useId();
  if (simulated.length === 0) {
    return <p className="panel-hint">{t("simulator.invitation")}</p>;
  }
  return (
    <section className="portfolio-simulator" aria-labelledby={titleId}>
      <h3 id={titleId} className="panel-title">
        {t("simulator.title")}
      </h3>
      <ul className="portfolio-simulator-options" aria-label={t("simulator.options")}>
        {simulated.map((option) => (
          <SimulatedLine
            key={option.optionId}
            option={option}
            cost={costOf(option, boards)}
            onContracts={(netContracts) =>
              onChange((current) =>
                current.map((kept) => (kept.optionId === option.optionId ? { ...kept, netContracts } : kept)),
              )
            }
            onRemove={() => onChange((current) => current.filter((kept) => kept.optionId !== option.optionId))}
            onAsk={onAsk}
          />
        ))}
      </ul>
      <RiskComparison
        before={portfolioRiskOf(held, boards, now)}
        after={portfolioRiskOf([...held, ...simulated], boards, now)}
      />
      <p className="panel-hint">{t("simulator.hint")}</p>
    </section>
  );
}

type SimulatedLineProps = {
  option: SimulatedOption;
  cost: number | null;
  onContracts: (netContracts: number) => void;
  onRemove: () => void;
  onAsk: PortfolioSimulatorProps["onAsk"];
};

function SimulatedLine({ option, cost, onContracts, onRemove, onAsk }: Readonly<SimulatedLineProps>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const sign = Math.sign(option.netContracts);
  const contracts = Math.abs(option.netContracts);
  const right = option.right === "Put" ? "Put" : "Call";
  const name = [
    chainNameOf(option.underlyingSymbol, option.expiryDate, formatters),
    formatters.strike.format(option.strike),
    t(`trades.rights.${right}`),
  ].join(" ");
  const costShown = () => {
    if (cost === null) {
      return t("simulator.waiting");
    }
    return t(cost < 0 ? "simulator.receives" : "simulator.pays", { amount: formatters.price.format(Math.abs(cost)) });
  };
  return (
    <li>
      <span className="portfolio-simulator-name">{name}</span>
      <Button
        type="button"
        size="sm"
        variant="outline"
        aria-label={t("simulator.changeSide", { option: name })}
        onClick={() => onContracts(-option.netContracts)}
      >
        {t(sign > 0 ? "trades.sides.Buy" : "trades.sides.Sell")}
      </Button>
      <Input
        type="number"
        inputMode="decimal"
        min={0}
        step="any"
        className="portfolio-simulator-contracts"
        aria-label={t("simulator.contracts", { option: name })}
        defaultValue={contracts}
        onChange={(event) => {
          const typed = Number(event.target.value);
          if (Number.isFinite(typed) && typed > 0) {
            onContracts(sign * typed);
          }
        }}
      />
      <span className="portfolio-simulator-cost">{costShown()}</span>
      {onAsk && (
        <Button
          type="button"
          size="sm"
          onClick={() =>
            onAsk(
              {
                optionId: option.optionId,
                underlyingSymbol: option.underlyingSymbol,
                expiryDate: option.expiryDate,
                strike: option.strike,
                right,
                asked: { side: sign > 0 ? "Buy" : "Sell", contracts },
              },
              { underlyingSymbol: option.underlyingSymbol, expiryDate: option.expiryDate },
            )
          }
        >
          {t("simulator.ask")}
        </Button>
      )}
      <Button
        type="button"
        size="sm"
        variant="ghost"
        aria-label={t("simulator.remove", { option: name })}
        onClick={onRemove}
      >
        {t("simulator.removeShort")}
      </Button>
    </li>
  );
}

type RiskRow = { name: string; read: (risk: PortfolioRisk) => number; isAmountDue?: boolean };

function RiskComparison({ before, after }: Readonly<{ before: PortfolioRisk | null; after: PortfolioRisk | null }>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const rows: RiskRow[] = [
    { name: t("simulator.worstLoss"), read: (risk) => risk.worstLoss },
    { name: t("simulator.margin"), read: (risk) => risk.marginRequired, isAmountDue: true },
    { name: t("simulator.aDayLater"), read: (risk) => risk.gainADayLater },
    ...spotMovesInPercent.flatMap((move, index) =>
      move === 0
        ? []
        : [
            {
              name: t("simulator.ifThePriceMoves", {
                move: `${move > 0 ? "+" : ""}${formatters.strike.format(move)}`,
              }),
              read: (risk: PortfolioRisk) => risk.gainsBySpotMove[index] ?? 0,
            },
          ],
    ),
  ];
  const shown = (risk: PortfolioRisk | null, row: RiskRow) => {
    if (risk === null) {
      return "—";
    }
    return (row.isAmountDue ? formatters.price : formatters.priceChange).format(row.read(risk));
  };
  const signOf = (risk: PortfolioRisk | null, row: RiskRow) =>
    risk === null || row.isAmountDue ? undefined : Math.sign(Math.round(row.read(risk) * 100));
  return (
    <table className="portfolio-simulator-risk">
      <caption className="sr-only">{t("simulator.comparison")}</caption>
      <thead>
        <tr>
          <th scope="col">{t("simulator.measure")}</th>
          <th scope="col">{t("simulator.today")}</th>
          <th scope="col">{t("simulator.withTheseOptions")}</th>
        </tr>
      </thead>
      <tbody>
        {rows.map((row) => (
          <tr key={row.name}>
            <th scope="row">{row.name}</th>
            <td data-sign={signOf(before, row)}>{shown(before, row)}</td>
            <td data-sign={signOf(after, row)}>{shown(after, row)}</td>
          </tr>
        ))}
      </tbody>
    </table>
  );
}

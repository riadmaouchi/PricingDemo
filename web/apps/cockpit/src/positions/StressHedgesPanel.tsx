import { describeExpiry } from "@pricing/desk-kit/chains/expiryCalendar";
import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import { useDeskQuoteRequests } from "@pricing/desk-kit/quotes/deskQuoteRequests";
import type { StressHedgeMessage, StressHedgesMessage } from "@pricing/desk-kit/wire/deskWire.generated";
import { useMutation } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/ui/button";
import "./StressHedgesPanel.css";

function HedgesTable({ hedges }: Readonly<{ hedges: StressHedgesMessage }>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const signed = (units: number) => `${units > 0 ? "+" : ""}${formatters.amount.format(units)}`;
  const traded = (units: number) => (units === 0 ? "—" : signed(units));
  const optionOf = ({ Option: option, OptionContracts: contracts }: StressHedgeMessage) => {
    if (option === null) {
      return "—";
    }
    const right = t(option.Right === "Call" ? "positions.stress.hedges.call" : "positions.stress.hedges.put");
    const expiry = describeExpiry(option.ExpiryDate, formatters.expiry);
    return `${signed(contracts)} ${right} ${formatters.strike.format(option.Strike)} ${expiry}`;
  };
  const rows = [
    { name: "none" as const, hedge: { ...hedges.DeltaOnly, UnderlyingUnits: 0, WorstLoss: hedges.WorstLoss } },
    { name: "deltaOnly" as const, hedge: hedges.DeltaOnly },
    { name: "underlyingOnly" as const, hedge: hedges.UnderlyingOnly },
    ...hedges.WithAnOption.map((hedge) => ({ name: "withAnOption" as const, hedge })),
  ];
  return (
    <table className="stress-hedges-table">
      <caption>{t("positions.stress.hedges.title", { underlying: hedges.UnderlyingSymbol })}</caption>
      <thead>
        <tr>
          <th scope="col">{t("positions.stress.hedges.hedge")}</th>
          <th scope="col">{t("positions.stress.hedges.option")}</th>
          <th scope="col">{t("positions.stress.hedges.underlying")}</th>
          <th scope="col">{t("positions.stress.hedges.worstLoss")}</th>
          <th scope="col">{t("positions.stress.hedges.cost")}</th>
        </tr>
      </thead>
      <tbody>
        {rows.map(({ name, hedge }) => (
          <tr key={`${name} ${hedge.Option?.OptionId ?? ""}`}>
            <th scope="row">{t(`positions.stress.hedges.${name}`)}</th>
            <td>{optionOf(hedge)}</td>
            <td>{traded(hedge.UnderlyingUnits)}</td>
            <td>{formatters.amount.format(Math.round(hedge.WorstLoss))}</td>
            <td>{formatters.amount.format(Math.round(hedge.Cost))}</td>
          </tr>
        ))}
      </tbody>
    </table>
  );
}

export function StressHedgesPanel({ underlyingSymbol }: Readonly<{ underlyingSymbol: string }>) {
  const { t } = useTranslation();
  const client = useDeskQuoteRequests();
  const proposal = useMutation({ mutationFn: () => client.proposeStressHedges(underlyingSymbol) });
  const isWithoutHedge = proposal.isError || proposal.data === null;
  return (
    <div className="stress-hedges">
      <Button type="button" size="sm" variant="outline" disabled={proposal.isPending} onClick={() => proposal.mutate()}>
        {t("positions.stress.hedges.propose", { underlying: underlyingSymbol })}
      </Button>
      {proposal.isPending && <p className="panel-hint">{t("positions.stress.hedges.waiting")}</p>}
      {isWithoutHedge && <p className="panel-hint">{t("positions.stress.hedges.unavailable")}</p>}
      {proposal.data && (
        <>
          <HedgesTable hedges={proposal.data} />
          <p className="panel-hint">{t("positions.stress.hedges.hint")}</p>
        </>
      )}
    </div>
  );
}

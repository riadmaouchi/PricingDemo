import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import type { DeskHedgeMessage } from "@pricing/desk-kit/wire/deskWire.generated";
import { useTranslation } from "react-i18next";
import { addCockpitViewMessages } from "../i18n/cockpitViewMessages";
import { feesInBasisPointsOf, hedgesWithFeesOf, totalFeesOf } from "./executionFees";
import { HedgeTable } from "./HedgeTable";

addCockpitViewMessages();

const columns = ["hedge", "venue", "units", "price", "fees", "basisPoints"] as const;

type HedgeFeesProps = { hedges: readonly DeskHedgeMessage[] | null };

export function HedgeFees({ hedges }: Readonly<HedgeFeesProps>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const charged = hedgesWithFeesOf(hedges);
  if (charged.length === 0) {
    return null;
  }
  const number = (amount: string) => formatters.greek.format(Number(amount));
  const price = (amount: string) => formatters.price.format(Number(amount));
  const basisPoints = (fees: string, units: string, paid: string) =>
    formatters.greek.format(feesInBasisPointsOf(Number(fees), Number(units), Number(paid)) ?? 0);
  return (
    <HedgeTable
      summary={t("hedgeFees.total", { fees: formatters.price.format(totalFeesOf(charged)), count: charged.length })}
      columns={columns.map((column) => t(`hedgeFees.${column}`))}
    >
      {charged.map((hedge) => (
        <tbody key={hedge.HedgeId}>
          <tr className="hedge-table-hedge">
            <th scope="row">
              {t(hedge.Side === "Buy" ? "hedgeOrders.buy" : "hedgeOrders.sell")} {hedge.UnderlyingSymbol}
            </th>
            <td>{t("hedgeFees.allVenues")}</td>
            <td>{number(hedge.Units)}</td>
            <td>{price(hedge.Price)}</td>
            <td>{price(hedge.Fees)}</td>
            <td>{basisPoints(hedge.Fees, hedge.Units, hedge.Price)}</td>
          </tr>
          {hedge.Shares.map((share) => (
            <tr key={share.Venue}>
              <td />
              <td>{share.Venue}</td>
              <td>{number(share.Units)}</td>
              <td>{price(share.Price)}</td>
              <td>{price(share.Fees)}</td>
              <td>{basisPoints(share.Fees, share.Units, share.Price)}</td>
            </tr>
          ))}
        </tbody>
      ))}
    </HedgeTable>
  );
}

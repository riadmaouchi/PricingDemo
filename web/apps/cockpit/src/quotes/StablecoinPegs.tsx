import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import { useQuery } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { addCockpitViewMessages } from "../i18n/cockpitViewMessages";
import { describeStablecoinPegs, quotedPegsOf, worstPegStatusOf } from "./pegStatus";
import "./StablecoinPegs.css";

addCockpitViewMessages();

const pegRefreshInMilliseconds = 5_000;

type StablecoinPegsProps = { readPegs?: typeof describeStablecoinPegs };

export function StablecoinPegs({ readPegs = describeStablecoinPegs }: Readonly<StablecoinPegsProps>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const { data } = useQuery({
    queryKey: ["stablecoin-pegs"],
    queryFn: readPegs,
    refetchInterval: pegRefreshInMilliseconds,
  });
  const pegs = quotedPegsOf(data ?? []);
  if (pegs.length === 0) {
    return null;
  }
  const worst = worstPegStatusOf(pegs);
  return (
    <details className="stablecoin-pegs" data-status={worst}>
      <summary>
        {t("stablecoinPegs.title")} : {t(`stablecoinPegs.summary${worst}`)}
      </summary>
      <table>
        <thead>
          <tr>
            {(["token", "price", "deviation", "status"] as const).map((column) => (
              <th key={column} scope="col">
                {t(`stablecoinPegs.${column}`)}
              </th>
            ))}
          </tr>
        </thead>
        <tbody>
          {pegs.map((peg) => (
            <tr key={peg.Token}>
              <th scope="row">{peg.Token}</th>
              <td>
                {formatters.greek.format(peg.PriceInReference ?? 0)} {peg.ReferenceCurrency}
              </td>
              <td>{formatters.percentChange.format(peg.Deviation ?? 0)}</td>
              <td>{t(`stablecoinPegs.status${peg.Status}`)}</td>
            </tr>
          ))}
        </tbody>
      </table>
    </details>
  );
}

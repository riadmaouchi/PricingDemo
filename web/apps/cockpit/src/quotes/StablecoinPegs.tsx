import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import { alertArrivals, type BrowserAlerts, notificationAlerts } from "@pricing/desk-kit/quotes/browserAlerts";
import { useQuery } from "@tanstack/react-query";
import { useEffect, useRef } from "react";
import { useTranslation } from "react-i18next";
import { toast } from "sonner";
import { addCockpitViewMessages } from "../i18n/cockpitViewMessages";
import { describeStablecoinPegs, type PegStatus, pegsWorseThan, quotedPegsOf, worstPegStatusOf } from "./pegStatus";
import "./StablecoinPegs.css";

addCockpitViewMessages();

const pegRefreshInMilliseconds = 5_000;

type StablecoinPegsProps = { readPegs?: typeof describeStablecoinPegs; alerts?: BrowserAlerts };

export function StablecoinPegs({
  readPegs = describeStablecoinPegs,
  alerts = notificationAlerts,
}: Readonly<StablecoinPegsProps>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const { data } = useQuery({
    queryKey: ["stablecoin-pegs"],
    queryFn: readPegs,
    refetchInterval: pegRefreshInMilliseconds,
  });
  const known = useRef<Map<string, PegStatus>>(new Map());
  useEffect(() => {
    const pegs = quotedPegsOf(data ?? []);
    const warnings = pegsWorseThan(known.current, pegs).map((peg) => ({
      requestId: `peg-${peg.Token}`,
      text: t(peg.Status === "Lost" ? "stablecoinPegs.lostAlert" : "stablecoinPegs.strainedAlert", {
        token: peg.Token,
        deviation: formatters.percentChange.format(peg.Deviation ?? 0),
        currency: peg.ReferenceCurrency,
      }),
    }));
    for (const peg of pegs) {
      known.current.set(peg.Token, peg.Status);
    }
    for (const warning of warnings) {
      toast.warning(warning.text);
    }
    alertArrivals(warnings, t("stablecoinPegs.title"), document.visibilityState === "hidden", alerts);
  }, [data, t, formatters, alerts]);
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

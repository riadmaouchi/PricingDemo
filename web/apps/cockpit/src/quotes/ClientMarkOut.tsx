import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import { useDeskClock } from "@pricing/desk-kit/shell/deskClock";
import { useQuery } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { markOutPeriodInDays, markOutsOfClient, readClientMarkOuts } from "./clientMarkOuts";
import "./ClientMarkOut.css";

const markOutRefreshInMilliseconds = 60_000;

type ClientMarkOutProps = { clientId: string; read?: typeof readClientMarkOuts };

export function ClientMarkOut({ clientId, read = readClientMarkOuts }: Readonly<ClientMarkOutProps>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const clock = useDeskClock();
  const summary = useQuery({
    queryKey: ["client-mark-outs"],
    queryFn: () => read(clock.now()),
    refetchInterval: markOutRefreshInMilliseconds,
  });
  if (summary.isError) {
    return null;
  }
  const lines = markOutsOfClient(summary.data ?? [], clientId);
  return (
    <section className="client-mark-out" aria-label={t("blotter.markOut.title", { days: markOutPeriodInDays })}>
      <h5 className="client-mark-out-title">{t("blotter.markOut.title", { days: markOutPeriodInDays })}</h5>
      {lines.length === 0 ? (
        <p className="panel-hint">{t("blotter.markOut.none")}</p>
      ) : (
        <dl className="client-mark-out-horizons">
          {lines.map((line) => (
            <div key={line.horizonInMilliseconds} data-sign={Math.sign(line.deskMarkOut)}>
              <dt>{t("blotter.markOut.after", { seconds: line.horizonInMilliseconds / 1000 })}</dt>
              <dd>
                {`${line.deskMarkOut > 0 ? "+" : ""}${formatters.amount.format(Math.round(line.deskMarkOut))}`}
                <span className="client-mark-out-trades">{t("blotter.markOut.trades", { count: line.trades })}</span>
              </dd>
            </div>
          ))}
        </dl>
      )}
    </section>
  );
}

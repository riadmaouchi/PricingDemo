import "./ExecutionQuality.css";
import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import { useTranslation } from "react-i18next";
import type { ExecutionWindow } from "./executionReport";

export function ExecutionQuality({ windows }: Readonly<{ windows: readonly ExecutionWindow[] }>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  if (windows.every((window) => window.trades === 0)) {
    return null;
  }
  return (
    <section className="execution-quality" aria-label={t("client.activity.execution.title")}>
      <h3 className="panel-title">{t("client.activity.execution.title")}</h3>
      <p className="panel-hint">{t("client.activity.execution.hint")}</p>
      <dl className="execution-quality-windows">
        {windows.map((window) => (
          <div key={window.days} className="execution-quality-window">
            <dt>{t("client.activity.execution.window", { count: window.days })}</dt>
            <dd>
              <span>{t("client.activity.execution.trades", { count: window.trades })}</span>
              <span className={window.savedAgainstMid >= 0 ? "execution-quality-saved" : "execution-quality-paid"}>
                {t(window.savedAgainstMid >= 0 ? "client.activity.execution.saved" : "client.activity.execution.paid", {
                  amount: formatters.price.format(Math.abs(window.savedAgainstMid)),
                })}
              </span>
              <span>
                {t("client.activity.execution.atOrBetter", {
                  share: formatters.percent.format(window.atOrBetterThanMid),
                })}
              </span>
            </dd>
          </div>
        ))}
      </dl>
    </section>
  );
}

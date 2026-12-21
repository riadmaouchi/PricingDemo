import "./AtTheMoneyTermStrip.css";
import { useTranslation } from "react-i18next";
import { useDeskFormatters } from "../i18n/deskLanguage";
import { atTheMoneyTermsOf, describeAtTheMoneyTerms, useAtTheMoneyTerms } from "./atTheMoneyTerms";

export function AtTheMoneyTermStrip({
  underlyingSymbol,
  readTerms = describeAtTheMoneyTerms,
}: Readonly<{ underlyingSymbol: string; readTerms?: typeof describeAtTheMoneyTerms }>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const terms = atTheMoneyTermsOf(useAtTheMoneyTerms(underlyingSymbol, readTerms).data ?? []);
  if (terms.length < 2) {
    return null;
  }
  return (
    <ol className="at-the-money-terms" aria-label={t("client.market.terms")}>
      {terms.map((term) => (
        <li key={term.days}>
          <span className="at-the-money-terms-days">{t("client.market.termDays", { count: term.days })}</span>
          <span className="at-the-money-terms-volatility">{formatters.volatility.format(term.volatility)}</span>
        </li>
      ))}
    </ol>
  );
}

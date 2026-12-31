import { useTranslation } from "react-i18next";
import { describeExpiry } from "../chains/expiryCalendar";
import { useDeskFormatters } from "../i18n/deskLanguage";
import type { QuotedOptionRequest } from "./quoteStreams";

type TicketIntentProps = {
  option: QuotedOptionRequest;
  laterExpiryDate: string | null;
};

export function TicketIntent({ option: { closes, asked, rolls }, laterExpiryDate }: Readonly<TicketIntentProps>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  return (
    <>
      {closes && (
        <p className="quote-closing-hint">
          {t(closes.side === "Sell" ? "quotes.closing.sell" : "quotes.closing.buy", {
            contracts: formatters.amount.format(closes.contracts),
          })}
        </p>
      )}
      {asked?.side && (
        <p className="quote-closing-hint">
          {t(asked.side === "Buy" ? "quotes.asked.buy" : "quotes.asked.sell", {
            contracts: formatters.amount.format(asked.contracts),
          })}
        </p>
      )}
      {rolls && (
        <p className="quote-closing-hint">
          {laterExpiryDate === null
            ? t("quotes.rolling.noLaterExpiry")
            : t(rolls.side === "Buy" ? "quotes.rolling.buy" : "quotes.rolling.sell", {
                contracts: formatters.amount.format(rolls.contracts),
                expiry: describeExpiry(laterExpiryDate, formatters.expiry),
              })}
        </p>
      )}
    </>
  );
}

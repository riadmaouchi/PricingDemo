import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import { useTranslation } from "react-i18next";
import { deskDebtOf, type WaitingTrade } from "./tokenLedger";

export function DeskDebtWarning({ waitingTrades }: Readonly<{ waitingTrades: readonly WaitingTrade[] }>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const { trades, tokens } = deskDebtOf(waitingTrades);
  if (trades === 0) {
    return null;
  }
  return (
    <p className="token-ledger-alarm" role="alert">
      {t("tokens.settlements.deskOwes", { count: trades, tokens: formatters.units.format(tokens) })}
    </p>
  );
}

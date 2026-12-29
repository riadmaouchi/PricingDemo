import { useTranslation } from "react-i18next";
import "./LedgerAccountButton.css";

type LedgerAccountButtonProps = { accountId: string; onOpen: (accountId: string) => void };

export function LedgerAccountButton({ accountId, onOpen }: Readonly<LedgerAccountButtonProps>) {
  const { t } = useTranslation();
  return (
    <button type="button" className="ledger-account" title={t("tokens.openAccount")} onClick={() => onOpen(accountId)}>
      {accountId}
    </button>
  );
}

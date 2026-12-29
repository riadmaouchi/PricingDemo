import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import { relativeTimeOf } from "@pricing/desk-kit/i18n/relativeTime";
import { useId } from "react";
import { useTranslation } from "react-i18next";
import { LedgerAccountButton } from "./LedgerAccountButton";
import type { AccountFreeze } from "./tokenLedger";
import "./FrozenAccounts.css";

type FrozenAccountsProps = {
  freezes: readonly AccountFreeze[];
  now: number;
  onOpenAccount: (accountId: string) => void;
};

export function FrozenAccounts({ freezes, now, onOpenAccount }: Readonly<FrozenAccountsProps>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const titleId = useId();
  return (
    <section className="frozen-accounts" aria-labelledby={titleId}>
      <h3 id={titleId}>{t("tokens.freezes.title")}</h3>
      <ul>
        {freezes.map((freeze) => (
          <li key={freeze.accountId}>
            <LedgerAccountButton accountId={freeze.accountId} onOpen={onOpenAccount} />
            <span>{freeze.reason}</span>
            <time dateTime={freeze.frozenAt} title={formatters.appointment.format(Date.parse(freeze.frozenAt))}>
              {t("tokens.freezes.by", {
                person: freeze.frozenBy,
                time: relativeTimeOf(Date.parse(freeze.frozenAt), now, formatters.relativeTime),
              })}
            </time>
          </li>
        ))}
      </ul>
    </section>
  );
}

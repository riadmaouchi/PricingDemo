import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import { useQuery } from "@tanstack/react-query";
import { type FormEvent, useId, useState } from "react";
import { useTranslation } from "react-i18next";
import { LoadingState } from "@/components/kit/LoadingState";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { AccountFreezeForm } from "./AccountFreezeForm";
import { LedgerFigures } from "./LedgerFigures";
import { TokenMovementForm } from "./TokenMovementForm";
import { type AccountReading, accountQueryOf } from "./tokenLedger";
import "./TokenAccountPanel.css";

function AccountFigures({ reading: { account, margin } }: Readonly<{ reading: AccountReading }>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const amount = (value: number | null) =>
    value === null ? t("tokens.account.notMeasured") : formatters.units.format(value);
  return (
    <LedgerFigures
      figures={[
        { label: t("tokens.account.balance"), value: amount(account.balance) },
        { label: t("tokens.account.awaitingIssuance"), value: amount(account.dollarsAwaitingIssuance) },
        { label: t("tokens.account.pledged"), value: amount(account.pledged) },
        { label: t("tokens.account.marginRequired"), value: amount(margin.required) },
        {
          label: t("tokens.account.tokensMissing"),
          value: amount(margin.tokensMissing),
          isWrong: (margin.tokensMissing ?? 0) > 0,
        },
        { label: t("tokens.account.haircut"), value: formatters.percent.format(margin.haircut) },
      ]}
    />
  );
}

type TokenAccountPanelProps = { accountId: string; onOpen: (accountId: string) => void };

export function TokenAccountPanel({ accountId, onOpen }: Readonly<TokenAccountPanelProps>) {
  const { t } = useTranslation();
  const titleId = useId();
  const fieldId = useId();
  const [typed, setTyped] = useState(accountId);
  const reading = useQuery(accountQueryOf(accountId));
  const open = (event: FormEvent) => {
    event.preventDefault();
    onOpen(typed.trim());
  };
  return (
    <section className="token-account" aria-labelledby={titleId}>
      <h3 id={titleId}>{t("tokens.account.title")}</h3>
      <form className="token-account-search" onSubmit={open}>
        <label htmlFor={fieldId}>{t("tokens.account.identifier")}</label>
        <Input
          id={fieldId}
          className="token-account-identifier"
          autoComplete="off"
          maxLength={200}
          value={typed}
          onChange={(event) => setTyped(event.target.value)}
        />
        <Button type="submit" size="sm" variant="outline" disabled={typed.trim() === ""}>
          {t("tokens.account.open")}
        </Button>
      </form>
      {accountId !== "" && (
        <>
          {reading.isPending && <LoadingState label={t("tokens.account.loading")} />}
          {reading.isError && !reading.data && <p role="alert">{t("tokens.account.unavailable")}</p>}
          {reading.data === null && <p className="panel-hint">{t("tokens.account.unknown")}</p>}
          {reading.data && <AccountFigures reading={reading.data} />}
          {reading.data !== undefined && (
            <>
              <AccountFreezeForm accountId={accountId} freeze={reading.data?.account.freeze ?? null} />
              <TokenMovementForm key={accountId} accountId={accountId} />
            </>
          )}
        </>
      )}
    </section>
  );
}

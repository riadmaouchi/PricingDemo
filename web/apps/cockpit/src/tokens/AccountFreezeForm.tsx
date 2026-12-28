import { useMutation, useQueryClient } from "@tanstack/react-query";
import { type FormEvent, useId, useState } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { type AccountFreeze, decideFreeze, movementRefusalOf, tokenLedgerKey } from "./tokenLedger";
import "./AccountFreezeForm.css";

type AccountFreezeFormProps = { accountId: string; freeze: AccountFreeze | null };

export function AccountFreezeForm({ accountId, freeze }: Readonly<AccountFreezeFormProps>) {
  const { t } = useTranslation();
  const queryClient = useQueryClient();
  const reasonId = useId();
  const [typed, setTyped] = useState("");
  const reason = typed.trim();
  const decision = useMutation({
    mutationFn: decideFreeze,
    onSuccess: () => setTyped(""),
    onSettled: () => queryClient.invalidateQueries({ queryKey: tokenLedgerKey }),
  });
  const submit = (event: FormEvent) => {
    event.preventDefault();
    decision.mutate({ decision: freeze ? "account-freeze-lifts" : "account-freezes", account: accountId, reason });
  };
  return (
    <div className="account-freeze">
      {freeze && (
        <p className="account-freeze-notice" role="alert">
          {t("tokens.freezes.frozen", { person: freeze.frozenBy, reason: freeze.reason })}
        </p>
      )}
      {freeze && !freeze.youMayLift ? (
        <p className="panel-hint">{t("tokens.freezes.awaitsAnother")}</p>
      ) : (
        <form className="account-freeze-form" aria-label={t("tokens.freezes.form")} onSubmit={submit}>
          <label htmlFor={reasonId}>{t("tokens.freezes.reason")}</label>
          <Input
            id={reasonId}
            className="account-freeze-reason"
            autoComplete="off"
            maxLength={200}
            value={typed}
            onChange={(event) => setTyped(event.target.value)}
            disabled={decision.isPending}
          />
          <Button type="submit" size="sm" variant="outline" disabled={reason === "" || decision.isPending}>
            {t(freeze ? "tokens.freezes.lift" : "tokens.freezes.freeze")}
          </Button>
        </form>
      )}
      {decision.isError && (
        <p className="account-freeze-refused" role="alert">
          {t(`tokens.movement.refusals.${movementRefusalOf(decision.error)}`)}
        </p>
      )}
    </div>
  );
}

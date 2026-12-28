import { useDeskFormatters, useDeskLanguage } from "@pricing/desk-kit/i18n/deskLanguage";
import { amountToWire } from "@pricing/desk-kit/quotes/quoteStreams";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { type FormEvent, useId, useState } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import {
  type MovementKind,
  type MovementOrder,
  movementKinds,
  movementRefusalOf,
  recordMovement,
  tokenLedgerKey,
  wasAnswered,
} from "./tokenLedger";
import "./TokenMovementForm.css";

type TokenMovementFormProps = { accountId: string; record?: (order: MovementOrder) => Promise<void> };

export function TokenMovementForm({ accountId, record = recordMovement }: Readonly<TokenMovementFormProps>) {
  const { t } = useTranslation();
  const { language } = useDeskLanguage();
  const formatters = useDeskFormatters();
  const queryClient = useQueryClient();
  const fieldId = useId();
  const [kind, setKind] = useState<MovementKind>("deposits");
  const [typed, setTyped] = useState("");
  const [movementId, setMovementId] = useState(() => crypto.randomUUID());
  const amount = amountToWire(typed, language);
  const movement = useMutation({
    mutationFn: record,
    onSuccess: async () => {
      setTyped("");
      setMovementId(crypto.randomUUID());
      await queryClient.invalidateQueries({ queryKey: tokenLedgerKey });
    },
    onError: (error) => {
      if (wasAnswered(error)) {
        setMovementId(crypto.randomUUID());
      }
    },
  });
  const submit = (event: FormEvent) => {
    event.preventDefault();
    if (amount !== null) {
      movement.mutate({ movementId, kind, account: accountId, amount: Number(amount) });
    }
  };
  const refusal = movement.isError && wasAnswered(movement.error) ? movementRefusalOf(movement.error) : "Unanswered";
  return (
    <form className="token-movement" aria-label={t("tokens.movement.title")} onSubmit={submit}>
      <label htmlFor={`${fieldId}-kind`}>{t("tokens.movement.kind")}</label>
      <select
        id={`${fieldId}-kind`}
        value={kind}
        onChange={(event) => setKind(event.target.value as MovementKind)}
        disabled={movement.isPending}
      >
        {movementKinds.map((candidate) => (
          <option key={candidate} value={candidate}>
            {t(`tokens.movement.kinds.${candidate}`)}
          </option>
        ))}
      </select>
      <label htmlFor={`${fieldId}-amount`}>{t("tokens.movement.amount")}</label>
      <Input
        id={`${fieldId}-amount`}
        className="token-movement-amount"
        inputMode="decimal"
        autoComplete="off"
        value={typed}
        onChange={(event) => setTyped(event.target.value)}
        disabled={movement.isPending}
      />
      <Button type="submit" size="sm" disabled={amount === null || movement.isPending}>
        {t("tokens.movement.record")}
      </Button>
      {movement.isError && (
        <p className="token-movement-refused" role="alert">
          {t(`tokens.movement.refusals.${refusal}`)}
        </p>
      )}
      {movement.isSuccess && (
        <p className="token-movement-recorded" role="status">
          {t("tokens.movement.recorded", {
            kind: t(`tokens.movement.kinds.${movement.variables.kind}`),
            amount: formatters.units.format(movement.variables.amount),
          })}
        </p>
      )}
    </form>
  );
}

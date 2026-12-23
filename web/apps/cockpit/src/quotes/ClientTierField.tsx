import { useDeskQuoteRequests } from "@pricing/desk-kit/quotes/deskQuoteRequests";
import type { AutoPricingRulesMessage } from "@pricing/desk-kit/wire/deskWire.generated";
import { useEffect, useId, useState } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/ui/button";

export function tiersKnownTo(rules: AutoPricingRulesMessage): string[] {
  const named = [
    ...rules.Rules.flatMap((rule) => (rule.ClientTier ? [rule.ClientTier] : [])),
    ...rules.ClientTiers.map((line) => line.Tier),
  ];
  return [...new Set(named)].sort((left, right) => left.localeCompare(right));
}

export function ClientTierField({ clientId }: Readonly<{ clientId: string }>) {
  const { t } = useTranslation();
  const desk = useDeskQuoteRequests();
  const inputId = useId();
  const listId = useId();
  const [known, setKnown] = useState<string[]>([]);
  const [typed, setTyped] = useState("");
  const [status, setStatus] = useState<"idle" | "saved" | "refused">("idle");
  useEffect(() => {
    let isCurrent = true;
    desk
      .describeAutoPricingRules()
      .then((rules) => {
        if (isCurrent) {
          setKnown(tiersKnownTo(rules));
          setTyped(rules.ClientTiers.find((line) => line.ClientId === clientId)?.Tier ?? "");
        }
      })
      .catch(() => {});
    return () => {
      isCurrent = false;
    };
  }, [desk, clientId]);
  const save = () => {
    const tier = typed.trim();
    desk
      .setClientTier(clientId, tier === "" ? null : tier)
      .then((refusal) => setStatus(refusal === null ? "saved" : "refused"))
      .catch(() => setStatus("refused"));
  };
  return (
    <form
      className="client-tier-field"
      onSubmit={(event) => {
        event.preventDefault();
        save();
      }}
    >
      <label htmlFor={inputId}>{t("blotter.clientCard.tier")}</label>
      <input
        id={inputId}
        list={listId}
        value={typed}
        maxLength={32}
        placeholder={t("blotter.clientCard.noTier")}
        onChange={(event) => {
          setTyped(event.target.value);
          setStatus("idle");
        }}
      />
      <datalist id={listId}>
        {known.map((tier) => (
          <option key={tier} value={tier} />
        ))}
      </datalist>
      <Button type="submit" size="sm" variant="outline">
        {t("blotter.clientCard.saveTier")}
      </Button>
      {status !== "idle" && (
        <output className="client-tier-status">
          {t(status === "saved" ? "blotter.clientCard.tierSaved" : "blotter.clientCard.tierRefused")}
        </output>
      )}
    </form>
  );
}

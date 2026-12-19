import { useMutation, useQueryClient } from "@tanstack/react-query";
import { useId, useState } from "react";
import { useTranslation } from "react-i18next";
import { toast } from "sonner";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import {
  type ExpiryHoldChange,
  holdExpiryParameters,
  parametersFailureOf,
  pricingParametersQueryKey,
  type UnderlyingPricingParameters,
} from "../chains/pricingParameters";
import { GatewayRequestError } from "../gateway/gatewayRequests";
import { useDeskFormatters } from "../i18n/deskLanguage";
import { type ExpiryHoldDraft, expiryHoldChangeOf, holdsOf, releaseOf } from "./expiryHoldDrafts";
import { allPricingParametersQueryKey } from "./marketReturn";
import "./ExpiryHolds.css";

const emptyDraft: ExpiryHoldDraft = { expiryDate: "", volatility: "", riskFreeRate: "", dividendYield: "" };

export function ExpiryHolds({
  parameters,
  reason,
}: Readonly<{ parameters: UnderlyingPricingParameters; reason: string }>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const queryClient = useQueryClient();
  const [draft, setDraft] = useState(emptyDraft);
  const change = useMutation({
    mutationFn: ({ expiryDate, held }: { expiryDate: string; held: ExpiryHoldChange }) =>
      holdExpiryParameters(parameters.underlyingSymbol, expiryDate, held),
    onSuccess: (_, { expiryDate }) => {
      toast.success(
        t("parametersView.expiryHolds.changed", { underlying: parameters.underlyingSymbol, expiry: expiryDate }),
      );
      setDraft(emptyDraft);
    },
    onError: (error) =>
      toast.error(t(error instanceof GatewayRequestError ? parametersFailureOf(error) : "parameters.failed")),
    onSettled: () => {
      void queryClient.invalidateQueries({ queryKey: allPricingParametersQueryKey });
      void queryClient.invalidateQueries({ queryKey: pricingParametersQueryKey(parameters.underlyingSymbol) });
    },
  });
  const typed = expiryHoldChangeOf(draft, parameters, reason);
  const percent = (value: number | null, format: Intl.NumberFormat) => (value === null ? "—" : format.format(value));
  const formId = useId();
  const field = (name: keyof ExpiryHoldDraft, type = "text") => (
    <label htmlFor={`${formId}-${name}`}>
      {t(`parametersView.expiryHolds.${name}`)}
      <Input
        id={`${formId}-${name}`}
        type={type}
        inputMode={type === "text" ? "decimal" : undefined}
        value={draft[name]}
        onChange={(event) => setDraft((held) => ({ ...held, [name]: event.target.value }))}
      />
    </label>
  );
  return (
    <section
      className="expiry-holds"
      aria-label={t("parametersView.expiryHolds.title", { underlying: parameters.underlyingSymbol })}
    >
      <h3 className="panel-title">
        {t("parametersView.expiryHolds.title", { underlying: parameters.underlyingSymbol })}
      </h3>
      {holdsOf(parameters).length === 0 ? (
        <p className="panel-hint">{t("parametersView.expiryHolds.none")}</p>
      ) : (
        <table className="parameters-table">
          <caption className="sr-only">
            {t("parametersView.expiryHolds.title", { underlying: parameters.underlyingSymbol })}
          </caption>
          <tbody>
            {holdsOf(parameters).map((hold) => (
              <tr key={hold.expiryDate} className="parameters-row parameters-row--held">
                <th scope="row">{formatters.expiry.format(new Date(`${hold.expiryDate}T00:00:00Z`))}</th>
                <td>{percent(hold.volatility, formatters.volatility)}</td>
                <td>{percent(hold.riskFreeRate, formatters.rate)}</td>
                <td>{percent(hold.dividendYield, formatters.rate)}</td>
                <td>
                  <Button
                    variant="outline"
                    size="sm"
                    disabled={change.isPending}
                    onClick={() => change.mutate({ expiryDate: hold.expiryDate, held: releaseOf(parameters, reason) })}
                  >
                    {t("parameters.marks.backToMarket")}
                  </Button>
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
      <form
        className="expiry-holds-form"
        onSubmit={(event) => {
          event.preventDefault();
          if (typeof typed !== "string") {
            change.mutate({ expiryDate: draft.expiryDate, held: typed });
          }
        }}
      >
        {field("expiryDate", "date")}
        {field("volatility")}
        {field("riskFreeRate")}
        {field("dividendYield")}
        <Button type="submit" size="sm" disabled={typeof typed === "string" || change.isPending}>
          {t("parametersView.expiryHolds.hold")}
        </Button>
        {typeof typed === "string" && typed !== "nothingHeld" && typed !== "noExpiry" && (
          <span className="panel-hint" role="status">
            {t(`parametersView.expiryHolds.refusals.${typed}`)}
          </span>
        )}
      </form>
    </section>
  );
}

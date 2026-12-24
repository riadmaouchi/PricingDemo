import { useDeskFormatters, useDeskLanguage } from "@pricing/desk-kit/i18n/deskLanguage";
import { useDeskQuoteRequests } from "@pricing/desk-kit/quotes/deskQuoteRequests";
import type { AutoPricingRulesMessage } from "@pricing/desk-kit/wire/deskWire.generated";
import { useCallback, useEffect, useState } from "react";
import { useTranslation } from "react-i18next";
import { toast } from "sonner";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { type AutoPricingRuleRow, emptyRow, rowOf, ruleMessagesOf } from "./autoPricingRuleRows";
import "./AutoPricingRulesEditor.css";

const columns = [
  ["clientTier", "autoPricingRules.clientTier"],
  ["underlyingSymbol", "autoPricingRules.underlying"],
  ["minimumQuantity", "autoPricingRules.minimumQuantity"],
  ["halfSpreadInTicks", "autoPricingRules.halfSpread"],
  ["skewInTicks", "autoPricingRules.skew"],
  ["minimumEdgeInTicks", "autoPricingRules.minimumEdge"],
  ["minimumAbsoluteDelta", "autoPricingRules.minimumDelta"],
  ["maximumAbsoluteDelta", "autoPricingRules.maximumDelta"],
  ["maximumInventorySkewInTicks", "autoPricingRules.maximumInventorySkew"],
  ["maximumVegaSkewInTicks", "autoPricingRules.maximumVegaSkew"],
  ["eventWideningInTicks", "autoPricingRules.eventWidening"],
] as const;

export function AutoPricingRulesEditor() {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const { language } = useDeskLanguage();
  const client = useDeskQuoteRequests();
  const [described, setDescribed] = useState<AutoPricingRulesMessage | null>(null);
  const [rows, setRows] = useState<AutoPricingRuleRow[]>([]);
  const [nextKey, setNextKey] = useState(0);
  const [failure, setFailure] = useState<string | null>(null);
  const load = useCallback(
    () =>
      client
        .describeAutoPricingRules()
        .then((rules) => {
          setDescribed(rules);
          setRows(rules.Rules.map((rule, index) => rowOf(rule, index, language)));
          setNextKey(rules.Rules.length);
        })
        .catch(() => {}),
    [client, language],
  );
  useEffect(() => {
    void load();
  }, [load]);
  const change = (key: number, field: (typeof columns)[number][0], value: string) =>
    setRows((current) => current.map((row) => (row.key === key ? { ...row, [field]: value } : row)));
  const save = () => {
    const messages = ruleMessagesOf(rows, language);
    if (messages === null) {
      setFailure(t("autoPricingRules.unreadable"));
      return;
    }
    void client
      .setAutoPricingRules(messages)
      .then((refusal) => {
        if (refusal === null) {
          setFailure(null);
          toast.success(t("autoPricingRules.saved"));
          return load();
        }
        setFailure(t("autoPricingRules.refused"));
      })
      .catch(() => setFailure(t("autoPricingRules.refused")));
  };
  if (described === null) {
    return null;
  }
  return (
    <section className="auto-pricing-rules" aria-label={t("autoPricingRules.title")}>
      <h3 className="provider-section-title">{t("autoPricingRules.title")}</h3>
      <p className="panel-hint">
        {described.IsFromConfiguration || described.ChangedAtUnixMilliseconds === null
          ? t("autoPricingRules.fromConfiguration")
          : t("autoPricingRules.changed", {
              by: described.ChangedBy ?? "?",
              time: formatters.time.format(described.ChangedAtUnixMilliseconds),
            })}
      </p>
      {rows.length === 0 && <p className="panel-hint">{t("autoPricingRules.empty")}</p>}
      {rows.length > 0 && (
        <table className="auto-pricing-rules-table">
          <thead>
            <tr>
              {columns.map(([field, label]) => (
                <th key={field} scope="col">
                  {t(label)}
                </th>
              ))}
              <th scope="col">
                <span className="sr-only">{t("autoPricingRules.remove", { index: "" })}</span>
              </th>
            </tr>
          </thead>
          <tbody>
            {rows.map((row, index) => (
              <tr key={row.key}>
                {columns.map(([field, label]) => (
                  <td key={field}>
                    <Input
                      aria-label={`${t(label)} ${index + 1}`}
                      value={row[field]}
                      onChange={(event) => change(row.key, field, event.target.value)}
                    />
                  </td>
                ))}
                <td>
                  <Button
                    type="button"
                    size="sm"
                    variant="ghost"
                    onClick={() => setRows((current) => current.filter((candidate) => candidate.key !== row.key))}
                  >
                    {t("autoPricingRules.remove", { index: index + 1 })}
                  </Button>
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
      {failure && (
        <p className="quote-notice" role="alert">
          {failure}
        </p>
      )}
      <div className="auto-pricing-rules-actions">
        <Button
          type="button"
          size="sm"
          variant="outline"
          onClick={() => {
            setRows((current) => [...current, emptyRow(nextKey)]);
            setNextKey((key) => key + 1);
          }}
        >
          {t("autoPricingRules.add")}
        </Button>
        <Button type="button" size="sm" onClick={save}>
          {t("autoPricingRules.save")}
        </Button>
      </div>
    </section>
  );
}

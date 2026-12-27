import { useId } from "react";
import { useTranslation } from "react-i18next";
import { Input } from "@/components/ui/input";
import "./ComparisonFields.css";

export function ComparisonField({
  label,
  value,
  type = "text",
  onChange,
}: Readonly<{
  label: string;
  value: string;
  type?: "text" | "date" | "datetime-local";
  onChange: (value: string) => void;
}>) {
  const id = useId();
  return (
    <div className="comparison-field">
      <label htmlFor={id}>{label}</label>
      <Input id={id} type={type} value={value} onChange={(event) => onChange(event.target.value)} />
    </div>
  );
}

export function ComparedUnderlying({
  underlyingSymbols,
  value,
  onChange,
}: Readonly<{ underlyingSymbols: readonly string[]; value: string; onChange: (underlyingSymbol: string) => void }>) {
  const { t } = useTranslation();
  const id = useId();
  return (
    <div className="comparison-field">
      <label htmlFor={id}>{t("parametersView.underlying")}</label>
      <select
        id={id}
        className="comparison-underlying"
        value={value}
        onChange={(event) => onChange(event.target.value)}
      >
        {underlyingSymbols.map((symbol) => (
          <option key={symbol}>{symbol}</option>
        ))}
      </select>
    </div>
  );
}

export function SpreadChangeFields({
  spreadChanges,
  onChange,
}: Readonly<{ spreadChanges: readonly string[]; onChange: (spreadChanges: string[]) => void }>) {
  const { t } = useTranslation();
  return spreadChanges.map((typed, position) => {
    const label = t("quotingRulesComparison.change", { index: position + 1 });
    return (
      <ComparisonField
        key={label}
        label={label}
        value={typed}
        onChange={(value) => onChange(spreadChanges.map((held, index) => (index === position ? value : held)))}
      />
    );
  });
}

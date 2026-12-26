import { useId } from "react";
import { useTranslation } from "react-i18next";
import { Input } from "@/components/ui/input";
import "./ComparisonFields.css";

export function ComparisonField({
  label,
  value,
  type = "text",
  onChange,
}: Readonly<{ label: string; value: string; type?: "text" | "datetime-local"; onChange: (value: string) => void }>) {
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

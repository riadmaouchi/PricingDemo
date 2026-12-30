import { useId } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { useDeskLanguage } from "../i18n/deskLanguage";
import { DeltaHedgeChoice } from "./PackageHedge";
import { PresetPicture } from "./PresetPicture";
import type { PayoffLeg } from "./payoff";
import { amountToWire, quantityPresets } from "./quoteStreams";
import type { StrategyKind } from "./strategies";
import "./QuoteRequestForm.css";

export function QuoteRequestForm({
  strategyKindsOffered,
  strategyKind,
  onStrategyKind,
  typedQuantity,
  onTypedQuantity,
  hedgesDelta,
  onHedgesDelta,
  isSending,
  onRequest,
  right,
}: Readonly<{
  right: PayoffLeg["right"];
  strategyKindsOffered: readonly StrategyKind[];
  strategyKind: StrategyKind;
  onStrategyKind: (kind: StrategyKind) => void;
  typedQuantity: string;
  onTypedQuantity: (typed: string) => void;
  hedgesDelta: boolean;
  onHedgesDelta: (hedgesDelta: boolean) => void;
  isSending: boolean;
  onRequest: () => void;
}>) {
  const { t } = useTranslation();
  const { language } = useDeskLanguage();
  const quantityInputId = useId();
  const quantity = amountToWire(typedQuantity, language);
  return (
    <form
      className="quote-ticket-body"
      onSubmit={(event) => {
        event.preventDefault();
        onRequest();
      }}
    >
      {strategyKindsOffered.length > 1 && (
        <fieldset className="quote-strategies" aria-label={t("quotes.strategyPicker")}>
          {strategyKindsOffered.map((kind) => (
            <Button
              key={kind}
              type="button"
              size="sm"
              aria-pressed={strategyKind === kind}
              variant={strategyKind === kind ? "secondary" : "outline"}
              onClick={() => onStrategyKind(kind)}
            >
              <PresetPicture kind={kind} right={right} />
              {t(`quotes.strategy.${kind}`)}
            </Button>
          ))}
        </fieldset>
      )}
      <div className="quote-quantity">
        <label htmlFor={quantityInputId}>{t("quotes.quantity")}</label>
        <Input
          id={quantityInputId}
          inputMode="decimal"
          value={typedQuantity}
          aria-invalid={quantity === null}
          onChange={(event) => onTypedQuantity(event.target.value)}
          className="font-mono"
          autoFocus
        />
      </div>
      <fieldset className="quote-presets" aria-label={t("quotes.presets")}>
        {quantityPresets.map((preset) => (
          <Button
            key={preset}
            type="button"
            size="sm"
            variant={typedQuantity === preset ? "secondary" : "outline"}
            onClick={() => onTypedQuantity(preset)}
          >
            {preset}
          </Button>
        ))}
      </fieldset>
      <DeltaHedgeChoice hedgesDelta={hedgesDelta} onHedgesDelta={onHedgesDelta} />
      {quantity === null && <p className="quote-notice">{t("quotes.invalidQuantity")}</p>}
      <Button type="submit" size="sm" disabled={isSending || quantity === null}>
        {t("quotes.request")}
      </Button>
    </form>
  );
}

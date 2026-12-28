import { useDeskLanguage } from "@pricing/desk-kit/i18n/deskLanguage";
import { useDeskQuoteRequests } from "@pricing/desk-kit/quotes/deskQuoteRequests";
import { amountToWire, rejectionReasonOf } from "@pricing/desk-kit/quotes/quoteStreams";
import { useId, useState } from "react";
import { useTranslation } from "react-i18next";
import { toast } from "sonner";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Popover, PopoverContent, PopoverTrigger } from "@/components/ui/popover";
import { ToggleGroup, ToggleGroupItem } from "@/components/ui/toggle-group";
import { addCockpitViewMessages } from "../i18n/cockpitViewMessages";
import "./LimitRaises.css";

addCockpitViewMessages();

const raisableLimits = ["NetDollarDeltaPerUnderlying", "NetVega", "NetVegaPerExpiry", "StressLoss"] as const;

export function LimitRaiseRequest({ onAsked }: Readonly<{ onAsked: () => void }>) {
  const { t } = useTranslation();
  const { language } = useDeskLanguage();
  const client = useDeskQuoteRequests();
  const amountId = useId();
  const reasonId = useId();
  const [isOpen, setIsOpen] = useState(false);
  const [limit, setLimit] = useState<string>(raisableLimits[0]);
  const [amount, setAmount] = useState("");
  const [reason, setReason] = useState("");
  const raisedTo = amountToWire(amount, language);
  const givenReason = rejectionReasonOf(reason);
  const ask = async (wireAmount: string, askedFor: string) => {
    try {
      const refusal = await client.askLimitRaise(limit, wireAmount, askedFor);
      if (refusal !== null) {
        toast.error(t(`limitRaise.refusals.${refusal}`, { defaultValue: refusal }));
        return;
      }
      toast.success(t("limitRaise.asked"));
      setAmount("");
      setReason("");
      setIsOpen(false);
      onAsked();
    } catch {
      toast.error(t("limitRaise.failed"));
    }
  };
  return (
    <Popover open={isOpen} onOpenChange={setIsOpen}>
      <PopoverTrigger asChild>
        <Button type="button" size="sm" variant="outline">
          {t("limitRaise.ask")}
        </Button>
      </PopoverTrigger>
      <PopoverContent align="end" className="limit-raise-form">
        <p>{t("limitRaise.explanation")}</p>
        <ToggleGroup
          type="single"
          value={limit}
          onValueChange={(chosen) => chosen && setLimit(chosen)}
          aria-label={t("limitRaise.limit")}
        >
          {raisableLimits.map((raisable) => (
            <ToggleGroupItem key={raisable} value={raisable}>
              {t(`limitRaise.limits.${raisable}`)}
            </ToggleGroupItem>
          ))}
        </ToggleGroup>
        <label htmlFor={amountId}>{t("limitRaise.amount")}</label>
        <Input id={amountId} inputMode="decimal" value={amount} onChange={(event) => setAmount(event.target.value)} />
        <label htmlFor={reasonId}>{t("limitRaise.reason")}</label>
        <Input id={reasonId} value={reason} onChange={(event) => setReason(event.target.value)} />
        <Button
          type="button"
          size="sm"
          disabled={raisedTo === null || givenReason === null}
          onClick={() => {
            if (raisedTo !== null && givenReason !== null) {
              void ask(raisedTo, givenReason);
            }
          }}
        >
          {t("limitRaise.send")}
        </Button>
      </PopoverContent>
    </Popover>
  );
}

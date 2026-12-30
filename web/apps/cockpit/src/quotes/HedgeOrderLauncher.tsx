import { useDeskFormatters, useDeskLanguage } from "@pricing/desk-kit/i18n/deskLanguage";
import { useDeskQuoteRequests } from "@pricing/desk-kit/quotes/deskQuoteRequests";
import { amountToWire } from "@pricing/desk-kit/quotes/quoteStreams";
import { useQueryClient } from "@tanstack/react-query";
import { useId, useState } from "react";
import { useTranslation } from "react-i18next";
import { toast } from "sonner";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Popover, PopoverContent, PopoverTrigger } from "@/components/ui/popover";
import { ToggleGroup, ToggleGroupItem } from "@/components/ui/toggle-group";
import { addCockpitViewMessages } from "../i18n/cockpitViewMessages";
import { hedgeOrdersQueryKey } from "./HedgeOrders";
import { hedgeDurationOf, participationRateOf, usualHedgeDurationInMinutes } from "./hedgeOrderProgress";
import "./HedgeOrderLauncher.css";

addCockpitViewMessages();

type HedgeStrategy = "Twap" | "Vwap" | "Pov" | "Resting";

export type HedgeOrderLauncherProps = {
  underlyingSymbol: string;
  side: "Buy" | "Sell";
  units: string;
};

export function HedgeOrderLauncher({ underlyingSymbol, side, units }: Readonly<HedgeOrderLauncherProps>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const { language } = useDeskLanguage();
  const client = useDeskQuoteRequests();
  const queryClient = useQueryClient();
  const durationId = useId();
  const limitId = useId();
  const participationId = useId();
  const shownId = useId();
  const [isOpen, setIsOpen] = useState(false);
  const [strategy, setStrategy] = useState<HedgeStrategy>("Twap");
  const [duration, setDuration] = useState(String(usualHedgeDurationInMinutes));
  const [limit, setLimit] = useState("");
  const [shown, setShown] = useState("");
  const [participation, setParticipation] = useState("10");
  const [isSending, setIsSending] = useState(false);
  const start = async () => {
    const minutes = hedgeDurationOf(duration);
    const limitPrice = limit.trim() === "" ? null : amountToWire(limit, language);
    if (minutes === null || (limit.trim() !== "" && limitPrice === null)) {
      toast.error(t("riskStrip.hedgeOrderInvalid"));
      return;
    }
    const participationRate = strategy === "Pov" ? participationRateOf(participation, language) : null;
    if (strategy === "Pov" && participationRate === null) {
      toast.error(t("riskStrip.hedgeParticipationInvalid"));
      return;
    }
    const shownSize = strategy === "Resting" && shown.trim() !== "" ? amountToWire(shown, language) : null;
    if (strategy === "Resting" && (limitPrice === null || (shown.trim() !== "" && shownSize === null))) {
      toast.error(t("riskStrip.hedgeRestingInvalid"));
      return;
    }
    setIsSending(true);
    try {
      const order = await client.startHedgeOrder({
        UnderlyingSymbol: underlyingSymbol,
        Side: side,
        Units: units,
        Strategy: strategy,
        DurationInMinutes: minutes,
        LimitPrice: limitPrice,
        ParticipationRate: participationRate,
        ShownSize: shownSize,
      });
      if (order.Refusal === null) {
        toast.success(
          t("riskStrip.hedgeOrderStarted", {
            strategy: strategy === "Resting" ? t("riskStrip.restHedge") : strategy.toUpperCase(),
            units: formatters.greek.format(Number(units)),
            underlying: underlyingSymbol,
            minutes,
          }),
        );
        setIsOpen(false);
      } else {
        toast.error(
          t("riskStrip.hedgeOrderRefused", {
            reason: t(`riskStrip.hedgeOrderRefusals.${order.Refusal}`, { defaultValue: order.Refusal }),
          }),
        );
      }
      await queryClient.invalidateQueries({ queryKey: hedgeOrdersQueryKey });
    } catch {
      toast.error(t("riskStrip.hedgeOrderRefused", { reason: t("riskStrip.hedgeRefused") }));
    } finally {
      setIsSending(false);
    }
  };
  return (
    <Popover open={isOpen} onOpenChange={setIsOpen}>
      <PopoverTrigger asChild>
        <Button type="button" size="sm" variant="outline">
          {t("riskStrip.workHedge")}
        </Button>
      </PopoverTrigger>
      <PopoverContent align="end" className="hedge-order-launcher">
        <ToggleGroup
          type="single"
          value={strategy}
          onValueChange={(value) => {
            if (value) {
              setStrategy(value as HedgeStrategy);
            }
          }}
          aria-label={t("riskStrip.hedgeStrategy")}
        >
          <ToggleGroupItem value="Twap">TWAP</ToggleGroupItem>
          <ToggleGroupItem value="Vwap">VWAP</ToggleGroupItem>
          <ToggleGroupItem value="Pov">POV</ToggleGroupItem>
          <ToggleGroupItem value="Resting">{t("riskStrip.restHedge")}</ToggleGroupItem>
        </ToggleGroup>
        {strategy === "Pov" && (
          <>
            <label htmlFor={participationId}>{t("riskStrip.hedgeParticipation")}</label>
            <Input
              id={participationId}
              inputMode="decimal"
              value={participation}
              onChange={(event) => setParticipation(event.target.value)}
            />
          </>
        )}
        <label htmlFor={durationId}>{t("riskStrip.hedgeDuration")}</label>
        <Input
          id={durationId}
          inputMode="numeric"
          value={duration}
          onChange={(event) => setDuration(event.target.value)}
        />
        <label htmlFor={limitId}>
          {t(strategy === "Resting" ? "riskStrip.hedgeRestingLimit" : "riskStrip.hedgeLimit")}
        </label>
        <Input id={limitId} inputMode="decimal" value={limit} onChange={(event) => setLimit(event.target.value)} />
        {strategy === "Resting" && (
          <>
            <label htmlFor={shownId}>{t("riskStrip.hedgeShown")}</label>
            <Input id={shownId} inputMode="decimal" value={shown} onChange={(event) => setShown(event.target.value)} />
          </>
        )}
        <Button type="button" size="sm" disabled={isSending} onClick={() => void start()}>
          {t("riskStrip.startHedgeOrder")}
        </Button>
      </PopoverContent>
    </Popover>
  );
}

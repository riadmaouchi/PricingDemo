import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import { useDeskQuoteRequests } from "@pricing/desk-kit/quotes/deskQuoteRequests";
import { useState } from "react";
import { useTranslation } from "react-i18next";
import { toast } from "sonner";
import { type DeltaHedge, hedgeUnitsOf } from "./deltaHedge";

export function useSendHedge(underlyingSymbol: string, onHedged: () => void) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const client = useDeskQuoteRequests();
  const [isSending, setIsSending] = useState(false);
  const send = async (hedge: DeltaHedge) => {
    setIsSending(true);
    try {
      const outcome = await client.hedge(underlyingSymbol, hedge.side, hedgeUnitsOf(hedge.units));
      if (outcome.Hedge) {
        toast.success(
          t(outcome.Hedge.Side === "Sell" ? "riskStrip.hedgedSell" : "riskStrip.hedgedBuy", {
            underlying: outcome.Hedge.UnderlyingSymbol,
            units: formatters.greek.format(Number(outcome.Hedge.Units)),
            price: formatters.price.format(Number(outcome.Hedge.Price)),
            venue: outcome.Hedge.Venue,
          }),
          outcome.Hedge.Shares.length === 0
            ? undefined
            : {
                description: t("hedgeFees.paid", { fees: formatters.price.format(Number(outcome.Hedge.Fees)) }),
              },
        );
        onHedged();
      } else if (outcome.Refusal === "AwaitingVenue") {
        toast.warning(t("riskStrip.hedgeAwaited"));
      } else {
        toast.error(t("riskStrip.hedgeRefused"));
      }
    } catch {
      toast.error(t("riskStrip.hedgeRefused"));
    } finally {
      setIsSending(false);
    }
  };
  return { isSending, send };
}

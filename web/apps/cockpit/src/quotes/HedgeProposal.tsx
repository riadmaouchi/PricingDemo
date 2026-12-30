import { compositeSpotOf } from "@pricing/desk-kit/desk/spotIndex";
import { describeVenues, useVenueHealth } from "@pricing/desk-kit/desk/venueHealth";
import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import { useDeskQuoteRequests } from "@pricing/desk-kit/quotes/deskQuoteRequests";
import { useEffect, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import { toast } from "sonner";
import { Button } from "@/components/ui/button";
import { addCockpitViewMessages } from "../i18n/cockpitViewMessages";
import { deltaHedgeOf, hedgeUnitsOf } from "./deltaHedge";
import { HedgeOrderLauncher } from "./HedgeOrderLauncher";
import "./HedgeProposal.css";

addCockpitViewMessages();

type HedgeProposalProps = {
  underlyingSymbol: string;
  dollarDelta: number;
  readVenueHealth?: typeof describeVenues;
  onHedged: () => void;
  focusCalls?: number;
};

export function HedgeProposal({
  underlyingSymbol,
  dollarDelta,
  readVenueHealth = describeVenues,
  onHedged,
  focusCalls = 0,
}: Readonly<HedgeProposalProps>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const client = useDeskQuoteRequests();
  const [isSending, setIsSending] = useState(false);
  const health = useVenueHealth(underlyingSymbol, readVenueHealth);
  const hedge = deltaHedgeOf(dollarDelta, compositeSpotOf(health.data ?? [])?.price ?? null);
  const sendButton = useRef<HTMLButtonElement>(null);
  const isProposed = hedge !== null;
  useEffect(() => {
    if (focusCalls > 0 && isProposed) {
      sendButton.current?.focus();
    }
  }, [focusCalls, isProposed]);
  if (hedge === null) {
    return null;
  }
  const send = async () => {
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
  return (
    <output className="risk-strip-hedge" data-side={hedge.side}>
      {t(hedge.side === "Sell" ? "riskStrip.hedgeSell" : "riskStrip.hedgeBuy", {
        underlying: underlyingSymbol,
        units: formatters.greek.format(hedge.units),
        dollars: formatters.amount.format(Math.round(hedge.dollars)),
      })}{" "}
      <Button
        ref={sendButton}
        type="button"
        size="sm"
        variant="outline"
        disabled={isSending}
        onClick={() => void send()}
      >
        {t("riskStrip.sendHedge")}
      </Button>{" "}
      <HedgeOrderLauncher underlyingSymbol={underlyingSymbol} side={hedge.side} units={hedgeUnitsOf(hedge.units)} />
    </output>
  );
}

import { compositeSpotOf } from "@pricing/desk-kit/desk/spotIndex";
import { describeVenues, useVenueHealth } from "@pricing/desk-kit/desk/venueHealth";
import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import { useEffect, useRef } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/ui/button";
import { addCockpitViewMessages } from "../i18n/cockpitViewMessages";
import { deltaHedgeOf, hedgeUnitsOf } from "./deltaHedge";
import { HedgeOrderLauncher } from "./HedgeOrderLauncher";
import { useSendHedge } from "./useSendHedge";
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
  const { isSending, send } = useSendHedge(underlyingSymbol, onHedged);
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
        onClick={() => void send(hedge)}
      >
        {t("riskStrip.sendHedge")}
      </Button>{" "}
      <HedgeOrderLauncher underlyingSymbol={underlyingSymbol} side={hedge.side} units={hedgeUnitsOf(hedge.units)} />
    </output>
  );
}

import { useState } from "react";
import { useTranslation } from "react-i18next";
import { ToggleGroup, ToggleGroupItem } from "@/components/ui/toggle-group";
import { unitsOf } from "../chains/contractUnits";
import type { TraderBoard } from "../chains/traderBoard";
import { useNow } from "../shell/useNow";
import { indicativePremiumOf, takenFrom } from "./indicativePremium";
import { PayoffPreview } from "./PayoffPreview";
import type { PayoffLeg } from "./payoff";
import { payoffMarketOf } from "./payoffAhead";
import { amountOf, type ClientSide, clientPriceOf, type QuoteStreamMessage } from "./quoteStreams";
import { StrategySensitivities } from "./StrategySensitivities";
import "./TicketPayoff.css";

type TicketPayoffProps = {
  legs: readonly PayoffLeg[];
  underlyingSymbol: string;
  quantity: number;
  firstSide: ClientSide;
  stream: QuoteStreamMessage | null;
  board: TraderBoard | null;
};

const signOf = (side: ClientSide) => (side === "Buy" ? 1 : -1);

function firmPriceOf(stream: QuoteStreamMessage | null, side: ClientSide): number | null {
  const price = stream?.TradePrice ?? (stream ? clientPriceOf(stream, side) : null);
  return price === null ? null : amountOf(price);
}

export function TicketPayoff({
  legs,
  underlyingSymbol,
  quantity,
  firstSide,
  stream,
  board,
}: Readonly<TicketPayoffProps>) {
  const { t } = useTranslation();
  const now = useNow(60_000);
  const [chosenSide, setChosenSide] = useState(firstSide);
  const tradedSide = stream?.TradeSide ?? null;
  const side = tradedSide ?? chosenSide;
  const takenLegs = takenFrom(side, legs);
  const firmPrice = firmPriceOf(stream, side);
  const estimate = firmPrice === null && board ? indicativePremiumOf(takenLegs, board) : null;
  return (
    <>
      {tradedSide === null && (
        <ToggleGroup
          type="single"
          className="ticket-payoff-sides"
          value={side}
          onValueChange={(chosen) => {
            if (chosen) {
              setChosenSide(chosen as ClientSide);
            }
          }}
          aria-label={t("quotes.payoff.sides")}
        >
          <ToggleGroupItem value="Buy">{t("quotes.payoff.ifIBuy")}</ToggleGroupItem>
          <ToggleGroupItem value="Sell">{t("quotes.payoff.ifISell")}</ToggleGroupItem>
        </ToggleGroup>
      )}
      <PayoffPreview
        legs={takenLegs}
        side={side}
        premiumPerPackage={firmPrice === null ? estimate : signOf(side) * firmPrice}
        isEstimated={firmPrice === null}
        units={unitsOf(underlyingSymbol, quantity)}
        market={board && payoffMarketOf(board, now)}
      />
      {side === "Sell" && <p className="ticket-payoff-hint">{t("quotes.payoff.withoutWhatYouHold")}</p>}
      {board && <StrategySensitivities legs={takenLegs} board={board} quantity={quantity} />}
    </>
  );
}

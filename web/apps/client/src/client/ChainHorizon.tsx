import type { TraderBoard } from "@pricing/desk-kit/chains/traderBoard";
import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import { indicativePremiumOf, takenFrom } from "@pricing/desk-kit/quotes/indicativePremium";
import type { PayoffLeg } from "@pricing/desk-kit/quotes/payoff";
import { payoffMarketOf } from "@pricing/desk-kit/quotes/payoffAhead";
import type { QuotedOptionRequest } from "@pricing/desk-kit/quotes/quoteStreams";
import { useQuoteTickets } from "@pricing/desk-kit/quotes/quoteTickets";
import { type DrawnGain, HorizonChart } from "./HorizonChart";
import { priceScaleOf } from "./horizon";
import { describeSpotHistory, useSpotHistory } from "./spotHistory";
import "./ClientTradePage.css";

type ChainHorizonProps = { board: TraderBoard; now: number; readSpotHistory?: typeof describeSpotHistory };

export function ChainHorizon({ board, now, readSpotHistory = describeSpotHistory }: Readonly<ChainHorizonProps>) {
  const formatters = useDeskFormatters();
  const { ticket } = useQuoteTickets();
  const history = useSpotHistory(board.UnderlyingSymbol, readSpotHistory).data?.Prices ?? [];
  const market = payoffMarketOf(board, now);
  return (
    <div className="chain-horizon">
      {market && (
        <HorizonChart
          market={market}
          history={history}
          scale={priceScaleOf(market, history)}
          gain={ticket ? gainOfTheTicket(ticket.option, board) : undefined}
          expiry={formatters.expiry.format(new Date(`${board.ExpiryDate}T00:00:00Z`))}
        />
      )}
    </div>
  );
}

function gainOfTheTicket(option: QuotedOptionRequest, board: TraderBoard): DrawnGain | undefined {
  if (option.underlyingSymbol !== board.UnderlyingSymbol || option.expiryDate !== board.ExpiryDate) {
    return undefined;
  }
  const bought: readonly PayoffLeg[] = option.strategy?.legs ?? [
    { strike: option.strike, right: option.right, ratio: 1, direction: "Buy" },
  ];
  const legs = takenFrom(option.side ?? "Buy", bought);
  const premium = indicativePremiumOf(legs, board);
  return premium === null ? undefined : { legs, premium };
}

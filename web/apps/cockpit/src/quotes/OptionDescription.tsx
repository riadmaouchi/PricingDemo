import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import { chainNameOf, optionNameOf } from "@pricing/desk-kit/i18n/optionNames";
import { amountOf, isStrategy, type QuoteStreamMessage } from "@pricing/desk-kit/quotes/quoteStreams";
import { describeLegs } from "@pricing/desk-kit/quotes/strategies";

export function OptionDescription({ stream }: { stream: QuoteStreamMessage }) {
  const formatters = useDeskFormatters();
  return isStrategy(stream) ? (
    <>
      {chainNameOf(stream.UnderlyingSymbol, stream.ExpiryDate, formatters)} {stream.StrategyName}{" "}
      <span className="blotter-legs">
        {describeLegs(
          stream.Legs.map((leg) => ({
            strike: leg.Strike,
            right: leg.Right,
            ratio: leg.Ratio,
            direction: leg.Direction,
            expiryDate: leg.ExpiryDate,
          })),
          (strike) => formatters.strike.format(strike),
        )}
      </span>
    </>
  ) : (
    optionNameOf(
      {
        underlyingSymbol: stream.UnderlyingSymbol,
        expiryDate: stream.ExpiryDate,
        strike: amountOf(stream.Strike),
        right: stream.Right,
      },
      formatters,
    )
  );
}

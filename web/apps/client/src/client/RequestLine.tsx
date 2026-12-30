import type { ChainSelection } from "@pricing/desk-kit/chains/useOptionChainStream";
import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import { chainNameOf } from "@pricing/desk-kit/i18n/optionNames";
import { relativeTimeOf } from "@pricing/desk-kit/i18n/relativeTime";
import { rejectionReasonShown } from "@pricing/desk-kit/quotes/quoteStreams";
import { useQuoteTickets } from "@pricing/desk-kit/quotes/quoteTickets";
import { ChevronRightIcon } from "lucide-react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/ui/button";
import { askAgainOf, storyEndOf } from "./activityStory";
import type { OwnRequest } from "./OwnTrades";
import { TradeConfirmationButton } from "./TradeConfirmationButton";
import "./RequestLine.css";

type RequestLineProps = {
  request: OwnRequest;
  now: number;
  onShowChain?: ((chain: ChainSelection) => void) | undefined;
};

export function RequestLine({ request, now, onShowChain }: Readonly<RequestLineProps>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const { open } = useQuoteTickets();
  const end = storyEndOf(request);
  const again = askAgainOf(request, now);
  const legNameOf = (leg: OwnRequest["legs"][number]) =>
    [
      chainNameOf(leg.underlyingSymbol, leg.expiryDate, formatters),
      formatters.strike.format(leg.strike),
      t(leg.right === "Put" ? "trades.rights.Put" : "trades.rights.Call"),
    ].join(" ");
  const legOf = (leg: OwnRequest["legs"][number]) =>
    `${leg.direction === "Sell" ? "−" : "+"}${leg.ratio} ${legNameOf(leg)}`;
  const [onlyLeg, ...otherLegs] = request.legs;
  const subject =
    onlyLeg?.ratio === 1 && otherLegs.length === 0
      ? legNameOf(onlyLeg)
      : `${request.strategyName} ${request.legs.map(legOf).join(" · ")}`;
  const endShown = () => {
    if (end === "traded") {
      return t("client.activity.story.traded", {
        side: t(request.tradeSide === "Sell" ? "trades.sides.Sell" : "trades.sides.Buy"),
        price: request.tradePrice === null ? "—" : formatters.price.format(request.tradePrice),
      });
    }
    if (end === "declined") {
      return t("client.activity.story.declined", {
        reason: rejectionReasonShown(request.rejectionReason, t) || t("client.activity.story.noReason"),
      });
    }
    return t(`client.activity.story.${end}`);
  };
  const instantOf = (at: string) => `${formatters.expiry.format(new Date(at))} ${formatters.time.format(new Date(at))}`;
  return (
    <li className="request-line">
      <details>
        <summary>
          <span className="request-line-subject">
            <ChevronRightIcon aria-hidden="true" size={14} />
            {subject} × {formatters.amount.format(request.quantity)}
          </span>
          <span className="request-line-end" data-end={end}>
            {endShown()}
          </span>
          <time dateTime={request.settledAt} title={instantOf(request.settledAt)}>
            {relativeTimeOf(Date.parse(request.settledAt), now, formatters.relativeTime)}
          </time>
        </summary>
        <div className="request-line-detail">
          <dl>
            <div>
              <dt>{t("client.activity.detail.asked")}</dt>
              <dd>
                <time dateTime={request.requestedAt}>{instantOf(request.requestedAt)}</time>
              </dd>
            </div>
            <div>
              <dt>{t("client.activity.detail.ended")}</dt>
              <dd>{instantOf(request.settledAt)}</dd>
            </div>
            {request.tradePrice !== null && (
              <div>
                <dt>{t("client.activity.detail.amount")}</dt>
                <dd>{formatters.price.format(Math.abs(request.tradePrice * request.quantity))}</dd>
              </div>
            )}
          </dl>
          <TradeConfirmationButton request={request} />
          {again !== null && onShowChain && (
            <Button
              type="button"
              size="sm"
              variant="outline"
              onClick={() => {
                open(again);
                onShowChain({ underlyingSymbol: again.underlyingSymbol, expiryDate: again.expiryDate });
              }}
            >
              {t("client.activity.askAgain")}
            </Button>
          )}
        </div>
      </details>
    </li>
  );
}

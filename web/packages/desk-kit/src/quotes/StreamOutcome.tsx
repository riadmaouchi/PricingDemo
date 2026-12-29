import { useTranslation } from "react-i18next";
import { unitsOf } from "../chains/contractUnits";
import { useDeskFormatters } from "../i18n/deskLanguage";
import { LiveQuote } from "./LiveQuote";
import { priceImprovementOf, type SeenPrice } from "./priceImprovement";
import {
  amountOf,
  type ClientSide,
  isOpen,
  type QuoteStreamMessage,
  rejectionReasonShown,
  tradeAgainstScreenMidOf,
  tradedAtOf,
} from "./quoteStreams";

export function StreamOutcome({
  stream,
  seen,
  now,
  isSending,
  onHit,
  onCancel,
}: Readonly<{
  stream: QuoteStreamMessage;
  seen: SeenPrice | null;
  now: number;
  isSending: boolean;
  onHit: (side: ClientSide) => void;
  onCancel: () => void;
}>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  if (stream.Status === "Rejected") {
    return (
      <output className="quote-rejected block">
        {t("quotes.rejectedBecause", { reason: rejectionReasonShown(stream.RejectionReason, t) })}
      </output>
    );
  }
  if (stream.Status === "Accepted" && stream.TradeSide && stream.TradePrice) {
    const tradedAt = tradedAtOf(stream);
    const improvement = priceImprovementOf(seen, stream.RequestId, stream.TradeSide, amountOf(stream.TradePrice));
    const againstMid = tradeAgainstScreenMidOf(stream);
    return (
      <output className="quote-traded quote-receipt block">
        <strong className="quote-receipt-title">✓ {t("quotes.receipt.title")}</strong>
        <span>
          {t("quotes.traded", {
            side: t(`quotes.side.${stream.TradeSide}`),
            quantity: formatters.amount.format(amountOf(stream.Quantity)),
            price: formatters.price.format(amountOf(stream.TradePrice)),
          })}
        </span>
        <dl className="quote-receipt-details">
          {againstMid !== null && (
            <>
              <dt>{t("quotes.receipt.againstScreenMid")}</dt>
              <dd>
                {againstMid === 0
                  ? t("quotes.receipt.atScreenMid")
                  : t(againstMid > 0 ? "quotes.receipt.aboveScreenMid" : "quotes.receipt.belowScreenMid", {
                      amount: formatters.price.format(Math.abs(againstMid)),
                    })}
              </dd>
            </>
          )}
          <dt>{t("quotes.receipt.premium")}</dt>
          <dd>
            {formatters.price.format(
              amountOf(stream.TradePrice) * unitsOf(stream.UnderlyingSymbol, amountOf(stream.Quantity)),
            )}
          </dd>
          {tradedAt !== null && (
            <>
              <dt>{t("quotes.receipt.executedAt")}</dt>
              <dd>{formatters.time.format(tradedAt)}</dd>
            </>
          )}
          {improvement !== null && (
            <>
              <dt>{t("quotes.receipt.againstSeen")}</dt>
              <dd data-improvement={Math.sign(improvement)}>
                {improvement === 0
                  ? t("quotes.receipt.atSeenPrice")
                  : t(improvement > 0 ? "quotes.receipt.improvedBy" : "quotes.receipt.worseBy", {
                      amount: formatters.price.format(Math.abs(improvement)),
                    })}
              </dd>
            </>
          )}
          <dt>{t("quotes.receipt.reference")}</dt>
          <dd className="font-mono">{stream.RequestId.slice(0, 8)}</dd>
        </dl>
        <span className="quote-context">{t("quotes.receipt.activity")}</span>
      </output>
    );
  }
  return isOpen(stream) ? (
    <LiveQuote stream={stream} now={now} isSending={isSending} onHit={onHit} onCancel={onCancel} />
  ) : null;
}

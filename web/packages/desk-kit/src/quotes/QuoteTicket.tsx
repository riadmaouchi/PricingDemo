import type { TFunction } from "i18next";
import { useEffect, useState } from "react";
import { useTranslation } from "react-i18next";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Card, CardContent, CardHeader, CardTitle } from "@/components/ui/card";
import { describeExpiry } from "../chains/expiryCalendar";
import type { TraderBoard } from "../chains/traderBoard";
import { useDeskFormatters, useDeskLanguage } from "../i18n/deskLanguage";
import { addQuoteMessages } from "../i18n/quoteMessages";
import { type BrowserAlerts, notificationAlerts, useBrowserAlertPermission } from "./browserAlerts";
import { useClientQuoteRequests } from "./clientQuoteRequests";
import { useLaterExpiryOption } from "./laterExpiryOption";
import { DeltaHedgeLine } from "./PackageHedge";
import type { SeenPrice } from "./priceImprovement";
import { QuoteRequestForm } from "./QuoteRequestForm";
import {
  amountOf,
  amountToWire,
  type ClientSide,
  clientPriceOf,
  deskRefusalOf,
  isOpen,
  type QuotedOptionRequest,
  type QuoteStreamMessage,
} from "./quoteStreams";
import { useQuoteTickets } from "./quoteTickets";
import { RequestSteps } from "./RequestSteps";
import { StreamOutcome } from "./StreamOutcome";
import { availableStrategyKinds, describeLegs, type StrategyKind, strategyLegsOf, strategyNames } from "./strategies";
import { TicketPayoff } from "./TicketPayoff";
import { ticketKeyOf } from "./ticketIdentity";
import { kindOfName, payoffLegsOf, shownLegsOf } from "./ticketLegs";
import { useStreamNotices } from "./useStreamNotices";
import { reasonOf, useTicker } from "./useTicker";
import "./QuotePartialOffer.css";

addQuoteMessages();

type QuoteTicketProps = {
  option: QuotedOptionRequest;
  requestId: string | null;
  board?: TraderBoard | null;
  alerts: BrowserAlerts;
};

const countdownRefreshInMilliseconds = 100;

function boardOfTheChain(board: TraderBoard | null | undefined, option: QuotedOptionRequest): TraderBoard | null {
  return board?.UnderlyingSymbol === option.underlyingSymbol && board.ExpiryDate === option.expiryDate ? board : null;
}

function QuoteTicketForOption({ option, requestId, board, alerts }: Readonly<QuoteTicketProps>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const client = useClientQuoteRequests();
  const [typedQuantity, setTypedQuantity] = useState(
    String(option.closes?.contracts ?? option.rolls?.contracts ?? option.asked?.contracts ?? 1),
  );
  const [strategyKind, setStrategyKind] = useState<StrategyKind>(
    option.rolls ? "Calendar" : (option.strategy?.kind ?? "Option"),
  );
  const laterExpiryOption = useLaterExpiryOption(option);
  const strategyKindsOffered = availableStrategyKinds(option, laterExpiryOption);
  const legs =
    option.strategy?.kind === strategyKind
      ? option.strategy.legs
      : strategyLegsOf(strategyKind, option, laterExpiryOption);
  const { attach, recordOpenStream, startOver } = useQuoteTickets();
  const [stream, setStream] = useState<QuoteStreamMessage | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const [offeredPart, setOfferedPart] = useState<{ requestId: string; side: ClientSide; quantity: string } | null>(
    null,
  );
  const [isSending, setIsSending] = useState(false);
  const [hedgesDelta, setHedgesDelta] = useState(false);
  const [seen, setSeen] = useState<SeenPrice | null>(null);
  const { language } = useDeskLanguage();
  const now = useTicker(stream !== null && isOpen(stream), countdownRefreshInMilliseconds);
  const quantity = amountToWire(typedQuantity, language);
  useStreamNotices(stream, alerts);
  const browserAlerts = useBrowserAlertPermission(alerts);
  const rightLabel = option.right === "Call" ? t("inspector.call") : t("inspector.put");

  useEffect(() => {
    if (requestId === null) {
      setStream(null);
      return;
    }
    return client.watchStream(requestId, setStream, () => {});
  }, [client, requestId]);

  useEffect(() => {
    recordOpenStream(stream !== null && isOpen(stream));
  }, [recordOpenStream, stream]);

  const request = async () => {
    if (quantity === null) {
      return;
    }
    setIsSending(true);
    setNotice(null);
    try {
      const opened =
        strategyKind === "Option" || legs === null
          ? await client.requestStream(option, quantity, hedgesDelta)
          : await client.requestStrategy(strategyNames[strategyKind], option, legs, quantity, hedgesDelta);
      setStream(opened);
      attach(opened.RequestId);
    } catch (error) {
      setNotice(failureOf(t, reasonOf(error)));
    } finally {
      setIsSending(false);
    }
  };

  const hit = async (side: ClientSide, part: string | null = null) => {
    if (!stream) {
      return;
    }
    setIsSending(true);
    setNotice(null);
    setOfferedPart(null);
    const price = clientPriceOf(stream, side);
    setSeen(price === null ? null : { requestId: stream.RequestId, side, price: amountOf(price) });
    try {
      const outcome =
        part === null
          ? await client.accept(stream.RequestId, stream.QuoteVersion, side, price)
          : await client.acceptPart(stream.RequestId, stream.QuoteVersion, side, price, part);
      setNotice(
        outcome.IsAccepted
          ? null
          : t(`quotes.rejection.${outcome.Rejection ?? "NotStreaming"}` as "quotes.rejection.NotStreaming"),
      );
      if (!outcome.IsAccepted && outcome.AcceptableQuantity) {
        setOfferedPart({ requestId: stream.RequestId, side, quantity: outcome.AcceptableQuantity });
      }
    } catch (error) {
      setNotice(failureOf(t, reasonOf(error)));
    } finally {
      setIsSending(false);
    }
  };

  const cancel = () => {
    if (stream && isOpen(stream)) {
      client.cancel(stream.RequestId).catch((error: unknown) => setNotice(failureOf(t, reasonOf(error))));
    }
  };

  const expiryLabel = formatters.expiry.format(new Date(`${option.expiryDate}T00:00:00Z`));
  const formatStrike = (strike: number) => formatters.strike.format(strike);
  const formatExpiryDate = (expiryDate: string) => formatters.expiry.format(new Date(`${expiryDate}T00:00:00Z`));
  const shownLegs = shownLegsOf(stream, strategyKind, legs);
  const payoffLegs = payoffLegsOf(shownLegs, option);
  const shownQuantity = stream ? amountOf(stream.Quantity) : amountOf(quantity ?? "1");
  const firstSide = option.side ?? option.asked?.side ?? "Buy";
  const chainBoard = boardOfTheChain(board, option);
  const strategyLabel = t(`quotes.strategy.${stream ? kindOfName(stream.StrategyName) : strategyKind}`);
  const title = shownLegs
    ? `${option.underlyingSymbol} ${expiryLabel} ${strategyLabel} ${describeLegs(shownLegs, formatStrike, formatExpiryDate)}`
    : `${option.underlyingSymbol} ${expiryLabel} ${formatStrike(option.strike)} ${rightLabel}`;

  return (
    <Card
      size="sm"
      className="quote-ticket"
      aria-label={t("quotes.ticket", { option: title })}
      role="region"
      data-request-id={stream?.RequestId}
    >
      <CardHeader className="quote-ticket-header">
        <CardTitle className="panel-title">{t("quotes.title")}</CardTitle>
        <span className="quote-ticket-title">{title}</span>
        <Badge variant={stream && isOpen(stream) ? "default" : "secondary"} className="w-fit">
          {stream ? t(`quotes.status.${stream.Status}`) : t("quotes.ready")}
        </Badge>
      </CardHeader>
      <CardContent className="quote-ticket-content">
        {stream !== null && isOpen(stream) && browserAlerts.permission === "default" && (
          <Button type="button" variant="link" size="sm" className="quote-enable-alerts" onClick={browserAlerts.enable}>
            {t("quotes.enableAlerts")}
          </Button>
        )}
        {option.closes && stream === null && (
          <p className="quote-closing-hint">
            {t(option.closes.side === "Sell" ? "quotes.closing.sell" : "quotes.closing.buy", {
              contracts: formatters.amount.format(option.closes.contracts),
            })}
          </p>
        )}
        {option.asked?.side && stream === null && (
          <p className="quote-closing-hint">
            {t(option.asked.side === "Buy" ? "quotes.asked.buy" : "quotes.asked.sell", {
              contracts: formatters.amount.format(option.asked.contracts),
            })}
          </p>
        )}
        {option.rolls && stream === null && (
          <p className="quote-closing-hint">
            {laterExpiryOption === null
              ? t("quotes.rolling.noLaterExpiry")
              : t(option.rolls.side === "Buy" ? "quotes.rolling.buy" : "quotes.rolling.sell", {
                  contracts: formatters.amount.format(option.rolls.contracts),
                  expiry: describeExpiry(laterExpiryOption.expiryDate, formatters.expiry),
                })}
          </p>
        )}
        {stream === null ? (
          <QuoteRequestForm
            right={option.right}
            strategyKindsOffered={strategyKindsOffered}
            strategyKind={strategyKind}
            onStrategyKind={setStrategyKind}
            typedQuantity={typedQuantity}
            onTypedQuantity={setTypedQuantity}
            hedgesDelta={hedgesDelta}
            onHedgesDelta={setHedgesDelta}
            isSending={isSending}
            onRequest={() => void request()}
          />
        ) : (
          <div className="quote-ticket-body">
            <span className="quote-option">
              {t("quotes.quantity")} {formatters.amount.format(amountOf(stream.Quantity))}
            </span>
            <RequestSteps stream={stream} />
            <DeltaHedgeLine stream={stream} />
            <StreamOutcome
              stream={stream}
              seen={seen}
              now={now}
              isSending={isSending}
              onHit={(side) => void hit(side)}
              onCancel={cancel}
            />
            {!isOpen(stream) && (
              <Button
                type="button"
                variant="outline"
                size="sm"
                onClick={() => {
                  setNotice(null);
                  startOver();
                }}
              >
                {t("quotes.newRequest")}
              </Button>
            )}
          </div>
        )}
        {payoffLegs ? (
          <TicketPayoff
            key={firstSide}
            legs={payoffLegs}
            underlyingSymbol={option.underlyingSymbol}
            quantity={shownQuantity}
            firstSide={firstSide}
            stream={stream}
            board={chainBoard}
          />
        ) : (
          <p className="quote-context">{t("quotes.payoff.calendar")}</p>
        )}
        <p className="quote-notice" role={notice ? "alert" : undefined}>
          {notice ?? ""}
        </p>
        {offeredPart !== null && stream?.RequestId === offeredPart.requestId && isOpen(stream) && (
          <div className="quote-partial-offer">
            <p>
              {t("quotes.partial.offer", {
                quantity: formatters.amount.format(amountOf(offeredPart.quantity)),
                requested: formatters.amount.format(amountOf(stream.Quantity)),
              })}
            </p>
            <Button
              type="button"
              size="sm"
              disabled={isSending || clientPriceOf(stream, offeredPart.side) === null}
              onClick={() => void hit(offeredPart.side, offeredPart.quantity)}
            >
              {t(offeredPart.side === "Buy" ? "quotes.partial.buy" : "quotes.partial.sell", {
                quantity: formatters.amount.format(amountOf(offeredPart.quantity)),
              })}
            </Button>
          </div>
        )}
      </CardContent>
    </Card>
  );
}

function failureOf(t: TFunction, reason: string): string {
  const refusal = deskRefusalOf(reason);
  return refusal ? t(`quotes.refused.${refusal}`) : t("quotes.failed", { reason });
}

export function QuoteTicket({
  board = null,
  alerts = notificationAlerts,
}: Readonly<{ board?: TraderBoard | null; alerts?: BrowserAlerts }>) {
  const { ticket } = useQuoteTickets();
  if (ticket === null) {
    return null;
  }
  return (
    <QuoteTicketForOption
      key={ticketKeyOf(ticket.option)}
      option={ticket.option}
      requestId={ticket.requestId}
      board={board}
      alerts={alerts}
    />
  );
}

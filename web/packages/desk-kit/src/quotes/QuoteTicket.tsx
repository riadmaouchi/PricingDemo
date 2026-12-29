import type { TFunction } from "i18next";
import { type CSSProperties, type PointerEvent, useEffect, useId, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Card, CardContent, CardHeader, CardTitle } from "@/components/ui/card";
import { Input } from "@/components/ui/input";
import { unitsOf } from "../chains/contractUnits";
import { describeExpiry } from "../chains/expiryCalendar";
import type { TraderBoard } from "../chains/traderBoard";
import { useDeskFormatters, useDeskLanguage } from "../i18n/deskLanguage";
import { addQuoteMessages } from "../i18n/quoteMessages";
import { type BrowserAlerts, notificationAlerts, useBrowserAlertPermission } from "./browserAlerts";
import { useClientQuoteRequests } from "./clientQuoteRequests";
import { useLaterExpiryOption } from "./laterExpiryOption";
import { DeltaHedgeChoice, DeltaHedgeLine } from "./PackageHedge";
import { PayoffPreview } from "./PayoffPreview";
import { PresetPicture } from "./PresetPicture";
import type { PayoffLeg } from "./payoff";
import { priceImprovementOf, type SeenPrice } from "./priceImprovement";
import {
  allows,
  amountOf,
  amountToWire,
  type ClientSide,
  canHit,
  clientPriceOf,
  countdownFraction,
  deskRefusalOf,
  isMadeAgainstAScreen,
  isOpen,
  isSizeAdjusted,
  millisecondsLeftToHit,
  type QuotedOptionRequest,
  type QuoteStreamMessage,
  quantityPresets,
  rejectionReasonShown,
  tradeAgainstScreenMidOf,
  tradedAtOf,
} from "./quoteStreams";
import { useQuoteTickets } from "./quoteTickets";
import { lifecycleOf } from "./requestLifecycle";
import { StrategySensitivities } from "./StrategySensitivities";
import {
  availableStrategyKinds,
  type DescribedLeg,
  describeLegs,
  type StrategyKind,
  strategyLegsOf,
  strategyNames,
} from "./strategies";
import { usePriceFlash } from "./usePriceFlash";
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
const clientSides: ClientSide[] = ["Sell", "Buy"];

export const holdToTradeInMilliseconds = 500;

function isWithin(area: DOMRect, { clientX, clientY }: PointerEvent): boolean {
  return clientX >= area.left && clientX <= area.right && clientY >= area.top && clientY <= area.bottom;
}

function ClientSideButton({
  stream,
  side,
  isDisabled,
  onHit,
}: Readonly<{
  stream: QuoteStreamMessage;
  side: ClientSide;
  isDisabled: boolean;
  onHit: (side: ClientSide) => void;
}>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const sidePrice = clientPriceOf(stream, side);
  const flash = usePriceFlash(amountOf(sidePrice));
  const flashClass = flash ? ` quote-side--flash-${flash}` : "";
  const priceLabelKey = side === "Buy" ? "quotes.buy" : "quotes.sell";
  const holdTimer = useRef<number | null>(null);
  const pressedArea = useRef<DOMRect | null>(null);
  const [isHolding, setIsHolding] = useState(false);
  const release = () => {
    if (holdTimer.current !== null) {
      window.clearTimeout(holdTimer.current);
      holdTimer.current = null;
    }
    setIsHolding(false);
  };
  const releaseOncePointedAway = (event: PointerEvent) => {
    if (pressedArea.current !== null && !isWithin(pressedArea.current, event)) {
      release();
    }
  };
  useEffect(
    () => () => {
      if (holdTimer.current !== null) {
        window.clearTimeout(holdTimer.current);
      }
    },
    [],
  );
  return (
    <Button
      type="button"
      className={`quote-side quote-side--${side.toLowerCase()}${flashClass}`}
      data-flash={flash ?? undefined}
      data-holding={isHolding || undefined}
      style={{ "--hold-duration": `${holdToTradeInMilliseconds}ms` } as CSSProperties}
      aria-label={
        sidePrice === null
          ? t("quotes.noPrice")
          : t(priceLabelKey, { price: formatters.price.format(amountOf(sidePrice)) })
      }
      disabled={isDisabled}
      onPointerDown={(event) => {
        if (isDisabled || event.button !== 0) {
          return;
        }
        release();
        event.currentTarget.setPointerCapture?.(event.pointerId);
        pressedArea.current = event.currentTarget.getBoundingClientRect();
        setIsHolding(true);
        holdTimer.current = window.setTimeout(() => {
          holdTimer.current = null;
          setIsHolding(false);
          onHit(side);
        }, holdToTradeInMilliseconds);
      }}
      onPointerUp={release}
      onPointerMove={releaseOncePointedAway}
      onPointerLeave={releaseOncePointedAway}
      onPointerCancel={release}
      onClick={(event) => {
        if (event.detail === 0) {
          onHit(side);
        }
      }}
    >
      <span className="quote-side-label">{t(side === "Buy" ? "quotes.buyLabel" : "quotes.sellLabel")}</span>
      <span className="quote-side-price">
        {sidePrice === null ? t("quotes.noPrice") : formatters.price.format(amountOf(sidePrice))}
      </span>
    </Button>
  );
}

function shownLegsOf(
  stream: QuoteStreamMessage | null,
  strategyKind: StrategyKind,
  legs: readonly DescribedLeg[] | null,
): readonly DescribedLeg[] | null {
  if (stream && stream.Legs.length > 1) {
    return stream.Legs.map((leg) => ({
      strike: leg.Strike,
      right: leg.Right,
      ratio: leg.Ratio,
      direction: leg.Direction,
      expiryDate: leg.ExpiryDate,
    }));
  }
  return stream === null && strategyKind !== "Option" && legs ? legs : null;
}

function QuoteRequestForm({
  strategyKindsOffered,
  strategyKind,
  onStrategyKind,
  typedQuantity,
  onTypedQuantity,
  hedgesDelta,
  onHedgesDelta,
  isSending,
  onRequest,
  right,
}: Readonly<{
  right: PayoffLeg["right"];
  strategyKindsOffered: readonly StrategyKind[];
  strategyKind: StrategyKind;
  onStrategyKind: (kind: StrategyKind) => void;
  typedQuantity: string;
  onTypedQuantity: (typed: string) => void;
  hedgesDelta: boolean;
  onHedgesDelta: (hedgesDelta: boolean) => void;
  isSending: boolean;
  onRequest: () => void;
}>) {
  const { t } = useTranslation();
  const { language } = useDeskLanguage();
  const quantityInputId = useId();
  const quantity = amountToWire(typedQuantity, language);
  return (
    <form
      className="quote-ticket-body"
      onSubmit={(event) => {
        event.preventDefault();
        onRequest();
      }}
    >
      {strategyKindsOffered.length > 1 && (
        <fieldset className="quote-presets" aria-label={t("quotes.strategyPicker")}>
          {strategyKindsOffered.map((kind) => (
            <Button
              key={kind}
              type="button"
              size="sm"
              aria-pressed={strategyKind === kind}
              variant={strategyKind === kind ? "secondary" : "outline"}
              onClick={() => onStrategyKind(kind)}
            >
              <PresetPicture kind={kind} right={right} />
              {t(`quotes.strategy.${kind}`)}
            </Button>
          ))}
        </fieldset>
      )}
      <div className="quote-quantity">
        <label htmlFor={quantityInputId}>{t("quotes.quantity")}</label>
        <Input
          id={quantityInputId}
          inputMode="decimal"
          value={typedQuantity}
          aria-invalid={quantity === null}
          onChange={(event) => onTypedQuantity(event.target.value)}
          className="font-mono"
          autoFocus
        />
      </div>
      <fieldset className="quote-presets" aria-label={t("quotes.presets")}>
        {quantityPresets.map((preset) => (
          <Button
            key={preset}
            type="button"
            size="sm"
            variant={typedQuantity === preset ? "secondary" : "outline"}
            onClick={() => onTypedQuantity(preset)}
          >
            {preset}
          </Button>
        ))}
      </fieldset>
      <DeltaHedgeChoice hedgesDelta={hedgesDelta} onHedgesDelta={onHedgesDelta} />
      {quantity === null && <p className="quote-notice">{t("quotes.invalidQuantity")}</p>}
      <Button type="submit" size="sm" disabled={isSending || quantity === null}>
        {t("quotes.request")}
      </Button>
    </form>
  );
}

function LiveQuote({
  stream,
  now,
  isSending,
  onHit,
  onCancel,
}: Readonly<{
  stream: QuoteStreamMessage;
  now: number;
  isSending: boolean;
  onHit: (side: ClientSide) => void;
  onCancel: () => void;
}>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const [validFor, setValidFor] = useState<{ version: number; milliseconds: number } | null>(null);
  const left = millisecondsLeftToHit(stream, now);
  useEffect(() => {
    setValidFor((held) =>
      held?.version === stream.QuoteVersion ? held : { version: stream.QuoteVersion, milliseconds: left },
    );
  }, [stream.QuoteVersion, left]);
  const fraction = countdownFraction(left, validFor?.version === stream.QuoteVersion ? validFor.milliseconds : left);
  const price = (wire: string | null) => (wire === null ? "—" : formatters.price.format(amountOf(wire)));
  const validity = () => {
    if (stream.Status !== "Streaming" || stream.QuoteVersion <= 0) {
      return t("quotes.waiting");
    }
    const version = t("quotes.version", { version: stream.QuoteVersion });
    const validFor = t("quotes.validFor", {
      seconds: formatters.amount.format(millisecondsLeftToHit(stream, now) / 1000),
    });
    return `${version} · ${validFor}`;
  };
  return (
    <>
      <div className="quote-sides">
        {clientSides.map((side) => (
          <ClientSideButton
            key={side}
            stream={stream}
            side={side}
            isDisabled={isSending || !canHit(stream, side, now)}
            onHit={onHit}
          />
        ))}
      </div>
      <p className="quote-hold-hint">{t("quotes.holdToTrade")}</p>
      {isMadeAgainstAScreen(stream) && (
        <>
          <p className="quote-context" data-testid="quote-screen">
            {t("quotes.screen", { bid: price(stream.ScreenBid), ask: price(stream.ScreenAsk) })}
          </p>
          <p className="quote-context" data-testid="quote-size">
            {isSizeAdjusted(stream)
              ? t("quotes.sizeAdjustment", { bid: stream.SizeTicksOnBid, ask: stream.SizeTicksOnAsk })
              : t("quotes.sizeCovered")}
          </p>
        </>
      )}
      <div className="quote-validity-row">
        <span
          className="quote-countdown"
          aria-hidden="true"
          style={{ "--countdown": `${fraction * 360}deg` } as CSSProperties}
        />
        <meter
          className="sr-only"
          aria-label={t("quotes.countdown")}
          min={0}
          max={100}
          value={Math.round(fraction * 100)}
        />
        <p className="quote-validity" data-testid="quote-validity">
          {validity()}
        </p>
      </div>
      {allows(stream, "Cancel") && (
        <Button type="button" variant="ghost" size="sm" onClick={onCancel}>
          {t("quotes.cancel")}
        </Button>
      )}
    </>
  );
}

function RequestLifecycle({ stream }: Readonly<{ stream: QuoteStreamMessage }>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  return (
    <ol className="request-lifecycle" aria-label={t("quotes.lifecycle.label")}>
      {lifecycleOf(stream).map((step) => (
        <li
          key={step.name}
          className={`request-lifecycle-step request-lifecycle-step--${step.state}`}
          {...(step.state === "current" ? { "aria-current": "step" as const } : {})}
        >
          <span>{t(`quotes.lifecycle.${step.name}`)}</span>
          {step.at !== null && <time className="font-mono">{formatters.time.format(step.at)}</time>}
        </li>
      ))}
    </ol>
  );
}

function StreamOutcome({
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

function payoffLegsOf(
  shownLegs: readonly DescribedLeg[] | null,
  option: { strike: number; right: string },
): PayoffLeg[] | null {
  const legs = shownLegs ?? [
    { strike: option.strike, right: option.right, ratio: 1, direction: "Buy", expiryDate: null },
  ];
  if (new Set(legs.map((leg) => leg.expiryDate ?? "")).size > 1) {
    return null;
  }
  return legs.map((leg) => ({
    strike: Number(leg.strike),
    right: leg.right === "Put" ? "Put" : "Call",
    ratio: leg.ratio,
    direction: leg.direction === "Sell" ? "Sell" : "Buy",
  }));
}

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
  const [strategyKind, setStrategyKind] = useState<StrategyKind>(option.rolls ? "Calendar" : "Option");
  const laterExpiryOption = useLaterExpiryOption(option);
  const strategyKindsOffered = availableStrategyKinds(option, laterExpiryOption);
  const legs = strategyLegsOf(strategyKind, option, laterExpiryOption);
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
            <RequestLifecycle stream={stream} />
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
          <>
            <PayoffPreview
              legs={payoffLegs}
              premiumPerPackage={stream?.Ask ? amountOf(stream.Ask) : null}
              units={unitsOf(option.underlyingSymbol, shownQuantity)}
            />
            {chainBoard && <StrategySensitivities legs={payoffLegs} board={chainBoard} quantity={shownQuantity} />}
          </>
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

function kindOfName(strategyName: string): StrategyKind {
  return (
    (Object.entries(strategyNames).find(([, name]) => name === strategyName)?.[0] as StrategyKind | undefined) ??
    "Option"
  );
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
      key={ticket.option.optionId}
      option={ticket.option}
      requestId={ticket.requestId}
      board={board}
      alerts={alerts}
    />
  );
}

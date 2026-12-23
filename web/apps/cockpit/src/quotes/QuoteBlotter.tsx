import { useDeskFormatters, useDeskLanguage } from "@pricing/desk-kit/i18n/deskLanguage";
import { chainNameOf, optionNameOf } from "@pricing/desk-kit/i18n/optionNames";
import { addQuoteMessages } from "@pricing/desk-kit/i18n/quoteMessages";
import {
  alertArrivals,
  type BrowserAlerts,
  notificationAlerts,
  useBrowserAlertPermission,
} from "@pricing/desk-kit/quotes/browserAlerts";
import { useDeskQuoteRequests } from "@pricing/desk-kit/quotes/deskQuoteRequests";
import { DeltaHedgeLine } from "@pricing/desk-kit/quotes/PackageHedge";
import {
  adjustedPricing,
  allows,
  amountOf,
  type DeskQuotingMessage,
  haltReasonShown,
  isOpen,
  isSizeAdjusted,
  isStrategy,
  latestDecisionsFirst,
  manualPriceToWire,
  passReasonOf,
  pricedLegsOf,
  type QuoteStreamMessage,
  rejectionReasonOf,
  rejectionReasonShown,
  shiftedVolatility,
  tradeAgainstScreenMidOf,
  volatilityShiftOf,
  volatilityStep,
} from "@pricing/desk-kit/quotes/quoteStreams";
import {
  arrivedRequestsOf,
  clientLabelOf,
  type InboxSelection,
  inboxOrder,
  inboxSearchTextOf,
  inboxSelectionOf,
  lifetimeLeftOf,
  matchesInboxSearch,
  noInboxSelection,
  passReasons,
  priceAgainstTheMarketOf,
  selectedRequestOf,
  settledTodayOf,
  timeLeftInSeconds,
  titleWithUnseen,
  urgencyOf,
} from "@pricing/desk-kit/quotes/requestInbox";
import { describeLegs } from "@pricing/desk-kit/quotes/strategies";
import { reasonOf } from "@pricing/desk-kit/quotes/useTicker";
import { useNow } from "@pricing/desk-kit/shell/useNow";
import { BanIcon, MinusIcon, PauseIcon, PlayIcon, PlusIcon } from "lucide-react";
import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import { toast } from "sonner";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from "@/components/ui/table";
import { ToggleGroup, ToggleGroupItem } from "@/components/ui/toggle-group";
import { inputSourceOf } from "../chains/pricingParameters";
import { addCockpitViewMessages } from "../i18n/cockpitViewMessages";
import { browserChime, type Chime } from "./arrivalChime";
import { blotterKeyActionOf, isTypingIn, neighbourOf, priceKeyEffectOf } from "./blotterKeys";
import { ClientMarkOut } from "./ClientMarkOut";
import { ClientTierField } from "./ClientTierField";
import { clientCardOf, clientTiersOf } from "./clientCard";
import { readClientMarkOuts } from "./clientMarkOuts";
import { HaltQuoting } from "./HaltQuoting";
import { InventorySkew } from "./InventorySkew";
import { forgetInboxFocus, useInboxFocus } from "./inboxFocus";
import { LastLookPanel } from "./LastLookPanel";
import { LegQuotes } from "./LegQuotes";
import { PriceScale } from "./PriceScale";
import { priceShortcuts, shortcutPricesOf } from "./priceShortcuts";
import { RequestExposure } from "./RequestExposure";
import { SettledTodayHeader } from "./SettledTodayHeader";
import {
  expiringRequestsOf,
  readTraderAlerts,
  soundsFor,
  type TraderAlertPreferences,
  traderAlertStorageKey,
} from "./traderAlerts";
import { usePendingTarget } from "./usePendingTarget";
import "./ClientStanding.css";
import "./KeyHint.css";

addQuoteMessages();

addCockpitViewMessages();

function ManualQuote({
  stream,
  onFailure,
}: Readonly<{ stream: QuoteStreamMessage; onFailure: (reason: string) => void }>) {
  const { t } = useTranslation();
  const client = useDeskQuoteRequests();
  const { language } = useDeskLanguage();
  const [bid, setBid] = useState("");
  const [ask, setAsk] = useState("");
  const bidWire = bid.trim() === "" ? null : manualPriceToWire(stream, bid, language);
  const askWire = ask.trim() === "" ? null : manualPriceToWire(stream, ask, language);
  const isValid =
    (bid.trim() === "" || bidWire !== null) &&
    (ask.trim() === "" || askWire !== null) &&
    (bidWire !== null || askWire !== null);
  return (
    <form
      className="manual-quote"
      onSubmit={(event) => {
        event.preventDefault();
        client.priceManually(stream.RequestId, bidWire, askWire).catch((error: unknown) => onFailure(reasonOf(error)));
      }}
    >
      <Input
        data-blotter-key="price"
        aria-keyshortcuts="P"
        aria-label={t("blotter.manualBid")}
        placeholder={t("blotter.bid")}
        inputMode="decimal"
        value={bid}
        onChange={(event) => setBid(event.target.value)}
        className="font-mono"
      />
      <Input
        aria-label={t("blotter.manualAsk")}
        placeholder={t("blotter.ask")}
        inputMode="decimal"
        value={ask}
        onChange={(event) => setAsk(event.target.value)}
        className="font-mono"
      />
      <Button type="submit" size="sm" variant="outline" disabled={!isValid}>
        {t("blotter.applyManual")}
      </Button>
      <fieldset className="price-shortcuts" aria-label={t("blotter.shortcuts.label")}>
        {priceShortcuts.map((shortcut) => {
          const prices = shortcutPricesOf(stream, shortcut, language);
          return (
            <Button
              key={shortcut}
              type="button"
              size="sm"
              variant="ghost"
              disabled={prices === null}
              onClick={() => {
                if (prices) {
                  setBid(prices.bid);
                  setAsk(prices.ask);
                }
              }}
            >
              {t(`blotter.shortcuts.${shortcut}`, { ticks: Math.max(1, stream.HalfSpreadInTicks) })}
            </Button>
          );
        })}
      </fieldset>
    </form>
  );
}

function RejectRequest({
  stream,
  onFailure,
}: Readonly<{ stream: QuoteStreamMessage; onFailure: (reason: string) => void }>) {
  const { t } = useTranslation();
  const client = useDeskQuoteRequests();
  const [typedReason, setTypedReason] = useState("");
  const reason = rejectionReasonOf(typedReason);
  const pass = (chosen: string) =>
    client.reject(stream.RequestId, chosen).catch((error: unknown) => onFailure(reasonOf(error)));
  return (
    <>
      <fieldset className="pass-reasons" aria-label={t("blotter.pass")}>
        {passReasons.map((preset) => (
          <Button
            key={preset}
            type="button"
            size="sm"
            variant="outline"
            onClick={() => void pass(passReasonOf(preset))}
          >
            {t("blotter.pass")} · {t(`quotes.passReasons.${preset}`)}
          </Button>
        ))}
      </fieldset>
      <form
        className="manual-quote"
        onSubmit={(event) => {
          event.preventDefault();
          if (reason !== null) {
            client.reject(stream.RequestId, reason).catch((error: unknown) => onFailure(reasonOf(error)));
          }
        }}
      >
        <Input
          data-blotter-key="reject"
          aria-keyshortcuts="R"
          aria-label={t("blotter.rejectionReason")}
          placeholder={t("blotter.rejectionPlaceholder")}
          value={typedReason}
          maxLength={200}
          onChange={(event) => setTypedReason(event.target.value)}
        />
        <Button type="submit" size="sm" variant="destructive" disabled={reason === null}>
          <BanIcon /> {t("blotter.reject")}
        </Button>
      </form>
    </>
  );
}

export const recentDecisionCount = 6;

function DecisionHistory({ stream }: Readonly<{ stream: QuoteStreamMessage }>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const [isShowingEveryDecision, setShowingEveryDecision] = useState(false);
  const decisions = latestDecisionsFirst(stream);
  const shownDecisions = isShowingEveryDecision ? decisions : decisions.slice(0, recentDecisionCount);
  return (
    <section className="blotter-history">
      <h4 className="panel-title">{t("blotter.historyTitle")}</h4>
      <ol
        aria-label={t("blotter.historyOf", {
          option: `${stream.UnderlyingSymbol} ${stream.ExpiryDate} ${stream.Strike}`,
        })}
      >
        {shownDecisions.map((decision) => (
          <li key={`${decision.AtUnixMilliseconds}-${decision.Kind}-${decision.Detail}`}>
            <time dateTime={new Date(decision.AtUnixMilliseconds).toISOString()}>
              {formatters.time.format(decision.AtUnixMilliseconds)}
            </time>{" "}
            <strong>{t(`blotter.decisions.${decision.Kind}`)}</strong>{" "}
            {decision.Kind === "Rejected" ? rejectionReasonShown(decision.Detail, t) : decision.Detail}{" "}
            <span className="blotter-history-author">{t("blotter.decidedBy", { who: decision.DecidedBy })}</span>
          </li>
        ))}
      </ol>
      {decisions.length > recentDecisionCount && (
        <Button
          variant="ghost"
          size="sm"
          className="blotter-history-toggle"
          aria-expanded={isShowingEveryDecision}
          onClick={() => setShowingEveryDecision((showing) => !showing)}
        >
          {isShowingEveryDecision
            ? t("blotter.showRecentDecisions", { count: recentDecisionCount })
            : t("blotter.showEveryDecision", { count: decisions.length })}
        </Button>
      )}
    </section>
  );
}

function OptionDescription({ stream }: { stream: QuoteStreamMessage }) {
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

type Act = (action: Promise<void>) => void;

function Stepper({
  label,
  value,
  decrease,
  increase,
}: Readonly<{
  label: string;
  value: string;
  decrease: { label: string; icon: React.ReactNode; onClick: () => void };
  increase: { label: string; icon: React.ReactNode; onClick: () => void };
}>) {
  return (
    <fieldset className="request-stepper" aria-label={label}>
      <span className="request-stepper-label">{label}</span>
      <Button size="icon-sm" variant="outline" aria-label={decrease.label} onClick={decrease.onClick}>
        {decrease.icon}
      </Button>
      <span className="request-stepper-value">{value}</span>
      <Button size="icon-sm" variant="outline" aria-label={increase.label} onClick={increase.onClick}>
        {increase.icon}
      </Button>
    </fieldset>
  );
}

function TradeAgainstScreenMid({ stream }: Readonly<{ stream: QuoteStreamMessage }>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const difference = tradeAgainstScreenMidOf(stream);
  if (difference === null || stream.ScreenMidAtTrade === null) {
    return null;
  }
  const deskEdge = stream.TradeSide === "Sell" ? -difference : difference;
  return (
    <p className="request-trade-against-mid" data-sign={Math.sign(deskEdge)}>
      {t("blotter.tradeAgainstScreenMid", {
        mid: formatters.price.format(amountOf(stream.ScreenMidAtTrade)),
        edge: `${deskEdge > 0 ? "+" : ""}${formatters.price.format(deskEdge)}`,
      })}
    </p>
  );
}

type KeyCommand = { action: "pullOrResume" | "skewDown" | "skewUp"; sequence: number };

const isSamePricing = (
  left: { halfSpreadInTicks: number; skewInTicks: number },
  right: { halfSpreadInTicks: number; skewInTicks: number },
) => left.halfSpreadInTicks === right.halfSpreadInTicks && left.skewInTicks === right.skewInTicks;

function PricedWith({ stream }: Readonly<{ stream: QuoteStreamMessage }>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const legs = pricedLegsOf(stream);
  if (legs.length === 0) {
    return null;
  }
  return (
    <section className="request-priced-with" aria-label={t("blotter.pricedWith")}>
      <h4 className="provider-section-title">{t("blotter.pricedWith")}</h4>
      <table className="request-priced-with-table">
        <thead>
          <tr>
            <th scope="col">{t("blotter.pricedOption")}</th>
            <th scope="col">{t("blotter.theoretical")}</th>
            <th scope="col">{t("blotter.pricedScreen")}</th>
            <th scope="col">{t("blotter.pricedVolatility")}</th>
            <th scope="col">{t("board.forward")}</th>
          </tr>
        </thead>
        <tbody>
          {legs.map((leg) => (
            <tr key={leg.optionId} data-testid="priced-leg">
              <th scope="row">{leg.label}</th>
              <td>{formatters.price.format(leg.theoreticalValue)}</td>
              <td>
                {leg.screenBid === null ? "—" : formatters.price.format(leg.screenBid)} /{" "}
                {leg.screenAsk === null ? "—" : formatters.price.format(leg.screenAsk)}
              </td>
              <td>
                {formatters.volatility.format(leg.modelVolatility)}{" "}
                <span className="pricing-parameters-source">
                  {t(`parameters.sources.${inputSourceOf(leg.volatilitySource)}`, { count: 0 })}
                </span>
              </td>
              <td>
                {formatters.price.format(leg.forward)}{" "}
                <span className="pricing-parameters-source">
                  {t(`parameters.sources.${inputSourceOf(leg.carrySource)}`, { count: 0 })}
                </span>
              </td>
            </tr>
          ))}
        </tbody>
      </table>
      <p className="pricing-parameters-author">
        {t("blotter.pricedParameters", { version: legs[0]?.parametersVersion ?? 0 })}
      </p>
      <TradeAgainstScreenMid stream={stream} />
    </section>
  );
}

function ticksOf(value: number | null, format: (value: number) => string) {
  return value === null ? "—" : format(value);
}

function EdgeInTicks({ stream }: Readonly<{ stream: QuoteStreamMessage }>) {
  const formatters = useDeskFormatters();
  const against = priceAgainstTheMarketOf(stream);
  const format = (value: number) => formatters.ticks.format(value);
  return (
    <span className="blotter-edge">
      {ticksOf(against.bidEdgeInTicks, format)} / {ticksOf(against.askEdgeInTicks, format)}
    </span>
  );
}

function AgainstTheMarket({ stream }: Readonly<{ stream: QuoteStreamMessage }>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const against = priceAgainstTheMarketOf(stream);
  const ticks = (value: number | null) =>
    value === null ? "—" : t("blotter.ticks", { value: formatters.ticks.format(value) });
  return (
    <section className="against-the-market" aria-label={t("blotter.againstTheMarket")}>
      <h3 className="against-the-market-title">{t("blotter.againstTheMarket")}</h3>
      <dl className="against-the-market-grid">
        <dt>{t("blotter.edgeToFair")}</dt>
        <dd>
          {t("blotter.bid")} {ticks(against.bidEdgeInTicks)} · {t("blotter.ask")} {ticks(against.askEdgeInTicks)}
        </dd>
        <dt title={t("blotter.betterThanTheScreen")}>{t("blotter.againstTheScreen")}</dt>
        <dd>
          {t("blotter.bid")} {ticks(against.bidAgainstScreenInTicks)} · {t("blotter.ask")}{" "}
          {ticks(against.askAgainstScreenInTicks)}
        </dd>
      </dl>
      {against.isThroughTheMarket && (
        <p className="quote-notice" role="alert">
          {t("blotter.throughTheMarket")}
        </p>
      )}
    </section>
  );
}

function ClientCardOf({
  stream,
  streams,
  readMarkOuts,
}: Readonly<{
  stream: QuoteStreamMessage;
  streams: readonly QuoteStreamMessage[];
  readMarkOuts: typeof readClientMarkOuts;
}>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const card = clientCardOf(stream.ClientId, streams);
  return (
    <section className="client-card" aria-label={t("blotter.clientCard.title", { client: clientLabelOf(stream) })}>
      <h4 className="panel-title" title={card.clientId}>
        {t("blotter.clientCard.title", { client: clientLabelOf(stream) })}
      </h4>
      <dl className="client-card-figures">
        <dt>{t("blotter.clientCard.requests")}</dt>
        <dd>{card.requests}</dd>
        <dt>{t("blotter.clientCard.open")}</dt>
        <dd>{card.open}</dd>
        <dt>{t("blotter.clientCard.hitRatio")}</dt>
        <dd>{card.hitRatio === null ? "—" : formatters.volatility.format(card.hitRatio)}</dd>
        <dt>{t("blotter.clientCard.traded")}</dt>
        <dd>{t("blotter.clientCard.sides", { bought: card.bought, sold: card.sold })}</dd>
        <dt>{t("blotter.clientCard.contracts")}</dt>
        <dd>{formatters.amount.format(card.tradedContracts)}</dd>
      </dl>
      <p className="panel-hint">{t("blotter.clientCard.scope")}</p>
      <ClientTierField clientId={stream.ClientId} />
      <ClientMarkOut clientId={card.clientId} read={readMarkOuts} />
    </section>
  );
}

function RequestDetail({
  stream,
  streams,
  act,
  onFailure,
  desk,
  readMarkOuts,
  keyCommand = null,
}: Readonly<{
  stream: QuoteStreamMessage;
  streams: readonly QuoteStreamMessage[];
  act: Act;
  onFailure: (reason: string) => void;
  desk: DeskQuotingMessage | null;
  readMarkOuts: typeof readClientMarkOuts;
  keyCommand?: KeyCommand | null;
}>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const client = useDeskQuoteRequests();
  const priceOf = (wire: string | null) => (wire === null ? "—" : formatters.price.format(amountOf(wire)));
  const volatility = usePendingTarget(volatilityShiftOf(stream));
  const shownShift = volatility.shown;
  const shiftVolatility = (change: number) => {
    const target = shiftedVolatility(shownShift, change);
    act(volatility.aimAt(target, client.shiftVolatility(stream.RequestId, target)));
  };
  const confirmedPricing = useMemo(
    () => ({ halfSpreadInTicks: stream.HalfSpreadInTicks, skewInTicks: stream.SkewInTicks }),
    [stream.HalfSpreadInTicks, stream.SkewInTicks],
  );
  const pricing = usePendingTarget(confirmedPricing, isSamePricing);
  const priced = {
    ...stream,
    HalfSpreadInTicks: pricing.shown.halfSpreadInTicks,
    SkewInTicks: pricing.shown.skewInTicks,
  };
  const adjust = (change: { halfSpreadInTicks?: number; skewInTicks?: number }) => {
    const next = adjustedPricing(priced, change);
    act(pricing.aimAt(next, client.adjustAutomaticPricing(stream.RequestId, next.halfSpreadInTicks, next.skewInTicks)));
  };
  const status = usePendingTarget(stream.Status);
  const pullOrResume = () => {
    if (status.shown === "Streaming" && allows(stream, "Pull")) {
      act(status.aimAt("Pulled", client.pull(stream.RequestId)));
    } else if (status.shown === "Pulled" && allows(stream, "Resume")) {
      act(status.aimAt("Streaming", client.resume(stream.RequestId)));
    }
  };
  const applyKey = useRef<(command: KeyCommand) => void>(() => {});
  applyKey.current = (command) => {
    if (command.action === "pullOrResume") {
      pullOrResume();
      return;
    }
    const effect = priceKeyEffectOf(command.action, { ...priced, Status: status.shown });
    if (effect?.kind === "adjust") {
      adjust({
        halfSpreadInTicks: effect.halfSpreadInTicks - priced.HalfSpreadInTicks,
        skewInTicks: effect.skewInTicks - priced.SkewInTicks,
      });
    }
  };
  const appliedKeys = useRef(keyCommand?.sequence ?? 0);
  useEffect(() => {
    if (keyCommand !== null && keyCommand.sequence > appliedKeys.current) {
      appliedKeys.current = keyCommand.sequence;
      applyKey.current(keyCommand);
    }
  }, [keyCommand]);
  return (
    <aside className="request-detail" aria-label={t("blotter.detail")}>
      <header className="request-detail-header">
        <div className="request-detail-option">
          <OptionDescription stream={stream} />
        </div>
        <Badge variant={isOpen(stream) ? "default" : "secondary"}>{t(`quotes.status.${status.shown}`)}</Badge>
      </header>
      <dl className="request-detail-prices">
        <div className="request-detail-price request-detail-price--bid">
          <dt>{t("blotter.bid")}</dt>
          <dd>{priceOf(stream.Bid)}</dd>
        </div>
        <div className="request-detail-price">
          <dt>{t("blotter.theoretical")}</dt>
          <dd>{stream.TheoreticalValue > 0 ? formatters.price.format(stream.TheoreticalValue) : "—"}</dd>
        </div>
        <div className="request-detail-price request-detail-price--ask">
          <dt>{t("blotter.ask")}</dt>
          <dd>{priceOf(stream.Ask)}</dd>
        </div>
      </dl>
      <PriceScale
        stream={stream}
        onPriceManually={
          allows(stream, "PriceManually") && !isStrategy(stream)
            ? (bid, ask) => client.priceManually(stream.RequestId, bid, ask)
            : undefined
        }
        onFailure={onFailure}
      />
      <DeltaHedgeLine stream={stream} />
      <p className="request-detail-context">
        {t("blotter.screen")} {priceOf(stream.ScreenBid)} / {priceOf(stream.ScreenAsk)} ·{" "}
        {stream.Mode === "Manual"
          ? t("blotter.manual")
          : t("blotter.automatic", { halfSpread: priced.HalfSpreadInTicks, skew: priced.SkewInTicks })}
        {isSizeAdjusted(stream) &&
          ` · ${t("blotter.sizeTicks", { bid: stream.SizeTicksOnBid, ask: stream.SizeTicksOnAsk })}`}
      </p>
      <AgainstTheMarket stream={stream} />
      {allows(stream, "AdjustAutomaticPricing") && !isStrategy(stream) && (
        <InventorySkew
          stream={stream}
          onSkew={(skewInTicks) => adjust({ skewInTicks: skewInTicks - priced.SkewInTicks })}
        />
      )}
      {isOpen(stream) ? (
        <div className="request-detail-controls">
          <Stepper
            label={t("blotter.spread")}
            value={t("blotter.halfSpreadTicks", { count: priced.HalfSpreadInTicks })}
            decrease={{
              label: t("blotter.tighten"),
              icon: <MinusIcon />,
              onClick: () => adjust({ halfSpreadInTicks: -1 }),
            }}
            increase={{
              label: t("blotter.widen"),
              icon: <PlusIcon />,
              onClick: () => adjust({ halfSpreadInTicks: 1 }),
            }}
          />
          <Stepper
            label={t("blotter.skew")}
            value={t("blotter.skewTicks", { count: priced.SkewInTicks })}
            decrease={{ label: t("blotter.skewDown"), icon: "▼", onClick: () => adjust({ skewInTicks: -1 }) }}
            increase={{ label: t("blotter.skewUp"), icon: "▲", onClick: () => adjust({ skewInTicks: 1 }) }}
          />
          <Stepper
            label={t("blotter.volatilityShift")}
            value={t("blotter.volatilityPoints", {
              points: formatters.volatilityPoints.format(shownShift),
            })}
            decrease={{
              label: t("blotter.volatilityDown"),
              icon: <MinusIcon />,
              onClick: () => shiftVolatility(-volatilityStep),
            }}
            increase={{
              label: t("blotter.volatilityUp"),
              icon: <PlusIcon />,
              onClick: () => shiftVolatility(volatilityStep),
            }}
          />
          <div className="request-detail-row">
            {status.shown === "Streaming" ? (
              <Button
                size="sm"
                variant="destructive"
                aria-keyshortcuts="X"
                disabled={!allows(stream, "Pull")}
                onClick={pullOrResume}
              >
                <PauseIcon /> {t("blotter.pull")} <kbd className="key-hint">X</kbd>
              </Button>
            ) : (
              <Button size="sm" aria-keyshortcuts="X" disabled={!allows(stream, "Resume")} onClick={pullOrResume}>
                <PlayIcon /> {t("blotter.resume")} <kbd className="key-hint">X</kbd>
              </Button>
            )}
            {stream.Mode === "Manual" && (
              <Button size="sm" variant="ghost" onClick={() => adjust({})}>
                {t("blotter.backToAutomatic")}
              </Button>
            )}
          </div>
          <ManualQuote stream={stream} onFailure={onFailure} />
          {allows(stream, "PriceByLeg") && <LegQuotes key={stream.RequestId} stream={stream} onFailure={onFailure} />}
          {allows(stream, "Reject") && <RejectRequest stream={stream} onFailure={onFailure} />}
        </div>
      ) : (
        <p className="panel-hint">{t("blotter.settled")}</p>
      )}
      <ClientCardOf stream={stream} streams={streams} readMarkOuts={readMarkOuts} />
      <PricedWith stream={stream} />
      <RequestExposure stream={stream} desk={desk} />
      <DecisionHistory stream={stream} />
      <LastLookPanel lastLook={stream.LastLook} />
    </aside>
  );
}

function DeskExposure({ desk }: Readonly<{ desk: DeskQuotingMessage }>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const dollars = (wire: string) => formatters.amount.format(Math.round(amountOf(wire)));
  return (
    <section className="desk-exposure" aria-label={t("blotter.exposure")}>
      <h3 className="provider-section-title">{t("blotter.exposure")}</h3>
      {desk.Exposure.length === 0 ? (
        <p className="panel-hint">{t("blotter.noExposure")}</p>
      ) : (
        <ul className="desk-exposure-lines">
          {desk.Exposure.map((underlying) => (
            <li key={underlying.UnderlyingSymbol}>
              {t("blotter.exposureLine", {
                underlying: underlying.UnderlyingSymbol,
                delta: dollars(underlying.DollarDelta),
                vega: dollars(underlying.VegaPerVolatilityPoint),
              })}
            </li>
          ))}
        </ul>
      )}
      <p className="desk-exposure-total">{t("blotter.netVega", { vega: dollars(desk.NetVegaPerVolatilityPoint) })}</p>
    </section>
  );
}

type BlotterFilter = "all" | "open";

const clientTiersRefreshInMilliseconds = 30_000;

function useClientTiers(): ReadonlyMap<string, string> {
  const client = useDeskQuoteRequests();
  const [tiers, setTiers] = useState<ReadonlyMap<string, string>>(new Map());
  useEffect(() => {
    let isCurrent = true;
    const read = () =>
      client
        .describeAutoPricingRules()
        .then((rules) => {
          if (isCurrent) {
            setTiers(clientTiersOf(rules.ClientTiers));
          }
        })
        .catch(() => {});
    void read();
    const timer = window.setInterval(() => void read(), clientTiersRefreshInMilliseconds);
    return () => {
      isCurrent = false;
      window.clearInterval(timer);
    };
  }, [client]);
  return tiers;
}

function ClientStanding({
  clientId,
  streams,
  tiers,
}: Readonly<{ clientId: string; streams: readonly QuoteStreamMessage[]; tiers: ReadonlyMap<string, string> }>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const tier = tiers.get(clientId);
  const hitRatio = clientCardOf(clientId, streams).hitRatio;
  return (
    <span className="blotter-client-standing">
      {tier && <span className="blotter-client-tier">{tier}</span>}
      {hitRatio !== null && (
        <span className="blotter-client-hits" title={t("blotter.clientCard.hitRatio")}>
          {t("blotter.hitRatioShort", { ratio: formatters.volatility.format(hitRatio) })}
        </span>
      )}
    </span>
  );
}

function storedTraderAlerts(): string | null {
  try {
    return window.localStorage.getItem(traderAlertStorageKey);
  } catch {
    return null;
  }
}

function storeTraderAlerts(preferences: TraderAlertPreferences) {
  try {
    window.localStorage.setItem(traderAlertStorageKey, JSON.stringify(preferences));
  } catch {
    return;
  }
}

const deskStatusRefreshInMilliseconds = 3_000;

export function QuoteBlotter({
  alerts = notificationAlerts,
  readMarkOuts = readClientMarkOuts,
  chime = browserChime,
}: Readonly<{ alerts?: BrowserAlerts; readMarkOuts?: typeof readClientMarkOuts; chime?: Chime }> = {}) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const client = useDeskQuoteRequests();
  const [streams, setStreams] = useState<QuoteStreamMessage[]>([]);
  const [failure, setFailure] = useState<string | null>(null);
  const [selection, setSelection] = useState<InboxSelection>(noInboxSelection);
  const [filter, setFilter] = useState<BlotterFilter>("all");
  const [settledChoice, setSettledChoice] = useState<boolean | null>(null);
  const [settledSearch, setSettledSearch] = useState("");
  const clientTiers = useClientTiers();
  const [alertPreferences, setAlertPreferences] = useState<TraderAlertPreferences>(() =>
    readTraderAlerts(storedTraderAlerts()),
  );
  const changeAlerts = (change: Partial<TraderAlertPreferences>) =>
    setAlertPreferences((current) => {
      const next = { ...current, ...change };
      storeTraderAlerts(next);
      return next;
    });
  const isChiming = useRef(false);
  isChiming.current = soundsFor(alertPreferences);
  const isQuiet = useRef(false);
  isQuiet.current = alertPreferences.quiet;
  const browserAlerts = useBrowserAlertPermission(alerts);

  const now = useNow(1_000);
  useEffect(() => client.watchBlotter(setStreams), [client]);
  const inboxFocus = useInboxFocus();
  useEffect(() => {
    if (inboxFocus !== null) {
      setFilter("all");
      setSelection({ requestId: inboxFocus.requestId, isChosenSettled: true });
      forgetInboxFocus();
    }
  }, [inboxFocus]);
  const knownRequests = useRef<Set<string> | null>(null);
  const [unseen, setUnseen] = useState(0);
  useEffect(() => {
    if (knownRequests.current === null) {
      if (streams.length > 0) {
        knownRequests.current = new Set(streams.map((stream) => stream.RequestId));
      }
      return;
    }
    const known = knownRequests.current;
    const arrived = arrivedRequestsOf(known, streams);
    for (const stream of streams) {
      known.add(stream.RequestId);
    }
    const arrivals = arrived.map((stream) => ({
      requestId: stream.RequestId,
      text: t("blotter.arrived", {
        client: clientLabelOf(stream),
        option: `${stream.UnderlyingSymbol} ${stream.ExpiryDate} ${stream.Strike} ${stream.Right}`,
      }),
    }));
    for (const arrival of arrivals) {
      toast.info(arrival.text);
    }
    if (!isQuiet.current) {
      alertArrivals(arrivals, t("blotter.title"), document.visibilityState === "hidden", alerts);
    }
    if (arrivals.length > 0 && isChiming.current) {
      chime();
    }
    if (arrived.length > 0 && document.visibilityState === "hidden") {
      setUnseen((count) => count + arrived.length);
    }
  }, [streams, t, alerts, chime]);
  useEffect(() => {
    document.title = titleWithUnseen(document.title, unseen);
  }, [unseen]);
  const announcedExpiries = useRef(new Set<string>());
  useEffect(() => {
    const expiring = expiringRequestsOf(streams, now, announcedExpiries.current);
    if (expiring.length === 0) {
      return;
    }
    const notices = expiring.map((stream) => {
      announcedExpiries.current.add(stream.RequestId);
      return {
        requestId: stream.RequestId,
        text: t("blotter.expiringSoon", {
          client: clientLabelOf(stream),
          option: `${stream.UnderlyingSymbol} ${stream.ExpiryDate} ${stream.Strike} ${stream.Right}`,
          seconds: timeLeftInSeconds(stream, now),
        }),
      };
    });
    for (const notice of notices) {
      toast.warning(notice.text);
    }
    if (!isQuiet.current) {
      alertArrivals(notices, t("blotter.title"), document.visibilityState === "hidden", alerts);
    }
    if (isChiming.current) {
      chime();
    }
  }, [streams, now, t, alerts, chime]);
  useEffect(() => {
    const seen = () => {
      if (document.visibilityState === "visible") {
        setUnseen(0);
      }
    };
    document.addEventListener("visibilitychange", seen);
    return () => {
      document.removeEventListener("visibilitychange", seen);
      document.title = titleWithUnseen(document.title, 0);
    };
  }, []);

  const [desk, setDesk] = useState<DeskQuotingMessage | null>(null);
  const [pulledCount, setPulledCount] = useState<number | null>(null);
  const refreshDesk = useCallback(
    () =>
      client
        .describeDesk()
        .then(setDesk)
        .catch(() => {}),
    [client],
  );
  useEffect(() => {
    void refreshDesk();
    const timer = window.setInterval(() => void refreshDesk(), deskStatusRefreshInMilliseconds);
    return () => window.clearInterval(timer);
  }, [refreshDesk]);
  const haltQuoting = (reason: string) =>
    client
      .haltQuoting(reason)
      .then((pulled) => {
        setPulledCount(pulled);
        setFailure(null);
        void refreshDesk();
        return true;
      })
      .catch((error: unknown) => {
        setFailure(reasonOf(error));
        return false;
      });
  const act: Act = (action) => {
    action.then(() => setFailure(null)).catch((error: unknown) => setFailure(reasonOf(error)));
  };
  const resumeQuoting = () => {
    setPulledCount(null);
    act(client.resumeQuoting().then(refreshDesk));
  };

  const priceOf = (wire: string | null) => (wire === null ? "—" : formatters.price.format(amountOf(wire)));
  const openStreams = inboxOrder(streams.filter(isOpen));
  const settledToday = filter === "open" ? [] : inboxOrder(settledTodayOf(streams, now));
  const isSettledExpanded =
    settledChoice ??
    (openStreams.length === 0 ||
      (selection.isChosenSettled && settledToday.some((stream) => stream.RequestId === selection.requestId)));
  const settledShown = isSettledExpanded
    ? settledToday.filter((stream) =>
        matchesInboxSearch(inboxSearchTextOf(stream, t(`quotes.status.${stream.Status}`)), settledSearch),
      )
    : [];
  const shownStreams = [...openStreams, ...settledShown];
  const selected = selectedRequestOf(shownStreams, selection);
  const [keyCommand, setKeyCommand] = useState<KeyCommand | null>(null);
  const keyboard = useRef({ shownStreams, selected });
  keyboard.current = { shownStreams, selected };
  useEffect(() => {
    const onKey = (event: KeyboardEvent) => {
      const action = blotterKeyActionOf(event.key, event, isTypingIn(event.target));
      const { shownStreams: shown, selected: current } = keyboard.current;
      if (action === null) {
        return;
      }
      event.preventDefault();
      if (action === "pullOrResume" || action === "skewDown" || action === "skewUp") {
        setKeyCommand((previous) => ({ action, sequence: (previous?.sequence ?? 0) + 1 }));
        return;
      }
      if (action !== "next" && action !== "previous") {
        const effect = priceKeyEffectOf(action, current);
        if (effect?.kind === "focus") {
          document.querySelector<HTMLElement>(`[data-blotter-key="${effect.field}"]`)?.focus();
        }
        return;
      }
      const neighbour = neighbourOf(shown, current?.RequestId ?? null, action === "next" ? 1 : -1);
      setSelection(inboxSelectionOf(shown.find((stream) => stream.RequestId === neighbour) ?? null));
    };
    document.addEventListener("keydown", onKey);
    return () => document.removeEventListener("keydown", onKey);
  });

  const rowOf = (stream: QuoteStreamMessage) => (
    <TableRow
      key={stream.RequestId}
      data-state={isOpen(stream) ? "open" : "settled"}
      data-request-id={stream.RequestId}
      aria-selected={selected?.RequestId === stream.RequestId}
      className={`blotter-row blotter-row--${urgencyOf(stream, now)}`}
    >
      <TableCell className="blotter-client" title={stream.ClientId}>
        {clientLabelOf(stream)}
        <ClientStanding clientId={stream.ClientId} streams={streams} tiers={clientTiers} />
      </TableCell>
      <TableCell className="whitespace-nowrap">
        <button type="button" className="blotter-open" onClick={() => setSelection(inboxSelectionOf(stream))}>
          <OptionDescription stream={stream} />
        </button>
      </TableCell>
      <TableCell className="text-right">{formatters.amount.format(amountOf(stream.Quantity))}</TableCell>
      <TableCell className="whitespace-nowrap">
        <Badge variant={isOpen(stream) ? "default" : "secondary"}>{t(`quotes.status.${stream.Status}`)}</Badge>
        {stream.Status === "Rejected" && stream.RejectionReason && (
          <span className="blotter-trade"> {rejectionReasonShown(stream.RejectionReason, t)}</span>
        )}
        {stream.TradeSide && stream.TradePrice && (
          <span className="blotter-trade">
            {" "}
            {t(`quotes.side.${stream.TradeSide}`)} {priceOf(stream.TradePrice)}
          </span>
        )}
      </TableCell>
      <TableCell className="text-right blotter-time-left">
        {isOpen(stream) ? (
          <>
            {t("blotter.secondsLeft", { count: timeLeftInSeconds(stream, now) })}
            <span className="blotter-countdown" aria-hidden="true">
              <span style={{ inlineSize: `${Math.round(lifetimeLeftOf(stream, now) * 100)}%` }} />
            </span>
          </>
        ) : (
          "—"
        )}
      </TableCell>
      <TableCell className="text-right">{priceOf(stream.Bid)}</TableCell>
      <TableCell className="text-right">{priceOf(stream.Ask)}</TableCell>
      <TableCell className="text-right">
        {stream.TheoreticalValue > 0 ? formatters.price.format(stream.TheoreticalValue) : "—"}
      </TableCell>
      <TableCell className="text-right">
        <EdgeInTicks stream={stream} />
      </TableCell>
      <TableCell className="whitespace-nowrap">
        {stream.Mode === "Manual"
          ? t("blotter.manual")
          : t("blotter.automatic", { halfSpread: stream.HalfSpreadInTicks, skew: stream.SkewInTicks })}
      </TableCell>
    </TableRow>
  );

  return (
    <section className="quote-blotter" aria-label={t("blotter.title")}>
      <header className="quote-blotter-header">
        <h2 className="panel-title">{t("blotter.title")}</h2>
        {browserAlerts.permission === "default" && (
          <Button type="button" variant="outline" size="sm" onClick={browserAlerts.enable}>
            {t("blotter.enableBrowserAlerts")}
          </Button>
        )}
        {browserAlerts.permission === "granted" && (
          <output className="panel-hint">{t("blotter.browserAlertsOn")}</output>
        )}
        <Button
          type="button"
          variant="outline"
          size="sm"
          aria-pressed={alertPreferences.sound}
          disabled={alertPreferences.quiet}
          onClick={() => changeAlerts({ sound: !alertPreferences.sound })}
        >
          {t("blotter.arrivalSound")}
        </Button>
        <Button
          type="button"
          variant="outline"
          size="sm"
          aria-pressed={alertPreferences.quiet}
          onClick={() => changeAlerts({ quiet: !alertPreferences.quiet })}
        >
          {t("blotter.quietMode")}
        </Button>
        <ToggleGroup
          type="single"
          value={filter}
          onValueChange={(value) => {
            if (value) {
              setFilter(value as BlotterFilter);
            }
          }}
          aria-label={t("blotter.filter")}
          className="inspector-tabs blotter-filter"
        >
          <ToggleGroupItem value="all" className="inspector-tab">
            {t("blotter.all")}
          </ToggleGroupItem>
          <ToggleGroupItem value="open" className="inspector-tab">
            {t("blotter.openOnly")}
          </ToggleGroupItem>
        </ToggleGroup>
        <span className="quote-blotter-spacer" />
        {desk?.IsHalted ? null : <HaltQuoting onHalt={haltQuoting} />}
      </header>
      {desk?.IsHalted && (
        <div className="desk-halt">
          <output className="block">
            {t("blotter.halted", {
              by: desk.HaltedBy ?? "?",
              time:
                desk.HaltedAtUnixMilliseconds === null ? "?" : formatters.time.format(desk.HaltedAtUnixMilliseconds),
              reason: haltReasonShown(desk.Reason ?? null, t),
            })}
            {pulledCount !== null && ` · ${t("blotter.haltedCount", { count: pulledCount })}`}
          </output>
          <Button type="button" size="sm" onClick={resumeQuoting}>
            {t("blotter.resumeQuoting")}
          </Button>
        </div>
      )}
      {desk && <DeskExposure desk={desk} />}
      {failure && (
        <p className="quote-notice" role="alert">
          {t("blotter.failed", { reason: failure })}
        </p>
      )}
      {openStreams.length === 0 && settledToday.length === 0 ? (
        <p className="panel-hint">{t("blotter.empty")}</p>
      ) : (
        <div className="quote-blotter-body">
          <Table className="desk-table text-xs">
            <TableHeader>
              <TableRow>
                <TableHead>{t("blotter.client")}</TableHead>
                <TableHead>{t("blotter.option")}</TableHead>
                <TableHead className="text-right">{t("blotter.quantity")}</TableHead>
                <TableHead>{t("blotter.status")}</TableHead>
                <TableHead className="text-right">{t("blotter.timeLeft")}</TableHead>
                <TableHead className="text-right">{t("blotter.bid")}</TableHead>
                <TableHead className="text-right">{t("blotter.ask")}</TableHead>
                <TableHead className="text-right">{t("blotter.theoretical")}</TableHead>
                <TableHead className="text-right">{t("blotter.edge")}</TableHead>
                <TableHead>{t("blotter.pricing")}</TableHead>
              </TableRow>
            </TableHeader>
            <TableBody>
              {openStreams.length > 0 && (
                <TableRow className="blotter-group">
                  <TableCell colSpan={10}>{t("blotter.openSection", { count: openStreams.length })}</TableCell>
                </TableRow>
              )}
              {openStreams.map(rowOf)}
              {settledToday.length > 0 && (
                <SettledTodayHeader
                  settledToday={settledToday.length}
                  shown={settledShown.length}
                  isExpanded={isSettledExpanded}
                  onToggle={() => setSettledChoice(!isSettledExpanded)}
                  search={settledSearch}
                  onSearch={setSettledSearch}
                />
              )}
              {settledShown.map(rowOf)}
            </TableBody>
          </Table>
          {selected && (
            <RequestDetail
              key={selected.RequestId}
              stream={selected}
              streams={streams}
              act={act}
              onFailure={setFailure}
              desk={desk}
              readMarkOuts={readMarkOuts}
              keyCommand={keyCommand}
            />
          )}
        </div>
      )}
    </section>
  );
}

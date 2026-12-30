import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import { useDeskQuoteRequests } from "@pricing/desk-kit/quotes/deskQuoteRequests";
import { DeltaHedgeLine } from "@pricing/desk-kit/quotes/PackageHedge";
import {
  adjustedPricing,
  allows,
  amountOf,
  type DeskQuotingMessage,
  isOpen,
  isSizeAdjusted,
  isStrategy,
  passReasonOf,
  type QuoteStreamMessage,
  rejectionReasonOf,
  shiftedVolatility,
  volatilityShiftOf,
  volatilityStep,
  volatilityTenth,
} from "@pricing/desk-kit/quotes/quoteStreams";
import { clientLabelOf, passReasons } from "@pricing/desk-kit/quotes/requestInbox";
import { reasonOf } from "@pricing/desk-kit/quotes/useTicker";
import { BanIcon, MinusIcon, PauseIcon, PlayIcon, PlusIcon } from "lucide-react";
import { useMemo, useState } from "react";
import { useTranslation } from "react-i18next";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { priceKeyEffectOf, type TicketKeyAction } from "./blotterKeys";
import { ClientAtAGlance } from "./ClientAtAGlance";
import { ClientMarkOut } from "./ClientMarkOut";
import { ClientTierField } from "./ClientTierField";
import { clientCardOf } from "./clientCard";
import type { readClientMarkOuts } from "./clientMarkOuts";
import { DecisionHistory } from "./DecisionHistory";
import { HedgeOfTheTrade } from "./HedgeOfTheTrade";
import { InventorySkew } from "./InventorySkew";
import { KeyHint } from "./KeyHint";
import { LastLookPanel } from "./LastLookPanel";
import { LegQuotes } from "./LegQuotes";
import { OptionDescription } from "./OptionDescription";
import { PriceScale } from "./PriceScale";
import { AgainstTheMarket, PricedWith } from "./RequestAgainstTheMarket";
import { RequestExposure } from "./RequestExposure";
import { RequestHandling } from "./RequestHandling";
import { ManualQuote, Stepper } from "./RequestPricingControls";
import { TicketLegs } from "./TicketLegs";
import { TicketPrices } from "./TicketPrices";
import { TicketVolatility } from "./TicketVolatility";
import { type KeyCommand, useKeyCommand } from "./useKeyCommand";
import { usePendingTarget } from "./usePendingTarget";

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
          <BanIcon /> {t("blotter.reject")} <KeyHint keys="R" />
        </Button>
      </form>
    </>
  );
}

export type Act = (action: Promise<void>) => void;

const isSamePricing = (
  left: { halfSpreadInTicks: number; skewInTicks: number },
  right: { halfSpreadInTicks: number; skewInTicks: number },
) => left.halfSpreadInTicks === right.halfSpreadInTicks && left.skewInTicks === right.skewInTicks;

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

const noFurtherReading = () => {};

export function RequestDetail({
  stream,
  streams,
  act,
  onFailure,
  desk,
  readMarkOuts,
  keyCommand = null,
  pricedInUnitsAt = null,
  onHedged = noFurtherReading,
}: Readonly<{
  stream: QuoteStreamMessage;
  streams: readonly QuoteStreamMessage[];
  act: Act;
  onFailure: (reason: string) => void;
  desk: DeskQuotingMessage | null;
  readMarkOuts: typeof readClientMarkOuts;
  keyCommand?: KeyCommand | null;
  pricedInUnitsAt?: number | null;
  onHedged?: () => void;
}>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const client = useDeskQuoteRequests();
  const priceOf = (wire: string | null) => (wire === null ? "—" : formatters.price.format(amountOf(wire)));
  const volatility = usePendingTarget(volatilityShiftOf(stream));
  const shownShift = volatility.shown;
  const shiftVolatility = (change: number, step = volatilityStep) => {
    const target = shiftedVolatility(shownShift, change, step);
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
  const applyKey = (action: TicketKeyAction) => {
    if (action === "pullOrResume") {
      pullOrResume();
      return;
    }
    if ((action === "volatilityDown" || action === "volatilityUp") && pricedInUnitsAt === null) {
      if (allows(stream, "ShiftVolatility")) {
        shiftVolatility(action === "volatilityUp" ? volatilityTenth : -volatilityTenth, volatilityTenth);
      }
      return;
    }
    const effect = priceKeyEffectOf(action, { ...priced, Status: status.shown });
    if (effect?.kind === "adjust") {
      adjust({
        halfSpreadInTicks: effect.halfSpreadInTicks - priced.HalfSpreadInTicks,
        skewInTicks: effect.skewInTicks - priced.SkewInTicks,
      });
    }
  };
  useKeyCommand(keyCommand, applyKey);
  return (
    <aside className="request-detail" aria-label={t("blotter.detail")}>
      <header className="request-detail-header">
        <div className="request-detail-option">
          <OptionDescription stream={stream} />
        </div>
        <Badge variant={isOpen(stream) ? "default" : "secondary"}>{t(`quotes.status.${status.shown}`)}</Badge>
      </header>
      <RequestHandling stream={stream} desk={desk} act={act} />
      {pricedInUnitsAt === null ? (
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
      ) : (
        <>
          <TicketPrices stream={stream} now={pricedInUnitsAt} onFailure={onFailure} />
          {isStrategy(stream) && (
            <TicketLegs key={stream.RequestId} stream={stream} now={pricedInUnitsAt} onFailure={onFailure} />
          )}
          {isOpen(stream) && (
            <TicketVolatility
              stream={stream}
              streams={streams}
              now={pricedInUnitsAt}
              onFailure={onFailure}
              keyCommand={keyCommand}
            />
          )}
          <HedgeOfTheTrade stream={stream} desk={desk} onHedged={onHedged} />
          <RequestExposure stream={stream} desk={desk} />
          <ClientAtAGlance stream={stream} streams={streams} now={pricedInUnitsAt} />
        </>
      )}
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
      {pricedInUnitsAt === null && <AgainstTheMarket stream={stream} />}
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
            keys="← →"
            value={t("blotter.skewTicks", { count: priced.SkewInTicks })}
            decrease={{ label: t("blotter.skewDown"), icon: "▼", onClick: () => adjust({ skewInTicks: -1 }) }}
            increase={{ label: t("blotter.skewUp"), icon: "▲", onClick: () => adjust({ skewInTicks: 1 }) }}
          />
          {pricedInUnitsAt === null && (
            <Stepper
              label={t("blotter.volatilityShift")}
              keys="− +"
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
          )}
          <div className="request-detail-row">
            {status.shown === "Streaming" ? (
              <Button
                size="sm"
                variant="destructive"
                aria-keyshortcuts="X"
                disabled={!allows(stream, "Pull")}
                onClick={pullOrResume}
              >
                <PauseIcon /> {t("blotter.pull")} <KeyHint keys="X" />
              </Button>
            ) : (
              <Button size="sm" aria-keyshortcuts="X" disabled={!allows(stream, "Resume")} onClick={pullOrResume}>
                <PlayIcon /> {t("blotter.resume")} <KeyHint keys="X" />
              </Button>
            )}
            {stream.Mode === "Manual" && (
              <Button size="sm" variant="ghost" onClick={() => adjust({})}>
                {t("blotter.backToAutomatic")}
              </Button>
            )}
          </div>
          {pricedInUnitsAt === null && <ManualQuote stream={stream} onFailure={onFailure} />}
          {pricedInUnitsAt === null && allows(stream, "PriceByLeg") && (
            <LegQuotes key={stream.RequestId} stream={stream} onFailure={onFailure} />
          )}
          {allows(stream, "Reject") && <RejectRequest stream={stream} onFailure={onFailure} />}
        </div>
      ) : (
        <p className="panel-hint">{t("blotter.settled")}</p>
      )}
      <ClientCardOf stream={stream} streams={streams} readMarkOuts={readMarkOuts} />
      <PricedWith stream={stream} />
      {pricedInUnitsAt === null && <RequestExposure stream={stream} desk={desk} />}
      <DecisionHistory stream={stream} />
      <LastLookPanel lastLook={stream.LastLook} />
    </aside>
  );
}

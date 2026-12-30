import { compositeSpotOf } from "@pricing/desk-kit/desk/spotIndex";
import { describeVenues, useVenueHealth } from "@pricing/desk-kit/desk/venueHealth";
import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import { alertArrivals, type BrowserAlerts, notificationAlerts } from "@pricing/desk-kit/quotes/browserAlerts";
import { useDeskQuoteRequests } from "@pricing/desk-kit/quotes/deskQuoteRequests";
import { type DeskQuotingMessage, haltReasonShown } from "@pricing/desk-kit/quotes/quoteStreams";
import { useNow } from "@pricing/desk-kit/shell/useNow";
import { useCallback, useEffect, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import { toast } from "sonner";
import { Button } from "@/components/ui/button";
import { PersonalAlerts } from "../alerts/PersonalAlerts";
import { addCockpitViewMessages } from "../i18n/cockpitViewMessages";
import { useTraderPresence } from "../shell/traderPresence";
import { deltaHedgeOf, hedgeUnitsOf } from "./deltaHedge";
import { HaltQuoting } from "./HaltQuoting";
import { HedgeFees } from "./HedgeFees";
import { HedgeOrderLauncher } from "./HedgeOrderLauncher";
import { HedgeOrders } from "./HedgeOrders";
import { HedgeRouting } from "./HedgeRouting";
import { LimitRaiseRequest } from "./LimitRaiseRequest";
import { LimitRaises } from "./LimitRaises";
import { type LimitLevel, type LimitUsage, limitKeyOf, limitNamesOf, limitsRisenOf, limitUsagesOf } from "./limitUsage";
import { StablecoinPegs } from "./StablecoinPegs";
import "./RiskStrip.css";

addCockpitViewMessages();

const riskRefreshInMilliseconds = 3_000;

const noTraderPresentReason = "reason:noTraderPresent";

type HedgeProposalProps = {
  underlyingSymbol: string;
  dollarDelta: number;
  readVenueHealth: typeof describeVenues;
  onHedged: () => void;
};

function HedgeProposal({ underlyingSymbol, dollarDelta, readVenueHealth, onHedged }: Readonly<HedgeProposalProps>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const client = useDeskQuoteRequests();
  const [isSending, setIsSending] = useState(false);
  const health = useVenueHealth(underlyingSymbol, readVenueHealth);
  const hedge = deltaHedgeOf(dollarDelta, compositeSpotOf(health.data ?? [])?.price ?? null);
  if (hedge === null) {
    return null;
  }
  const send = async () => {
    setIsSending(true);
    try {
      const outcome = await client.hedge(underlyingSymbol, hedge.side, hedgeUnitsOf(hedge.units));
      if (outcome.Hedge) {
        toast.success(
          t(outcome.Hedge.Side === "Sell" ? "riskStrip.hedgedSell" : "riskStrip.hedgedBuy", {
            underlying: outcome.Hedge.UnderlyingSymbol,
            units: formatters.greek.format(Number(outcome.Hedge.Units)),
            price: formatters.price.format(Number(outcome.Hedge.Price)),
            venue: outcome.Hedge.Venue,
          }),
          outcome.Hedge.Shares.length === 0
            ? undefined
            : {
                description: t("hedgeFees.paid", { fees: formatters.price.format(Number(outcome.Hedge.Fees)) }),
              },
        );
        onHedged();
      } else if (outcome.Refusal === "AwaitingVenue") {
        toast.warning(t("riskStrip.hedgeAwaited"));
      } else {
        toast.error(t("riskStrip.hedgeRefused"));
      }
    } catch {
      toast.error(t("riskStrip.hedgeRefused"));
    } finally {
      setIsSending(false);
    }
  };
  return (
    <output className="risk-strip-hedge" data-side={hedge.side}>
      {t(hedge.side === "Sell" ? "riskStrip.hedgeSell" : "riskStrip.hedgeBuy", {
        underlying: underlyingSymbol,
        units: formatters.greek.format(hedge.units),
        dollars: formatters.amount.format(Math.round(hedge.dollars)),
      })}{" "}
      <Button type="button" size="sm" variant="outline" disabled={isSending} onClick={() => void send()}>
        {t("riskStrip.sendHedge")}
      </Button>{" "}
      <HedgeOrderLauncher underlyingSymbol={underlyingSymbol} side={hedge.side} units={hedgeUnitsOf(hedge.units)} />
    </output>
  );
}

export function RiskStrip({
  readVenueHealth = describeVenues,
  alerts = notificationAlerts,
}: Readonly<{ readVenueHealth?: typeof describeVenues; alerts?: BrowserAlerts }> = {}) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const client = useDeskQuoteRequests();
  const [desk, setDesk] = useState<DeskQuotingMessage | null>(null);
  const refresh = useCallback(
    () =>
      client
        .describeDesk()
        .then(setDesk)
        .catch(() => {}),
    [client],
  );
  const limitNames = useCallback((usage: LimitUsage) => limitNamesOf(usage, formatters.expiry), [formatters]);
  const knownLevels = useRef<Map<string, LimitLevel> | null>(null);
  useEffect(() => {
    if (desk === null) {
      return;
    }
    const usages = limitUsagesOf(desk);
    const risen = knownLevels.current === null ? [] : limitsRisenOf(knownLevels.current, usages);
    knownLevels.current = new Map(usages.map((usage) => [limitKeyOf(usage), usage.level]));
    const warnings = risen.map((usage) => ({
      requestId: `limit-${limitKeyOf(usage)}`,
      text: t(usage.level === "beyond" ? "riskStrip.limitBeyond" : "riskStrip.limitClose", {
        limit: t(`riskStrip.${usage.label}`, limitNames(usage)),
      }),
    }));
    for (const warning of warnings) {
      toast.warning(warning.text);
    }
    alertArrivals(warnings, t("riskStrip.title"), document.visibilityState === "hidden", alerts);
  }, [desk, t, alerts, limitNames]);
  useEffect(() => {
    void refresh();
    const timer = window.setInterval(() => void refresh(), riskRefreshInMilliseconds);
    return () => window.clearInterval(timer);
  }, [refresh]);
  const halt = (reason: string) =>
    client
      .haltQuoting(reason)
      .then((pulled) => {
        toast.success(t("blotter.haltedCount", { count: pulled }));
        return refresh();
      })
      .then(() => true)
      .catch(() => false);
  const reportPresence = useCallback(() => client.reportPresence(), [client]);
  useTraderPresence(reportPresence);
  const now = useNow(1_000);
  const imHere = () => {
    void client
      .reportPresence()
      .then(refresh)
      .catch(() => {});
  };
  const resume = () => {
    void client
      .resumeQuoting()
      .then(refresh)
      .catch(() => {});
  };
  if (desk === null) {
    return null;
  }
  const haltTold = ({ HaltedAtUnixMilliseconds: haltedAt, HaltedBy: by, Reason: reason }: DeskQuotingMessage) => {
    if (haltedAt === null) {
      return t("riskStrip.halted");
    }
    const time = formatters.time.format(haltedAt);
    return reason === noTraderPresentReason
      ? t("riskStrip.haltedNoTrader", { time })
      : t("blotter.halted", { by: by ?? "?", time, reason: haltReasonShown(reason, t) });
  };
  const dollars = (amount: number) => formatters.compactAmount.format(Math.round(amount));
  const percent = formatters.percent;
  return (
    <section className="risk-strip" aria-label={t("riskStrip.title")} data-halted={desk.IsHalted}>
      <output className="risk-strip-status">{desk.IsHalted ? haltTold(desk) : t("riskStrip.quoting")}</output>
      {!desk.IsHalted && desk.AbsenceHaltAtUnixMilliseconds !== null && (
        <output className="risk-strip-absence" role="alert">
          {t("riskStrip.absenceCountdown", {
            seconds: Math.max(0, Math.ceil((desk.AbsenceHaltAtUnixMilliseconds - now) / 1000)),
          })}{" "}
          <Button type="button" size="sm" onClick={imHere}>
            {t("riskStrip.imHere")}
          </Button>
        </output>
      )}
      {desk.Exposure.length === 0 && <span className="risk-strip-flat">{t("riskStrip.flat")}</span>}
      <ul className="risk-strip-limits">
        {limitUsagesOf(desk).map((usage) => (
          <li key={limitKeyOf(usage)} className="risk-strip-limit" data-level={usage.level}>
            <span className="risk-strip-name">{t(`riskStrip.${usage.label}`, limitNames(usage))}</span>
            <meter
              className="risk-strip-meter"
              min={0}
              max={1}
              low={0.8}
              high={0.99}
              optimum={0}
              value={Math.min(usage.share, 1)}
              aria-label={t("riskStrip.usage", {
                held: dollars(usage.held),
                limit: dollars(usage.limit),
                percent: percent.format(usage.share),
              })}
            />
            <data className="risk-strip-value" value={Math.round(usage.held)}>
              {t("riskStrip.usage", {
                held: dollars(usage.held),
                limit: dollars(usage.limit),
                percent: percent.format(usage.share),
              })}
            </data>
          </li>
        ))}
      </ul>
      {desk.Exposure.map((exposure) => (
        <HedgeProposal
          key={exposure.UnderlyingSymbol}
          underlyingSymbol={exposure.UnderlyingSymbol}
          dollarDelta={Number(exposure.DollarDelta)}
          readVenueHealth={readVenueHealth}
          onHedged={() => void refresh()}
        />
      ))}
      <LimitRaises raises={desk.LimitRaises ?? []} onDecided={() => void refresh()} />
      <HedgeOrders />
      <HedgeRouting hedges={desk.Hedges} awaited={desk.AwaitedHedges} />
      <HedgeFees hedges={desk.Hedges} />
      <StablecoinPegs />
      <span className="risk-strip-switch">
        <PersonalAlerts /> <LimitRaiseRequest onAsked={() => void refresh()} />{" "}
        {desk.IsHalted ? (
          <Button type="button" size="sm" onClick={resume}>
            {t("blotter.resumeQuoting")}
          </Button>
        ) : (
          <HaltQuoting onHalt={halt} />
        )}
      </span>
    </section>
  );
}

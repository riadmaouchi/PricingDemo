import { describeExpiry } from "@pricing/desk-kit/chains/expiryCalendar";
import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import { useDeskQuoteRequests } from "@pricing/desk-kit/quotes/deskQuoteRequests";
import {
  allows,
  maximumVolatilityShift,
  type QuoteStreamMessage,
  shiftedVolatility,
  volatilityShiftOf,
  volatilityStep,
  volatilityTenth,
} from "@pricing/desk-kit/quotes/quoteStreams";
import { reasonOf } from "@pricing/desk-kit/quotes/useTicker";
import { useQueryClient } from "@tanstack/react-query";
import { MinusIcon, PlusIcon } from "lucide-react";
import { useState } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { ToggleGroup, ToggleGroupItem } from "@/components/ui/toggle-group";
import {
  changeDeskMarks,
  deskMarksQueryKey,
  deskMarksRejectionOf,
  maximumAtTheMoneyShift,
  maximumSkewShift,
  useDeskMarks,
} from "../chains/pricingParameters";
import type { TicketKeyAction } from "./blotterKeys";
import { KeyHint } from "./KeyHint";
import { Stepper } from "./RequestPricingControls";
import { type KeyCommand, useKeyCommand } from "./useKeyCommand";
import { usePendingTarget } from "./usePendingTarget";
import {
  expiriesOf,
  largestChangeInPoints,
  openRequestsOn,
  priceAfter,
  reasonThresholdInPoints,
  type VolatilityChange,
  volatilityAfter,
} from "./volatilityChange";
import { valueAtVolatilityOf } from "./volatilityPricing";
import "./TicketVolatility.css";

const scopes = ["request", "desk"] as const;

type Scope = (typeof scopes)[number];

const keyedChangeOf = (action: TicketKeyAction) =>
  ({ volatilityUp: volatilityTenth, volatilityDown: -volatilityTenth })[action as string] ?? 0;

const steppedWithin = (largest: number, points: number, change: number, step = volatilityStep) =>
  Math.max(-largest, Math.min(largest, shiftedVolatility(points, change, step)));

type TicketVolatilityProps = {
  stream: QuoteStreamMessage;
  streams: readonly QuoteStreamMessage[];
  now: number;
  onFailure: (reason: string) => void;
  keyCommand?: KeyCommand | null;
};

function NewPrice({
  stream,
  change,
  now,
}: Readonly<{ stream: QuoteStreamMessage; change: VolatilityChange; now: number }>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  if (change.level === 0 && change.slope === 0) {
    return null;
  }
  const next = priceAfter(stream, change, now);
  const known = valueAtVolatilityOf(stream, now);
  const priceOf = (price: number | null) => (price === null ? "—" : formatters.price.format(price));
  return (
    <output className="ticket-volatility-new">
      {next === null ? (
        t("station.volatility.unknownPrice")
      ) : (
        <>
          <strong>{t("station.volatility.newPrice", { bid: priceOf(next.bid), ask: priceOf(next.ask) })}</strong>
          <span>
            {t("station.volatility.newFair", { fair: priceOf(next.fair) })}
            {known !== null &&
              ` · ${t("station.volatility.from", {
                before: formatters.volatility.format(known.volatility),
                after: formatters.volatility.format(volatilityAfter(known, change)),
              })}`}
          </span>
        </>
      )}
    </output>
  );
}

function PointsStepper({
  name,
  points,
  largest,
  onChange,
}: Readonly<{ name: "level" | "slope"; points: number; largest: number; onChange: (points: number) => void }>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const stepped = (change: number) => steppedWithin(largest, points, change);
  return (
    <Stepper
      label={t(`station.volatility.${name}`)}
      {...(name === "level" ? { keys: "− +" } : {})}
      value={t("blotter.volatilityPoints", { points: formatters.volatilityPoints.format(points) })}
      decrease={{
        label: t(`station.volatility.${name}Down`),
        icon: <MinusIcon />,
        onClick: () => onChange(stepped(-volatilityStep)),
      }}
      increase={{
        label: t(`station.volatility.${name}Up`),
        icon: <PlusIcon />,
        onClick: () => onChange(stepped(volatilityStep)),
      }}
    />
  );
}

function VolatilityOfTheRequest({
  stream,
  now,
  onFailure,
  keyCommand = null,
}: Readonly<Omit<TicketVolatilityProps, "streams">>) {
  const { t } = useTranslation();
  const client = useDeskQuoteRequests();
  const confirmed = volatilityShiftOf(stream);
  const set = usePendingTarget(confirmed);
  const [chosen, setChosen] = useState<number | null>(null);
  const points = chosen ?? set.shown;
  const apply = () => {
    setChosen(null);
    set
      .aimAt(points, client.shiftVolatility(stream.RequestId, points))
      .catch((error: unknown) => onFailure(reasonOf(error)));
  };
  const canApply = points !== set.shown && allows(stream, "ShiftVolatility");
  useKeyCommand(keyCommand, (action) => {
    const change = keyedChangeOf(action);
    if (change !== 0) {
      setChosen(steppedWithin(maximumVolatilityShift, points, change, volatilityTenth));
    } else if (action === "applyVolatility" && canApply) {
      apply();
    }
  });
  return (
    <>
      <PointsStepper name="level" points={points} largest={maximumVolatilityShift} onChange={setChosen} />
      <NewPrice stream={stream} change={{ level: points - confirmed, slope: 0, expiryDate: null }} now={now} />
      <Button size="sm" disabled={!canApply} onClick={apply}>
        {t("station.volatility.applyToTheRequest")} <KeyHint keys="⏎" />
      </Button>
    </>
  );
}

function VolatilityOfTheDesk({ stream, streams, now, onFailure, keyCommand = null }: Readonly<TicketVolatilityProps>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const queryClient = useQueryClient();
  const expiries = expiriesOf(stream);
  const [expiryDate, setExpiryDate] = useState(expiries[0] ?? stream.ExpiryDate);
  const marks = useDeskMarks(stream.UnderlyingSymbol, expiryDate, true);
  const [chosen, setChosen] = useState<{ level: number; slope: number } | null>(null);
  const [reason, setReason] = useState("");
  const [isSending, setIsSending] = useState(false);
  const current = { level: marks.data?.AtTheMoneyShift ?? 0, slope: marks.data?.SkewShift ?? 0 };
  const version = marks.data?.Version ?? 0;
  const next = chosen ?? current;
  const change = { level: next.level - current.level, slope: next.slope - current.slope, expiryDate };
  const size = Math.max(Math.abs(change.level), Math.abs(change.slope));
  const isBackToMarket = next.level === 0 && next.slope === 0;
  const isTooLarge = size > largestChangeInPoints && !isBackToMarket;
  const needsAReason = size > reasonThresholdInPoints && !isBackToMarket;
  const rejectionText = (rejection: string | null) => {
    const known = deskMarksRejectionOf(rejection);
    if (known !== null) {
      return t(`parameters.marks.rejections.${known}`);
    }
    return rejection === "VersionConflict" ? t("parameters.conflict") : t("parameters.failed");
  };
  const apply = async () => {
    setIsSending(true);
    try {
      const outcome = await changeDeskMarks(
        stream.UnderlyingSymbol,
        expiryDate,
        next.level,
        next.slope,
        version,
        reason.trim() === "" ? null : reason.trim(),
      );
      queryClient.setQueryData(deskMarksQueryKey(stream.UnderlyingSymbol, expiryDate), outcome.Marks);
      if (outcome.IsAccepted) {
        setChosen(null);
        setReason("");
      } else {
        onFailure(rejectionText(outcome.Rejection));
      }
    } catch (error: unknown) {
      onFailure(reasonOf(error));
    } finally {
      setIsSending(false);
    }
  };
  const canApply =
    marks.data !== undefined && size > 0 && !isTooLarge && !isSending && !(needsAReason && reason.trim() === "");
  useKeyCommand(keyCommand, (action) => {
    const pressed = keyedChangeOf(action);
    if (pressed !== 0 && marks.data !== undefined) {
      setChosen({ ...next, level: steppedWithin(maximumAtTheMoneyShift, next.level, pressed, volatilityTenth) });
    } else if (action === "applyVolatility" && canApply) {
      void apply();
    }
  });
  if (!marks.data) {
    return (
      <p className="panel-hint">
        {t(marks.isError ? "station.volatility.marksUnavailable" : "station.volatility.readingMarks")}
      </p>
    );
  }
  return (
    <>
      {expiries.length > 1 && (
        <label className="ticket-volatility-expiry">
          <span>{t("station.volatility.expiry")}</span>
          <select
            value={expiryDate}
            onChange={(event) => {
              setExpiryDate(event.target.value);
              setChosen(null);
            }}
          >
            {expiries.map((expiry) => (
              <option key={expiry} value={expiry}>
                {describeExpiry(expiry, formatters.expiry)}
              </option>
            ))}
          </select>
        </label>
      )}
      <PointsStepper
        name="level"
        points={next.level}
        largest={maximumAtTheMoneyShift}
        onChange={(level) => setChosen({ ...next, level })}
      />
      <PointsStepper
        name="slope"
        points={next.slope}
        largest={maximumSkewShift}
        onChange={(slope) => setChosen({ ...next, slope })}
      />
      <p className="panel-hint">{t("station.volatility.slopeMeaning")}</p>
      <NewPrice stream={stream} change={change} now={now} />
      <p className="ticket-volatility-touched">
        {t("station.volatility.touched", {
          count: openRequestsOn(streams, stream.UnderlyingSymbol, expiryDate),
          expiry: describeExpiry(expiryDate, formatters.expiry),
        })}
      </p>
      {needsAReason && (
        <Input
          aria-label={t("parameters.marks.reason")}
          placeholder={t("parameters.marks.reason")}
          value={reason}
          maxLength={200}
          onChange={(event) => setReason(event.target.value)}
        />
      )}
      {isTooLarge && <p className="quote-notice">{t("parameters.marks.rejections.ChangeTooLarge")}</p>}
      <Button size="sm" disabled={!canApply} onClick={() => void apply()}>
        {t("station.volatility.applyToTheDesk")} <KeyHint keys="⏎" />
      </Button>
    </>
  );
}

export function TicketVolatility({
  stream,
  streams,
  now,
  onFailure,
  keyCommand = null,
}: Readonly<TicketVolatilityProps>) {
  const { t } = useTranslation();
  const [scope, setScope] = useState<Scope>("request");
  return (
    <section className="ticket-volatility" aria-label={t("station.volatility.title")}>
      <h4 className="panel-title">{t("station.volatility.title")}</h4>
      <ToggleGroup
        type="single"
        value={scope}
        onValueChange={(chosen) => {
          if (chosen) {
            setScope(chosen as Scope);
          }
        }}
        aria-label={t("station.volatility.scope")}
        className="inspector-tabs"
      >
        {scopes.map((candidate) => (
          <ToggleGroupItem key={candidate} value={candidate} className="inspector-tab">
            {t(`station.volatility.scopes.${candidate}`)}
          </ToggleGroupItem>
        ))}
      </ToggleGroup>
      {scope === "request" ? (
        <VolatilityOfTheRequest stream={stream} now={now} onFailure={onFailure} keyCommand={keyCommand} />
      ) : (
        <VolatilityOfTheDesk
          stream={stream}
          streams={streams}
          now={now}
          onFailure={onFailure}
          keyCommand={keyCommand}
        />
      )}
    </section>
  );
}

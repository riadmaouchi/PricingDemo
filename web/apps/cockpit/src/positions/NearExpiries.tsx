import { describeExpiry, expiryTimeOf } from "@pricing/desk-kit/chains/expiryCalendar";
import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import { useDeskClock } from "@pricing/desk-kit/shell/deskClock";
import { useTranslation } from "react-i18next";
import { addCockpitViewMessages } from "../i18n/cockpitViewMessages";
import {
  type Ending,
  type NearExpiry,
  nearExpiriesOf,
  nearExpiryHorizonInDays,
  nearExpiryPositionsOf,
} from "./expiryWatch";
import { heldOptionsOf } from "./greeksByStrike";
import { HeldPositions } from "./HeldPositions";
import type { DeskPosition } from "./positionMarks";
import { useChainsOfTheBook } from "./useChainsOfTheBook";
import "./NearExpiries.css";

addCockpitViewMessages();

const smallestQuantityToTrade = 0.005;

const endingNames = { [-1]: "lower", 0: "here", 1: "higher" } as const;

function useQuantities(underlyingSymbol: string) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const language = formatters.amount.resolvedOptions().locale;
  const digits = { minimumFractionDigits: 2, maximumFractionDigits: 2 };
  const signed = new Intl.NumberFormat(language, { ...digits, signDisplay: "exceptZero" });
  const plain = new Intl.NumberFormat(language, digits);
  return {
    contracts: new Intl.NumberFormat(language, { signDisplay: "exceptZero" }),
    distance: new Intl.NumberFormat(language, { style: "percent", ...digits, signDisplay: "exceptZero" }),
    delta: (value: number) => signed.format(value),
    trade: (units: number) => {
      if (Math.abs(units) < smallestQuantityToTrade) {
        return t("positions.nearExpiries.nothing");
      }
      return t(units > 0 ? "positions.nearExpiries.buy" : "positions.nearExpiries.sell", {
        quantity: plain.format(Math.abs(units)),
        underlying: underlyingSymbol,
      });
    },
  };
}

function Endings({ expiry, underlyingSymbol }: Readonly<{ expiry: NearExpiry; underlyingSymbol: string }>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const quantities = useQuantities(underlyingSymbol);
  const time = expiryTimeOf(underlyingSymbol, expiry.expiryDate);
  const levelOf = (ending: Ending) =>
    t(`positions.nearExpiries.${endingNames[ending.moves]}`, {
      spot: formatters.amount.format(Math.round(ending.spot)),
    });
  return (
    <table className="near-expiry-table" aria-label={t("positions.nearExpiries.toHedge", { time })}>
      <thead>
        <tr>
          <th scope="col">{t("positions.nearExpiries.finish")}</th>
          <th scope="col">{t("positions.nearExpiries.before", { time })}</th>
          <th scope="col">{t("positions.nearExpiries.after")}</th>
        </tr>
      </thead>
      <tbody>
        {expiry.endings.map((ending) => (
          <tr key={ending.moves} data-here={ending.moves === 0 || undefined}>
            <th scope="row">{levelOf(ending)}</th>
            <td>{quantities.trade(ending.toTradeBefore)}</td>
            <td>{quantities.trade(ending.deliveredDelta)}</td>
          </tr>
        ))}
      </tbody>
    </table>
  );
}

function StrikesAtRisk({ expiry, underlyingSymbol }: Readonly<{ expiry: NearExpiry; underlyingSymbol: string }>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const quantities = useQuantities(underlyingSymbol);
  if (expiry.strikes.length === 0) {
    return <p className="panel-hint">{t("positions.nearExpiries.noStrike")}</p>;
  }
  return (
    <table className="near-expiry-table" aria-label={t("positions.nearExpiries.strikes")}>
      <thead>
        <tr>
          <th scope="col">{t("positions.nearExpiries.strike")}</th>
          <th scope="col">{t("positions.nearExpiries.distance")}</th>
          <th scope="col">{t("positions.nearExpiries.calls")}</th>
          <th scope="col">{t("positions.nearExpiries.puts")}</th>
          <th scope="col">{t("positions.nearExpiries.jump")}</th>
        </tr>
      </thead>
      <tbody>
        {expiry.strikes.map((strike) => (
          <tr key={strike.strike} data-within-one-move={strike.isWithinOneMove || undefined}>
            <th scope="row">
              {formatters.strike.format(strike.strike)}
              {strike.isWithinOneMove && (
                <span className="near-expiry-risk"> {t("positions.nearExpiries.atRisk")}</span>
              )}
            </th>
            <td>{quantities.distance.format(strike.distance)}</td>
            <td>{strike.calls === 0 ? "—" : quantities.contracts.format(strike.calls)}</td>
            <td>{strike.puts === 0 ? "—" : quantities.contracts.format(strike.puts)}</td>
            <td>{quantities.delta(strike.deltaWhenCrossedUpwards)}</td>
          </tr>
        ))}
      </tbody>
    </table>
  );
}

function ExpiryToWatch({ expiry, underlyingSymbol }: Readonly<{ expiry: NearExpiry; underlyingSymbol: string }>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const quantities = useQuantities(underlyingSymbol);
  const minutesLeft = Math.max(0, Math.floor(expiry.hoursLeft * 60));
  const name = describeExpiry(expiry.expiryDate, formatters.expiry);
  return (
    <section className="near-expiry" aria-label={name}>
      <h4 className="near-expiry-title">
        {name}{" "}
        <span className="near-expiry-countdown">
          {t("positions.nearExpiries.left", { hours: Math.floor(minutesLeft / 60), minutes: minutesLeft % 60 })}
        </span>
      </h4>
      <p className="near-expiry-reading">
        {t("positions.nearExpiries.reading", {
          spot: formatters.amount.format(Math.round(expiry.spot)),
          move: formatters.amount.format(Math.round(expiry.expectedMove)),
          delta: quantities.delta(expiry.delta),
          underlying: underlyingSymbol,
        })}
      </p>
      <Endings expiry={expiry} underlyingSymbol={underlyingSymbol} />
      <StrikesAtRisk expiry={expiry} underlyingSymbol={underlyingSymbol} />
    </section>
  );
}

function NearExpiriesOf({
  underlyingSymbol,
  positions,
}: Readonly<{ underlyingSymbol: string; positions: readonly DeskPosition[] }>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const now = useDeskClock().now();
  const { near, nextExpiry } = nearExpiryPositionsOf(underlyingSymbol, positions, now);
  const { valued, feeds } = useChainsOfTheBook(underlyingSymbol, near, now);
  const options = heldOptionsOf(valued, now);
  if (nextExpiry === null) {
    return <p className="panel-hint">{t("station.noPosition", { underlying: underlyingSymbol })}</p>;
  }
  if (near.length === 0) {
    return (
      <p className="panel-hint">
        {t("positions.nearExpiries.none", {
          days: nearExpiryHorizonInDays,
          expiry: describeExpiry(nextExpiry, formatters.expiry),
        })}
      </p>
    );
  }
  return (
    <div className="near-expiries">
      {feeds}
      {options.length < near.length && (
        <p className="panel-hint" role="status">
          {t("positions.byStrike.missing", { count: near.length - options.length })}
        </p>
      )}
      {nearExpiriesOf(options).map((expiry) => (
        <ExpiryToWatch key={expiry.expiryDate} expiry={expiry} underlyingSymbol={underlyingSymbol} />
      ))}
    </div>
  );
}

export function NearExpiries({ underlyingSymbol }: Readonly<{ underlyingSymbol: string }>) {
  return (
    <HeldPositions>
      {(positions) => (
        <NearExpiriesOf key={underlyingSymbol} underlyingSymbol={underlyingSymbol} positions={positions} />
      )}
    </HeldPositions>
  );
}

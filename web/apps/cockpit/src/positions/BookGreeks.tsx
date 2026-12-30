import { describeExpiry } from "@pricing/desk-kit/chains/expiryCalendar";
import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import type { DeskQuotingMessage } from "@pricing/desk-kit/quotes/quoteStreams";
import { useDeskClock } from "@pricing/desk-kit/shell/deskClock";
import { CloudOffIcon } from "lucide-react";
import { type CSSProperties, useState } from "react";
import { useTranslation } from "react-i18next";
import { EmptyState } from "@/components/kit/EmptyState";
import { LoadingState } from "@/components/kit/LoadingState";
import { ToggleGroup, ToggleGroupItem } from "@/components/ui/toggle-group";
import { addCockpitViewMessages } from "../i18n/cockpitViewMessages";
import {
  type BookGreek,
  bookGreeks,
  type GammaLevel,
  type GreekCell,
  gammaAlongTheSpotOf,
  gammaDangerOf,
  greekMapOf,
  type HeldOption,
  heldOptionsOf,
  mainSourcesOf,
} from "./greeksByStrike";
import type { DeskPosition } from "./positionMarks";
import { useChainsOfTheBook } from "./useChainsOfTheBook";
import { positionsRefreshInMilliseconds, useDeskPositions } from "./useDeskPositions";
import "./BookGreeks.css";

addCockpitViewMessages();

const strongestTintInPercent = 40;

const signOf = (value: number) => (value > 0 ? "positive" : value < 0 ? "negative" : "flat");

function tintOf(cell: GreekCell | null, largest: number): CSSProperties {
  const strength = cell && largest > 0 ? Math.abs(cell.value) / largest : 0;
  return { "--greek-tint": `${strength * strongestTintInPercent}%` } as CSSProperties;
}

function useGreekFormat(greek: BookGreek) {
  const formatters = useDeskFormatters();
  const language = formatters.amount.resolvedOptions().locale;
  const digits = greek === "gamma" || greek === "delta" ? 2 : 0;
  const format = new Intl.NumberFormat(language, {
    minimumFractionDigits: digits,
    maximumFractionDigits: digits,
    signDisplay: "exceptZero",
  });
  return (value: number) => format.format(value);
}

function HeldContracts({ cell }: Readonly<{ cell: GreekCell }>) {
  const formatters = useDeskFormatters();
  const signed = new Intl.NumberFormat(formatters.amount.resolvedOptions().locale, { signDisplay: "exceptZero" });
  const held = [
    [cell.calls, "C"],
    [cell.puts, "P"],
  ] as const;
  return (
    <span className="book-greeks-held">
      {held
        .filter(([contracts]) => contracts !== 0)
        .map(([contracts, right]) => `${signed.format(contracts)} ${right}`)
        .join(" ")}
    </span>
  );
}

function GreekMapTable({
  options,
  greek,
  spot,
}: Readonly<{ options: readonly HeldOption[]; greek: BookGreek; spot: number }>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const format = useGreekFormat(greek);
  const map = greekMapOf(options, greek);
  const nearest = map.rows.reduce(
    (closest, row) => (Math.abs(row.strike - spot) < Math.abs(closest - spot) ? row.strike : closest),
    map.rows[0]?.strike ?? Number.NaN,
  );
  return (
    <table className="book-greeks-map" aria-label={t(`positions.byStrike.${greek}`)}>
      <thead>
        <tr>
          <th scope="col">{t("positions.byStrike.strike")}</th>
          {map.expiries.map((expiry) => (
            <th key={expiry} scope="col">
              {describeExpiry(expiry, formatters.expiry)}
            </th>
          ))}
          <th scope="col">{t("positions.byStrike.total")}</th>
        </tr>
      </thead>
      <tbody>
        {map.rows.map((row) => (
          <tr key={row.strike} data-nearest-the-spot={row.strike === nearest || undefined}>
            <th scope="row">{formatters.strike.format(row.strike)}</th>
            {row.cells.map((cell, index) => (
              <td
                key={map.expiries[index]}
                data-sign={cell ? signOf(cell.value) : undefined}
                style={tintOf(cell, map.largest)}
              >
                {cell && (
                  <>
                    <HeldContracts cell={cell} /> <span>{format(cell.value)}</span>
                  </>
                )}
              </td>
            ))}
            <td className="book-greeks-total">{format(row.total)}</td>
          </tr>
        ))}
      </tbody>
      <tfoot>
        <tr>
          <th scope="row">{t("positions.byStrike.total")}</th>
          {map.totals.map((total, index) => (
            <td key={map.expiries[index]}>{format(total)}</td>
          ))}
          <td className="book-greeks-total">{format(map.total)}</td>
        </tr>
      </tfoot>
    </table>
  );
}

function MainSources({ options, greek }: Readonly<{ options: readonly HeldOption[]; greek: BookGreek }>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const format = useGreekFormat(greek);
  const share = new Intl.NumberFormat(formatters.amount.resolvedOptions().locale, {
    style: "percent",
    maximumFractionDigits: 0,
  });
  const sources = mainSourcesOf(greekMapOf(options, greek));
  return (
    sources.length > 0 && (
      <section className="book-greeks-sources" aria-label={t(`positions.byStrike.sources.${greek}`)}>
        <h4 className="provider-section-title">{t(`positions.byStrike.sources.${greek}`)}</h4>
        <ol>
          {sources.map((source) => (
            <li key={`${source.expiryDate}|${source.strike}`}>
              {t("positions.byStrike.source", {
                share: share.format(source.share),
                expiry: describeExpiry(source.expiryDate, formatters.expiry),
                strike: formatters.strike.format(source.strike),
                value: format(source.value),
              })}
            </li>
          ))}
        </ol>
      </section>
    )
  );
}

function GammaAlongTheSpot({
  options,
  underlyingSymbol,
  deltaLimit,
}: Readonly<{ options: readonly HeldOption[]; underlyingSymbol: string; deltaLimit: number | null }>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const format = useGreekFormat("gamma");
  const language = formatters.amount.resolvedOptions().locale;
  const move = new Intl.NumberFormat(language, { style: "percent", signDisplay: "exceptZero" });
  const share = new Intl.NumberFormat(language, { style: "percent", maximumFractionDigits: 0 });
  const levels = gammaAlongTheSpotOf(options);
  const danger = gammaDangerOf(options);
  const largest = Math.max(...levels.map((level) => Math.abs(level.gamma)));
  const heightOf = (level: GammaLevel) => (largest > 0 ? (Math.abs(level.gamma) / largest) * 100 : 0);
  return (
    <section className="book-greeks-danger" aria-label={t("positions.byStrike.danger.title")}>
      <h4 className="provider-section-title">{t("positions.byStrike.danger.title")}</h4>
      <p role="note">
        {danger
          ? t("positions.byStrike.danger.short", {
              spot: formatters.amount.format(Math.round(danger.spot)),
              move: move.format(danger.spotMovePercent / 100),
              delta: format(danger.gamma),
              underlying: underlyingSymbol,
              dollars: formatters.compactAmount.format(danger.dollarsToHedge),
              expiry: describeExpiry(danger.expiryDate, formatters.expiry),
            })
          : t("positions.byStrike.danger.none")}
        {danger && deltaLimit !== null && (
          <> {t("positions.byStrike.danger.ofTheLimit", { share: share.format(danger.dollarsToHedge / deltaLimit) })}</>
        )}
      </p>
      <ol className="book-greeks-levels">
        {levels.map((level) => (
          <li key={level.spotMovePercent} data-sign={signOf(level.gamma)}>
            <span className="book-greeks-bar" aria-hidden="true">
              <span style={{ height: `${heightOf(level)}%` }} />
            </span>
            <span>{format(level.gamma)}</span>
            <span className="book-greeks-move">{move.format(level.spotMovePercent / 100)}</span>
          </li>
        ))}
      </ol>
    </section>
  );
}

export function deltaLimitOf(desk: DeskQuotingMessage | null): number | null {
  return desk ? Number(desk.MaximumNetDollarDeltaPerUnderlying) : null;
}

type BookGreeksProps = { underlyingSymbol: string; deltaLimit: number | null };

function GreeksOf({
  underlyingSymbol,
  positions,
  deltaLimit,
}: Readonly<BookGreeksProps & { positions: readonly DeskPosition[] }>) {
  const { t } = useTranslation();
  const [greek, setGreek] = useState<BookGreek>("gamma");
  const now = useDeskClock().now();
  const { held, valued, feeds } = useChainsOfTheBook(underlyingSymbol, positions, now);
  const options = heldOptionsOf(valued, now);
  const heldCount = held.reduce((count, chain) => count + chain.positions.length, 0);
  if (heldCount === 0) {
    return <p className="panel-hint">{t("station.noPosition", { underlying: underlyingSymbol })}</p>;
  }
  return (
    <div className="book-greeks">
      {feeds}
      {options.length === 0 ? (
        <p className="panel-hint">{t("positions.ladder.waiting")}</p>
      ) : (
        <>
          <ToggleGroup
            type="single"
            value={greek}
            onValueChange={(value) => {
              if (value) {
                setGreek(value as BookGreek);
              }
            }}
            aria-label={t("positions.byStrike.greek")}
            className="inspector-tabs book-greeks-choice"
          >
            {bookGreeks.map((offered) => (
              <ToggleGroupItem key={offered} value={offered} className="inspector-tab">
                {t(`positions.byStrike.${offered}`)}
              </ToggleGroupItem>
            ))}
          </ToggleGroup>
          {options.length < heldCount && (
            <p className="panel-hint" role="status">
              {t("positions.byStrike.missing", { count: heldCount - options.length })}
            </p>
          )}
          <div className="book-greeks-parts">
            <div className="book-greeks-scroll">
              <GreekMapTable options={options} greek={greek} spot={options[0]?.spot ?? 0} />
            </div>
            <div className="book-greeks-reading">
              {greek === "gamma" && (
                <GammaAlongTheSpot options={options} underlyingSymbol={underlyingSymbol} deltaLimit={deltaLimit} />
              )}
              <MainSources options={options} greek={greek} />
            </div>
          </div>
        </>
      )}
    </div>
  );
}

export function BookGreeks({ underlyingSymbol, deltaLimit }: Readonly<BookGreeksProps>) {
  const { t } = useTranslation();
  const { data, isError, isLoading } = useDeskPositions();
  if (isError) {
    return (
      <EmptyState
        tone="error"
        icon={<CloudOffIcon size={18} />}
        title={t("positions.unavailable")}
        hint={t("positions.unavailableHint", { seconds: positionsRefreshInMilliseconds / 1_000 })}
      />
    );
  }
  if (isLoading) {
    return <LoadingState label={t("positions.loading")} />;
  }
  return (
    <GreeksOf
      key={underlyingSymbol}
      underlyingSymbol={underlyingSymbol}
      positions={data ?? []}
      deltaLimit={deltaLimit}
    />
  );
}

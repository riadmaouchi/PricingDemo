import type { TraderBoard } from "@pricing/desk-kit/chains/traderBoard";
import type { ShownStreamStatus } from "@pricing/desk-kit/chains/useOptionChainStream";
import { providersOf } from "@pricing/desk-kit/desk/providerCatalog";
import { venueOptionQuotesLinesOf, venueSpotLinesOf } from "@pricing/desk-kit/desk/spotIndex";
import { describeVenues, useVenueHealth } from "@pricing/desk-kit/desk/venueHealth";
import { useTranslation } from "react-i18next";
import { deskVersion } from "./deskVersion";

type StatusBarProps = {
  status: ShownStreamStatus;
  board: TraderBoard | null;
  now: number;
  underlyingSymbol?: string;
  onOpenMarkets?: () => void;
  readVenueHealth?: typeof describeVenues;
};

function VenueCoverage({
  underlyingSymbol,
  now,
  onOpenMarkets,
  readVenueHealth,
}: Readonly<{
  underlyingSymbol: string;
  now: number;
  onOpenMarkets: () => void;
  readVenueHealth: typeof describeVenues;
}>) {
  const { t } = useTranslation();
  const health = useVenueHealth(underlyingSymbol, readVenueHealth).data ?? [];
  const spots = venueSpotLinesOf(providersOf("spot"), health, now);
  const options = venueOptionQuotesLinesOf(providersOf("listings"), health, now);
  const freshSpots = spots.filter((line) => line.state === "contributes").length;
  const freshOptions = options.filter((line) => line.state === "fresh").length;
  const isComplete = freshSpots === spots.length && freshOptions === options.length;
  return (
    <button
      type="button"
      className={`status-bar-item status-bar-link ${isComplete ? "status-bar-item--streaming" : "status-bar-item--reconnecting"}`}
      title={t("markets.openMarkets")}
      onClick={onOpenMarkets}
    >
      <span className="status-dot" aria-hidden="true" />
      {t("markets.coverage", {
        fresh: freshSpots,
        total: spots.length,
        optionsFresh: freshOptions,
        optionsTotal: options.length,
      })}
    </button>
  );
}

export function StatusBar({
  status,
  board,
  now,
  underlyingSymbol,
  onOpenMarkets,
  readVenueHealth = describeVenues,
}: Readonly<StatusBarProps>) {
  const { t } = useTranslation();
  return (
    <footer className="status-bar">
      <span className={`status-bar-item status-bar-item--${status}`}>
        <span className="status-dot" aria-hidden="true" />
        {t(`stream.${status}`)}
      </span>
      {board && (
        <>
          <span className="status-bar-item">{t("statusBar.sequence", { sequence: board.Sequence })}</span>
          <span className="status-bar-item">
            {t("statusBar.valuedAgo", { milliseconds: Math.max(0, now - board.ValuedAtUnixMilliseconds) })}
          </span>
          <span className="status-bar-item">
            {t("statusBar.parameters", { version: board.PricingParametersVersion })}
          </span>
        </>
      )}
      <span className="status-bar-spacer" />
      {underlyingSymbol && onOpenMarkets && (
        <VenueCoverage
          underlyingSymbol={underlyingSymbol}
          now={now}
          onOpenMarkets={onOpenMarkets}
          readVenueHealth={readVenueHealth}
        />
      )}
      <span className="status-bar-item">{t("statusBar.model")}</span>
      <span className="status-bar-item">{t("statusBar.deskVersion", { version: deskVersion })}</span>
    </footer>
  );
}

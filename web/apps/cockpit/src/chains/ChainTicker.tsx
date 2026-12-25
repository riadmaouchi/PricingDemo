import { countdownLabel } from "@pricing/desk-kit/chains/ExpiryStrip";
import { expiryCountdownOf } from "@pricing/desk-kit/chains/expiryCalendar";
import { MarketHours } from "@pricing/desk-kit/chains/MarketHours";
import { boardAgeInSeconds, isBoardFrozenAt, spotAgeInSeconds } from "@pricing/desk-kit/chains/strikeRows";
import type { TraderBoard } from "@pricing/desk-kit/chains/traderBoard";
import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import { StarIcon } from "lucide-react";
import { lazy, type ReactNode, Suspense } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/ui/button";
import { PricingParametersTrigger } from "./PricingParametersTrigger";
import { SpotTickerButton } from "./SpotTickerButton";
import "./ChainTicker.css";

const PricingParametersMenu = lazy(() =>
  import("./PricingParametersMenu").then((module) => ({ default: module.PricingParametersMenu })),
);
const SpotIndexMenu = lazy(() => import("./SpotIndexMenu").then((module) => ({ default: module.SpotIndexMenu })));

export type SpotDirection = "up" | "down" | "flat";

const spotArrows: Readonly<Record<SpotDirection, string>> = { up: "▲ ", down: "▼ ", flat: "" };

type ChainTickerProps = {
  board: TraderBoard;
  now: number;
  expiryLabel: string;
  spotDirection: SpotDirection;
  isFavourite: boolean;
  onToggleFavourite: () => void;
  pricingParametersOf?: ((underlyingSymbol: string, expiryDate: string) => ReactNode) | undefined;
};

export function ChainTicker({
  board,
  now,
  expiryLabel,
  spotDirection,
  isFavourite,
  onToggleFavourite,
  pricingParametersOf,
}: Readonly<ChainTickerProps>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const isFrozen = isBoardFrozenAt(board, now);
  const freshness = (
    <div
      className={`ticker-item ${board.IsSpotStale || isFrozen ? "ticker-item--alert" : "ticker-item--ok"}`}
      {...(isFrozen ? { role: "alert" } : {})}
    >
      <span className="ticker-label">{t("board.freshness")}</span>
      <span className="ticker-value">
        {isFrozen
          ? t("board.frozen", { seconds: boardAgeInSeconds(board, now) })
          : t(board.IsSpotStale ? "board.stale" : "board.fresh", { seconds: spotAgeInSeconds(board, now) })}
      </span>
    </div>
  );
  return (
    <header className="ticker">
      <Button
        variant="ghost"
        size="icon-sm"
        aria-pressed={isFavourite}
        aria-label={isFavourite ? t("favourites.remove") : t("favourites.add")}
        onClick={onToggleFavourite}
      >
        <StarIcon className={isFavourite ? "fill-[var(--brand)] text-[var(--brand)]" : "text-muted-foreground"} />
      </Button>
      <div className="ticker-instrument">
        <span className="ticker-symbol">{board.UnderlyingSymbol}</span>
        <span className="ticker-expiry">
          {expiryLabel} · {countdownLabel(t, expiryCountdownOf(board.UnderlyingSymbol, board.ExpiryDate, now))}
        </span>
      </div>
      <Suspense
        fallback={
          <SpotTickerButton
            direction={spotDirection}
            arrow={spotArrows[spotDirection]}
            price={formatters.price.format(board.SpotPrice)}
            disabled
          />
        }
      >
        <SpotIndexMenu
          underlyingSymbol={board.UnderlyingSymbol}
          direction={spotDirection}
          arrow={spotArrows[spotDirection]}
          price={formatters.price.format(board.SpotPrice)}
        />
      </Suspense>
      {isFrozen ? (
        freshness
      ) : (
        <MarketHours underlyingSymbol={board.UnderlyingSymbol} now={now} className="ticker-item">
          {freshness}
        </MarketHours>
      )}
      <div className="ticker-item" title={t("board.forwardHelp")}>
        <span className="ticker-label">{t("board.forward")}</span>
        <span className="ticker-value" data-testid="forward">
          {Number.isFinite(board.Forward) ? formatters.price.format(board.Forward) : "—"}
        </span>
      </div>
      <div className="ticker-item">
        <span className="ticker-label">{t("board.modelVolatility")}</span>
        <span className="ticker-value" data-testid="model-volatility">
          {Number.isNaN(board.ModelVolatility) ? "—" : formatters.volatility.format(board.ModelVolatility)}
        </span>
      </div>
      {pricingParametersOf && (
        <Suspense fallback={<PricingParametersTrigger version={board.PricingParametersVersion} disabled />}>
          <PricingParametersMenu version={board.PricingParametersVersion}>
            {pricingParametersOf(board.UnderlyingSymbol, board.ExpiryDate)}
          </PricingParametersMenu>
        </Suspense>
      )}
      {board.IsExpired && <span className="badge badge--alert">{t("board.expired")}</span>}
      <div className="ticker-item">
        <span className="ticker-label">{t("board.options")}</span>
        <span className="ticker-value">{board.Composition.OptionIds.length}</span>
      </div>
    </header>
  );
}

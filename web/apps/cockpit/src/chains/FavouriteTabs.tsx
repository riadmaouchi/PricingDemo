import { describeExpiry } from "@pricing/desk-kit/chains/expiryCalendar";
import type { ChainSelection } from "@pricing/desk-kit/chains/useOptionChainStream";
import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import { StarIcon, XIcon } from "lucide-react";
import { useEffect } from "react";
import { useTranslation } from "react-i18next";
import { favouriteKey } from "./favouriteChains";
import type { FavouriteSpot } from "./useFavouriteSpots";

export function favouriteShortcutIndex(
  event: Pick<KeyboardEvent, "key" | "metaKey" | "ctrlKey" | "altKey">,
): number | null {
  if (!(event.metaKey || event.ctrlKey) || event.altKey || !/^[1-9]$/.test(event.key)) {
    return null;
  }
  return Number(event.key) - 1;
}

type FavouriteTabsProps = {
  favourites: ChainSelection[];
  current: ChainSelection;
  spots: Record<string, FavouriteSpot>;
  onOpen: (chain: ChainSelection) => void;
  onRemove: (chain: ChainSelection) => void;
};

export function FavouriteTabs({ favourites, current, spots, onOpen, onRemove }: Readonly<FavouriteTabsProps>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();

  useEffect(() => {
    const openByShortcut = (event: KeyboardEvent) => {
      const index = favouriteShortcutIndex(event);
      const favourite = index === null ? undefined : favourites[index];
      if (favourite) {
        event.preventDefault();
        onOpen(favourite);
      }
    };
    window.addEventListener("keydown", openByShortcut);
    return () => window.removeEventListener("keydown", openByShortcut);
  }, [favourites, onOpen]);

  return (
    <nav className="favourite-tabs" aria-label={t("favourites.list")}>
      <span className="favourite-tabs-title" title={favourites.length === 0 ? t("favourites.hint") : undefined}>
        <StarIcon className="size-3.5 fill-current" aria-hidden="true" />
        {t("favourites.title")}
      </span>
      {favourites.length === 0 && <span className="favourite-tabs-hint">{t("favourites.hint")}</span>}
      <ul className="favourite-tab-list">
        {favourites.map((favourite, index) => {
          const key = favouriteKey(favourite);
          const spot = spots[key];
          const isCurrent = key === favouriteKey(current);
          const label = `${favourite.underlyingSymbol} ${describeExpiry(favourite.expiryDate, formatters.expiry)}`;
          return (
            <li key={key} className={isCurrent ? "favourite-tab favourite-tab--active" : "favourite-tab"}>
              <button
                type="button"
                aria-current={isCurrent ? "true" : undefined}
                title={index < 9 ? t("favourites.shortcut", { chain: label, position: index + 1 }) : label}
                className="favourite-tab-open"
                onClick={() => onOpen(favourite)}
              >
                <span className="favourite-tab-symbol">{favourite.underlyingSymbol}</span>{" "}
                <span className="favourite-tab-expiry">{describeExpiry(favourite.expiryDate, formatters.expiry)}</span>{" "}
                <span
                  className={`favourite-tab-spot favourite-tab-spot--${spot?.direction ?? "flat"}${spot?.isSpotStale ? " favourite-tab-spot--stale" : ""}`}
                  data-testid={`favourite-spot-${key}`}
                >
                  {spot ? formatters.price.format(spot.spotPrice) : "…"}
                </span>
              </button>
              <button
                type="button"
                className="favourite-tab-remove"
                aria-label={t("favourites.removeTab", { chain: label })}
                onClick={() => onRemove(favourite)}
              >
                <XIcon className="size-3" />
              </button>
            </li>
          );
        })}
      </ul>
    </nav>
  );
}

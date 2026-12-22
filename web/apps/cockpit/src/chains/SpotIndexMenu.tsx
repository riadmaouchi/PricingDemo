import { SpotIndexTable } from "@pricing/desk-kit/desk/MarketTables";
import { useVenueHealth } from "@pricing/desk-kit/desk/venueHealth";
import { useDeskClock } from "@pricing/desk-kit/shell/deskClock";
import { useTranslation } from "react-i18next";
import { Popover, PopoverContent, PopoverTrigger } from "@/components/ui/popover";
import { SpotTickerButton } from "./SpotTickerButton";

type SpotIndexMenuProps = { underlyingSymbol: string; direction: string; arrow: string; price: string };

export function SpotIndexMenu({ underlyingSymbol, direction, arrow, price }: Readonly<SpotIndexMenuProps>) {
  return (
    <Popover>
      <PopoverTrigger asChild>
        <SpotTickerButton direction={direction} arrow={arrow} price={price} />
      </PopoverTrigger>
      <PopoverContent align="start" className="spot-index-popover">
        <SpotIndexPopover underlyingSymbol={underlyingSymbol} />
      </PopoverContent>
    </Popover>
  );
}

function SpotIndexPopover({ underlyingSymbol }: Readonly<{ underlyingSymbol: string }>) {
  const { t } = useTranslation();
  const clock = useDeskClock();
  const venueHealth = useVenueHealth(underlyingSymbol);
  return (
    <section aria-label={t("markets.spotIndex")}>
      <h3 className="panel-title">
        {t("markets.spotIndex")} · {underlyingSymbol}
      </h3>
      <SpotIndexTable health={venueHealth.data ?? []} now={clock.now()} />
    </section>
  );
}

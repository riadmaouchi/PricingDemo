import { CloudOffIcon } from "lucide-react";
import { useTranslation } from "react-i18next";
import { EmptyState } from "@/components/kit/EmptyState";
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card";
import { useDeskClock } from "../shell/deskClock";
import { MarketDataProviders } from "./MarketDataProviders";
import { OptionQuotesTable, SpotIndexTable } from "./MarketTables";
import { describeVenues, useVenueHealth } from "./venueHealth";

type MarketsViewProps = { underlyingSymbol: string; readVenueHealth?: typeof describeVenues };

export function MarketsView({ underlyingSymbol, readVenueHealth = describeVenues }: Readonly<MarketsViewProps>) {
  const { t } = useTranslation();
  const venueHealth = useVenueHealth(underlyingSymbol, readVenueHealth);
  const now = useDeskClock().now();
  return (
    <div className="markets-view">
      <div className="markets-view-tables">
        <Card size="sm" role="region" aria-label={t("markets.spotIndex")}>
          <CardHeader>
            <CardTitle className="panel-title">
              {t("markets.spotIndex")} · {underlyingSymbol}
            </CardTitle>
            <CardDescription>{t("markets.spotIndexHint")}</CardDescription>
          </CardHeader>
          <CardContent>
            {venueHealth.isError && (
              <EmptyState
                tone="error"
                icon={<CloudOffIcon size={18} />}
                title={t("markets.unavailable")}
                hint={t("markets.unavailableHint")}
              />
            )}
            {!venueHealth.isError && <SpotIndexTable health={venueHealth.data ?? []} now={now} />}
          </CardContent>
        </Card>
        <Card size="sm" role="region" aria-label={t("markets.optionQuotes")}>
          <CardHeader>
            <CardTitle className="panel-title">
              {t("markets.optionQuotes")} · {underlyingSymbol}
            </CardTitle>
            <CardDescription>{t("markets.optionQuotesHint")}</CardDescription>
          </CardHeader>
          <CardContent>
            <OptionQuotesTable health={venueHealth.data ?? []} now={now} />
          </CardContent>
        </Card>
      </div>
      <MarketDataProviders sections={["listings", "volatility", "rates"]} readVenueHealth={readVenueHealth} />
    </div>
  );
}

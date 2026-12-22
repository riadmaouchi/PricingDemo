import { readFromGateway } from "@pricing/desk-kit/gateway/gatewayRequests";
import { useQuery } from "@tanstack/react-query";
import { lazy, Suspense, useState } from "react";
import { useTranslation } from "react-i18next";
import { ToggleGroup, ToggleGroupItem } from "@/components/ui/toggle-group";

const InstrumentsGrid = lazy(() => import("./InstrumentsGrid"));
const everyUnderlying = "*";

export function InstrumentsBrowser() {
  const { t } = useTranslation();
  const [underlying, setUnderlying] = useState(everyUnderlying);
  const underlyings = useQuery({
    queryKey: ["underlyings", "all"],
    queryFn: () => readFromGateway<string[]>("/api/instruments/underlyings?limit=100"),
    staleTime: 60_000,
  });
  return (
    <section className="board">
      <header className="ticker">
        <ToggleGroup
          type="single"
          size="sm"
          variant="outline"
          value={underlying}
          onValueChange={(value) => {
            if (value) {
              setUnderlying(value);
            }
          }}
          aria-label={t("referential.filter")}
          className="flex-wrap"
        >
          <ToggleGroupItem value={everyUnderlying}>{t("referential.all")}</ToggleGroupItem>
          {(underlyings.data ?? []).map((symbol) => (
            <ToggleGroupItem key={symbol} value={symbol} className="font-mono">
              {symbol}
            </ToggleGroupItem>
          ))}
        </ToggleGroup>
        <span className="panel-hint">{t("referential.paging")}</span>
      </header>
      <div className="board-grid">
        <Suspense fallback={<div className="grid-skeleton" />}>
          <InstrumentsGrid underlyingSymbol={underlying === everyUnderlying ? null : underlying} />
        </Suspense>
      </div>
    </section>
  );
}

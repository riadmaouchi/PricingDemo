import { readFromGateway } from "@pricing/desk-kit/gateway/gatewayRequests";
import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import type { QuoteStreamMessage } from "@pricing/desk-kit/quotes/quoteStreams";
import { useQuery } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/ui/button";
import { type DeskPosition, deskPositionsPath } from "../positions/positionMarks";
import { inventorySkewOf } from "./inventorySkewTicks";

export function InventorySkew({
  stream,
  onSkew,
}: Readonly<{ stream: QuoteStreamMessage; onSkew: (skewInTicks: number) => void }>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const positions = useQuery({
    queryKey: ["desk-positions", stream.UnderlyingSymbol],
    queryFn: () => readFromGateway<DeskPosition[]>(deskPositionsPath(stream.UnderlyingSymbol)),
    staleTime: 10_000,
  });
  const held = positions.data?.find((position) => position.optionId === stream.OptionId)?.netQuantity ?? 0;
  if (held === 0) {
    return null;
  }
  const suggested = inventorySkewOf(held);
  return (
    <p className="request-detail-context">
      {t("blotter.inventory", { quantity: formatters.amount.format(held), skew: suggested })}{" "}
      {stream.Mode !== "Manual" && stream.SkewInTicks !== suggested && (
        <Button size="sm" variant="ghost" onClick={() => onSkew(suggested)}>
          {t("blotter.applyInventorySkew", { skew: suggested })}
        </Button>
      )}
    </p>
  );
}

import type { OwnRequest } from "./OwnTrades";

export const outcomeFilters = ["all", "Traded", "Rejected", "Cancelled", "Expired"] as const;
export type OutcomeFilter = (typeof outcomeFilters)[number];

export function filteredBy(requests: readonly OwnRequest[], filter: OutcomeFilter): OwnRequest[] {
  return filter === "all" ? [...requests] : requests.filter((request) => request.outcome === filter);
}

const csvField = (value: string | number | null) => {
  const text = value === null ? "" : String(value);
  return /[",\n\r]/.test(text) ? `"${text.replaceAll('"', '""')}"` : text;
};

const legsOf = (request: OwnRequest) =>
  request.legs
    .map(
      (leg) =>
        `${leg.direction === "Sell" ? "-" : "+"}${leg.ratio} ${leg.underlyingSymbol} ${leg.expiryDate} ${leg.strike} ${leg.right}`,
    )
    .join(" / ");

export function csvOf(
  requests: readonly OwnRequest[],
  readableReasonOf: (reason: string | null) => string = (reason) => reason ?? "",
): string {
  const header = ["settled_at", "strategy", "legs", "quantity", "outcome", "side", "price", "trade_id", "reason"];
  const rows = requests.map((request) =>
    [
      request.settledAt,
      request.strategyName,
      legsOf(request),
      request.quantity,
      request.outcome,
      request.tradeSide,
      request.tradePrice,
      request.tradeId,
      request.rejectionReason === null ? null : readableReasonOf(request.rejectionReason),
    ]
      .map(csvField)
      .join(","),
  );
  return `${[header.join(","), ...rows].join("\r\n")}\r\n`;
}

export function exportFileNameOf(todayIso: string): string {
  return `my-trades-${todayIso}.csv`;
}

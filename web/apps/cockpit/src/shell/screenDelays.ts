import type { TraderBoard } from "@pricing/desk-kit/chains/traderBoard";

export type ScreenDelay = { since: "spot" | "valuation"; seconds: number };

type TimedBoard = Pick<
  TraderBoard,
  "UnderlyingSymbol" | "ExpiryDate" | "ValuedAtUnixMilliseconds" | "SpotQuotedAtUnixMilliseconds"
>;

const clockReadings = 3;

export function screenDelaysOf(previous: TimedBoard | null, shown: TimedBoard, shownAt: number): ScreenDelay[] {
  if (previous?.UnderlyingSymbol !== shown.UnderlyingSymbol || previous.ExpiryDate !== shown.ExpiryDate) {
    return [];
  }
  const delaySince = (since: ScreenDelay["since"], before: number, instant: number): ScreenDelay[] =>
    instant > before ? [{ since, seconds: Math.max(0, shownAt - instant) / 1_000 }] : [];
  return [
    ...delaySince("spot", previous.SpotQuotedAtUnixMilliseconds, shown.SpotQuotedAtUnixMilliseconds),
    ...delaySince("valuation", previous.ValuedAtUnixMilliseconds, shown.ValuedAtUnixMilliseconds),
  ];
}

export async function gatewayClockLead(now: () => number, readGatewayTime: () => Promise<number>): Promise<number> {
  let shortestRoundTrip = Number.POSITIVE_INFINITY;
  let lead = 0;
  for (let reading = 0; reading < clockReadings; reading++) {
    const askedAt = now();
    const gatewayTime = await readGatewayTime();
    const answeredAt = now();
    if (answeredAt - askedAt < shortestRoundTrip) {
      shortestRoundTrip = answeredAt - askedAt;
      lead = gatewayTime - (askedAt + answeredAt) / 2;
    }
  }
  return lead;
}

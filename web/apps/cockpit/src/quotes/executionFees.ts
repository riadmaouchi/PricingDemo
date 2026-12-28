import type { DeskHedgeMessage } from "@pricing/desk-kit/wire/deskWire.generated";

export function feesInBasisPointsOf(fees: number, units: number, price: number): number | null {
  const notional = units * price;
  return notional > 0 ? (fees / notional) * 10_000 : null;
}

export function hedgesWithFeesOf(hedges: readonly DeskHedgeMessage[] | null): DeskHedgeMessage[] {
  return (hedges ?? []).filter((hedge) => hedge.Shares.length > 0);
}

export function totalFeesOf(hedges: readonly DeskHedgeMessage[]): number {
  return hedges.reduce((total, hedge) => total + Number(hedge.Fees), 0);
}

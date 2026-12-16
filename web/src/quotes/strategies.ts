import type { ClientSide, QuotedOptionRequest } from "./quoteStreams";

export type ListedStrike = {
  strike: number;
  callOptionId: string | null;
  putOptionId: string | null;
};

export type StrategyKind = "Option" | "CallSpread" | "PutSpread" | "Straddle" | "Strangle" | "Butterfly" | "Calendar";

const strategyKinds: StrategyKind[] = [
  "Option",
  "CallSpread",
  "PutSpread",
  "Straddle",
  "Strangle",
  "Butterfly",
  "Calendar",
];

export type LaterExpiryOption = {
  optionId: string;
  expiryDate: string;
};

export type StrategyLegRequest = {
  optionId: string;
  strike: number;
  right: "Call" | "Put";
  ratio: number;
  direction: ClientSide;
  expiryDate?: string;
};

export const strategyNames: Record<StrategyKind, string> = {
  Option: "Option",
  CallSpread: "Call spread",
  PutSpread: "Put spread",
  Straddle: "Straddle",
  Strangle: "Strangle",
  Butterfly: "Butterfly",
  Calendar: "Calendar",
};

function legOf(
  listed: ListedStrike | undefined,
  right: "Call" | "Put",
  ratio: number,
  direction: ClientSide,
): StrategyLegRequest | null {
  const optionId = right === "Call" ? listed?.callOptionId : listed?.putOptionId;
  return listed && optionId ? { optionId, strike: listed.strike, right, ratio, direction } : null;
}

function allLegs(legs: (StrategyLegRequest | null)[]): StrategyLegRequest[] | null {
  return legs.every((leg) => leg !== null) ? (legs as StrategyLegRequest[]) : null;
}

export function strategyLegsOf(
  kind: StrategyKind,
  option: QuotedOptionRequest,
  laterExpiryOption: LaterExpiryOption | null = null,
): StrategyLegRequest[] | null {
  const strikes = [...(option.chainStrikes ?? [])].sort((left, right) => left.strike - right.strike);
  const index = strikes.findIndex((listed) => listed.strike === option.strike);
  const [below, at, above] = [strikes[index - 1], strikes[index], strikes[index + 1]];
  if (index < 0) {
    return null;
  }
  switch (kind) {
    case "Option":
      return [{ optionId: option.optionId, strike: option.strike, right: option.right, ratio: 1, direction: "Buy" }];
    case "CallSpread":
      return allLegs([legOf(at, "Call", 1, "Buy"), legOf(above, "Call", 1, "Sell")]);
    case "PutSpread":
      return allLegs([legOf(at, "Put", 1, "Buy"), legOf(below, "Put", 1, "Sell")]);
    case "Straddle":
      return allLegs([legOf(at, "Call", 1, "Buy"), legOf(at, "Put", 1, "Buy")]);
    case "Strangle":
      return allLegs([legOf(below, "Put", 1, "Buy"), legOf(above, "Call", 1, "Buy")]);
    case "Calendar":
      return laterExpiryOption
        ? [
            {
              optionId: option.optionId,
              strike: option.strike,
              right: option.right,
              ratio: 1,
              direction: "Sell",
              expiryDate: option.expiryDate,
            },
            {
              optionId: laterExpiryOption.optionId,
              strike: option.strike,
              right: option.right,
              ratio: 1,
              direction: "Buy",
              expiryDate: laterExpiryOption.expiryDate,
            },
          ]
        : null;
    case "Butterfly":
      return allLegs([
        legOf(below, option.right, 1, "Buy"),
        legOf(at, option.right, 2, "Sell"),
        legOf(above, option.right, 1, "Buy"),
      ]);
  }
}

export function availableStrategyKinds(
  option: QuotedOptionRequest,
  laterExpiryOption: LaterExpiryOption | null = null,
): StrategyKind[] {
  return strategyKinds.filter((kind) => strategyLegsOf(kind, option, laterExpiryOption) !== null);
}

export type DescribedLeg = {
  strike: number | string;
  right: string;
  ratio: number;
  direction: string;
  expiryDate?: string | null | undefined;
};

export function describeLegs(
  legs: readonly DescribedLeg[],
  formatStrike: (strike: number) => string,
  formatExpiry: (expiryDate: string) => string = (expiryDate) => expiryDate,
): string {
  const spansSeveralExpiries = new Set(legs.map((leg) => leg.expiryDate ?? "")).size > 1;
  return legs
    .map((leg) => {
      const sign = leg.direction === "Buy" ? "+" : "−";
      const expiry = spansSeveralExpiries && leg.expiryDate ? [formatExpiry(leg.expiryDate)] : [];
      const right = leg.right === "Call" ? "C" : "P";
      return [`${sign}${leg.ratio}`, ...expiry, formatStrike(Number(leg.strike)), right].join(" ");
    })
    .join(" / ");
}

export const widgetKinds = [
  "chain",
  "smile",
  "sheets",
  "quoteRequests",
  "positions",
  "markets",
  "ownTrades",
  "portfolio",
  "openRequests",
  "ticket",
  "underlyingPositions",
  "greeks",
  "nearExpiries",
  "result",
  "hedges",
  "risk",
  "alerts",
] as const;

export type WidgetKind = (typeof widgetKinds)[number];

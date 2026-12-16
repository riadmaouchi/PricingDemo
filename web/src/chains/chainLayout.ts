import { useCallback, useEffect, useState } from "react";
import { defaultSignalThresholdInTicks, signalThresholdsInTicks } from "./marketPosition";
import type { OptionMeasure } from "./traderBoard";

export const chainLayoutStorageKey = "pricing-desk.chain-layout";

export const optionalColumnSets = [
  "signals",
  "quantities",
  "impliedVolatilities",
  "ticks",
  "delta",
  "greeks",
  "markVolatility",
  "deskFair",
] as const;
export type OptionalColumnSet = (typeof optionalColumnSets)[number];

const deskOnlyColumnSets: readonly OptionalColumnSet[] = ["deskFair"];

export function columnSetsOfferedTo(isDesk: boolean): readonly OptionalColumnSet[] {
  return isDesk ? optionalColumnSets : optionalColumnSets.filter((set) => !deskOnlyColumnSets.includes(set));
}

export type ChainColumn = OptionMeasure | "VersusMidInTicks" | "TradeSignal";

export type ChainLayout = {
  shownColumnSets: OptionalColumnSet[];
  isSmileShown: boolean;
  isInspectorShown: boolean;
  columnWidths: Record<string, number>;
  signalThresholdInTicks: number;
};

export const defaultChainLayout: ChainLayout = {
  shownColumnSets: ["signals", "quantities", "impliedVolatilities", "ticks", "delta"],
  isSmileShown: true,
  isInspectorShown: true,
  columnWidths: {},
  signalThresholdInTicks: defaultSignalThresholdInTicks,
};

const columnsOfSet: Record<OptionalColumnSet, ChainColumn[]> = {
  signals: ["TradeSignal"],
  quantities: ["BidAmount", "AskAmount"],
  impliedVolatilities: ["BidImpliedVolatility", "AskImpliedVolatility"],
  ticks: ["VersusMidInTicks"],
  delta: ["Delta"],
  greeks: ["Gamma", "Vega", "Theta"],
  markVolatility: ["MarkImpliedVolatility"],
  deskFair: ["DeskFairValue", "DeskVolatility"],
};

const callSideOrder: ChainColumn[] = [
  "MarkImpliedVolatility",
  "BidImpliedVolatility",
  "BidAmount",
  "BidPrice",
  "AskPrice",
  "AskAmount",
  "AskImpliedVolatility",
  "TheoreticalValue",
  "DeskFairValue",
  "DeskVolatility",
  "TradeSignal",
  "VersusMidInTicks",
  "Delta",
  "Gamma",
  "Vega",
  "Theta",
];

export function callSideColumns(shownColumnSets: readonly OptionalColumnSet[]): ChainColumn[] {
  const optional = new Set(Object.values(columnsOfSet).flat());
  const shown = new Set(shownColumnSets.flatMap((set) => columnsOfSet[set]));
  return callSideOrder.filter((column) => !optional.has(column) || shown.has(column));
}

export function putSideColumns(shownColumnSets: readonly OptionalColumnSet[]): ChainColumn[] {
  return [...callSideColumns(shownColumnSets)].reverse();
}

export function defaultWidthOf(column: ChainColumn): number {
  switch (column) {
    case "TheoreticalValue":
    case "DeskFairValue":
      return 96;
    case "BidPrice":
    case "AskPrice":
      return 88;
    case "VersusMidInTicks":
      return 58;
    case "BidAmount":
    case "AskAmount":
      return 66;
    case "TradeSignal":
      return 108;
    case "Delta":
      return 74;
    case "Gamma":
    case "Vega":
    case "Theta":
      return 88;
    default:
      return 68;
  }
}

function isChainLayout(value: unknown): value is Partial<ChainLayout> {
  return typeof value === "object" && value !== null;
}

export function readChainLayout(stored: string | null): ChainLayout {
  try {
    const parsed: unknown = JSON.parse(stored ?? "{}");
    if (!isChainLayout(parsed)) {
      return defaultChainLayout;
    }
    return {
      shownColumnSets: Array.isArray(parsed.shownColumnSets)
        ? parsed.shownColumnSets.filter((set): set is OptionalColumnSet => optionalColumnSets.includes(set))
        : defaultChainLayout.shownColumnSets,
      isSmileShown: typeof parsed.isSmileShown === "boolean" ? parsed.isSmileShown : true,
      isInspectorShown: typeof parsed.isInspectorShown === "boolean" ? parsed.isInspectorShown : true,
      signalThresholdInTicks: (signalThresholdsInTicks as readonly unknown[]).includes(parsed.signalThresholdInTicks)
        ? (parsed.signalThresholdInTicks as number)
        : defaultSignalThresholdInTicks,
      columnWidths:
        typeof parsed.columnWidths === "object" && parsed.columnWidths !== null
          ? Object.fromEntries(
              Object.entries(parsed.columnWidths).filter(
                (entry): entry is [string, number] => typeof entry[1] === "number" && entry[1] >= 40 && entry[1] <= 400,
              ),
            )
          : {},
    };
  } catch {
    return defaultChainLayout;
  }
}

export function useChainLayout() {
  const [layout, setLayout] = useState<ChainLayout>(() => {
    try {
      return readChainLayout(window.localStorage.getItem(chainLayoutStorageKey));
    } catch {
      return defaultChainLayout;
    }
  });
  useEffect(() => {
    try {
      window.localStorage.setItem(chainLayoutStorageKey, JSON.stringify(layout));
    } catch {
      return;
    }
  }, [layout]);
  const toggleColumnSet = useCallback(
    (set: OptionalColumnSet) =>
      setLayout((current) => ({
        ...current,
        shownColumnSets: current.shownColumnSets.includes(set)
          ? current.shownColumnSets.filter((shown) => shown !== set)
          : [...current.shownColumnSets, set],
      })),
    [],
  );
  const toggleSmile = useCallback(
    () => setLayout((current) => ({ ...current, isSmileShown: !current.isSmileShown })),
    [],
  );
  const toggleInspector = useCallback(
    () => setLayout((current) => ({ ...current, isInspectorShown: !current.isInspectorShown })),
    [],
  );
  const recordColumnWidths = useCallback(
    (widths: Record<string, number>) =>
      setLayout((current) => ({ ...current, columnWidths: { ...current.columnWidths, ...widths } })),
    [],
  );
  const resetColumnWidths = useCallback(() => setLayout((current) => ({ ...current, columnWidths: {} })), []);
  const chooseSignalThreshold = useCallback(
    (signalThresholdInTicks: number) => setLayout((current) => ({ ...current, signalThresholdInTicks })),
    [],
  );
  return {
    layout,
    toggleColumnSet,
    toggleSmile,
    toggleInspector,
    recordColumnWidths,
    resetColumnWidths,
    chooseSignalThreshold,
  };
}

import { useCallback, useEffect, useRef, useState } from "react";
import { readFromGateway, replaceOnGateway } from "../gateway/gatewayRequests";
import {
  deskPreferenceChannel,
  type PreferenceChannel,
  usePreferenceFromOtherTabs,
} from "../realtime/preferenceChannel";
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

const deskOnlyColumnSets: ReadonlySet<OptionalColumnSet> = new Set(["deskFair"]);

export const clientColumnSets: readonly OptionalColumnSet[] = optionalColumnSets.filter(
  (set) => !deskOnlyColumnSets.has(set),
);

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

export type ColumnFamily = "market" | "model" | "greeks";

const familyOfColumn: Record<ChainColumn, ColumnFamily> = {
  MarkImpliedVolatility: "market",
  BidImpliedVolatility: "market",
  BidAmount: "market",
  BidPrice: "market",
  AskPrice: "market",
  AskAmount: "market",
  AskImpliedVolatility: "market",
  MidImpliedVolatility: "market",
  BidVenue: "market",
  AskVenue: "market",
  TheoreticalValue: "model",
  DeskFairValue: "model",
  DeskVolatility: "model",
  ModelVolatility: "model",
  TradeSignal: "model",
  VersusMidInTicks: "model",
  TickSize: "model",
  Delta: "greeks",
  Gamma: "greeks",
  Vega: "greeks",
  Theta: "greeks",
  Rho: "greeks",
};

const columnsKeptWhenCollapsed: ReadonlySet<ChainColumn> = new Set([
  "BidPrice",
  "AskPrice",
  "TheoreticalValue",
  "Delta",
]);

export function columnFamilyOf(column: ChainColumn): ColumnFamily {
  return familyOfColumn[column];
}

export function isKeptWhenCollapsed(column: ChainColumn): boolean {
  return columnsKeptWhenCollapsed.has(column);
}

export function columnFamiliesOf(columns: readonly ChainColumn[]): { family: ColumnFamily; columns: ChainColumn[] }[] {
  const families: { family: ColumnFamily; columns: ChainColumn[] }[] = [];
  for (const column of columns) {
    const family = columnFamilyOf(column);
    const last = families.at(-1);
    if (last?.family === family) {
      last.columns.push(column);
    } else {
      families.push({ family, columns: [column] });
    }
  }
  return families;
}

const numericCharacterWidth = 8.4;
const cellPadding = 16;
const longestPriceText = "123 456,78";

const longestSignalText = "▼ Vente -99,9";

export const priceColumnWidth = Math.ceil(longestPriceText.length * numericCharacterWidth + cellPadding);

export const signalColumnWidth = Math.ceil(longestSignalText.length * numericCharacterWidth + cellPadding);

export function defaultWidthOf(column: ChainColumn): number {
  switch (column) {
    case "TheoreticalValue":
    case "DeskFairValue":
    case "BidPrice":
    case "AskPrice":
      return priceColumnWidth;
    case "VersusMidInTicks":
      return 58;
    case "BidAmount":
    case "AskAmount":
      return 66;
    case "TradeSignal":
      return signalColumnWidth;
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

export type ChainLayoutStore = {
  read: () => Promise<ChainLayout | null>;
  save: (layout: ChainLayout) => Promise<void>;
};

export const chainLayoutPath = "/bff/chain-layout";

export const gatewayChainLayoutStore: ChainLayoutStore = {
  read: async () => {
    const saved: unknown = await readFromGateway(chainLayoutPath);
    const isSavedLayout =
      typeof saved === "object" &&
      saved !== null &&
      Array.isArray((saved as { shownColumnSets?: unknown }).shownColumnSets);
    return isSavedLayout ? readChainLayout(JSON.stringify(saved)) : null;
  },
  save: (layout) => replaceOnGateway(chainLayoutPath, layout),
};

export function readStoredChainLayout(): ChainLayout {
  try {
    return readChainLayout(window.localStorage.getItem(chainLayoutStorageKey));
  } catch {
    return defaultChainLayout;
  }
}

export const chainLayoutPreference = "chain-layout";

const chainLayoutFromAnotherTab = (value: unknown): ChainLayout | null =>
  typeof value === "object" && value !== null ? readChainLayout(JSON.stringify(value)) : null;

export function useChainLayout(
  store: ChainLayoutStore = gatewayChainLayoutStore,
  channel: PreferenceChannel = deskPreferenceChannel,
) {
  const [layout, setLayout] = useState<ChainLayout>(readStoredChainLayout);
  const isReadFromTheGateway = useRef(false);
  const changedBeforeTheAnswer = useRef<Partial<ChainLayout>>({});
  useEffect(() => {
    let isCurrent = true;
    store
      .read()
      .then((saved) => {
        if (!isCurrent) {
          return;
        }
        isReadFromTheGateway.current = true;
        if (saved === null) {
          store.save(readStoredChainLayout()).catch(() => {});
          return;
        }
        const changed = changedBeforeTheAnswer.current;
        setLayout({ ...saved, ...changed });
        if (Object.keys(changed).length > 0) {
          store.save({ ...saved, ...changed }).catch(() => {});
        }
      })
      .catch(() => {});
    return () => {
      isCurrent = false;
    };
  }, [store]);
  useEffect(() => {
    try {
      window.localStorage.setItem(chainLayoutStorageKey, JSON.stringify(layout));
    } catch {
      return;
    }
  }, [layout]);
  const changeLayout = useCallback(
    (change: (current: ChainLayout) => Partial<ChainLayout>) =>
      setLayout((current) => {
        const changed = change(current);
        const next = { ...current, ...changed };
        if (isReadFromTheGateway.current) {
          store.save(next).catch(() => {});
        } else {
          changedBeforeTheAnswer.current = { ...changedBeforeTheAnswer.current, ...changed };
        }
        channel.announce(chainLayoutPreference, next);
        return next;
      }),
    [store, channel],
  );
  usePreferenceFromOtherTabs(chainLayoutPreference, chainLayoutFromAnotherTab, setLayout, channel);
  const toggleColumnSet = useCallback(
    (set: OptionalColumnSet) =>
      changeLayout((current) => ({
        shownColumnSets: current.shownColumnSets.includes(set)
          ? current.shownColumnSets.filter((shown) => shown !== set)
          : [...current.shownColumnSets, set],
      })),
    [changeLayout],
  );
  const toggleSmile = useCallback(
    () => changeLayout((current) => ({ isSmileShown: !current.isSmileShown })),
    [changeLayout],
  );
  const toggleInspector = useCallback(
    () => changeLayout((current) => ({ isInspectorShown: !current.isInspectorShown })),
    [changeLayout],
  );
  const recordColumnWidths = useCallback(
    (widths: Record<string, number>) =>
      changeLayout((current) => ({ columnWidths: { ...current.columnWidths, ...widths } })),
    [changeLayout],
  );
  const resetColumnWidths = useCallback(() => changeLayout(() => ({ columnWidths: {} })), [changeLayout]);
  const chooseSignalThreshold = useCallback(
    (signalThresholdInTicks: number) => changeLayout(() => ({ signalThresholdInTicks })),
    [changeLayout],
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

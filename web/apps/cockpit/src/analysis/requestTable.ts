import {
  aggregationFn_mean,
  aggregationFn_sum,
  columnGroupingFeature,
  constructAggregationFn,
  createColumnHelper,
  createGroupedRowModel,
  createSortedRowModel,
  rowAggregationFeature,
  rowSortingFeature,
  sortFn_basic,
  tableFeatures,
} from "@tanstack/react-table";
import type { AnalysedRequest } from "./settledRequests";

const sumOfKnownAmounts = constructAggregationFn({
  aggregate: ({ rows, getValue }): number | null => {
    const known = rows.map((row) => getValue(row)).filter((value): value is number => typeof value === "number");
    return known.length === 0 ? null : known.reduce((total, value) => total + value, 0);
  },
});

export const requestTableFeatures = tableFeatures({
  columnGroupingFeature,
  rowAggregationFeature,
  rowSortingFeature,
  groupedRowModel: createGroupedRowModel(),
  sortedRowModel: createSortedRowModel(),
  sortFns: { basic: sortFn_basic },
  aggregationFns: { mean: aggregationFn_mean, sum: aggregationFn_sum, sumOfKnownAmounts },
});

const helper = createColumnHelper<typeof requestTableFeatures, AnalysedRequest>();

const everyRequestOfTheGroup = Number.POSITIVE_INFINITY;

export const requestMeasures = ["requests", "traded", "hitRatio", "contracts", "markOut"] as const;

export type RequestMeasure = (typeof requestMeasures)[number];

const measured = { maxAggregationDepth: everyRequestOfTheGroup, sortFn: "basic", sortDescFirst: true } as const;

export const requestColumns = helper.columns([
  helper.accessor("client", {}),
  helper.accessor("underlying", {}),
  helper.accessor("expiry", {}),
  helper.accessor("strategy", {}),
  helper.accessor("outcome", {}),
  helper.accessor(() => 1, { id: "requests", aggregationFn: "sum", ...measured }),
  helper.accessor("traded", { aggregationFn: "sum", ...measured }),
  helper.accessor("traded", { id: "hitRatio", aggregationFn: "mean", ...measured }),
  helper.accessor("contracts", { aggregationFn: "sum", ...measured }),
  helper.accessor("markOut", { aggregationFn: "sumOfKnownAmounts", ...measured }),
]);

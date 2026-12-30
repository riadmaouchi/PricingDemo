import { invokeOnOptionChainHub, optionChainConnection } from "@pricing/desk-kit/chains/optionChainHub";
import type * as Wire from "@pricing/desk-kit/wire/deskWire.generated";
import { keepPreviousData, useQuery } from "@tanstack/react-query";
import { isComplete, type SheetRow, type SheetRowValue, wireRowOf } from "./pricingSheet";

const refreshIntervalInMilliseconds = 1_000;

export type ValueRows = (rows: Wire.PricingSheetRowMessage[]) => Promise<SheetRowValue[]>;

export const valueSheetRows: ValueRows = async (rows) =>
  invokeOnOptionChainHub(await optionChainConnection.connected(), "ValueSheetRows", rows);

const termsOf = (row: Wire.PricingSheetRowMessage) => JSON.stringify(row);

export function useSheetValues(rows: readonly SheetRow[], valueRows: ValueRows) {
  const wireRows = rows.filter(isComplete).map(wireRowOf);
  const asked = [...new Map(wireRows.map((row) => [termsOf(row), row])).values()];
  const values = useQuery({
    queryKey: ["pricing-sheet-values", asked],
    queryFn: async () => {
      const valued = await valueRows(asked);
      return new Map(asked.map((row, index) => [termsOf(row), valued[index]]));
    },
    enabled: asked.length > 0,
    refetchInterval: refreshIntervalInMilliseconds,
    placeholderData: keepPreviousData,
  });
  return {
    values: rows.map((row) => (isComplete(row) ? values.data?.get(termsOf(wireRowOf(row))) : undefined)),
    isRefused: values.isError,
  };
}

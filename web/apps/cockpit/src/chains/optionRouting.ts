import { invokeOnOptionChainHub, optionChainConnection } from "@pricing/desk-kit/chains/optionChainHub";
import type { OptionRoutingMessage } from "@pricing/desk-kit/wire/deskWire.generated";

export type RoutedQuantity = {
  underlyingSymbol: string;
  expiryDate: string;
  optionId: string;
  isToBuy: boolean;
  quantity: string;
};

export async function describeOptionRoute(asked: RoutedQuantity): Promise<OptionRoutingMessage | null> {
  return invokeOnOptionChainHub(
    await optionChainConnection.connected(),
    "DescribeOptionRoute",
    asked.underlyingSymbol,
    asked.expiryDate,
    asked.optionId,
    asked.isToBuy,
    asked.quantity,
  );
}

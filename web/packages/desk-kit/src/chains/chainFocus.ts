import type { ChainSide } from "./ChainGrid";

export type ChosenOption = { strike: number; side: ChainSide };

export type OptionInFocus = ChosenOption & { underlyingSymbol: string; expiryDate: string };

export type ChainFocus = {
  options: readonly OptionInFocus[];
  onChooseOption: (option: OptionInFocus) => void;
};

export function optionsInFocusOn(
  options: readonly OptionInFocus[],
  chain: { UnderlyingSymbol: string; ExpiryDate: string },
): ChosenOption[] {
  return options
    .filter((option) => option.underlyingSymbol === chain.UnderlyingSymbol && option.expiryDate === chain.ExpiryDate)
    .map(({ strike, side }) => ({ strike, side }));
}

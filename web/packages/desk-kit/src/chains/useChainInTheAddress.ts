import { type Dispatch, type SetStateAction, useEffect, useRef, useState } from "react";
import { useLocation } from "wouter";
import type { ChainSelection } from "./useOptionChainStream";

type ChainAddress = {
  chainOf: (pathname: string) => ChainSelection | null;
  pathOf: (selection: ChainSelection) => string;
  isAddressed: (pathname: string) => boolean;
  firstChain: ChainSelection;
};

export function useChainInTheAddress({
  chainOf,
  pathOf,
  isAddressed,
  firstChain,
}: ChainAddress): [ChainSelection, Dispatch<SetStateAction<ChainSelection>>] {
  const [pathname, navigate] = useLocation();
  const addressed = chainOf(pathname);
  const addressedSymbol = addressed?.underlyingSymbol;
  const addressedExpiry = addressed?.expiryDate ?? "";
  const [selection, setSelection] = useState<ChainSelection>(() => addressed ?? firstChain);
  const ownNavigations = useRef(new Set<string>());
  const showsTheChain = isAddressed(pathname);

  useEffect(() => {
    if (ownNavigations.current.delete(pathname)) {
      return;
    }
    if (addressedSymbol) {
      setSelection((current) =>
        current.underlyingSymbol === addressedSymbol && current.expiryDate === addressedExpiry
          ? current
          : { underlyingSymbol: addressedSymbol, expiryDate: addressedExpiry },
      );
    }
  }, [pathname, addressedSymbol, addressedExpiry]);

  useEffect(() => {
    if (!showsTheChain) {
      return;
    }
    const path = pathOf(selection);
    if (path !== pathname && !ownNavigations.current.has(path)) {
      ownNavigations.current.add(path);
      navigate(path, { replace: addressedExpiry === "" });
    }
  }, [selection, showsTheChain, pathname, addressedExpiry, navigate, pathOf]);

  return [selection, setSelection];
}

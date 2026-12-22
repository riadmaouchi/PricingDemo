import { lazy, type ReactNode, Suspense } from "react";
import type { TraderBoard } from "../chains/traderBoard";
import type { ChainSelection } from "../chains/useOptionChainStream";
import { SimpleChain } from "./SimpleChain";

const PriceRequestBar = lazy(() => import("./PriceRequestBar").then((module) => ({ default: module.PriceRequestBar })));

type ClientTradePageProps = {
  board: TraderBoard | null;
  now: number;
  canRequestPrices: boolean;
  onShowChain: (chain: ChainSelection) => void;
  guide?: ReactNode;
};

export function ClientTradePage({ board, now, canRequestPrices, onShowChain, guide }: Readonly<ClientTradePageProps>) {
  return (
    <>
      {guide}
      {canRequestPrices && (
        <Suspense fallback={null}>
          <PriceRequestBar onShowChain={onShowChain} />
        </Suspense>
      )}
      <SimpleChain board={board} now={now} canRequestPrices={canRequestPrices} />
    </>
  );
}

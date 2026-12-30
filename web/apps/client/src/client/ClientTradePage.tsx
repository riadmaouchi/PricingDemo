import type { TraderBoard } from "@pricing/desk-kit/chains/traderBoard";
import type { ChainSelection } from "@pricing/desk-kit/chains/useOptionChainStream";
import { lazy, type ReactNode, Suspense } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/ui/button";
import { SimpleChain } from "./SimpleChain";
import { useKeptInTheBrowser } from "./useKeptInTheBrowser";
import "./ClientTradePage.css";

const PriceRequestBar = lazy(() => import("./PriceRequestBar").then((module) => ({ default: module.PriceRequestBar })));
const ChainHorizon = lazy(() => import("./ChainHorizon").then((module) => ({ default: module.ChainHorizon })));
const SimpleTrade = lazy(() => import("./SimpleTrade").then((module) => ({ default: module.SimpleTrade })));

export const tradeModeStorageKey = "mint-client.trade-mode";

const tradeModes = ["simple", "expert"] as const;

type TradeMode = (typeof tradeModes)[number];

const readTradeMode = (stored: string | null): TradeMode => (stored === JSON.stringify("simple") ? "simple" : "expert");

type ClientTradePageProps = {
  board: TraderBoard | null;
  now: number;
  canRequestPrices: boolean;
  onShowChain: (chain: ChainSelection) => void;
  offersSimpleMode?: boolean;
  guide?: ReactNode;
};

export function ClientTradePage({
  board,
  now,
  canRequestPrices,
  onShowChain,
  offersSimpleMode = false,
  guide,
}: Readonly<ClientTradePageProps>) {
  const { t } = useTranslation();
  const [mode, changeMode] = useKeptInTheBrowser(tradeModeStorageKey, readTradeMode);
  return (
    <>
      {guide}
      {offersSimpleMode && (
        <fieldset className="client-trade-mode" aria-label={t("client.tradeMode.title")}>
          {tradeModes.map((offered) => (
            <Button
              key={offered}
              type="button"
              size="sm"
              variant={mode === offered ? "secondary" : "outline"}
              aria-pressed={mode === offered}
              onClick={() => changeMode(() => offered)}
            >
              {t(`client.tradeMode.${offered}`)}
            </Button>
          ))}
        </fieldset>
      )}
      {offersSimpleMode && mode === "simple" ? (
        <Suspense fallback={<div className="grid-skeleton" />}>
          <SimpleTrade board={board} now={now} canRequestPrices={canRequestPrices} />
        </Suspense>
      ) : (
        <>
          {canRequestPrices && (
            <Suspense fallback={null}>
              <PriceRequestBar onShowChain={onShowChain} />
            </Suspense>
          )}
          {board && (
            <Suspense fallback={<div className="chain-horizon" />}>
              <ChainHorizon board={board} now={now} />
            </Suspense>
          )}
          <SimpleChain board={board} now={now} canRequestPrices={canRequestPrices} />
        </>
      )}
    </>
  );
}

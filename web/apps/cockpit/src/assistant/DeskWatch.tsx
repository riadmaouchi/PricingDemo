import { readStoredChainLayout } from "@pricing/desk-kit/chains/chainLayout";
import type { ChainSelection } from "@pricing/desk-kit/chains/useOptionChainStream";
import { useDeskLanguage } from "@pricing/desk-kit/i18n/deskLanguage";
import { useCallback, useEffect, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import { useTraderPresence } from "../shell/traderPresence";
import type { TraderFocus } from "./assistantAnswers";
import "./DeskWatch.css";

export const deskWatchStorageKey = "pricing-desk.assistant-watch";

type Look = (focus: TraderFocus) => Promise<void>;

function LooksWhileTheTraderIsPresent({
  look,
  chains,
  secondsBetweenLooks,
}: Readonly<{ look: Look; chains: readonly ChainSelection[]; secondsBetweenLooks: number }>) {
  const { language } = useDeskLanguage();
  const followed = useRef(chains);
  useEffect(() => {
    followed.current = chains;
  }, [chains]);
  const lookWhereTheTraderIs = useCallback(
    () =>
      look({
        language,
        chains: followed.current,
        signalThresholdInTicks: readStoredChainLayout().signalThresholdInTicks,
      }),
    [look, language],
  );
  useTraderPresence(lookWhereTheTraderIs, secondsBetweenLooks * 1_000);
  return null;
}

export function DeskWatch({
  look,
  chains,
  secondsBetweenLooks,
  hasTokensLeft,
}: Readonly<{ look: Look; chains: readonly ChainSelection[]; secondsBetweenLooks: number; hasTokensLeft: boolean }>) {
  const { t } = useTranslation();
  const [isWatching, setIsWatching] = useState(() => window.localStorage.getItem(deskWatchStorageKey) === "on");
  const choose = (watches: boolean) => {
    window.localStorage.setItem(deskWatchStorageKey, watches ? "on" : "off");
    setIsWatching(watches);
  };
  return (
    <label className="desk-watch" title={t("assistant.watch.explained")}>
      <input type="checkbox" checked={isWatching} onChange={(event) => choose(event.target.checked)} />
      {t("assistant.watch.label")}
      {isWatching && hasTokensLeft && (
        <LooksWhileTheTraderIsPresent look={look} chains={chains} secondsBetweenLooks={secondsBetweenLooks} />
      )}
    </label>
  );
}

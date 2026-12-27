import { useDeskLanguage } from "@pricing/desk-kit/i18n/deskLanguage";
import { useCallback, useState } from "react";
import { useTranslation } from "react-i18next";
import { useTraderPresence } from "../shell/traderPresence";
import "./DeskWatch.css";

export const deskWatchStorageKey = "pricing-desk.assistant-watch";

type Look = (language: string) => Promise<void>;

function LooksWhileTheTraderIsPresent({
  look,
  secondsBetweenLooks,
}: Readonly<{ look: Look; secondsBetweenLooks: number }>) {
  const { language } = useDeskLanguage();
  const lookInTheLanguageOfTheTrader = useCallback(() => look(language), [look, language]);
  useTraderPresence(lookInTheLanguageOfTheTrader, secondsBetweenLooks * 1_000);
  return null;
}

export function DeskWatch({
  look,
  secondsBetweenLooks,
  hasTokensLeft,
}: Readonly<{ look: Look; secondsBetweenLooks: number; hasTokensLeft: boolean }>) {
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
        <LooksWhileTheTraderIsPresent look={look} secondsBetweenLooks={secondsBetweenLooks} />
      )}
    </label>
  );
}

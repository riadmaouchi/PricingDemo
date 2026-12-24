import i18next from "i18next";
import { useCallback, useEffect, useMemo } from "react";
import { initReactI18next, useTranslation } from "react-i18next";
import { en, fr } from "./messages";

export const deskLanguages = [
  { language: "fr", label: "FR", locale: "fr-FR" },
  { language: "en", label: "EN", locale: "en-US" },
] as const;
export type DeskLanguage = (typeof deskLanguages)[number]["language"];
export const deskLanguageStorageKey = "pricing-desk.language";

export function isDeskLanguage(value: unknown): value is DeskLanguage {
  return deskLanguages.some((option) => option.language === value);
}

export function preferredDeskLanguage(stored: string | null, browserLanguages: readonly string[]): DeskLanguage {
  if (isDeskLanguage(stored)) {
    return stored;
  }
  const browserLanguage = browserLanguages.map((language) => language.slice(0, 2)).find(isDeskLanguage);
  return browserLanguage ?? "fr";
}

export function localeOf(language: DeskLanguage): string {
  return deskLanguages.find((option) => option.language === language)?.locale ?? "fr-FR";
}

function readStoredLanguage(): string | null {
  try {
    return window.localStorage.getItem(deskLanguageStorageKey);
  } catch {
    return null;
  }
}

type PageMessages = { readonly fr: object; readonly en: object };

export function startDeskTranslations(language?: DeskLanguage, pageMessages?: PageMessages) {
  const initialLanguage =
    language ?? preferredDeskLanguage(readStoredLanguage(), navigator.languages ?? [navigator.language]);
  if (!i18next.isInitialized) {
    void i18next.use(initReactI18next).init({
      resources: {
        fr: { translation: { ...fr, ...pageMessages?.fr } },
        en: { translation: { ...en, ...pageMessages?.en } },
      },
      lng: initialLanguage,
      fallbackLng: "fr",
      interpolation: { escapeValue: false },
      initAsync: false,
    });
  } else if (pageMessages) {
    i18next.addResourceBundle("fr", "translation", pageMessages.fr, true, false);
    i18next.addResourceBundle("en", "translation", pageMessages.en, true, false);
  }
  if (i18next.isInitialized && i18next.language !== initialLanguage) {
    void i18next.changeLanguage(initialLanguage);
  }
  return i18next;
}

export function useDeskLanguage() {
  const { i18n } = useTranslation();
  const language: DeskLanguage = isDeskLanguage(i18n.language) ? i18n.language : "fr";

  useEffect(() => {
    document.documentElement.lang = language;
  }, [language]);

  const setLanguage = useCallback(
    (next: DeskLanguage) => {
      try {
        window.localStorage.setItem(deskLanguageStorageKey, next);
      } catch {
        return;
      }
      void i18n.changeLanguage(next);
    },
    [i18n],
  );

  return { language, setLanguage };
}

export type DeskFormatters = {
  price: Intl.NumberFormat;
  priceChange: Intl.NumberFormat;
  percentChange: Intl.NumberFormat;
  ticks: Intl.NumberFormat;
  volatility: Intl.NumberFormat;
  rate: Intl.NumberFormat;
  volatilityPoints: Intl.NumberFormat;
  greek: Intl.NumberFormat;
  gamma: Intl.NumberFormat;
  amount: Intl.NumberFormat;
  compactAmount: Intl.NumberFormat;
  percent: Intl.NumberFormat;
  relativeTime: Intl.RelativeTimeFormat;
  strike: Intl.NumberFormat;
  units: Intl.NumberFormat;
  expiry: Intl.DateTimeFormat;
  time: Intl.DateTimeFormat;
  appointment: Intl.DateTimeFormat;
};

export function formattersFor(language: DeskLanguage): DeskFormatters {
  const locale = localeOf(language);
  return {
    price: new Intl.NumberFormat(locale, { minimumFractionDigits: 2, maximumFractionDigits: 2 }),
    priceChange: new Intl.NumberFormat(locale, {
      minimumFractionDigits: 2,
      maximumFractionDigits: 2,
      signDisplay: "exceptZero",
    }),
    percentChange: new Intl.NumberFormat(locale, {
      style: "percent",
      minimumFractionDigits: 2,
      maximumFractionDigits: 2,
      signDisplay: "exceptZero",
    }),
    volatility: new Intl.NumberFormat(locale, { style: "percent", minimumFractionDigits: 1, maximumFractionDigits: 1 }),
    rate: new Intl.NumberFormat(locale, { style: "percent", minimumFractionDigits: 2, maximumFractionDigits: 2 }),
    volatilityPoints: new Intl.NumberFormat(locale, {
      minimumFractionDigits: 1,
      maximumFractionDigits: 1,
      signDisplay: "exceptZero",
    }),
    greek: new Intl.NumberFormat(locale, { minimumFractionDigits: 4, maximumFractionDigits: 4 }),
    amount: new Intl.NumberFormat(locale, { maximumFractionDigits: 1 }),
    compactAmount: new Intl.NumberFormat(locale, { notation: "compact", maximumFractionDigits: 1 }),
    percent: new Intl.NumberFormat(locale, { style: "percent", maximumFractionDigits: 0 }),
    relativeTime: new Intl.RelativeTimeFormat(locale, { numeric: "auto", style: "short" }),
    ticks: new Intl.NumberFormat(locale, { maximumFractionDigits: 1, signDisplay: "exceptZero" }),
    gamma: new Intl.NumberFormat(locale, {
      minimumFractionDigits: 4,
      maximumFractionDigits: 7,
      maximumSignificantDigits: 3,
      roundingPriority: "lessPrecision",
    }),
    strike: new Intl.NumberFormat(locale, { maximumFractionDigits: 4 }),
    units: new Intl.NumberFormat(locale, { maximumFractionDigits: 6 }),
    expiry: new Intl.DateTimeFormat(locale, { day: "2-digit", month: "short", year: "2-digit", timeZone: "UTC" }),
    appointment: new Intl.DateTimeFormat(locale, { dateStyle: "medium", timeStyle: "short", hour12: false }),
    time: new Intl.DateTimeFormat(locale, { hour: "2-digit", minute: "2-digit", second: "2-digit", hour12: false }),
  };
}

export function useDeskFormatters(): DeskFormatters {
  const { language } = useDeskLanguage();
  return useMemo(() => formattersFor(language), [language]);
}

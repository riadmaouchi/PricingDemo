import { useCallback, useEffect, useState } from "react";

const deskThemes = ["terminal", "night", "day"] as const;
export type DeskTheme = (typeof deskThemes)[number];
export type DeskThemePreference = DeskTheme | "system";

export const deskThemePreferences: DeskThemePreference[] = ["terminal", "night", "day", "system"];

export const deskThemeStorageKey = "pricing-desk.theme";
const darkSchemeQuery = "(prefers-color-scheme: dark)";

export function resolveDeskTheme(preference: DeskThemePreference, systemPrefersDark: boolean): DeskTheme {
  if (preference === "system") {
    return systemPrefersDark ? "terminal" : "day";
  }
  return preference;
}

export function isDarkDeskTheme(theme: DeskTheme): boolean {
  return theme !== "day";
}

function readStoredPreference(defaultPreference: DeskThemePreference): DeskThemePreference {
  try {
    const stored = window.localStorage.getItem(deskThemeStorageKey);
    return (deskThemePreferences as readonly (string | null)[]).includes(stored)
      ? (stored as DeskThemePreference)
      : defaultPreference;
  } catch {
    return defaultPreference;
  }
}

function storePreference(preference: DeskThemePreference) {
  try {
    window.localStorage.setItem(deskThemeStorageKey, preference);
  } catch {
    return;
  }
}

export function useDeskTheme(defaultPreference: DeskThemePreference = "terminal") {
  const [preference, setPreference] = useState<DeskThemePreference>(() => readStoredPreference(defaultPreference));
  const [systemPrefersDark, setSystemPrefersDark] = useState(() => window.matchMedia(darkSchemeQuery).matches);
  const theme = resolveDeskTheme(preference, systemPrefersDark);

  useEffect(() => {
    const query = window.matchMedia(darkSchemeQuery);
    const follow = (event: MediaQueryListEvent) => setSystemPrefersDark(event.matches);
    query.addEventListener("change", follow);
    return () => query.removeEventListener("change", follow);
  }, []);

  useEffect(() => {
    document.documentElement.dataset.theme = theme;
    document.documentElement.style.colorScheme = isDarkDeskTheme(theme) ? "dark" : "light";
  }, [theme]);

  const choosePreference = useCallback((next: DeskThemePreference) => {
    storePreference(next);
    setPreference(next);
  }, []);

  return { preference, theme, setPreference: choosePreference };
}

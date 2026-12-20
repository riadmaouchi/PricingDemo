import { PaletteIcon } from "lucide-react";
import { useTranslation } from "react-i18next";
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from "@/components/ui/select";
import { type DeskThemePreference, deskThemePreferences } from "./deskTheme";

type ThemeSwitcherProps = { preference: DeskThemePreference; onChange: (preference: DeskThemePreference) => void };

export function ThemeSwitcher({ preference, onChange }: Readonly<ThemeSwitcherProps>) {
  const { t } = useTranslation();
  return (
    <Select value={preference} onValueChange={(value) => onChange(value as DeskThemePreference)}>
      <SelectTrigger size="sm" aria-label={t("topBar.theme")} className="theme-switcher w-32">
        <PaletteIcon className="text-primary" />
        <SelectValue />
      </SelectTrigger>
      <SelectContent>
        {deskThemePreferences.map((option) => (
          <SelectItem key={option} value={option}>
            {t(`themes.${option}`)}
          </SelectItem>
        ))}
      </SelectContent>
    </Select>
  );
}
